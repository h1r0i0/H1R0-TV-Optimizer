using System.IO.Compression;
using System.Security.Cryptography;
using System.Text;
using System.Buffers.Binary;

namespace H1R0.TV;

public sealed record OtaInspection(string Sha256, bool? ChecksumMatches, string? OtaType, string? TargetBuild,
    bool? DeviceMatches, bool? BuildMatches, bool? IncrementalMatches, string? MetadataStatus = null)
{
    public bool Downgrade { get; init; }
    public bool SecurityPatchDowngrade { get; init; }
    public bool WipesUserData { get; init; }
}
public sealed record OtaTarget(TvIdentity Identity, string? HardwareRevision, string? Device, string? Incremental)
{
    public string? Board { get; init; }
    public string? Region { get; init; }
}

public static class OtaInspector
{
    private const int MetadataLimit = 64 * 1024;
    private const string MetadataName = "META-INF/com/android/metadata";

    public static async Task<OtaTarget> ReadTargetAsync(AdbClient adb, string id, CancellationToken token)
    {
        var (pinned, transportId) = await adb.PinAsync(id, token);
        async Task<string?> Property(string key)
        {
            var response = await pinned.ReadAsync(id, token, "getprop", key);
            var value = response.Output.Trim();
            return response.Success && value.Length is > 0 and <= 512 && !value.Any(char.IsControl) ? value : null;
        }

        var android = new AndroidPackageDevice(pinned);
        var identity = await android.IdentifyAsync(id, token);
        var revision = await android.HardwareRevisionAsync(id, token);
        var device = await Property("ro.product.device");
        var incremental = await Property("ro.build.version.incremental");
        var board = await Property("ro.product.board");
        var region = await Property("ro.miui.region") ?? await Property("ro.boot.hwc");
        var (_, finalId) = await adb.PinAsync(id, token);
        if (transportId != finalId || await android.IdentifyAsync(id, token) != identity)
            throw new InvalidOperationException("Устройство или прошивка изменились во время чтения.");
        return new(identity, revision, device, incremental) { Board = board, Region = region };
    }

    public static Uri? SupportPage(TvIdentity identity)
    {
        string? address = (identity.Manufacturer.ToUpperInvariant(), identity.Model.ToUpperInvariant()) switch
        {
            ("TCL", "43P735") => "https://www.tcl.com/global/en/support/model/43p735",
            ("TCL", "65C8L") => "https://www.tcl.com/eu/en/support/model/65c8l",
            ("SONY", "XR-55X90J") => "https://www.sony.com/electronics/support/lcd-tvs-android-x90j_x91j_x92j_x93j_x94j-series-50-75-100-/xr-55x90j",
            ("SONY", "KD-55XH9096") => "https://www.sony.co.uk/electronics/support/lcd-tvs-android-xh90xx_x90xxh_x91xxh_xh92xx-series/kd-55xh9096",
            ("SONY", "KD-65XH9296") => "https://www.sony.co.uk/electronics/support/lcd-tvs-android-xh90xx_x90xxh_x91xxh_xh92xx-series/kd-65xh9296",
            ("SONY", "XBR-65X900H") => "https://www.sony.com/electronics/support/product/XBR-65X900H/downloads",
            ("XIAOMI", "MDZ-22-AB" or "MIBOX4") => "https://www.mi.com/global/mi-box-s/",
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
        if (checksumMatches == false) return new(digest, false, null, null, null, null, null, "Расхождение SHA-256. Метаданные не читались.");
        if (!await HasBoundedDirectoryAsync(file, token))
            return new(digest, checksumMatches, null, null, null, null, null,
                "Формат каталога ZIP не подтверждён или превышает лимит. Доступна только сверка SHA-256.");
        file.Position = 0;
        using var archive = new ZipArchive(file, ZipArchiveMode.Read, leaveOpen: true);
        var entries = archive.Entries.Where(entry => entry.FullName == MetadataName).Take(2).ToArray();
        if (entries.Length == 0) return new(digest, checksumMatches, null, null, null, null, null, "Текстовый манифест Android OTA отсутствует.");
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
        bool Risk(string key) => metadata.GetValueOrDefault(key) switch
        {
            "yes" => true,
            null or "no" => false,
            _ => throw new InvalidDataException("OTA содержит неизвестное значение признака риска.")
        };
        var downgrade = Risk("ota-downgrade");
        var securityPatchDowngrade = Risk("spl-downgrade");
        var wipesUserData = Risk("ota-wipe");
        var warnings = new List<string>();
        if (downgrade) warnings.Add("В метаданных указано понижение версии.");
        if (securityPatchDowngrade) warnings.Add("В метаданных указано понижение уровня обновлений безопасности.");
        if (wipesUserData) warnings.Add("В метаданных указано удаление пользовательских данных.");
        return new(digest, checksumMatches, metadata.GetValueOrDefault("ota-type"), metadata.GetValueOrDefault("post-build"),
            Matches("pre-device", device), Matches("pre-build", fingerprint), Matches("pre-build-incremental", incremental),
            warnings.Count == 0 ? "Текстовый манифест прочитан." : string.Join(" ", warnings))
        {
            Downgrade = downgrade, SecurityPatchDowngrade = securityPatchDowngrade, WipesUserData = wipesUserData
        };
    }

    internal static async Task<bool> HasBoundedDirectoryAsync(FileStream file, CancellationToken token)
    {
        const int endSize = 22;
        var tail = new byte[(int)Math.Min(endSize + ushort.MaxValue, file.Length)];
        long start = file.Length - tail.Length;
        file.Position = start;
        await file.ReadExactlyAsync(tail, token);
        for (int i = tail.Length - endSize; i >= 0; i--)
        {
            if (BinaryPrimitives.ReadUInt32LittleEndian(tail.AsSpan(i)) != 0x06054b50) continue;
            if (BinaryPrimitives.ReadUInt16LittleEndian(tail.AsSpan(i + 20)) != tail.Length - i - endSize) return false;
            var count = BinaryPrimitives.ReadUInt16LittleEndian(tail.AsSpan(i + 10));
            var size = BinaryPrimitives.ReadUInt32LittleEndian(tail.AsSpan(i + 12));
            var offset = BinaryPrimitives.ReadUInt32LittleEndian(tail.AsSpan(i + 16));
            return BinaryPrimitives.ReadUInt32LittleEndian(tail.AsSpan(i + 4)) == 0 &&
                BinaryPrimitives.ReadUInt16LittleEndian(tail.AsSpan(i + 8)) == count &&
                count <= 8192 && size <= 8 * 1024 * 1024 && offset != uint.MaxValue && (long)offset + size == start + i &&
                (i < 20 || BinaryPrimitives.ReadUInt32LittleEndian(tail.AsSpan(i - 20)) != 0x07064b50);
        }
        return false;
    }
}
