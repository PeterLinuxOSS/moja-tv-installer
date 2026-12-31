using System.Net;
using System.Net.Http.Headers;
using System.Net.Sockets;
using System.Text.Json;
using Apps2Samsung.Certificate;
using Apps2Samsung.Install;
using Apps2Samsung.Interfaces;
using Apps2Samsung.Models;
using Apps2Samsung.Packaging;
using Apps2Samsung.Remote;
using Apps2Samsung.Sdb;
using Apps2Samsung.Services;
using TizenSdb.SdbClient;

namespace MojaTv.Installer;

/// <summary>The real television, GitHub and Samsung, through Apps2Samsung.Core.</summary>
sealed class World : IWorld, IAsyncDisposable
{
    const string App = "MojaTV0001.App", Package = "https://github.com/PeterLinuxOSS/moja-tv/releases/latest/download/MojaTV.wgt";
    readonly HttpClient web = new() { Timeout = TimeSpan.FromMinutes(5) }, near = new() { Timeout = TimeSpan.FromSeconds(4) };
    readonly Settings settings = new();
    readonly InProcessSdbEngine sdb;
    readonly NetworkService network;
    readonly Func<List<LocalNetwork>>? local;

    /// <param name="local">The networks of this device where .NET itself cannot list them (Android).</param>
    public World(Func<List<LocalNetwork>>? local = null)
    {
        this.local = local;
        network = new(maxConcurrentHosts: 64, localNetworksProvider: local);
        web.DefaultRequestHeaders.UserAgent.Add(new ProductInfoHeaderValue("MojaTV-Instalator", "1"));
        SdbTcpDevice.KeyDirectory = Files.Keys;
        sdb = new();
    }

    public async Task<List<Tv>> Search(CancellationToken stop)
    {
        var found = await network.GetLocalTizenAddresses(stop);
        var read = await Task.WhenAll(found.Select(d => d.IpAddress).Distinct().Select(ip => Read(ip, stop)));
        return [.. read.OfType<Tv>().OrderBy(t => t.Name)];
    }

    public async Task<Tv?> Read(string ip, CancellationToken stop)
    {
        try
        {
            using var json = JsonDocument.Parse(await near.GetStringAsync($"http://{ip}:8001/api/v2/", stop));
            if (!json.RootElement.TryGetProperty("device", out var d)) return null;
            string Word(string name) => d.TryGetProperty(name, out var v) ? v.ToString() : "";
            return new(ip, WebUtility.HtmlDecode(Word("name")) is { Length: > 0 } name ? name : "Samsung TV", Word("modelName"), Word("id") is { Length: > 0 } id ? id : ip, Word("developerMode") == "1", Word("developerIP"));
        }
        catch (Exception e) when (e is HttpRequestException or JsonException or InvalidOperationException || e is OperationCanceledException && !stop.IsCancellationRequested) { return null; }
    }

    /// <summary>A network to search. Some homes have 512 addresses or 1024, with the TV in the other half; more would take minutes.</summary>
    public static LocalNetwork Home(IPAddress mine, int prefix, string? name = null) => new(mine, LocalNetwork.MaskFromPrefixLength(prefix is > 0 and < 22 ? 22 : prefix), name);

    // The way to the TV decides, not the first network card. Nothing is sent.
    public string MyAddress(string ip)
    {
        var tv = IPAddress.Parse(ip);
        using var s = new Socket(AddressFamily.InterNetwork, SocketType.Dgram, ProtocolType.Udp);
        IPAddress? used = null;
        try { s.Connect(tv, 8001); used = ((IPEndPoint)s.LocalEndPoint!).Address; } catch (SocketException) when (local != null) { }
        // A phone can be on Wi-Fi and on mobile data at once; the address has to be one from the TV's network.
        var near = local?.Invoke().Where(n => n.Contains(tv)).Select(n => n.Address).ToList() ?? [];
        return (near.Count == 0 || used != null && near.Contains(used) ? used ?? IPAddress.Loopback : near[0]).ToString();
    }

    public async Task<bool> Reachable(string ip, CancellationToken stop)
    {
        using var time = CancellationTokenSource.CreateLinkedTokenSource(stop);
        time.CancelAfter(3000);
        using var c = new TcpClient();
        try { await c.ConnectAsync(ip, 26101, time.Token); return true; }
        catch (Exception e) when (e is SocketException || e is OperationCanceledException && !stop.IsCancellationRequested) { return false; }
    }

    public async Task<IRemote?> Remote(Tv tv, CancellationToken stop)
    {
        var can = await SamsungRemoteClient.ProbeAsync(tv.Ip, stop);
        var client = new SamsungRemoteClient(tv.Ip, "Moja TV", Files.Token(tv.Id), can.UsesToken || !can.Supported);
        client.TokenIssued += token => Files.SaveToken(tv.Id, token);
        if (await client.ConnectAsync(stop)) return new Hand(client);
        await client.DisposeAsync();
        return null;
    }

    sealed class Hand(SamsungRemoteClient client) : IRemote
    {
        public Task<bool> Key(string key, CancellationToken stop) => client.SendKeyAsync(key, stop);
        public ValueTask DisposeAsync() => client.DisposeAsync();
    }

    public async Task<string> Download(Action<int> percent, CancellationToken stop)
    {
        var to = Path.Combine(Files.Work, "MojaTV.wgt");
        try
        {
            using var r = await web.GetAsync(Package, HttpCompletionOption.ResponseHeadersRead, stop);
            r.EnsureSuccessStatusCode();
            var all = r.Content.Headers.ContentLength ?? 0;
            await using (var from = await r.Content.ReadAsStreamAsync(stop))
            await using (var file = File.Create(to))
            {
                var part = new byte[81920];
                long done = 0;
                for (int got; (got = await from.ReadAsync(part, stop)) > 0;)
                {
                    await file.WriteAsync(part.AsMemory(0, got), stop);
                    done += got;
                    if (all > 0) percent((int)(done * 100 / all));
                }
            }
            var (id, _) = await WgtManifest.ReadIdsAsync(to);
            if (id != App) throw new InvalidDataException("Downloaded package has id " + id);
            return to;
        }
        catch (Exception e) when (e is HttpRequestException or IOException or InvalidDataException || e is OperationCanceledException && !stop.IsCancellationRequested)
        {
            throw new Problem("Moju TV sa nepodarilo stiahnuť. Skontroluj internet a skús znova.", e);
        }
    }

    static CertificatePrivilegeLevel Level(string package) => WgtPrivileges.RequiresPartner(package) ? CertificatePrivilegeLevel.Partner : CertificatePrivilegeLevel.Public;

    public bool HasSamsung(Tv tv) => CertificateProvisioningService.HasProfile(Files.Certificates, CertificatePrivilegeLevel.Public) || CertificateProvisioningService.HasProfile(Files.Certificates, CertificatePrivilegeLevel.Partner);

    public async Task Install(Tv tv, string package, bool samsung, Action<string> login, Action<string, int?> progress, Func<Task<bool>> mayRemove, CancellationToken stop)
    {
        // Signing changes the file, so each try has its own.
        var copy = Path.Combine(Files.Work, "signed.wgt");
        File.Copy(package, copy, true);
        try
        {
            SigningProfile with;
            if (samsung)
            {
                progress("Pýtam sa televízora na jeho číslo…", 5);
                var duid = await TizenDuidReader.ReadAsync(sdb, tv.Ip);
                var service = new CertificateProvisioningService(new TizenCertificateService(web, CertificateEndpoints.Default), new SamsungLogin(login));
                var p = await service.EnsureAsync(duid, Level(package), Files.Certificates, Files.Ca(), progress: _ => progress("Vytváram povolenie pre tvoj televízor…", 10), ct: stop);
                with = new(p.AuthorP12, p.DistributorP12, p.Password, p.ProfileDir);
            }
            else
            {
                var p = await TizenProfileStore.EnsureAsync(Files.Certificates, Level(package) == CertificatePrivilegeLevel.Partner ? TizenDistributorLevel.Partner : TizenDistributorLevel.Public);
                with = new(p.AuthorP12, p.DistributorP12, p.Password, p.ProfileDir);
            }
            progress("Inštalujem do televízora…", 15);
            await new PackageInstaller(sdb, settings, []).InstallAsync(tv.Ip, copy, with,
                stage: (s, percent) => { if (s == InstallStage.Install) progress("Inštalujem do televízora…", 20 + (percent ?? 0) * 4 / 5); },
                ct: stop, confirmRemove: mayRemove);
        }
        catch (Exception e) when (!samsung && Certificate(e)) { throw new NeedsSamsung(e); }
        catch (Exception e) when (e is not (Problem or Kept or RemovalDeclinedException or OperationCanceledException)) { throw new Problem(Explain(e), e); }
        finally { File.Delete(copy); }
    }

    static bool Certificate(Exception e) => e is CertificateChainRejectedException || e.Message.Contains("[118, -12]") || e.Message.Contains("privilege your certificate");

    /// <summary>Core's messages are in English and for people who know what a certificate is.</summary>
    internal static string Explain(Exception e) => e switch
    {
        SamsungAccountEmailMissingException => "Tvoj účet Samsung nemá e-mail. Pridaj ho na account.samsung.com a skús znova.",
        CertificateNotYetValidException => "Povolenie začne platiť o chvíľu. Počkaj pár minút a skús znova.",
        _ when e.Message.Contains("[116]") => "V televízore nie je miesto. Zmaž nejakú aplikáciu a skús znova.",
        _ when e.Message.Contains("[118, -4]") || e.Message.Contains("needs Tizen") || e.Message.Contains("[118, -19]") => "Tento televízor je na Moju TV príliš starý.",
        _ when e.Message.Contains("[118, -12]") => "Televízor povolenie odmietol. Skontroluj, či má internet a správny dátum a čas, a skús znova.",
        _ when e.Message.Contains("[118, -22]") || e.Message.Contains("different certificate") => "V televízore je stará Moja TV. Zmaž ju tam (Aplikácie → Nastavenia) a skús znova.",
        _ when e.Message.Contains("interrupted") || e.Message.Contains("closed stream") || e is SocketException or IOException or TimeoutException || e.Message.Contains("DUID") => "Televízor neodpovedá. Vytiahni ho na 30 sekúnd zo zásuvky, zapni ho a skús znova.",
        _ => "Televízor aplikáciu neprijal. Skús to znova.",
    };

    public async Task<bool> Open(Tv tv, CancellationToken stop)
    {
        try { return (await sdb.LaunchAsync(tv.Ip, App)).ExitCode == 0; } catch (Exception) when (!stop.IsCancellationRequested) { return false; }
    }

    public async ValueTask DisposeAsync() => await sdb.DisposeAsync();
}
