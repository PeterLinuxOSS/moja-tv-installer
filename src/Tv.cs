namespace MojaTv.Installer;

/// <summary>What a television says about itself. Dev = Developer Mode is on, Host = the only computer it lets in.</summary>
sealed record Tv(string Ip, string Name, string Model, string Id, bool Dev, string Host);

/// <summary>A failure explained in words the user can act on.</summary>
sealed class Problem(string text, Exception? cause = null) : Exception(text, cause);

/// <summary>The TV wants a certificate made with a Samsung account.</summary>
sealed class NeedsSamsung(Exception cause) : Exception(cause.Message, cause);

/// <summary>The user does not want the old copy removed.</summary>
sealed class Kept : Exception;

interface IRemote : IAsyncDisposable
{
    Task<bool> Key(string key, CancellationToken stop);
}

/// <summary>Everything the installer does with the world outside; the tests put a made-up television here.</summary>
interface IWorld
{
    Task<List<Tv>> Search(CancellationToken stop);
    /// <summary>The TV's own words, or null when it does not answer.</summary>
    Task<Tv?> Read(string ip, CancellationToken stop);
    /// <summary>The address under which the TV sees this computer.</summary>
    string MyAddress(string ip);
    /// <summary>Waits for "Allow" on the TV. Null when it was refused or nobody answered.</summary>
    Task<IRemote?> Remote(Tv tv, CancellationToken stop);
    Task<bool> Reachable(string ip, CancellationToken stop);
    Task<string> Download(Action<int> percent, CancellationToken stop);
    /// <summary>True when this computer already has a certificate made with a Samsung account.</summary>
    bool HasSamsung(Tv tv);
    Task Install(Tv tv, string package, bool samsung, Action<string> login, Action<string, int?> progress, Func<Task<bool>> mayRemove, CancellationToken stop);
    Task<bool> Open(Tv tv, CancellationToken stop);
}
