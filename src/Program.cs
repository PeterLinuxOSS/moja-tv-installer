using System.Diagnostics;

namespace MojaTv.Installer;

static class Program
{
    static async Task Main()
    {
        // A second start only makes a second window; two installers at once would take each other's connection to the TV.
        using var one = new Mutex(true, "MojaTV-Instalator", out var first);
        if (!first) return;
        await using var world = new World();
        using var engine = new Engine(world);
        using var window = new Window(engine);
        window.Open();
        Browse(window.Address);
        // The window asks for news all the time; once it is closed, nobody does.
        while (!window.Closed.IsCancellationRequested && (engine.Busy || DateTime.UtcNow - window.Seen < TimeSpan.FromMinutes(5)))
            try { await Task.Delay(1000, window.Closed.Token); } catch (OperationCanceledException) { }
    }

    static void Browse(string address)
    {
        if (OperatingSystem.IsWindows())
        {
            // Edge without its bars looks like a program. It is on every Windows 10 and 11.
            foreach (var root in new[] { "ProgramFiles(x86)", "ProgramFiles" })
            {
                var edge = Path.Combine(Environment.GetEnvironmentVariable(root) ?? "", @"Microsoft\Edge\Application\msedge.exe");
                if (!File.Exists(edge)) continue;
                try { Process.Start(new ProcessStartInfo(edge) { ArgumentList = { "--app=" + address, "--window-size=1040,780" } }); return; } catch (System.ComponentModel.Win32Exception) { }
            }
            Process.Start(new ProcessStartInfo(address) { UseShellExecute = true });
        }
        else
            try { Process.Start(OperatingSystem.IsMacOS() ? "open" : "xdg-open", address); } catch (System.ComponentModel.Win32Exception) { Console.WriteLine(address); }
    }
}
