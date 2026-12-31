using System.Net;
using System.Net.Sockets;

namespace MojaTv.Installer;

/// <summary>What the window shows. Every change has a new number, so an answer to an older screen is not taken.</summary>
sealed record Screen(int N, string Step, object? Data = null);

/// <summary>Leads the user from "find the TV" to "it is installed".</summary>
sealed class Engine(IWorld world, TimeSpan? tick = null) : IDisposable
{
    static readonly HashSet<string> Keys = [.. Enumerable.Range(0, 10).Select(i => "KEY_" + i), "KEY_UP", "KEY_DOWN", "KEY_LEFT", "KEY_RIGHT", "KEY_ENTER", "KEY_RETURN", "KEY_HOME"];
    readonly TimeSpan tick = tick ?? TimeSpan.FromSeconds(2);
    readonly Lock gate = new();
    CancellationTokenSource run = new();
    TaskCompletionSource<(string What, string Value)>? answer;
    string[] allowed = [];
    IRemote? remote;
    int n;

    public Screen Now { get; private set; } = new(0, "start");
    public bool Busy => Now.Step is "install";

    Screen Show(string step, object? data = null) { lock (gate) { answer = null; allowed = []; return Now = new(++n, step, data); } }

    // The same screen with newer numbers in it; buttons stay valid.
    void Update(object data) { lock (gate) Now = Now with { Data = data }; }

    Task<(string What, string Value)> Ask(string step, object? data, params string[] answers)
    {
        lock (gate)
        {
            Now = new(++n, step, data);
            allowed = answers;
            answer = new(TaskCreationOptions.RunContinuationsAsynchronously);
            return answer.Task;
        }
    }

    /// <summary>A click in the window. False when it belongs to a screen that is gone.</summary>
    public async Task<bool> Do(int screen, string what, string value)
    {
        if (what == "start") { if (Now.Step is not ("start" or "problem" or "done")) return false; Start(); return true; }
        if (what == "again") { if (Busy) return false; Start(); return true; }
        if (what == "key")
        {
            var r = remote;
            return r != null && Keys.Contains(value) && await r.Key(value, run.Token);
        }
        lock (gate)
        {
            if (screen != Now.N || answer == null || !allowed.Contains(what)) return false;
            allowed = [];
            return answer.TrySetResult((what, value));
        }
    }

    public Task Running { get; private set; } = Task.CompletedTask;

    void Start()
    {
        run.Cancel();
        run = new();
        var stop = run.Token;
        var before = Running;
        Show("search");
        // The earlier round has to let go of the TV first.
        Running = Task.Run(async () => { await before; await Hang(); await Go(stop); }, CancellationToken.None);
    }

    async Task Go(CancellationToken stop)
    {
        try
        {
            var tv = await Choose(stop);
            tv = await Unlock(tv, stop);
            await Put(tv, stop);
        }
        catch (OperationCanceledException) when (stop.IsCancellationRequested) { }
        catch (Kept) { if (!stop.IsCancellationRequested) Show("problem", new { text = "Stará verzia ostala v televízore. Nič sa nezmenilo." }); }
        catch (Exception e) { if (!stop.IsCancellationRequested) Show("problem", new { text = e is Problem ? e.Message : "Niečo sa nepodarilo. Skús to znova.", detail = (e is Problem ? e.InnerException : e)?.Message }); }
        finally { if (!stop.IsCancellationRequested) await Hang(); }
    }

    async Task Hang() { var r = remote; remote = null; if (r != null) await r.DisposeAsync(); }

    // ---- 1. Which television ----
    async Task<Tv> Choose(CancellationToken stop)
    {
        while (true)
        {
            Show("search");
            var found = await world.Search(stop);
            stop.ThrowIfCancellationRequested();
            string? wrong = null;
            while (true)
            {
                var a = await Ask("tvs", new { tvs = found.Select(t => new { t.Ip, t.Name, t.Model }), wrong }, "tv", "search").WaitAsync(stop);
                if (a.What == "search") break;
                var address = a.Value.Trim();
                if (!IPAddress.TryParse(address, out var parsed) || parsed.AddressFamily != AddressFamily.InterNetwork || address.Count(c => c == '.') != 3) { wrong = "Adresa má tvar 192.168.1.30."; continue; }
                Show("search");
                if (await world.Read(address, stop) is { } tv) return tv;
                wrong = $"Na adrese {address} sa neozval televízor Samsung. Je zapnutý?";
            }
        }
    }

    // ---- 2. Developer Mode ----
    bool Ready(Tv tv) => tv.Dev && tv.Host == world.MyAddress(tv.Ip);

    async Task<Tv> Unlock(Tv tv, CancellationToken stop)
    {
        if (Ready(tv) && await world.Reachable(tv.Ip, stop)) return tv;
        while (true)
        {
            // Developer Mode set for another computer has to be changed the same way.
            await Pair(tv, stop);
            var other = tv.Dev && !Ready(tv) ? tv.Host : null;
            var a = await Ask("apps", new { other }, "send", "is-set").WaitAsync(stop);
            while (a.What == "send")
            {
                Show("sending");
                foreach (var digit in "12345")
                {
                    if (remote == null || !await remote.Key("KEY_" + digit, stop)) throw new Problem("Spojenie s televízorom sa prerušilo. Skús to znova.");
                    await Task.Delay(tick / 5, stop);
                }
                a = await Ask("window", new { address = world.MyAddress(tv.Ip) }, "is-set", "send").WaitAsync(stop);
            }
            await Hang();
            tv = await Restart(tv, stop);
            if (Ready(tv)) return tv;
        }
    }

    async Task Pair(Tv tv, CancellationToken stop)
    {
        while (remote == null)
        {
            Show("allow", new { tv.Name });
            using var time = CancellationTokenSource.CreateLinkedTokenSource(stop);
            time.CancelAfter(tick * 45);
            try { remote = await world.Remote(tv, time.Token); } catch (OperationCanceledException) when (!stop.IsCancellationRequested) { }
            if (remote == null) await Ask("refused", null, "retry").WaitAsync(stop);
        }
    }

    /// <summary>Waits until the TV went off, came back and says the right thing. Returns what it says when it does not.</summary>
    async Task<Tv> Restart(Tv tv, CancellationToken stop)
    {
        var asked = Ask("restart", new { off = false }, "is-back");
        bool off = false;
        int quiet = 0;
        while (true)
        {
            await Task.WhenAny(asked, Task.Delay(tick, stop));
            stop.ThrowIfCancellationRequested();
            var now = await world.Read(tv.Ip, stop);
            quiet = now == null ? quiet + 1 : 0;
            // One lost answer is not a restart.
            if (quiet == 2 && !off) { off = true; Update(new { off }); }
            if (now != null && Ready(now) && (off || asked.IsCompleted) && await world.Reachable(tv.Ip, stop)) return now;
            if (now != null && (off || asked.IsCompleted) && !Ready(now))
            {
                // Right after the start some sets still answer with the old values.
                for (var i = 0; i < 5; i++) { await Task.Delay(tick, stop); if (await world.Read(tv.Ip, stop) is { } later) { now = later; if (Ready(now)) return now; } }
                await Ask("not-set", new { on = now.Dev, host = now.Host, address = world.MyAddress(tv.Ip) }, "retry").WaitAsync(stop);
                return now;
            }
            if (now != null && asked.IsCompleted)
            {
                asked = Ask("restart", new { off = false, more = true }, "is-back");
                off = false;
            }
            else if (now == null && asked.IsCompleted) asked = Ask("restart", new { off = true }, "is-back");
        }
    }

    // ---- 3. The app ----
    async Task Put(Tv tv, CancellationToken stop)
    {
        Show("install", new { text = "Sťahujem Moju TV…", percent = 0 });
        var package = await world.Download(p => Update(new { text = "Sťahujem Moju TV…", percent = p / 5 }), stop);
        var samsung = world.HasSamsung(tv);
        async Task<bool> Remove()
        {
            var a = await Ask("remove", null, "yes", "no").WaitAsync(stop);
            Show("install", new { text = "Inštalujem do televízora…", percent = 50 });
            return a.What == "yes" ? true : throw new Kept();
        }
        void Progress(string text, int? percent) { lock (gate) if (Now.Step == "install") Now = Now with { Data = new { text, percent = 25 + (percent ?? 0) * 3 / 4 } }; }
        void Login(string address) => Show("samsung", new { address });
        void Progressing(string text, int? percent) { if (Now.Step == "samsung") Show("install", new { text, percent = 25 }); Progress(text, percent); }

        Show("install", new { text = "Pripravujem…", percent = 25 });
        try { await world.Install(tv, package, samsung, Login, Progressing, Remove, stop); }
        catch (NeedsSamsung) when (!samsung) { await world.Install(tv, package, true, Login, Progressing, Remove, stop); }
        var opened = await world.Open(tv, stop);
        Show("done", new { opened });
    }

    public void Dispose() { run.Cancel(); _ = Hang(); }
}
