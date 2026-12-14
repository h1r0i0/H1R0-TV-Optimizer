using System.Security.Cryptography;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace H1R0.TV;

public enum ProfileRisk { Low, Moderate, High, Critical }
public sealed record ProfileRule(string Package, string Purpose, [property: JsonRequired] ProfileRisk Risk,
    string Consequence, string Recovery, string[] Dependencies, bool VerifiedForOptimization = false);
public sealed record FirmwareProfile(string Manufacturer, string Model, string Fingerprint,
    string? HardwareRevision, Uri Source, DateOnly ReviewedOn, ProfileRule[] Rules);
public sealed record ProfileReview(ProfileRule Rule, string Status);
public sealed record ProfileDocument(int Schema, FirmwareProfile[] Profiles);

public sealed class FirmwareProfiles
{
    private const int MaxBytes = 512 * 1024;
    private static readonly JsonSerializerOptions Options = new(JsonSerializerDefaults.Web)
    {
        PropertyNameCaseInsensitive = false,
        UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow,
        AllowDuplicateProperties = false,
        MaxDepth = 12,
        Converters = { new JsonStringEnumConverter<ProfileRisk>(JsonNamingPolicy.CamelCase, allowIntegerValues: false) }
    };

    private readonly FirmwareProfile[] profiles;
    public string Sha256 { get; }

    private FirmwareProfiles(FirmwareProfile[] profiles, string sha256) =>
        (this.profiles, Sha256) = (profiles, sha256);

    public bool IsBundled { get; private init; }

    public static async Task<FirmwareProfiles> LoadBundledAsync(CancellationToken token)
    {
        await using var stream = typeof(FirmwareProfiles).Assembly.GetManifestResourceStream("H1R0.TV.FirmwareProfiles.json")
            ?? throw new InvalidDataException("Встроенный каталог профилей отсутствует.");
        var catalog = await ReadAsync(stream, token);
        if (catalog.Sha256 != "c72e2dd485c0b9ac447a14b3ad874611c0964c246102af2102812942fe8169c0")
            throw new InvalidDataException("Контрольная сумма встроенного каталога не совпала.");
        return new FirmwareProfiles(catalog.profiles, catalog.Sha256) { IsBundled = true };
    }

    public static async Task<FirmwareProfiles> LoadAsync(string path, CancellationToken token)
    {
        await using var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read, 8192, useAsync: true);
        return await ReadAsync(stream, token);
    }

    private static async Task<FirmwareProfiles> ReadAsync(Stream stream, CancellationToken token)
    {
        if (stream.Length is <= 0 or > MaxBytes)
            throw new InvalidDataException("Допустимый размер файла профилей — от 1 байта до 512 КиБ.");
        var payload = new byte[(int)stream.Length];
        await stream.ReadExactlyAsync(payload, token);
        if (stream.ReadByte() != -1) throw new InvalidDataException("Файл профилей изменился во время чтения.");
        return Parse(payload);
    }

    public static FirmwareProfiles Parse(ReadOnlySpan<byte> payload)
    {
        if (payload.Length is <= 0 or > MaxBytes) throw new InvalidDataException("Недопустимый размер профилей.");
        var json = payload.StartsWith(new byte[] { 0xEF, 0xBB, 0xBF }) ? payload[3..] : payload;
        var document = JsonSerializer.Deserialize<ProfileDocument>(json, Options);
        if (document is not { Schema: 1, Profiles.Length: > 0 and <= 100 })
            throw new InvalidDataException("Требуется схема 1 с непустым массивом profiles.");

        var keys = new HashSet<(string, string, string, string?)>();
        foreach (var profile in document.Profiles)
        {
            if (profile is null || !ValidText(profile.Manufacturer) || !ValidText(profile.Model) ||
                !ValidText(profile.Fingerprint) ||
                (profile.HardwareRevision is not null && !ValidText(profile.HardwareRevision)) ||
                profile.Source is not { IsAbsoluteUri: true, Scheme: "https", UserInfo.Length: 0 } ||
                profile.ReviewedOn == default || profile.Rules is not { Length: > 0 and <= 200 })
                throw new InvalidDataException("Некорректные данные прошивки, источника или правил.");
            if (!keys.Add((profile.Manufacturer, profile.Model, profile.Fingerprint, profile.HardwareRevision)))
                throw new InvalidDataException("Профиль для этой прошивки и ревизии повторяется.");

            var packages = new HashSet<string>(StringComparer.Ordinal);
            foreach (var rule in profile.Rules)
            {
                if (rule is null || !ValidText(rule.Package) || !ValidText(rule.Purpose) ||
                    !ValidText(rule.Consequence) || !ValidText(rule.Recovery) ||
                    rule.Dependencies is not { Length: <= 50 } ||
                    rule.Dependencies.Distinct(StringComparer.Ordinal).Count() != rule.Dependencies.Length)
                    throw new InvalidDataException("У правила отсутствуют сведения о риске, зависимостях или восстановлении.");
                PackageProtection.ValidateName(rule.Package);
                if (rule.VerifiedForOptimization && rule.Risk is ProfileRisk.High or ProfileRisk.Critical)
                    throw new InvalidDataException("Для автоматического плана допускается только низкий или средний риск.");
                if (!packages.Add(rule.Package)) throw new InvalidDataException("Пакет повторяется в профиле.");
                foreach (var dependency in rule.Dependencies)
                {
                    if (!ValidText(dependency) || dependency == rule.Package)
                        throw new InvalidDataException("Недопустимая зависимость пакета.");
                    PackageProtection.ValidateName(dependency);
                }
            }
        }
        // The digest identifies the imported bytes. Trust requires separate review and provenance.
        return new(document.Profiles, Convert.ToHexString(SHA256.HashData(payload)).ToLowerInvariant());
    }

    public FirmwareProfile? Match(TvIdentity identity, string? revision) =>
        profiles.Where(profile => profile.Manufacturer == identity.Manufacturer && profile.Model == identity.Model &&
                profile.Fingerprint == identity.Fingerprint &&
                (profile.HardwareRevision is null || profile.HardwareRevision == revision))
            .OrderByDescending(profile => profile.HardwareRevision is not null)
            .Select(profile => profile with
            {
                Rules = profile.Rules.Select(rule => rule with { Dependencies = (string[])rule.Dependencies.Clone() }).ToArray()
            })
            .FirstOrDefault();

    public static IReadOnlyList<ProfileReview> Review(FirmwareProfile profile, IEnumerable<PackageInfo> inventory)
    {
        var packages = inventory.ToDictionary(item => item.Name, StringComparer.Ordinal);
        return profile.Rules.Select(rule =>
        {
            var status = !packages.TryGetValue(rule.Package, out var item) ? "Пакет отсутствует в отчёте" :
                rule.Risk is ProfileRisk.High or ProfileRisk.Critical ? "Высокий или критический риск" :
                rule.Dependencies.Length > 0 ? "Нужно проверить зависимости" :
                item.Kind == "Системный" ? "Пакет прошивки защищён" :
                item.Kind != "Пользовательский" ? "Тип пакета не подтверждён" :
                item.Status != "Включён" ? "Нет подтверждённого включённого состояния" :
                "Кандидат для ручного исследования";
            return new ProfileReview(rule, status);
        }).ToArray();
    }

    public static IEnumerable<ProfileRule> AutomaticRules(FirmwareProfile profile, AutomaticOptimizationMode mode,
        IReadOnlySet<string> enabled)
    {
        if (mode is not (AutomaticOptimizationMode.Safe or AutomaticOptimizationMode.Extended))
            throw new ArgumentOutOfRangeException(nameof(mode));
        var required = profile.Rules.SelectMany(rule => rule.Dependencies).ToHashSet(StringComparer.Ordinal);
        return profile.Rules.Where(rule => rule.VerifiedForOptimization && !required.Contains(rule.Package) &&
            (mode == AutomaticOptimizationMode.Safe
                ? rule.Risk == ProfileRisk.Low && rule.Dependencies.Length == 0
                : rule.Risk is ProfileRisk.Low or ProfileRisk.Moderate && rule.Dependencies.All(enabled.Contains)));
    }

    private static bool ValidText(string? value) => value is { Length: > 0 and <= 512 } &&
        !string.IsNullOrWhiteSpace(value) && value == value.Trim() && !value.Any(char.IsControl);
}
