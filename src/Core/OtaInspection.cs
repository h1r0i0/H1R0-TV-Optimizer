using System.IO.Compression;
using System.Security.Cryptography;
using System.Text;

namespace H1R0.TV;

public sealed record OtaInspection(string Sha256, bool? ChecksumMatches, string? OtaType, string? TargetBuild,
    bool? DeviceMatches, bool? BuildMatches, bool? IncrementalMatches);
public sealed record OtaTarget(TvIdentity Identity, string? HardwareRevision, string? Device, string? Incremental);

public static class OtaInspector
{
    private const int MetadataLimit = 64 * 1024;
    private const string MetadataName = "META-INF/com/android/metadata";

    public static async Task<OtaTarget> ReadTargetAsync(AdbClient adb, string id, CancellationToken token)
    {
        async Task<string?> Property(string key)
        {
            var response = await adb.ReadAsync(id, token, "getprop", key);
            var value = response.Output.Trim();
            return response.Success && value.Length is > 0 and <= 512 && !value.Any(char.IsControl) ? value : null;
        }

        var android = new AndroidPackageDevice(adb);
        var identity = await android.IdentifyAsync(id, token);
        var revision = await android.HardwareRevisionAsync(id, token);
        var device = await Property("ro.product.device");
        var incremental = await Property("ro.build.version.incremental");
        if (await android.IdentifyAsync(id, token) != identity)
            throw new InvalidOperationException("Устройство или прошивка изменились во время чтения.");
        return new(identity, revision, device, incremental);
    }

    public static Uri? SupportPage(TvIdentity identity)
    {
        string? address = (identity.Manufacturer.ToUpperInvariant(), identity.Model.ToUpperInvariant()) switch
        {
            ("TCL", "43P735") => "https://www.tcl.com/global/en/support/model/43p735",
            ("TCL", "65C8L") => "https://www.tcl.com/eu/en/support/model/65c8l",
            ("SONY", "XR-55X90J") => "https://www.sony.com/electronics/support/lcd-tvs-android-x90j_x91j_x92j_x93j_x94j-series-50-75-100-/xr-55x90j",
            _ => null
        };
        return address is null ? null : new Uri(address);
    }

    public static async Task<OtaInspection> InspectAsync(string path, string? expectedSha256, string? device,
        string? fingerprint, string? incremental, CancellationToken token)
    {
        if (expectedSha256 is not null && (expectedSha256.Length != 64 || !expectedSha256.All(char.IsAsciiHexDigit)))
            throw new ArgumentException("Ожидаемый SHA-256 должен содержать 64 шестнадцатеричные цифры.");
        await using var file = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read, 65536, useAsync: true);
        var digest = Convert.ToHexString(await SHA256.HashDataAsync(file, token)).ToLowerInvariant();
        bool? checksumMatches = expectedSha256 is null ? null : digest.Equals(expectedSha256, StringComparison.OrdinalIgnoreCase);
        if (checksumMatches == false) return new(digest, false, null, null, null, null, null);
        file.Position = 0;
        using var archive = new ZipArchive(file, ZipArchiveMode.Read, leaveOpen: true);
        var entries = archive.Entries.Where(entry => entry.FullName == MetadataName).Take(2).ToArray();
        if (entries.Length == 0) return new(digest, checksumMatches, null, null, null, null, null);
        if (entries.Length != 1 || entries[0].Length is <= 0 or > MetadataLimit)
            throw new InvalidDataException("Пакет OTA содержит неоднозначные или слишком большие метаданные.");

        await using var reader = entries[0].Open();
        var payload = new byte[checked((int)entries[0].Length)];
        await reader.ReadExactlyAsync(payload, token);
        if (reader.ReadByte() != -1) throw new InvalidDataException("Размер метаданных OTA не совпал.");
        var metadata = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (var line in AdbClient.Lines(new UTF8Encoding(false, true).GetString(payload)))
        {
            var pair = line.Split('=', 2);
            if (pair.Length != 2 || pair[1].Any(char.IsControl) || !metadata.TryAdd(pair[0], pair[1]))
                throw new InvalidDataException("Метаданные OTA содержат неоднозначную запись.");
        }

        bool? Matches(string key, string? actual) =>
            metadata.TryGetValue(key, out var value) && !string.IsNullOrEmpty(actual)
                ? value.Split('|').Contains(actual, StringComparer.Ordinal) : null;
        return new(digest, checksumMatches, metadata.GetValueOrDefault("ota-type"), metadata.GetValueOrDefault("post-build"),
            Matches("pre-device", device), Matches("pre-build", fingerprint), Matches("pre-build-incremental", incremental));
    }
}
