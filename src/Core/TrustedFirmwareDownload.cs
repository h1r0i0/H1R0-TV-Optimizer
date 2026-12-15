using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace H1R0.TV;

public sealed record FirmwareArtifact(string Manufacturer, string Model, string Device, string Board, string Region,
    string HardwareRevision, string SourceFingerprint, string SourceIncremental, Uri Url, string Sha256);

public sealed class TrustedFirmwareDownload
{
    private static readonly JsonSerializerOptions Json = new()
    {
        UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow,
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase
    };

    private readonly FirmwareArtifact artifact;

    private TrustedFirmwareDownload(FirmwareArtifact artifact) => this.artifact = artifact;

    public string Summary => $"{artifact.Manufacturer} {artifact.Model} · {artifact.Region} · {artifact.HardwareRevision}\n{artifact.Url.Host}\nSHA-256: {artifact.Sha256}";

    public static TrustedFirmwareDownload Verify(byte[] manifest, byte[] signature, X509Certificate2 certificate,
        string expectedCertificateSha256, OtaTarget target)
    {
        if (manifest.Length is < 2 or > 32768 || signature.Length is < 256 or > 1024 ||
            !IsSha256(expectedCertificateSha256) ||
            !certificate.GetCertHashString(HashAlgorithmName.SHA256).Equals(expectedCertificateSha256, StringComparison.OrdinalIgnoreCase))
            throw new InvalidDataException("Сертификат не соответствует доверенному отпечатку или манифест превышает лимит.");
        using var key = certificate.GetRSAPublicKey();
        if (key is null || key.KeySize < 2048 || !key.VerifyData(manifest, signature, HashAlgorithmName.SHA256, RSASignaturePadding.Pss))
            throw new InvalidDataException("Подпись каталога прошивки недействительна.");
        using var document = JsonDocument.Parse(manifest);
        if (document.RootElement.ValueKind != JsonValueKind.Object)
            throw new InvalidDataException("Ожидался JSON-объект прошивки.");
        if (document.RootElement.EnumerateObject().GroupBy(x => x.Name).Any(x => x.Count() != 1))
            throw new InvalidDataException("JSON содержит неоднозначные поля.");
        var file = document.RootElement.Deserialize<FirmwareArtifact>(Json) ??
            throw new InvalidDataException("JSON не описывает файл прошивки.");
        if (!IsSha256(file.Sha256) || !Allowed(file.Url, file.Manufacturer) ||
            !Same(file.Manufacturer, target.Identity.Manufacturer) || !Same(file.Model, target.Identity.Model) ||
            !Same(file.Device, target.Device) || !Same(file.Board, target.Board) ||
            !Same(file.Region, target.Region) || !Same(file.HardwareRevision, target.HardwareRevision) ||
            !Same(file.SourceFingerprint, target.Identity.Fingerprint) || !Same(file.SourceIncremental, target.Incremental))
            throw new InvalidDataException("Устройство, регион, аппаратная ревизия, сборка или официальный источник не подтверждены.");
        return new(file);
    }

    public async Task<OtaInspection> DownloadAsync(string path, CancellationToken token)
    {
        if (!Path.GetExtension(path).Equals(".zip", StringComparison.OrdinalIgnoreCase))
            throw new ArgumentException("Файл OTA должен иметь расширение ZIP.");
        var temporary = path + "." + Guid.NewGuid().ToString("N") + ".download";
        try
        {
            await VerifiedDownload.DownloadAsync(artifact.Url, temporary, artifact.Sha256, 8L * 1024 * 1024 * 1024,
                uri => Allowed(uri, artifact.Manufacturer), token);
            var result = await OtaInspector.InspectAsync(temporary, artifact.Sha256, artifact.Device,
                artifact.SourceFingerprint, artifact.SourceIncremental, token);
            RequireSafeMetadata(result);
            token.ThrowIfCancellationRequested();
            File.Move(temporary, path, overwrite: true);
            return result;
        }
        finally
        {
            try { File.Delete(temporary); }
            catch (IOException) { }
            catch (UnauthorizedAccessException) { }
        }
    }

    internal static void RequireSafeMetadata(OtaInspection result)
    {
        if (result.ChecksumMatches != true || result.DeviceMatches != true ||
            result.BuildMatches == false || result.IncrementalMatches == false ||
            result.OtaType is not ("AB" or "BLOCK") || string.IsNullOrWhiteSpace(result.TargetBuild) || result.Downgrade ||
            result.SecurityPatchDowngrade || result.WipesUserData)
            throw new InvalidDataException("Загруженный OTA не подтвердил совместимые метаданные или объявляет понижение версии либо удаление данных.");
    }

    private static bool Same(string? first, string? second) => !string.IsNullOrWhiteSpace(first) &&
        !first.Equals("unknown", StringComparison.OrdinalIgnoreCase) && string.Equals(first, second, StringComparison.Ordinal);

    private static bool IsSha256(string? value) => value is { Length: 64 } && value.All(char.IsAsciiHexDigit);

    private static bool Allowed(Uri? uri, string? manufacturer) => uri is { IsAbsoluteUri: true, Scheme: "https", IsDefaultPort: true } &&
        uri.UserInfo.Length == 0 && uri.AbsolutePath.EndsWith(".zip", StringComparison.OrdinalIgnoreCase) &&
        (manufacturer?.ToUpperInvariant(), uri.Host) is ("XIAOMI", "bigota.d.miui.com" or "hugeota.d.miui.com") or
            ("SONY", "sony.net" or "tv.update.sony.net");
}
