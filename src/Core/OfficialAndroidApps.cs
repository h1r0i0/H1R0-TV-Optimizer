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

    public static Task DownloadHappAsync(string path, CancellationToken token)
    {
        if (!string.Equals(Path.GetExtension(path), ".apk", StringComparison.OrdinalIgnoreCase))
            throw new ArgumentException("Выберите имя файла с расширением APK.");
        return VerifiedDownload.DownloadAsync(new Uri($"{HappReleases}/download/{HappVersion}/Happ.apk"), path,
            HappSha256, StagedApks.MaxBytes, AllowedSource, token);
    }

    internal static bool AllowedSource(Uri uri) => uri.Scheme == "https" && uri.IsDefaultPort && uri.UserInfo.Length == 0 &&
        (uri.Host == "github.com" && uri.AbsolutePath == $"/Happ-proxy/happ-android/releases/download/{HappVersion}/Happ.apk" ||
            uri.Host == "release-assets.githubusercontent.com");

    public static async Task OpenHappAsync(AdbClient adb, Device selected, CancellationToken token)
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
            "-n", HappPackage + "/.feature.main.MainActivity");
        if (!result.Success || !AdbClient.Lines(result.Output).Contains("Status: ok") ||
            AdbClient.Lines(result.Output).Any(x => Regex.IsMatch(x, @"\A(?:Error|Exception|Warning: Activity not started)", RegexOptions.IgnoreCase)))
            throw new InvalidOperationException("Android не подтвердил запуск Happ. Проверьте установку и откройте Happ на ТВ.");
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
