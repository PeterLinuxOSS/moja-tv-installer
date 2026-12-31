using System.Net.Http.Json;
using System.Text.Json;
using Apps2Samsung.Certificate;
using Apps2Samsung.Packaging;
using Apps2Samsung.Samsung;
using MojaTv.Installer;

// dotnet run --project test            all tests, without any television
// dotnet run --project test serve 8399 the window with a made-up television, for looking at it

/// <summary>A television that behaves as the real ones do, faults included.</summary>
sealed class Fake : IWorld
{
    public const string Me = "192.168.1.25";
    public bool Dev, WindowOpen, Off, TakesTizen, OtherCopy, Refuses, NoTv, Account, Dies, Lags; public string Host = "", Pending = ""; public bool PendingDev;
    public List<string> Pressed = []; public List<string> Log = []; int lag;
    public TimeSpan Slow = TimeSpan.Zero;
    Tv Tv => new("192.168.1.30", "Obývačka <b>TV</b>", "QE65Q90R", "uuid:1", Dev, Host);
    public async Task<List<Tv>> Search(CancellationToken stop) { await Task.Delay(Slow, stop); return NoTv ? [] : [Tv]; }
    public Task<Tv?> Read(string ip, CancellationToken stop) => Task.FromResult(Off || ip != "192.168.1.30" ? null : lag-- > 0 ? Tv with { Dev = false } : Tv);
    public string MyAddress(string ip) => Me;
    public async Task<IRemote?> Remote(Tv tv, CancellationToken stop) { await Task.Delay(Slow, stop); if (Refuses) { Refuses = false; return null; } return new Hand(this); }
    public Task<bool> Reachable(string ip, CancellationToken stop) => Task.FromResult(!Off);
    public async Task<string> Download(Action<int> percent, CancellationToken stop) { for (var i = 0; i <= 100; i += 20) { percent(i); await Task.Delay(Slow / 5, stop); } return "x"; }
    public bool HasSamsung(Tv tv) => Account;
    public async Task Install(Tv tv, string package, bool samsung, Action<string> login, Action<string, int?> progress, Func<Task<bool>> mayRemove, CancellationToken stop)
    {
        Log.Add(samsung ? "samsung" : "tizen");
        if (!samsung && !TakesTizen) throw new NeedsSamsung(new Exception("chain"));
        if (samsung && !Account) { login("https://account.samsung.com/x"); while (!Account) await Task.Delay(10, stop); progress("Vytváram…", 5); }
        if (Dies) throw new Problem("Televízor neodpovedá.", new IOException("reset"));
        if (OtherCopy) { if (!await mayRemove()) throw new Kept(); Log.Add("removed"); }
        for (var i = 0; i <= 100; i += 10) { progress("Inštalujem do televízora…", i); await Task.Delay(Slow / 5, stop); }
    }
    public Task<bool> Open(Tv tv, CancellationToken stop) { Log.Add("open"); return Task.FromResult(true); }
    public void Restart(bool set) { Off = true; if (set) { Dev = PendingDev; Host = Pending; } }
    public void Back() { Off = false; if (Lags) lag = 2; }
    sealed class Hand(Fake tv) : IRemote
    {
        public Task<bool> Key(string key, CancellationToken stop) { tv.Pressed.Add(key); if (string.Concat(tv.Pressed).EndsWith("KEY_1KEY_2KEY_3KEY_4KEY_5")) tv.WindowOpen = true; return Task.FromResult(true); }
        public ValueTask DisposeAsync() { tv.Log.Add("hang"); return default; }
    }
}

static class Tests
{
    static readonly TimeSpan Tick = TimeSpan.FromMilliseconds(15);
    static int bad;
    static async Task Test(string name, Func<Task> body) { try { await body(); Console.WriteLine("OK   " + name); } catch (Exception e) { bad++; Console.WriteLine("FAIL " + name + "\n     " + e.Message); } }
    static void Is(bool ok, string what) { if (!ok) throw new Exception(what); }
    static async Task<Screen> At(Engine e, string step, int after = -1)
    {
        for (var i = 0; i < 400; i++) { if (e.Now.Step == step && e.Now.N > after) return e.Now; await Task.Delay(10); }
        throw new Exception($"expected {step}, is {e.Now.Step} {JsonSerializer.Serialize(e.Now.Data)}");
    }
    static async Task Click(Engine e, string step, string what, string value = "") { var s = await At(e, step); Is(await e.Do(s.N, what, value), $"{what} on {step} not taken"); }
    static async Task ToWindow(Engine e) { await e.Do(0, "start", ""); await Click(e, "tvs", "tv", "192.168.1.30"); await Click(e, "apps", "send"); await At(e, "window"); }

    static async Task<int> Main(string[] args)
    {
        if (args is ["serve", var port]) { await Serve(int.Parse(port)); return 0; }
        Environment.SetEnvironmentVariable("MOJATV_DATA", Directory.CreateTempSubdirectory("mojatv").FullName);

        await Test("a new TV: allow, 12345, window, restart, Samsung sign-in, done", async () =>
        {
            var tv = new Fake(); using var e = new Engine(tv, Tick);
            await ToWindow(e);
            Is(tv.WindowOpen, "window not open"); Is(JsonSerializer.Serialize(e.Now.Data).Contains(Fake.Me), "address");
            Is(await e.Do(0, "key", "KEY_RIGHT"), "key"); Is(!await e.Do(0, "key", "KEY_POWER"), "power key let through");
            tv.PendingDev = true; tv.Pending = Fake.Me;
            await Click(e, "window", "is-set"); await At(e, "restart"); Is(tv.Log.Contains("hang"), "remote not let go");
            tv.Restart(true); await Task.Delay(120); Is(JsonSerializer.Serialize(e.Now.Data).Contains("true"), "off not noticed"); tv.Back();
            await At(e, "samsung"); tv.Account = true;
            await At(e, "done"); Is(string.Join(",", tv.Log) == "hang,tizen,samsung,open", string.Join(",", tv.Log));
        });
        await Test("a TV that is ready goes straight to the install, also without an account", async () =>
        {
            var tv = new Fake { Dev = true, Host = Fake.Me, TakesTizen = true }; using var e = new Engine(tv, Tick);
            await e.Do(0, "start", ""); await Click(e, "tvs", "tv", "192.168.1.30"); await At(e, "done"); Is(tv.Pressed.Count == 0 && tv.Log[0] == "tizen", "touched the TV");
        });
        await Test("a TV set for another computer says so", async () =>
        {
            var tv = new Fake { Dev = true, Host = "192.168.1.99" }; using var e = new Engine(tv, Tick);
            await e.Do(0, "start", ""); await Click(e, "tvs", "tv", "192.168.1.30"); var s = await At(e, "apps"); Is(JsonSerializer.Serialize(s.Data).Contains("192.168.1.99"), "other not told");
        });
        await Test("the window was not saved, or has a wrong address", async () =>
        {
            var tv = new Fake { TakesTizen = true }; using var e = new Engine(tv, Tick);
            await ToWindow(e); await Click(e, "window", "is-set"); await At(e, "restart"); tv.Restart(false); await Task.Delay(100); tv.Back();
            var s = await At(e, "not-set"); Is(JsonSerializer.Serialize(s.Data).Contains("\"on\":false"), "on");
            await Click(e, "not-set", "retry"); await Click(e, "apps", "send"); await At(e, "window"); tv.PendingDev = true; tv.Pending = "192.168.1.2"; await Click(e, "window", "is-set");
            await At(e, "restart"); tv.Restart(true); await Task.Delay(100); tv.Back(); s = await At(e, "not-set", s.N); Is(JsonSerializer.Serialize(s.Data).Contains("192.168.1.2\""), "host");
        });
        await Test("a TV that tells the old values just after the start", async () =>
        {
            var tv = new Fake { TakesTizen = true, Lags = true, PendingDev = true, Pending = Fake.Me }; using var e = new Engine(tv, Tick);
            await ToWindow(e); await Click(e, "window", "is-set"); await At(e, "restart"); tv.Restart(true); await Task.Delay(100); tv.Back(); await At(e, "done");
        });
        await Test("the user says it is back though it never went off", async () =>
        {
            var tv = new Fake { TakesTizen = true }; using var e = new Engine(tv, Tick);
            await ToWindow(e); await Click(e, "window", "is-set"); await Click(e, "restart", "is-back"); await At(e, "not-set");
        });
        await Test("refused on the TV, then allowed", async () =>
        {
            var tv = new Fake { Refuses = true }; using var e = new Engine(tv, Tick);
            await e.Do(0, "start", ""); await Click(e, "tvs", "tv", "192.168.1.30"); await Click(e, "refused", "retry"); await At(e, "apps");
        });
        await Test("nothing found, wrong addresses, then the right one", async () =>
        {
            var tv = new Fake { NoTv = true, Dev = true, Host = Fake.Me, TakesTizen = true }; using var e = new Engine(tv, Tick);
            await e.Do(0, "start", "");
            var n = -1;
            foreach (var x in new[] { "abc", "1", "::1", "192.168.1.31" }) { var s = await At(e, "tvs", n); n = s.N; await e.Do(n, "tv", x); s = await At(e, "tvs", n); Is(!JsonSerializer.Serialize(s.Data).Contains("\"wrong\":null"), x); }
            await Click(e, "tvs", "tv", " 192.168.1.30 "); await At(e, "done");
        });
        await Test("an old copy from elsewhere: kept, then removed", async () =>
        {
            var tv = new Fake { Dev = true, Host = Fake.Me, TakesTizen = true, OtherCopy = true }; using var e = new Engine(tv, Tick);
            await e.Do(0, "start", ""); await Click(e, "tvs", "tv", "192.168.1.30"); await Click(e, "remove", "no"); await At(e, "problem"); Is(!tv.Log.Contains("removed"), "removed without a yes");
            await e.Do(0, "start", ""); await Click(e, "tvs", "tv", "192.168.1.30"); await Click(e, "remove", "yes"); await At(e, "done");
        });
        await Test("a failure is told and can be repeated", async () =>
        {
            var tv = new Fake { Dev = true, Host = Fake.Me, TakesTizen = true, Dies = true }; using var e = new Engine(tv, Tick);
            await e.Do(0, "start", ""); await Click(e, "tvs", "tv", "192.168.1.30"); var s = await At(e, "problem"); Is(JsonSerializer.Serialize(s.Data).Contains("reset"), "detail"); tv.Dies = false;
            await e.Do(0, "start", ""); await Click(e, "tvs", "tv", "192.168.1.30"); await At(e, "done");
        });
        await Test("old and double clicks do nothing; starting again ends the sign-in", async () =>
        {
            var tv = new Fake { Dev = true, Host = Fake.Me }; using var e = new Engine(tv, Tick);
            await e.Do(0, "start", ""); var s = await At(e, "tvs"); Is(!await e.Do(s.N - 1, "tv", "192.168.1.30"), "old"); Is(!await e.Do(s.N, "yes", ""), "foreign"); Is(await e.Do(s.N, "tv", "192.168.1.30"), "first"); Is(!await e.Do(s.N, "tv", "192.168.1.30"), "second");
            await At(e, "samsung"); Is(await e.Do(0, "again", ""), "again"); await At(e, "tvs"); tv.Account = true; await Task.Delay(100); Is(e.Now.Step == "tvs", "old round goes on: " + e.Now.Step);
        });
        await Test("the window answers only to its own page", async () =>
        {
            using var e = new Engine(new Fake(), Tick); using var w = new Window(e); w.Open(); using var http = new HttpClient();
            var root = new Uri(w.Address).GetLeftPart(UriPartial.Authority); var secret = w.Address.Split('#')[1];
            Is((await http.GetAsync(root + "/")).IsSuccessStatusCode, "page"); Is((int)(await http.GetAsync(root + "/api/state")).StatusCode == 403, "state without the secret"); Is((int)(await http.GetAsync(root + "/..%2f..%2fca.x.html")).StatusCode is 404 or 400 or 403, "path"); Is((int)(await http.GetAsync(root + "/ca.vd_tizen_dev_public2.crt")).StatusCode == 404, "other files");
            http.DefaultRequestHeaders.Add("X-Key", secret); Is((await http.GetStringAsync(root + "/api/state")).Contains("\"start\""), "state");
            Is((int)(await http.PostAsync(root + "/api/do", new StringContent("{"))).StatusCode == 400, "broken"); Is(await (await http.PostAsJsonAsync(root + "/api/do", new { n = 0, what = "start" })).Content.ReadAsStringAsync() == "true", "start");
        });
        await Test("the Samsung sign-in comes back only with the right state", async () =>
        {
            string? shown = null; var login = new SamsungLogin(a => shown = a).LoginAsync(); while (shown == null) await Task.Delay(5);
            Is(shown.StartsWith("https://account.samsung.com/") && shown.Contains("localhost%3A4794"), shown);
            using var http = new HttpClient(); var to = SamsungOAuth.LoopbackRedirectUri; var code = JsonSerializer.Serialize(new { access_token = "a+b/c=", userId = "u", inputEmailID = "x@example.com" });
            FormUrlEncodedContent Form(string state) => new(new Dictionary<string, string> { ["state"] = state, ["code"] = code });
            Is((int)(await http.PostAsync(to, Form("other"))).StatusCode == 404, "foreign state"); Is((int)(await http.GetAsync(to)).StatusCode == 404, "get");
            foreach (var host in new[] { "127.0.0.1", "[::1]" }) { var r = await http.PostAsync(to.Replace("localhost", host), Form(SamsungOAuth.State)); Is(r.IsSuccessStatusCode, host); break; }
            var auth = await login.WaitAsync(TimeSpan.FromSeconds(3)); Is(auth.access_token == "a+b/c=" && auth.inputEmailID == "x@example.com", auth.access_token);
        });
        await Test("the real package is downloaded and signed", async () =>
        {
            await using var world = new World(); var last = 0; var file = await world.Download(p => last = p, default); Is(last == 100, "percent");
            var (app, _) = await WgtManifest.ReadIdsAsync(file); Is(app == "MojaTV0001.App", app ?? "?"); Is(!WgtPrivileges.RequiresPartner(file), "needs partner");
            var p = await TizenProfileStore.EnsureAsync(Files.Certificates, TizenDistributorLevel.Public); var again = await TizenProfileStore.EnsureAsync(Files.Certificates, TizenDistributorLevel.Public); Is(p.Password == again.Password, "a new certificate each time");
            await using var sdb = new Apps2Samsung.Sdb.InProcessSdbEngine(); var r = await sdb.ResignAsync(file, p.AuthorP12, p.DistributorP12, p.Password); Is(r.ExitCode == 0, r.Output + r.Error);
            using var zip = System.IO.Compression.ZipFile.OpenRead(file); Is(zip.GetEntry("author-signature.xml") != null && zip.GetEntry("signature1.xml") != null, "signatures"); Is(Files.Ca() is var ca && Directory.GetFiles(ca).Length == 3, "ca");
        });
        await Test("failures are explained in Slovak", () =>
        {
            foreach (var (text, word) in new[] { ("Not enough free space on the TV [116].", "miesto"), ("The TV refused this package ([118, -4]).", "starý"), ("The TV rejected ([118, -12]: x)", "dátum"), ("refused ([118, -22])", "Zmaž"), ("Connection to the TV was interrupted.", "zásuvky"), ("Install failed: ?", "neprijal") }) Is(World.Explain(new InvalidOperationException(text)).Contains(word), text);
            return Task.CompletedTask;
        });
        Directory.Delete(Environment.GetEnvironmentVariable("MOJATV_DATA")!, true);
        Console.WriteLine(bad == 0 ? "all passed" : bad + " failed"); return bad == 0 ? 0 : 1;
    }

    static async Task Serve(int port)
    {
        var tv = new Fake { Slow = TimeSpan.FromSeconds(1.5), OtherCopy = true, NoTv = Environment.GetEnvironmentVariable("NOTV") == "1" }; using var e = new Engine(tv, TimeSpan.FromMilliseconds(400)); using var w = new Window(e); w.Open(port);
        await File.WriteAllTextAsync(Environment.GetEnvironmentVariable("ADDRESS_FILE") ?? "address.txt", w.Address);
        // The made-up user of the TV: fills the window in, restarts, signs in.
        while (!w.Closed.IsCancellationRequested)
        {
            await Task.Delay(100);
            if (e.Now.Step == "window") { tv.PendingDev = true; tv.Pending = Fake.Me; }
            if (e.Now.Step == "restart" && !tv.Dev) { await Task.Delay(4000); tv.Restart(true); await Task.Delay(4000); tv.Back(); }
            if (e.Now.Step == "samsung" && !tv.Account) { await Task.Delay(4000); tv.Account = true; }
        }
    }
}
