using System.IO.Compression;
using System.Security.Cryptography;

namespace H1R0.TV;

internal sealed class StagedApks(string source, string directory) : IDisposable
{
    internal const long MaxBytes = 512L * 1024 * 1024;
    internal string Source { get; } = source;
    internal string Sha256 { get; private set; } = "";
    internal long Bytes { get; private set; }
    private readonly List<string> paths = [];
    private readonly List<FileStream> locks = [];
    internal IReadOnlyList<string> Paths => paths;

    internal static async Task<StagedApks> CreateAsync(string file, CancellationToken token)
    {
        file = Path.GetFullPath(file);
        var extension = Path.GetExtension(file).ToLowerInvariant();
        if (extension is not (".apk" or ".apks")) throw new InvalidDataException("Выберите APK или APKS.");
        var temp = Directory.CreateTempSubdirectory("h1r0-apk-").FullName;
        var staged = new StagedApks(file, temp);
        try
        {
            await using var input = File.OpenRead(file);
            if (input.Length is <= 0 or > MaxBytes) throw new InvalidDataException("Превышен допустимый размер APK.");
            staged.Sha256 = Convert.ToHexString(await SHA256.HashDataAsync(input, token)).ToLowerInvariant();
            input.Position = 0;
            if (extension == ".apk")
                await staged.CopyAsync(input, temp, input.Length, token);
            else
            {
                if (!await OtaInspector.HasBoundedDirectoryAsync(input, token))
                    throw new InvalidDataException("Каталог APKS не прошёл проверку размеров.");
                input.Position = 0;
                using var archive = new ZipArchive(input, ZipArchiveMode.Read);
                var entries = archive.Entries.Where(x => x.Name.EndsWith(".apk", StringComparison.OrdinalIgnoreCase)).ToArray();
                if (archive.Entries.Count > 512 || entries.Length is < 1 or > 32 ||
                    entries.Select(x => x.FullName).Distinct(StringComparer.OrdinalIgnoreCase).Count() != entries.Length)
                    throw new InvalidDataException("APKS содержит неоднозначный набор APK.");
                foreach (var entry in entries)
                {
                    if (entry.Length is <= 0 or > MaxBytes || entry.Length > MaxBytes - staged.Bytes)
                        throw new InvalidDataException("Размер распакованных APK превышает лимит.");
                    using var part = entry.Open();
                    await staged.CopyAsync(part, temp, entry.Length, token);
                }
            }
            return staged;
        }
        catch
        {
            staged.Dispose();
            throw;
        }
    }

    private async Task CopyAsync(Stream sourceStream, string temp, long expected, CancellationToken token)
    {
        var path = Path.Combine(temp, $"part-{paths.Count}.apk");
        await using (var destination = File.Create(path))
        {
            var buffer = new byte[64 * 1024];
            long total = 0;
            int count;
            while ((count = await sourceStream.ReadAsync(buffer, token)) > 0)
            {
                total += count;
                if (total > expected) throw new InvalidDataException("Размер части APK не совпадает с заявленным.");
                await destination.WriteAsync(buffer.AsMemory(0, count), token);
            }
            if (total != expected) throw new InvalidDataException("Часть APK повреждена.");
        }
        paths.Add(path);
        locks.Add(File.OpenRead(path));
        Bytes += expected;
    }

    public void Dispose()
    {
        foreach (var stream in locks) stream.Dispose();
        try { Directory.Delete(directory, recursive: true); }
        catch (IOException) { }
        catch (UnauthorizedAccessException) { }
    }
}
