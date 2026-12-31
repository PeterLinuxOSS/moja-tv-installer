namespace MojaTv.Installer;

/// <summary>A television that behaves as the real ones do, faults included.</summary>
sealed class Fake : IWorld
{
    public const string Me = "192.168.1.25";
    public bool Dev, WindowOpen, Off, TakesTizen, OtherCopy, Refuses, NoTv, Account, Dies, Lags; public string Host = "", Pending = ""; public bool PendingDev;
    public List<string> Pressed = []; public List<string> Log = []; int lag;
    public TimeSpan Slow = TimeSpan.Zero;
    /// <summary>The real sign-in, where a test wants to try it.</summary>
    public Func<Action<string>, CancellationToken, Task>? SignIn;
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
        if (samsung && !Account && SignIn != null) { await SignIn(login, stop); Account = true; progress("Vytváram…", 5); }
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

    /// <summary>The made-up user of the TV: fills the window in, restarts, signs in.</summary>
    public async Task Live(Engine e, CancellationToken stop)
    {
        while (!stop.IsCancellationRequested)
        {
            await Task.Delay(100, CancellationToken.None);
            if (e.Now.Step == "window") { PendingDev = true; Pending = Me; }
            if (e.Now.Step == "restart" && !Dev) { await Task.Delay(4000, CancellationToken.None); Restart(true); await Task.Delay(4000, CancellationToken.None); Back(); }
            if (e.Now.Step == "samsung" && !Account && SignIn == null) { await Task.Delay(4000, CancellationToken.None); Account = true; }
        }
    }
}
