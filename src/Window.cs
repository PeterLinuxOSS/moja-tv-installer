using System.Net;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

namespace MojaTv.Installer;

/// <summary>The window is a page served to this computer only. Its requests carry a secret, so no website can click in it.</summary>
sealed class Window(Engine engine) : IDisposable
{
    static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);
    static readonly Dictionary<string, string> Types = new() { [".html"] = "text/html; charset=utf-8", [".js"] = "text/javascript; charset=utf-8", [".css"] = "text/css; charset=utf-8", [".svg"] = "image/svg+xml" };
    readonly string key = Convert.ToHexString(RandomNumberGenerator.GetBytes(16));
    HttpListener listener = new();
    int port;

    public DateTime Seen { get; private set; } = DateTime.UtcNow;
    public CancellationTokenSource Closed { get; } = new();
    public string Address => $"http://localhost:{port}/#{key}";

    public void Open(int from = 0)
    {
        for (var i = 0; ; i++)
        {
            port = from != 0 ? from : RandomNumberGenerator.GetInt32(49200, 65000);
            listener = new();
            listener.Prefixes.Add($"http://localhost:{port}/");
            try { listener.Start(); break; } catch (HttpListenerException) when (i < 20) { listener.Close(); }
        }
        _ = Task.Run(async () =>
        {
            while (listener.IsListening)
                try { var c = await listener.GetContextAsync(); _ = Task.Run(() => Serve(c)); } catch (Exception e) when (e is HttpListenerException or ObjectDisposedException) { return; }
        });
    }

    async Task Serve(HttpListenerContext c)
    {
        try
        {
            c.Response.Headers["Cache-Control"] = "no-store";
            c.Response.Headers["X-Content-Type-Options"] = "nosniff";
            c.Response.Headers["Content-Security-Policy"] = "default-src 'self'; frame-ancestors 'none'";
            var path = c.Request.Url!.AbsolutePath;
            if (c.Request.HttpMethod == "GET" && !path.StartsWith("/api/")) { await File(c, path == "/" ? "/index.html" : path); return; }
            if (c.Request.UserHostName != $"localhost:{port}" || !CryptographicOperations.FixedTimeEquals(Encoding.ASCII.GetBytes(c.Request.Headers["X-Key"] ?? ""), Encoding.ASCII.GetBytes(key))) { await Send(c, 403, "text/plain", []); return; }
            Seen = DateTime.UtcNow;
            if (path == "/api/state") await Send(c, 200, "application/json", JsonSerializer.SerializeToUtf8Bytes(engine.Now, Json));
            else if (path == "/api/do" && c.Request.HttpMethod == "POST")
            {
                using var body = await JsonDocument.ParseAsync(c.Request.InputStream);
                string Word(string name) => body.RootElement.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.String ? v.GetString()! : "";
                var what = Word("what");
                if (what == "close") { await Send(c, 200, "application/json", "true"u8.ToArray()); if (!engine.Busy) Closed.CancelAfter(300); return; }
                var ok = await engine.Do(body.RootElement.TryGetProperty("n", out var n) && n.TryGetInt32(out var number) ? number : -1, what, Word("value"));
                await Send(c, 200, "application/json", ok ? "true"u8.ToArray() : "false"u8.ToArray());
            }
            else await Send(c, 404, "text/plain", []);
        }
        catch (Exception e) when (e is HttpListenerException or IOException or ObjectDisposedException or OperationCanceledException) { }
        catch (Exception e) when (e is JsonException or InvalidOperationException) { try { await Send(c, 400, "text/plain", []); } catch { /* gone */ } }
    }

    static async Task File(HttpListenerContext c, string path)
    {
        var name = Path.GetFileName(path);
        if (path != "/" + name || !Types.TryGetValue(Path.GetExtension(name), out var type) || typeof(Window).Assembly.GetManifestResourceInfo("web." + name) == null) { await Send(c, 404, "text/plain", []); return; }
        using var data = new MemoryStream();
        using (var from = Files.Resource("web." + name)) from.CopyTo(data);
        await Send(c, 200, type, data.ToArray());
    }

    static async Task Send(HttpListenerContext c, int status, string type, byte[] data)
    {
        c.Response.StatusCode = status;
        c.Response.ContentType = type;
        c.Response.ContentLength64 = data.Length;
        await c.Response.OutputStream.WriteAsync(data);
        c.Response.Close();
    }

    public void Dispose() => listener.Close();
}
