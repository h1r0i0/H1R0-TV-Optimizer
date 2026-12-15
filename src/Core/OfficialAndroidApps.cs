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

    private static readonly HttpClient Http = new(new HttpClientHandler
    {
        AllowAutoRedirect = false,
        UseCookies = false
    });

    public static async Task DownloadHappAsync(string path, CancellationToken token)
    {
        if (!string.Equals(Path.GetExtension(path), ".apk", StringComparison.OrdinalIgnoreCase))
            throw new ArgumentException("Выберите имя файла с расширением APK.");
        using var limit = CancellationTokenSource.CreateLinkedTokenSource(token);
        limit.CancelAfter(TimeSpan.FromMinutes(8));
        var target = Path.GetFullPath(path);
        var temporary = target + "." + Guid.NewGuid().ToString("N") + ".part";
        var source = new Uri($"{HappReleases}/download/{HappVersion}/Happ.apk");
        try
        {
            for (int attempt = 0; attempt < 4; attempt++)
            {
                if (!AllowedSource(source)) throw new InvalidDataException("Переадресация APK вне официального источника.");
                using var response = await Http.GetAsync(source, HttpCompletionOption.ResponseHeadersRead, limit.Token);
                if (response.StatusCode is HttpStatusCode.Found or HttpStatusCode.MovedPermanently or
                    HttpStatusCode.TemporaryRedirect or HttpStatusCode.PermanentRedirect or HttpStatusCode.SeeOther)
                {
                    source = new Uri(source, response.Headers.Location ??
                        throw new InvalidDataException("Сервер не указал адрес загрузки."));
                    continue;
                }
                response.EnsureSuccessStatusCode();
                if (response.Content.Headers.ContentLength is > StagedApks.MaxBytes)
                    throw new InvalidDataException("Размер APK превышает лимит.");
                await using var remote = await response.Content.ReadAsStreamAsync(limit.Token);
                using var digest = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
                await using (var local = new FileStream(temporary, FileMode.CreateNew, FileAccess.Write, FileShare.None, 65536, true))
                {
                    var buffer = new byte[65536];
                    long total = 0;
                    int count;
                    while ((count = await remote.ReadAsync(buffer, limit.Token)) > 0)
                    {
                        total += count;
                        if (total > StagedApks.MaxBytes) throw new InvalidDataException("Размер APK превышает лимит.");
                        digest.AppendData(buffer.AsSpan(0, count));
                        await local.WriteAsync(buffer.AsMemory(0, count), limit.Token);
                    }
                }
                if (!Convert.ToHexString(digest.GetHashAndReset()).Equals(HappSha256, StringComparison.OrdinalIgnoreCase))
                    throw new InvalidDataException("SHA-256 установщика Happ не совпадает с опубликованным.");
                File.Move(temporary, target, overwrite: true);
                return;
            }
            throw new InvalidDataException("Превышено допустимое число переадресаций.");
        }
        catch (OperationCanceledException) when (!token.IsCancellationRequested)
        {
            throw new TimeoutException("Истекло время загрузки APK.");
        }
        finally
        {
            if (File.Exists(temporary)) File.Delete(temporary);
        }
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
        var user = identity.UserId.ToString(System.Globalization.CultureInfo.InvariantCulture);
        var result = await pinned.ReadAsync(selected.Id, token, "am", "start", "-W", "--user", user,
            "-n", HappPackage + "/.feature.main.MainActivity");
        if (!result.Success || !AdbClient.Lines(result.Output).Contains("Status: ok") ||
            AdbClient.Lines(result.Output).Any(x => Regex.IsMatch(x, @"\A(?:Error|Exception|Warning: Activity not started)", RegexOptions.IgnoreCase)))
            throw new InvalidOperationException("Android не подтвердил запуск Happ. Проверьте установку и откройте Happ на ТВ.");
    }
}
