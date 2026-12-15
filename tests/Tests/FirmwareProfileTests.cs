using System.Text;
using System.Text.Json;
using System.IO.Compression;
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
        ("Expanded community observations remain model-specific and cannot authorize optimization", async () =>
        {
            Check(FirmwareObservations.ForModel("Sony", "KD-65XH9296").Single().Package == "com.youview.poa");
            Check(FirmwareObservations.ForModel("Sony", "KD-55XH9096").All(x => x.Package != "com.youview.poa"));
            Check(FirmwareObservations.ForModel("Xiaomi", "MiTV4I").Any(x => x.Package == "com.droidlogic.tvinput"));
            Check(FirmwareObservations.ForModel("TCL", "32S6200").Any(x => x.Package == "com.tcl.guard"));
            Check(FirmwareObservations.ForModel("TCL", "Smart_TV").Count == 0);
            var catalog = await FirmwareProfiles.LoadBundledAsync(default);
            foreach (var item in new[] { ("Sony", "KD-55XH9096"), ("Sony", "KD-65XH9296"),
                ("Sony", "XBR-65X900H"), ("Xiaomi", "MiTV4I"), ("TCL", "32S6200") })
            {
                var notes = FirmwareObservations.ForModel(item.Item1, item.Item2);
                Check(notes.Count > 0 && notes.All(x => Uri.TryCreate(x.Source, UriKind.Absolute, out var uri) && uri.Scheme == "https"));
                Check(catalog.Match(new(item.Item1, item.Item2, "unverified/build", "test", 0), null) is null);
            }
        }),
        ("Priority Mi Box S first generation notes are research-only and never match a different generation", async () =>
        {
            var notes = FirmwareObservations.ForModel("Xiaomi", "MIBOX4");
            Check(notes.Count == 12);
            Check(notes.SequenceEqual(FirmwareObservations.ForModel("xiaomi", "MDZ-22-AB")));
            Check(notes.Any(x => x.Package == "com.xiaomi.android.tvsetup.partnercustomizer"));
            Check(notes.Any(x => x.Package == "com.xiaomi.mitv.updateservice"));
            Check(FirmwareObservations.ForModel("Xiaomi", "MDZ-28-AA").Count == 0);
            Check(FirmwareObservations.ForModel("Other", "MIBOX4").Count == 0);
            var catalog = await FirmwareProfiles.LoadBundledAsync(default);
            Check(catalog.Match(new("Xiaomi", "MIBOX4", "Xiaomi/oneday/oneday:9/PI/3933:user/release-keys", "test", 0), null) is null);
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
        }),
        ("OTA inspection checks local digest and exact build prerequisites", CheckOta)
    ];

    private static async Task CheckOta()
    {
        var path = Path.GetTempFileName();
        try
        {
            using (var stream = File.Create(path))
            using (var archive = new ZipArchive(stream, ZipArchiveMode.Create))
            using (var writer = new StreamWriter(archive.CreateEntry("META-INF/com/android/metadata").Open()))
                writer.Write("pre-device=board1|board2\npre-build=exact/build\npre-build-incremental=42\npost-build=next/build\nota-type=AB\n");
            var valid = await OtaInspector.InspectAsync(path, null, "board2", "exact/build", "41", default);
            Check(valid.DeviceMatches == true && valid.BuildMatches == true && valid.IncrementalMatches == false && valid.ChecksumMatches is null);
            Check(valid.TargetBuild == "next/build" && valid.OtaType == "AB");
            var mismatch = await OtaInspector.InspectAsync(path, new string('0', 64), "board2", "exact/build", "42", default);
            Check(mismatch.ChecksumMatches == false && mismatch.BuildMatches is null);
            var checkedFile = await OtaInspector.InspectAsync(path, valid.Sha256, "board", "other/build", null, default);
            Check(checkedFile.ChecksumMatches == true && checkedFile.DeviceMatches == false && checkedFile.BuildMatches == false);
            await File.AppendAllTextAsync(path, "unexpected trailing data");
            var malformed = await OtaInspector.InspectAsync(path, null, "board2", "exact/build", "42", default);
            Check(malformed.DeviceMatches is null && malformed.TargetBuild is null && malformed.Sha256 != valid.Sha256);

            using (var stream = File.Create(path))
            using (var archive = new ZipArchive(stream, ZipArchiveMode.Create))
            using (var writer = new StreamWriter(archive.CreateEntry("META-INF/com/android/metadata").Open()))
                writer.Write("pre-device=board2\nota-type=AB\nota-downgrade=yes\nspl-downgrade=yes\nota-wipe=yes\n");
            var risky = await OtaInspector.InspectAsync(path, null, "board2", "exact/build", "42", default);
            Check(risky.Downgrade && risky.SecurityPatchDowngrade && risky.WipesUserData);
            var safe = risky with { ChecksumMatches = true, TargetBuild = "next/build", Downgrade = false,
                SecurityPatchDowngrade = false, WipesUserData = false };
            TrustedFirmwareDownload.RequireSafeMetadata(safe);
            foreach (var blocked in new[] {
                safe with { Downgrade = true }, safe with { SecurityPatchDowngrade = true }, safe with { WipesUserData = true },
                safe with { TargetBuild = null }, safe with { DeviceMatches = false }, safe with { IncrementalMatches = false }
            })
            {
                try { TrustedFirmwareDownload.RequireSafeMetadata(blocked); }
                catch (InvalidDataException) { continue; }
                throw new Exception("Risky OTA was accepted for download.");
            }
        }
        finally { File.Delete(path); }
    }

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
