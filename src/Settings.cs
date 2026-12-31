using System.Reflection;
using Apps2Samsung.Configuration;

namespace MojaTv.Installer;

/// <summary>Where the installer keeps its files: the certificate for updates and the permission of the TV.</summary>
static class Files
{
    public static readonly string Home = Path.Combine(
        Environment.GetEnvironmentVariable("MOJATV_DATA") is { Length: > 0 } d ? d
            : Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData, Environment.SpecialFolderOption.Create), "MojaTV-Instalator");
    public static string Certificates => Made("certificates");
    public static string Keys => Made("sdb");
    public static string Work => Made("work");

    static string Made(string name) => Directory.CreateDirectory(Path.Combine(Home, name)).FullName;

    /// <summary>Samsung's public CA files; the certificate service wants them in a folder.</summary>
    public static string Ca()
    {
        var folder = Made("ca");
        foreach (var name in new[] { "vd_tizen_dev_author_ca.cer", "vd_tizen_dev_public2.crt", "vd_tizen_dev_partner2.crt" })
        {
            using var from = Resource("ca." + name);
            using var to = File.Create(Path.Combine(folder, name));
            from.CopyTo(to);
        }
        return folder;
    }

    public static Stream Resource(string name) => Assembly.GetExecutingAssembly().GetManifestResourceStream(name) ?? throw new FileNotFoundException(name);

    // The TV asks "Allow?" only once when it is given the same token again.
    static string TokenFile(string tv) => Path.Combine(Made("tv"), string.Concat(tv.Select(c => char.IsAsciiLetterOrDigit(c) ? c : '_')) + ".txt");
    public static string? Token(string tv) => File.Exists(TokenFile(tv)) ? File.ReadAllText(TokenFile(tv)).Trim() : null;
    public static void SaveToken(string tv, string token) => File.WriteAllText(TokenFile(tv), token);
}

/// <summary>The settings Apps2Samsung.Core asks for. Moja TV needs none of its extras.</summary>
sealed class Settings : IAppConfig
{
    public bool DeletePreviousInstall { get; set; }
    public bool OpenAfterInstall { get; set; }
    public bool KeepWgtFile { get; set; }
    public bool TryOverwrite { get; set; } = true;
    public bool ShowAllJellyfinVersions { get; set; }
    public string GitHubToken => "";
    public bool PartnerSigning { get; set; }
    public bool RequiresPartnerSigning { get; set; }
    public bool ForceSamsungLogin { get; set; }
    public string ManualDuids { get; set; } = "";
    public string CertificateStorePath => Files.Certificates;
    public string CustomAppIconsJson { get; set; } = "";
    public string CustomAppTitlesJson { get; set; } = "";
    public string TvAppChannelsJson { get; set; } = "";
    public string AppUserSettingsJson { get; set; } = "";
    public string PackageIdRenamesJson { get; set; } = "";
    public string ImmiTvServerUrl => "";
    public string ImmiTvEmail => "";
    public string ImmiTvPassword => "";
    public string ImmiTvApiKey => "";
    public bool TizenTubeProxyOverride => false;
    public string TizenTubeProxyHost => "";
    public string CameraPipConfigJson => "";
    public string JellyfinFullUrl => "";
    public string JellyfinServerLocalAddress => "";
    public string JellyfinAccessToken => "";
    public string JellyfinUserId => "";
    public string JellyfinServerId => "";
    public string JellyfinServerName => "";
    public bool UseServerScripts => false;
    public bool PatchYoutubePlugin => false;
    public bool EnableDevLogs => false;
    public string CustomCss => "";
    public string DisabledPluginIds => "";
    public string LocalIp { get; set; } = "";
}
