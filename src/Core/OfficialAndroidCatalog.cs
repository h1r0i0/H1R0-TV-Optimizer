using System.Text.Json;
using System.Text.Json.Serialization;
using System.Text.RegularExpressions;

namespace H1R0.TV;

internal sealed record OfficialAndroidRelease(string Id, string PackageName, string VersionName, long VersionCode,
    int MinSdk, string[] ApkAbis, string LaunchMode, string ActivityClass, Uri DownloadUrl,
    string[] RedirectHosts, string FileSha256, string[] SignerSha256, long MaxDownloadBytes, Uri ReleasePage, Uri HelpPage)
{
    internal bool AllowsDownload(Uri uri) => OfficialAndroidCatalog.IsHttps(uri) &&
        (uri == DownloadUrl || RedirectHosts.Contains(uri.Host, StringComparer.Ordinal));
}

internal sealed record OfficialAndroidCatalog(int SchemaVersion, OfficialAndroidRelease[] Apps)
{
    internal static OfficialAndroidCatalog Bundled { get; } = LoadBundled();

    private static OfficialAndroidCatalog LoadBundled()
    {
        using var resource = typeof(OfficialAndroidCatalog).Assembly
            .GetManifestResourceStream("H1R0.TV.OfficialAndroidApps.json")
            ?? throw new InvalidOperationException("Встроенный каталог Android отсутствует.");
        return Parse(resource);
    }

    internal static OfficialAndroidCatalog Parse(Stream input)
    {
        using var document = JsonDocument.Parse(input);
        RequireUniqueKeys(document.RootElement);
        var catalog = document.RootElement.Deserialize<OfficialAndroidCatalog>(new JsonSerializerOptions
        {
            PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
            UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow,
            RespectRequiredConstructorParameters = true,
            RespectNullableAnnotations = true
        });
        if (catalog is not { SchemaVersion: 1, Apps.Length: > 0 and <= 32 } ||
            catalog.Apps.Any(app => app is null || !Valid(app)) ||
            catalog.Apps.Select(app => app.Id).Distinct().Count() != catalog.Apps.Length ||
            catalog.Apps.Select(app => app.PackageName).Distinct().Count() != catalog.Apps.Length ||
            catalog.Apps.Select(app => app.FileSha256).Distinct().Count() != catalog.Apps.Length)
            throw new InvalidDataException("Каталог Android содержит неподдерживаемые или неоднозначные записи.");
        return catalog;
    }

    private static void RequireUniqueKeys(JsonElement element)
    {
        if (element.ValueKind == JsonValueKind.Object)
        {
            var names = new HashSet<string>(StringComparer.Ordinal);
            foreach (var property in element.EnumerateObject())
            {
                if (!names.Add(property.Name)) throw new InvalidDataException("В каталоге повторяется ключ JSON.");
                RequireUniqueKeys(property.Value);
            }
        }
        else if (element.ValueKind == JsonValueKind.Array)
            foreach (var item in element.EnumerateArray()) RequireUniqueKeys(item);
    }

    private static bool Valid(OfficialAndroidRelease app) =>
        Regex.IsMatch(app.Id, @"\A[a-z0-9-]{1,32}\z") &&
        Regex.IsMatch(app.PackageName, @"\A[A-Za-z][A-Za-z0-9_]*(?:\.[A-Za-z][A-Za-z0-9_]*)+\z") &&
        app.VersionName.Length is > 0 and <= 64 && !app.VersionName.Any(char.IsControl) &&
        app.VersionCode > 0 && app.MinSdk >= 21 &&
        app.ApkAbis.Length <= 16 &&
        AndroidCapabilities.ParseAbis(string.Join(",", app.ApkAbis)).SequenceEqual(app.ApkAbis) &&
        app.LaunchMode is "leanback" or "mobile" &&
        app.ActivityClass.StartsWith(app.PackageName + ".", StringComparison.Ordinal) &&
        Regex.IsMatch(app.ActivityClass, @"\A[A-Za-z0-9_.$]+\z") &&
        IsHttps(app.DownloadUrl) && app.DownloadUrl.Query.Length == 0 &&
        app.DownloadUrl.AbsolutePath.EndsWith(".apk", StringComparison.OrdinalIgnoreCase) &&
        IsHttps(app.ReleasePage) && IsHttps(app.HelpPage) &&
        app.RedirectHosts.Length <= 8 && app.RedirectHosts.Distinct().Count() == app.RedirectHosts.Length &&
        app.RedirectHosts.All(host => host is not null && host == host.ToLowerInvariant() &&
            Uri.CheckHostName(host) == UriHostNameType.Dns && host.Contains('.')) &&
        IsHash(app.FileSha256) && app.SignerSha256.Length is > 0 and <= 8 &&
        app.SignerSha256.All(IsHash) && app.SignerSha256.Distinct().Count() == app.SignerSha256.Length &&
        app.MaxDownloadBytes is > 0 and <= StagedApks.MaxBytes;

    private static bool IsHash(string? value) => value is not null && Regex.IsMatch(value, @"\A[0-9a-f]{64}\z");

    internal static bool IsHttps(Uri uri) => uri is { IsAbsoluteUri: true, Scheme: "https", IsDefaultPort: true } &&
        uri.UserInfo.Length == 0 && uri.Fragment.Length == 0;
}
