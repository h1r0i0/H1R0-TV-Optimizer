using System.Text;
using System.Text.Json;
using H1R0.TV;

internal static class FirmwareProfileTests
{
    private const string Sample = """
        {"schema":1,"profiles":[{
          "manufacturer":"H1R0","model":"Test TV","fingerprint":"test/build:1","hardwareRevision":"r2",
          "source":"https://example.test/firmware","reviewedOn":"2026-12-14",
          "rules":[{"package":"example.tv","purpose":"Тест","risk":"low","consequence":"Остановка","recovery":"Откат","dependencies":[]}]
        }]}
        """;

    public static IEnumerable<(string Name, Func<Task> Run)> Cases =>
    [
        ("Imported copies do not inherit bundled trust", async () =>
        {
            var bundled = await FirmwareProfiles.LoadBundledAsync(default);
            using var stream = typeof(FirmwareProfiles).Assembly.GetManifestResourceStream("H1R0.TV.FirmwareProfiles.json")!;
            using var bytes = new MemoryStream();
            await stream.CopyToAsync(bytes);
            var imported = FirmwareProfiles.Parse(bytes.ToArray());
            Check(bundled.IsBundled && !imported.IsBundled && bundled.Sha256 == imported.Sha256);
        }),

        ("Profiles require exact model, fingerprint and hardware revision", () =>
        {
            var catalog = Parse(Sample);
            var identity = new TvIdentity("H1R0", "Test TV", "test/build:1", "fixture", 0);
            Check(catalog.Match(identity, "r2") is not null);
            Check(catalog.Match(identity, null) is null && catalog.Match(identity, "r3") is null);
            Check(catalog.Match(identity with { Fingerprint = "test/build:2" }, "r2") is null);
            Check(catalog.Match(identity with { Model = "Other TV" }, "r2") is null);
            return Task.CompletedTask;
        }),
        ("Profile parser rejects ambiguous and unsafe metadata", () =>
        {
            Reject<JsonException>(Sample.Replace("\"schema\":1", "\"schema\":1,\"schema\":1"));
            Reject<JsonException>(Sample.Replace("\"risk\":\"low\",", ""));
            Reject<JsonException>(Sample.Replace("\"low\"", "0"));
            Reject<InvalidDataException>(Sample.Replace("https://", "http://"));
            Reject<InvalidDataException>(Sample.Replace("\"schema\":1", "\"schema\":2"));
            Reject<ArgumentException>(Sample.Replace("example.tv", "example.tv;reboot"));
            Reject<InvalidDataException>(Sample.Replace("[]", "[\"example.tv\"]"));
            Reject<InvalidDataException>(Sample.Replace("\"low\"", "\"high\",\"verifiedForOptimization\":true"));
            return Task.CompletedTask;
        }),
        ("Profile reviews never label system packages as manual candidates", () =>
        {
            var catalog = Parse(Sample);
            var profile = catalog.Match(new("H1R0", "Test TV", "test/build:1", "fixture", 0), "r2")!;
            Check(FirmwareProfiles.Review(profile, [new("example.tv", "Системный", "Включён")]).Single().Status == "Пакет прошивки защищён");
            Check(FirmwareProfiles.Review(profile, []).Single().Status == "Пакет отсутствует в отчёте");
            Check(catalog.Sha256.Length == 64 && catalog.Sha256 != Parse(Sample + " ").Sha256);
            return Task.CompletedTask;
        }),
        ("Real TV observations match the reported model and stay outside executable profiles", async () =>
        {
            var notes = FirmwareObservations.ForModel("tcl", "43P735");
            Check(notes.Any(note => note.Package == "com.tcl.bi"));
            Check(FirmwareObservations.ForModel("TCL", "50P735").Count == 0);
            var bundled = await FirmwareProfiles.LoadBundledAsync(default);
            Check(bundled.Match(new("TCL", "43P735", "arbitrary", "test", 0), null) is null);
        }),
        ("Safe and extended plans preserve required packages and reject missing dependencies", () =>
        {
            var profile = Parse(Sample).Match(new("H1R0", "Test TV", "test/build:1", "fixture", 0), "r2")!;
            var basic = profile.Rules.Single() with { VerifiedForOptimization = true };
            var extended = basic with { Package = "example.extra", Risk = ProfileRisk.Moderate, Dependencies = ["example.required"] };
            var required = basic with { Package = "example.required" };
            profile = profile with { Rules = [basic, extended, required] };
            var enabled = new HashSet<string> { "example.required" };
            Check(FirmwareProfiles.AutomaticRules(profile, AutomaticOptimizationMode.Safe, enabled).SequenceEqual([basic]));
            Check(FirmwareProfiles.AutomaticRules(profile, AutomaticOptimizationMode.Extended, enabled).SequenceEqual([basic, extended]));
            Check(FirmwareProfiles.AutomaticRules(profile, AutomaticOptimizationMode.Extended, new HashSet<string>()).SequenceEqual([basic]));
            return Task.CompletedTask;
        })
    ];

    private static FirmwareProfiles Parse(string text) => FirmwareProfiles.Parse(Encoding.UTF8.GetBytes(text));

    private static void Reject<T>(string text) where T : Exception
    {
        try { Parse(text); }
        catch (T) { return; }
        throw new Exception($"Expected {typeof(T).Name}");
    }

    private static void Check(bool condition)
    {
        if (!condition) throw new Exception("Unexpected firmware profile result");
    }
}
