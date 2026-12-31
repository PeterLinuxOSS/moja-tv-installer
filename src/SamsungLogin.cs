// The sign-in follows Apps2Samsung.Cli/BrowserSamsungLogin.cs, Copyright (C) 2025-2026 Patrick Stel and contributors, GPL-3.0-only.
// Changed: listens on this computer only, the page opens the sign-in itself, texts in Slovak.
using System.Net;
using System.Net.Sockets;
using System.Text;
using System.Text.Json;
using Apps2Samsung.Helpers.Core;
using Apps2Samsung.Interfaces;
using Apps2Samsung.Models;
using Apps2Samsung.Samsung;

namespace MojaTv.Installer;

/// <summary>Samsung account sign-in in the browser. The password is typed on Samsung's page, never here.</summary>
sealed class SamsungLogin(Action<string> show) : ISamsungLoginService
{
    public async Task<SamsungAuth> LoginAsync(CancellationToken stop = default)
    {
        using var time = CancellationTokenSource.CreateLinkedTokenSource(stop);
        time.CancelAfter(TimeSpan.FromMinutes(15));
        // Browsers take "localhost" for either of the two. Only this computer may answer, so Windows does not ask about the firewall.
        var four = new TcpListener(IPAddress.Loopback, SamsungOAuth.CallbackPort);
        var six = new TcpListener(IPAddress.IPv6Loopback, SamsungOAuth.CallbackPort);
        var result = new TaskCompletionSource<SamsungAuth>(TaskCreationOptions.RunContinuationsAsynchronously);
        try
        {
            try { four.Start(); }
            catch (SocketException e) { throw new Problem("Prihlásenie sa nedá prijať. Zavri iné programy na inštaláciu do televízora a skús znova.", e); }
            try { six.Start(); } catch (SocketException) { /* a computer without IPv6 */ }
            show(SamsungOAuth.BuildAuthorizeUrl(SamsungOAuth.LoopbackRedirectUri));
            _ = Listen(four, result, time.Token);
            if (six.Server.IsBound) _ = Listen(six, result, time.Token);
            return await result.Task.WaitAsync(time.Token);
        }
        catch (OperationCanceledException) when (!stop.IsCancellationRequested) { throw new Problem("Prihlásenie účtom Samsung neprišlo. Skús to znova."); }
        finally { four.Stop(); six.Stop(); }
    }

    static async Task Listen(TcpListener at, TaskCompletionSource<SamsungAuth> result, CancellationToken stop)
    {
        while (!stop.IsCancellationRequested && !result.Task.IsCompleted)
        {
            TcpClient client;
            try { client = await at.AcceptTcpClientAsync(stop); } catch { return; }
            _ = Task.Run(async () =>
            {
                using (client)
                    try { await One(client.GetStream(), result, stop); } catch (Exception e) when (e is IOException or OperationCanceledException or JsonException) { /* the next one */ }
            }, stop);
        }
    }

    static async Task One(NetworkStream stream, TaskCompletionSource<SamsungAuth> result, CancellationToken stop)
    {
        var data = new MemoryStream();
        var part = new byte[8192];
        int head = -1, length = 0;
        while (data.Length < 200_000)
        {
            if (head < 0)
            {
                var text = Encoding.ASCII.GetString(data.GetBuffer(), 0, (int)data.Length);
                if ((head = text.IndexOf("\r\n\r\n", StringComparison.Ordinal)) >= 0)
                    foreach (var line in text[..head].Split("\r\n"))
                        if (line.StartsWith("Content-Length:", StringComparison.OrdinalIgnoreCase)) int.TryParse(line[15..], out length);
            }
            if (head >= 0 && data.Length >= head + 4 + length) break;
            var n = await stream.ReadAsync(part, stop);
            if (n == 0) break;
            data.Write(part, 0, n);
        }
        if (head < 0) return;
        var all = Encoding.UTF8.GetString(data.GetBuffer(), 0, (int)data.Length);
        var cut = all.IndexOf("\r\n\r\n", StringComparison.Ordinal);
        var fields = all[(cut + 4)..].Split('&').Select(p => p.Split('=', 2)).Where(p => p.Length == 2).GroupBy(p => p[0]).ToDictionary(g => g.Key, g => WebUtility.UrlDecode(g.First()[1]));
        SamsungAuth? auth = null;
        if (all.StartsWith("POST " + SamsungOAuth.CallbackPath, StringComparison.Ordinal) && SamsungOAuth.IsValidState(fields.GetValueOrDefault("state")) && fields.GetValueOrDefault("code") is { Length: > 0 } code)
        {
            auth = JsonSerializer.Deserialize<SamsungAuth>(code, JsonSerializerOptionsProvider.Default);
            if (auth != null) auth.state = fields["state"];
        }
        var page = "<!DOCTYPE html><meta charset=utf-8><title>Moja TV</title><body style='font:24px Verdana,sans-serif;text-align:center;padding:15vh 20px'>"
            + (auth != null ? "<b>Hotovo, si prihlásený.</b><p>Zavri túto kartu a vráť sa do inštalátora.<script>setTimeout(close,1500)</script>" : "Tu nič nie je.");
        await stream.WriteAsync(Encoding.UTF8.GetBytes($"HTTP/1.1 {(auth != null ? "200 OK" : "404 Not Found")}\r\nContent-Type: text/html; charset=utf-8\r\nContent-Length: {Encoding.UTF8.GetByteCount(page)}\r\nConnection: close\r\n\r\n{page}"), stop);
        if (auth != null) result.TrySetResult(auth);
    }
}
