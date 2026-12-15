using System.Net;
using System.Security.Cryptography;
using System.Text.RegularExpressions;

namespace H1R0.TV;

public static class OfficialAndroidApps
{
    public const string HappPackage = "su.happ.proxyutility";
    public const string HappVersion = "4.13.0";
    public const string HappSha256 = "a43952f87ad400b92dbb6fac43cc7325977d6af12d59dba72ee03d6c0557b8e8";
    public const string HappSigner = "397e98abed03c5f263ffaf4e8a1043b2a59f538b99e75cf152fa05a7e8007d8d";
    public const string HappReleases = "https://github.com/Happ-proxy/happ-android/releases";
    public const string HappHelp = "https://www.happ.su/main/ru/faq/android-tv";
    public const string ByeByeDpiVersion = "1.8.3";
    public const string ByeByeDpiPackage = "io.github.romanvht.byedpi";
    public const string ByeByeDpiSha256 = "0bd6671769e17c5363f7e70805deaa62e7c74794beb4913d88434024f6c33bc5";
    public const string ByeByeDpiSigner = "77451075acea406406475d74d459883a49a64051faf32e42f718f3f9777a8dfb";
    private const string ByeByeDpiPath = "/romanvht/ByeByeDPI/releases/download/v.1.8.3/ByeByeDPI-v1.8.3-universal-release.apk";

    public static Task DownloadHappAsync(string path, CancellationToken token)
    {
        return DownloadAsync(new Uri($"{HappReleases}/download/{HappVersion}/Happ.apk"), path, HappSha256, token);
    }

    public static Task DownloadByeByeDpiAsync(string path, CancellationToken token) =>
        DownloadAsync(new Uri("https://github.com" + ByeByeDpiPath), path, ByeByeDpiSha256, token);

    private static Task DownloadAsync(Uri source, string path, string digest, CancellationToken token)
    {
        if (!string.Equals(Path.GetExtension(path), ".apk", StringComparison.OrdinalIgnoreCase))
            throw new ArgumentException("Выберите имя файла с расширением APK.");
        return VerifiedDownload.DownloadAsync(source, path, digest, StagedApks.MaxBytes, AllowedSource, token);
    }

    internal static bool AllowedSource(Uri uri) => uri.Scheme == "https" && uri.IsDefaultPort && uri.UserInfo.Length == 0 &&
        (uri.Host == "github.com" && (uri.AbsolutePath == $"/Happ-proxy/happ-android/releases/download/{HappVersion}/Happ.apk" ||
            uri.AbsolutePath == ByeByeDpiPath) ||
            uri.Host == "release-assets.githubusercontent.com");

    public static void ValidateKnownRelease(AndroidAppPlan plan)
    {
        if (plan.Sha256 == HappSha256 && (plan.Package != HappPackage || plan.Signers != HappSigner) ||
            plan.Sha256 == ByeByeDpiSha256 && (plan.Package != ByeByeDpiPackage || plan.Signers != ByeByeDpiSigner))
            throw new InvalidDataException("Пакет или сертификат официального APK отличается от ожидаемого.");
    }

    public static Task OpenHappAsync(AdbClient adb, Device selected, CancellationToken token) =>
        OpenClientAsync(adb, selected, HappPackage + "/.feature.main.MainActivity", token);

    public static Task OpenByeByeDpiAsync(AdbClient adb, Device selected, CancellationToken token) =>
        OpenClientAsync(adb, selected, ByeByeDpiPackage + "/.activities.MainActivity", token);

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
