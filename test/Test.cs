using System.Net.Http.Json;
using System.Text.Json;
using Apps2Samsung.Certificate;
using Apps2Samsung.Packaging;
using Apps2Samsung.Samsung;
using MojaTv.Installer;

// dotnet run --project test            all tests, without any television
// dotnet run --project test serve 8399 the window with a made-up television, for looking at it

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
        if (args is ["search", var net])
        {
            // The real search as the phone does it, e.g. search 192.168.0.5/23. Only looks.
            var (from, clock) = (net.Split('/'), System.Diagnostics.Stopwatch.StartNew());
            foreach (var t in await new World(() => [World.Home(System.Net.IPAddress.Parse(from[0]), int.Parse(from[1]))]).Search(default)) Console.WriteLine($"{t.Ip} {t.Model}");
            Console.WriteLine($"{clock.Elapsed.TotalSeconds:0} s"); return 0;
        }
        Environment.SetEnvironmentVariable("MOJATV_DATA", Directory.CreateTempSubdirectory("mojatv").FullName);

        await Test("the TV in the other half of a bigger home network", () =>
        {
            static bool Sees(string mine, int prefix, string tv) => World.Home(System.Net.IPAddress.Parse(mine), prefix).Contains(System.Net.IPAddress.Parse(tv));
            Is(Sees("192.168.0.37", 23, "192.168.1.80"), "/23"); Is(Sees("192.168.0.37", 22, "192.168.3.80"), "/22"); Is(!Sees("192.168.0.37", 24, "192.168.1.80"), "/24");
            Is(Sees("10.0.4.37", 16, "10.0.7.80") && !Sees("10.0.4.37", 16, "10.0.99.80"), "/16 must stay small"); Is(Sees("192.168.1.5", 0, "192.168.1.80"), "unknown");
            return Task.CompletedTask;
        });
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
            foreach (var (text, word) in new[] { ("Not enough free space on the TV [116].", "miesto"), ("The TV refused this package ([118, -4]).", "starý"), ("The TV rejected ([118, -12]: x)", "dátum"), ("refused ([118, -22])", "Zmaž"), ("Connection to the TV was interrupted.", "zásuvky"), ("Install failed: Remote closed stream while reading", "zásuvky"), ("Install failed: ?", "neprijal") }) Is(World.Explain(new InvalidOperationException(text)).Contains(word), text);
            return Task.CompletedTask;
        });
        Directory.Delete(Environment.GetEnvironmentVariable("MOJATV_DATA")!, true);
        Console.WriteLine(bad == 0 ? "all passed" : bad + " failed"); return bad == 0 ? 0 : 1;
    }

    static async Task Serve(int port)
    {
        var tv = new Fake { Slow = TimeSpan.FromSeconds(1.5), OtherCopy = true, NoTv = Environment.GetEnvironmentVariable("NOTV") == "1" }; using var e = new Engine(tv, TimeSpan.FromMilliseconds(400)); using var w = new Window(e); w.Open(port);
        await File.WriteAllTextAsync(Environment.GetEnvironmentVariable("ADDRESS_FILE") ?? "address.txt", w.Address);
        await tv.Live(e, w.Closed.Token);
    }
}
