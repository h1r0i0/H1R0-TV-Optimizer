using System.Net;
using System.Security.Cryptography;
using System.Text.RegularExpressions;

namespace H1R0.TV;

public static class OfficialAndroidApps
{
    private static OfficialAndroidRelease Happ => OfficialAndroidCatalog.Bundled.Apps.Single(app => app.Id == "happ");
    private static OfficialAndroidRelease ByeByeDpi => OfficialAndroidCatalog.Bundled.Apps.Single(app => app.Id == "byebyedpi");

    public static string HappPackage => Happ.PackageName;
    public static string HappVersion => Happ.VersionName;
    public static string HappSha256 => Happ.FileSha256;
    public static string HappSigner => string.Join(", ", Happ.SignerSha256);
    public static string HappHelp => Happ.HelpPage.AbsoluteUri;
    public static string ByeByeDpiVersion => ByeByeDpi.VersionName;
    public static string ByeByeDpiPackage => ByeByeDpi.PackageName;
    public static string ByeByeDpiSha256 => ByeByeDpi.FileSha256;

    public static Task DownloadHappAsync(string path, CancellationToken token) => DownloadAsync(Happ, path, token);

    public static Task DownloadByeByeDpiAsync(string path, CancellationToken token) => DownloadAsync(ByeByeDpi, path, token);

    private static Task DownloadAsync(OfficialAndroidRelease release, string path, CancellationToken token)
    {
        if (!string.Equals(Path.GetExtension(path), ".apk", StringComparison.OrdinalIgnoreCase))
            throw new ArgumentException("Выберите имя файла с расширением APK.");
        return VerifiedDownload.DownloadAsync(release.DownloadUrl, path, release.FileSha256,
            release.MaxDownloadBytes, release.AllowsDownload, token);
    }

    public static void ValidateKnownRelease(AndroidAppPlan plan)
    {
        var release = OfficialAndroidCatalog.Bundled.Apps.FirstOrDefault(app => app.FileSha256 == plan.Sha256);
        if (release is not null && (plan.Package != release.PackageName || plan.Version != release.VersionCode ||
            plan.MinSdk != release.MinSdk || plan.PartCount != 1 || plan.LaunchMode != release.LaunchMode ||
            plan.NativeAbis != string.Join(",", release.ApkAbis.Order(StringComparer.Ordinal)) ||
            plan.Signers != string.Join(", ", release.SignerSha256.Order(StringComparer.Ordinal))))
            throw new InvalidDataException("Сведения об APK или его сертификате отличаются от официального каталога.");
    }

    public static Task OpenHappAsync(AdbClient adb, Device selected, CancellationToken token) =>
        OpenClientAsync(adb, selected, $"{Happ.PackageName}/{Happ.ActivityClass}", token);

    public static Task OpenByeByeDpiAsync(AdbClient adb, Device selected, CancellationToken token) =>
        OpenClientAsync(adb, selected, $"{ByeByeDpi.PackageName}/{ByeByeDpi.ActivityClass}", token);

    private static async Task OpenClientAsync(AdbClient adb, Device selected, string component, CancellationToken token)
    {
        if (!selected.Ready) throw new InvalidOperationException("Подтвердите ADB на ТВ.");
        var (pinned, transportId) = await adb.PinAsync(selected.Id, token);
        if (selected.TransportId is not null && selected.TransportId != transportId)
            throw new InvalidOperationException("ТВ переподключён. Подтвердите выбор.");
        var identity = await new AndroidPackageDevice(pinned).IdentifyAsync(selected.Id, token);
        var connectivity = await pinned.ReadAsync(selected.Id, token, "dumpsys", "connectivity");
        if (connectivity.Success && NetworkDiagnostics.ParseSample(connectivity.Output).Vpn == true)
            throw new InvalidOperationException("Сеть по умолчанию использует VPN. Для переключения сначала завершите текущее подключение через приложение или настройки ТВ.");
        var user = identity.UserId.ToString(System.Globalization.CultureInfo.InvariantCulture);
        var result = await pinned.ReadAsync(selected.Id, token, "am", "start", "-W", "--user", user,
            "-n", component);
        if (!result.Success || !AdbClient.Lines(result.Output).Contains("Status: ok") ||
            AdbClient.Lines(result.Output).Any(x => Regex.IsMatch(x, @"\A(?:Error|Exception|Warning: Activity not started)", RegexOptions.IgnoreCase)))
            throw new InvalidOperationException("Android не подтвердил запуск клиента. Проверьте установку и откройте приложение на ТВ.");
    }

    public static async Task OpenVpnSettingsAsync(AdbClient adb, Device selected, CancellationToken token)
    {
        if (!selected.Ready) throw new InvalidOperationException("Подтвердите ADB на ТВ.");
        var (pinned, transportId) = await adb.PinAsync(selected.Id, token);
        if (selected.TransportId is not null && selected.TransportId != transportId)
            throw new InvalidOperationException("ТВ переподключён. Подтвердите выбор.");
        var identity = await new AndroidPackageDevice(pinned).IdentifyAsync(selected.Id, token);
        var user = identity.UserId.ToString(System.Globalization.CultureInfo.InvariantCulture);
        var result = await pinned.ReadAsync(selected.Id, token, "am", "start", "-W", "--user", user,
            "-a", "android.settings.VPN_SETTINGS");
        if (!result.Success || !AdbClient.Lines(result.Output).Contains("Status: ok"))
            throw new InvalidOperationException("Android не подтвердил открытие VPN-настроек. Используйте настройки сети на ТВ.");
    }
}
