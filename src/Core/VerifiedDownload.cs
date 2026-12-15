using System.Net;
using System.Security.Cryptography;

namespace H1R0.TV;

internal static class VerifiedDownload
{
    private static readonly HttpClient Http = new(new HttpClientHandler
    {
        AllowAutoRedirect = false,
        UseCookies = false
    });

    internal static Task DownloadAsync(Uri source, string path, string sha256, long maxBytes, Func<Uri, bool> allowedSource, CancellationToken token) =>
        DownloadAsync(Http, source, path, sha256, maxBytes, allowedSource, token);

    internal static async Task DownloadAsync(HttpClient client, Uri source, string path, string sha256, long maxBytes,
        Func<Uri, bool> allowedSource, CancellationToken token)
    {
        if (maxBytes <= 0 || sha256.Length != 64 || !sha256.All(char.IsAsciiHexDigit))
            throw new ArgumentException("Некорректный лимит или SHA-256 загрузки.");
        using var limit = CancellationTokenSource.CreateLinkedTokenSource(token);
        limit.CancelAfter(TimeSpan.FromMinutes(8));
        var target = Path.GetFullPath(path);
        var temporary = target + "." + Guid.NewGuid().ToString("N") + ".part";
        bool created = false;

        try
        {
            for (int attempt = 0; attempt < 4; attempt++)
            {
                if (!allowedSource(source)) throw new InvalidDataException("Переадресация файла вне официального источника.");
                using var response = await client.GetAsync(source, HttpCompletionOption.ResponseHeadersRead, limit.Token);
                if (response.StatusCode is HttpStatusCode.Found or HttpStatusCode.MovedPermanently or
                    HttpStatusCode.TemporaryRedirect or HttpStatusCode.PermanentRedirect or HttpStatusCode.SeeOther)
                {
                    source = new Uri(source, response.Headers.Location ??
                        throw new InvalidDataException("Сервер не указал адрес загрузки."));
                    continue;
                }
                if (response.StatusCode != HttpStatusCode.OK)
                    throw new HttpRequestException($"Источник вернул HTTP {(int)response.StatusCode}.", null, response.StatusCode);
                var declared = response.Content.Headers.ContentLength;
                if (declared is <= 0 || declared > maxBytes)
                    throw new InvalidDataException("Источник указал недопустимый размер файла.");
                var drive = new DriveInfo(Path.GetPathRoot(target)!);
                if (drive.AvailableFreeSpace < (response.Content.Headers.ContentLength ?? maxBytes))
                    throw new IOException("Недостаточно места для загрузки файла.");
                await using var remote = await response.Content.ReadAsStreamAsync(limit.Token);
                using var digest = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
                await using (var local = new FileStream(temporary, FileMode.CreateNew, FileAccess.Write, FileShare.None, 65536, true))
                {
                    created = true;
                    var buffer = new byte[65536];
                    long total = 0;
                    int count;
                    while ((count = await remote.ReadAsync(buffer, limit.Token)) > 0)
                    {
                        total += count;
                        if (total > maxBytes) throw new InvalidDataException("Размер файла превышает лимит.");
                        digest.AppendData(buffer.AsSpan(0, count));
                        await local.WriteAsync(buffer.AsMemory(0, count), limit.Token);
                    }
                    if (total == 0 || (declared.HasValue && total != declared.Value))
                        throw new InvalidDataException("Размер полученного файла отличается от ожидаемого.");
                }
                if (!Convert.ToHexString(digest.GetHashAndReset()).Equals(sha256, StringComparison.OrdinalIgnoreCase))
                    throw new InvalidDataException("SHA-256 файла не совпадает с ожидаемым.");
                limit.Token.ThrowIfCancellationRequested();
                File.Move(temporary, target, overwrite: true);
                created = false;
                return;
            }
            throw new InvalidDataException("Превышено допустимое число переадресаций.");
        }
        catch (OperationCanceledException) when (!token.IsCancellationRequested)
        {
            throw new TimeoutException("Истекло время загрузки файла.");
        }
        finally
        {
            if (created)
            {
                try { File.Delete(temporary); }
                catch (IOException) { }
                catch (UnauthorizedAccessException) { }
            }
        }
    }

}
