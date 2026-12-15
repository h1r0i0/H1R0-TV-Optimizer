using H1R0.TV;
using Microsoft.Data.Sqlite;

internal static class OptimizationTests
{
    internal const string FixturePackage = "org.h1r0.tv.fixture";
    private const string OtherPackage = "org.h1r0.tv.second";
    private const string Homes = "1 activities found:\n  com.google.android.tvlauncher/.Home";
    private const string Roles = "ROLE MANAGER STATE:\nroles {}";
    private const string Policy = "Current Device Policy Manager state:";
    private const string Settings = "bluetooth_on=1";

    public static IEnumerable<(string Name, Func<Task> Run)> Cases =>
    [
        ("Protected or unidentified package is blocked", TestProtection),
        ("Apply journals before ADB and restores manifest default", () => Lifecycle(EnabledState.Default)),
        ("Rollback preserves explicit enabled state", () => Lifecycle(EnabledState.Enabled)),
        ("Lost connection leaves pending journal and blocks the next package", TestInterrupted),
        ("Cancelled rollback is retryable after restart", TestInterruptedRestore),
        ("Stale plans and firmware changes stop all writes", TestStalePlan),
        ("Automatic optimization uses an exact bundled profile and restores the original state", TestAutomatic),
        ("Last optimization restores in reverse order and can resume after failure", TestGroupedRestore),
        ("Export/import is bounded and duplicate transfers are ignored", TestTransfer),
        ("A retained HOME record blocks new package writes, including an unreadable legacy record", TestHomeGuard),
        ("Real optimizer refuses missing pinned transport before package mutation", TestTransportGuard),
        ("APK failure diagnostics distinguish ABI, Android version, signature and split errors", TestApkFailure)
    ];

    private static Task TestApkFailure()
    {
        Check(HomeSwitcher.ApkInstallFailure("Failure [INSTALL_FAILED_NO_MATCHING_ABIS]", "").Contains("Архитектура"));
        Check(HomeSwitcher.ApkInstallFailure("", "INSTALL_FAILED_OLDER_SDK").Contains("более новую"));
        Check(HomeSwitcher.ApkInstallFailure("INSTALL_FAILED_UPDATE_INCOMPATIBLE", "").Contains("Подпись"));
        Check(HomeSwitcher.ApkInstallFailure("INSTALL_FAILED_MISSING_SPLIT", "").Contains("split"));
        Check(HomeSwitcher.ApkInstallFailure("INSTALL_FAILED_OLDER_SDK", "INSTALL_FAILED_INVALID_APK").Contains("не подтвердил"));
        Check(!HomeSwitcher.ApkInstallFailure("private/path", "").Contains("private/path"));
        return Task.CompletedTask;
    }

    private static Task TestTransportGuard() => WithJournal(async (_, journal) =>
    {
        var fake = new FakeAdb();
        fake.Add(["devices", "-l"], "tv device model:TV");
        var service = new OptimizationService(new AndroidPackageDevice(new AdbClient(fake)), journal);
        var plan = new OptimizationPlan("tv", new("Test", "TV", "test/fp", "serial", 0),
            new(FixturePackage, "revision", EnabledState.Default));
        await ThrowsAsync<InvalidOperationException>(() => service.ApplyAsync(plan, default));
        Check(journal.List().Count == 0);
        fake.Verify();

        var scoped = new FakeAdb();
        scoped.Add(["devices", "-l"], "tv device transport_id:7");
        scoped.Add(["-t", "7", "get-state"], "device");
        scoped.Add(["-t", "7", "shell", "getprop", "ro.boot.hardware.revision"], "", 1);
        var bound = await new AndroidPackageDevice(new AdbClient(scoped)).PinAsync("tv", default);
        Check(await bound.HardwareRevisionAsync("tv", default) is null);
        scoped.Verify();
    });

    private static Task TestHomeGuard() => WithJournal(async (path, journal) =>
    {
        var tv = new FakeTv();
        var service = new OptimizationService(tv, journal);
        var plan = await service.PlanAsync("tv", FixturePackage, default);
        var folder = Path.Combine(Path.GetDirectoryName(path)!, "home");
        Directory.CreateDirectory(folder);
        var hash = Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(
            System.Text.Encoding.UTF8.GetBytes($"{tv.Identity.Serial}\n{tv.Identity.UserId}")));
        var record = Path.Combine(folder, hash + ".json");
        Check(journal.HomeRecordPath(tv.Identity) == record);
        Check(journal.ValidateHomeFolder(folder) == folder);
        Throws<ArgumentException>(() => journal.ValidateHomeFolder(Path.Combine(Path.GetDirectoryName(path)!, "homes")));
        File.WriteAllText(record, "legacy or corrupted");
        await ThrowsAsync<InvalidOperationException>(() => service.ApplyAsync(plan, default));
        Check(tv.Writes.Count == 0 && journal.List().Count == 0 && File.Exists(record));
        File.Delete(record);
        await service.ApplyAsync(plan, default);
        Check(tv.Writes.Count == 1);
        await service.RestoreAsync("tv", journal.List().Single().Id, default);
    });

    private static Task TestGroupedRestore() => WithJournal(async (path, journal) =>
    {
        var tv = new FakeTv();
        var service = new OptimizationService(tv, journal);
        foreach (var package in new[] { FixturePackage, OtherPackage })
            await service.ApplyAsync(await service.PlanAsync("tv", package, default), default);
        // Simulate a persisted sequence with two actions from one run.
        using (var connection = new SqliteConnection(new SqliteConnectionStringBuilder { DataSource = path, Pooling = false }.ToString()))
        {
            connection.Open();
            using var command = connection.CreateCommand();
            command.CommandText = "INSERT INTO optimization_steps(operation_id, run_id) SELECT id, 'test-run' FROM operations";
            command.ExecuteNonQuery();
        }
        var reopened = new RecoveryJournal(path);
        var latest = reopened.LatestOptimization(tv.Identity);
        Check(latest.Select(entry => entry.Package.Name).SequenceEqual([OtherPackage, FixturePackage]));
        tv.OnWrite = _ => throw new TimeoutException();
        var recovery = new OptimizationService(tv, reopened);
        await ThrowsAsync<TimeoutException>(() => recovery.RestoreLatestAsync("tv", tv.Identity, latest.Select(x => x.Id).ToArray(), default));
        Check(reopened.List().Select(entry => entry.Status).SequenceEqual(["pending", "applied"]));
        tv.OnWrite = null;
        await recovery.RestoreLatestAsync("tv", tv.Identity, latest.Select(x => x.Id).ToArray(), default);
        Check(reopened.List().All(entry => entry.Status == "restored"));
    });

    private static Task TestAutomatic() => WithJournal(async (_, journal) =>
    {
        var tv = new FakeTv(EnabledState.Enabled);
        var service = new OptimizationService(tv, journal);
        await ThrowsAsync<InvalidOperationException>(() => service.PlanAutomaticAsync("tv", default));
        tv.Identity = new("Google", "sdk_google_atv64_x86_64",
            "google/sdk_google_atv64_x86_64/emu64xa:16/BT2A.260319.001/15058170:user/dev-keys", "fixture", 10);
        var plan = await service.PlanAutomaticAsync("tv", default);
        Check(plan.Steps.Single().Plan.Package.Name == FixturePackage && tv.Writes.Count == 0);
        await ThrowsAsync<InvalidOperationException>(() =>
            service.ApplyAutomaticAsync(plan with { CatalogSha256 = new string('0', 64) }, default));
        tv.HardwareRevision = "changed";
        await ThrowsAsync<InvalidOperationException>(() => service.ApplyAutomaticAsync(plan, default));
        Check(journal.List().Count == 0 && tv.Writes.Count == 0);
        tv.HardwareRevision = null;
        await service.ApplyAutomaticAsync(plan, default);
        Check((await service.PlanAutomaticAsync("tv", default)).Steps.Count == 0);
        var changes = journal.LatestOptimization(tv.Identity);
        var entryId = changes.Single().Id;
        await ThrowsAsync<InvalidOperationException>(() => service.RestoreLatestAsync("tv", tv.Identity, [entryId + 1], default));
        await service.RestoreLatestAsync("tv", tv.Identity, [entryId], default);
        Check(journal.LatestOptimization(tv.Identity).Count == 0);
        Check(tv.Writes.SequenceEqual([EnabledState.DisabledUser, EnabledState.Enabled]));
    });

    private static Task TestProtection()
    {
        Throws<InvalidOperationException>(() => PackageProtection.CheckInventory(FixturePackage, "", ""));
        Throws<InvalidOperationException>(() => PackageProtection.CheckInventory(FixturePackage,
            $"package:{FixturePackage}", $"package:{FixturePackage}"));
        Throws<ArgumentException>(() => PackageProtection.ValidateName("unsafe.app;reboot"));
        var dump = $"""
            Packages:
              Package [{FixturePackage}] (feed):
                codePath=/data/app/fixture
                versionCode=1 minSdk=28
                User 0: installed=true hidden=false enabled=1
                  firstInstallTime=2025-01-01 09:00:00
                User 10: installed=true hidden=false enabled=0
                  firstInstallTime=2026-12-13 12:00:00
            Queries:
              system apps queryable: false
            Domain verification state:
                User 10:
            """;
        var scoped = PackageProtection.Inspect(FixturePackage, 10, dump, Homes, Roles, Policy, Settings);
        Check(scoped.State == EnabledState.Default && scoped.Revision.Contains("2026-12-13"));
        Check(PackageProtection.Inspect(FixturePackage, 10, dump, Homes, Roles,
            Policy + $"\n  seenPackages=[{FixturePackage}]", Settings) == scoped);
        Throws<InvalidOperationException>(() => PackageProtection.Inspect(FixturePackage, 10, dump, Homes, Roles,
            Policy + $"\n  {FixturePackage}/.AdminReceiver:", Settings));
        Throws<InvalidOperationException>(() => PackageProtection.Inspect(FixturePackage, 10, dump, "Unknown command", Roles, Policy, Settings));
        Throws<InvalidOperationException>(() => PackageProtection.Inspect(FixturePackage, 10, dump, Homes, Roles, Policy, $"default_input_method={FixturePackage}/.Ime"));
        Throws<InvalidOperationException>(() => PackageProtection.Inspect(FixturePackage, 10, dump, Homes, Roles + $" {FixturePackage}", Policy, Settings));
        Throws<InvalidOperationException>(() => PackageProtection.Inspect(FixturePackage, 10, dump, Homes + $"\n  {FixturePackage}/.Home", Roles, Policy, Settings));
        Throws<InvalidOperationException>(() => PackageProtection.Inspect(FixturePackage, 10, "Service Resolver Table:\n" + dump, Homes, Roles, Policy, Settings));
        Throws<InvalidOperationException>(() => PackageProtection.Inspect(FixturePackage, 10,
            dump.Replace("versionCode=1", "pkgFlags=[ ALLOW_BACKUP SYSTEM ]\n    versionCode=1"), Homes, Roles, Policy, Settings));
        Throws<InvalidOperationException>(() => PackageProtection.Inspect(FixturePackage, 11, dump, Homes, Roles, Policy, Settings));
        return Task.CompletedTask;
    }

    private static Task Lifecycle(EnabledState original) => WithJournal(async (path, journal) =>
    {
        var tv = new FakeTv(original);
        var service = new OptimizationService(tv, journal);
        var plan = await service.PlanAsync("tv", FixturePackage, default);
        Check(journal.List().Count == 0 && tv.Writes.Count == 0);
        tv.OnWrite = _ => Check(new RecoveryJournal(path).List().Single().Status == "pending");
        await service.ApplyAsync(plan, default);
        var entry = journal.List().Single();
        Check(entry.Status == "applied");
        await service.RestoreAsync("tv", entry.Id, default);
        await service.RestoreAsync("tv", entry.Id, default);
        Check(tv.Writes.SequenceEqual([EnabledState.DisabledUser, original]));
        Check(new RecoveryJournal(path).List().Single().Status == "restored");
    });

    private static Task TestInterrupted() => WithJournal(async (path, journal) =>
    {
        var tv = new FakeTv();
        var service = new OptimizationService(tv, journal);
        tv.OnWrite = _ => throw new TimeoutException();
        var plan = await service.PlanAsync("tv", FixturePackage, default);
        await ThrowsAsync<TimeoutException>(() => service.ApplyAsync(plan, default));
        var reopened = new RecoveryJournal(path);
        var entry = reopened.List().Single();
        Check(entry.Status == "pending");
        var restarted = new OptimizationService(tv, reopened);
        var other = await restarted.PlanAsync("tv", OtherPackage, default);
        await ThrowsAsync<InvalidOperationException>(() => restarted.ApplyAsync(other, default));
        Check(tv.Writes.SequenceEqual([EnabledState.DisabledUser]));
        tv.OnWrite = null;
        await restarted.RestoreAsync("tv", entry.Id, default);
        Check(tv.Writes.SequenceEqual([EnabledState.DisabledUser, EnabledState.Default]));
        Check(reopened.List().Single().Status == "restored");
    });

    private static Task TestInterruptedRestore() => WithJournal(async (path, journal) =>
    {
        var tv = new FakeTv();
        var service = new OptimizationService(tv, journal);
        await service.ApplyAsync(await service.PlanAsync("tv", FixturePackage, default), default);
        var id = journal.List().Single().Id;
        tv.OnWrite = _ => throw new OperationCanceledException();
        await ThrowsAsync<OperationCanceledException>(() => service.RestoreAsync("tv", id, default));
        Check(journal.List().Single().Status == "pending");
        tv.OnWrite = null;
        await new OptimizationService(tv, new RecoveryJournal(path)).RestoreAsync("tv", id, default);
        Check(tv.Writes.Count == 2 && journal.List().Single().Status == "restored");
    });

    private static Task TestStalePlan() => WithJournal(async (_, journal) =>
    {
        var tv = new FakeTv();
        var service = new OptimizationService(tv, journal);
        var plan = await service.PlanAsync("tv", FixturePackage, default);
        tv.Identity = tv.Identity with { Fingerprint = "updated" };
        await ThrowsAsync<InvalidOperationException>(() => service.ApplyAsync(plan, default));
        Check(tv.Writes.Count == 0);
        await service.ApplyAsync(await service.PlanAsync("tv", FixturePackage, default), default);
        tv.Identity = tv.Identity with { Serial = "other-tv" };
        await ThrowsAsync<InvalidOperationException>(() => service.RestoreAsync("tv", journal.List().Single().Id, default));
        Check(tv.Writes.Count == 1);
    });

    private static Task TestTransfer() => WithJournal(async (path, journal) =>
    {
        var tv = new FakeTv();
        var service = new OptimizationService(tv, journal);
        await service.ApplyAsync(await service.PlanAsync("tv", FixturePackage, default), default);
        var output = Path.ChangeExtension(path, ".json");
        await journal.ExportAsync(output, default);
        var target = new RecoveryJournal(path + ".imported");
        Check(await target.ImportAsync(output, default) == 1);
        Check(await target.ImportAsync(output, default) == 0);
        Check(target.List().Single().Status == "pending");
        await new OptimizationService(tv, target).RestoreAsync("tv", target.List().Single().Id, default);
        Check(target.List().Single().Status == "restored");
        await File.WriteAllTextAsync(output, """{"Version":2,"Entries":[]}""");
        await ThrowsAsync<InvalidDataException>(() => target.ImportAsync(output, default));
    });

    private static async Task WithJournal(Func<string, RecoveryJournal, Task> test)
    {
        var folder = Path.Combine(AppContext.BaseDirectory, $"Журнал {Guid.NewGuid():N}");
        Directory.CreateDirectory(folder);
        try
        {
            var path = Path.Combine(folder, "recovery.db");
            await test(path, new(path));
        }
        finally { Directory.Delete(folder, recursive: true); }
    }

    private static void Check(bool condition)
    {
        if (!condition) throw new Exception("Unexpected optimization result");
    }

    private static void Throws<T>(Action action) where T : Exception
    {
        try { action(); }
        catch (T) { return; }
        throw new Exception($"Expected {typeof(T).Name}");
    }

    private static async Task ThrowsAsync<T>(Func<Task> action) where T : Exception
    {
        try { await action(); }
        catch (T) { return; }
        throw new Exception($"Expected {typeof(T).Name}");
    }

    private sealed class FakeTv(EnabledState original = EnabledState.Default) : IPackageDevice
    {
        private readonly Dictionary<string, EnabledState> states = new() { [FixturePackage] = original };
        public TvIdentity Identity { get; set; } = new("H1R0", "Virtual TV", "test/fingerprint", "tv-serial", 10);
        public List<EnabledState> Writes { get; } = [];
        public Action<EnabledState>? OnWrite { get; set; }
        public string? HardwareRevision { get; set; }
        public Task<TvIdentity> IdentifyAsync(string id, CancellationToken token) => Task.FromResult(Identity);
        public Task<string?> HardwareRevisionAsync(string id, CancellationToken token) => Task.FromResult(HardwareRevision);
        public Task<IReadOnlySet<string>> EnabledPackagesAsync(string id, int userId, bool thirdPartyOnly, CancellationToken token) =>
            Task.FromResult<IReadOnlySet<string>>(states.Where(pair => pair.Value != EnabledState.DisabledUser)
                .Select(pair => pair.Key).ToHashSet(StringComparer.Ordinal));
        public Task<PackageState> InspectAsync(string id, TvIdentity identity, string package, CancellationToken token)
        {
            var state = states.GetValueOrDefault(package);
            return Task.FromResult(new PackageState(package, "1|test", state, state != EnabledState.DisabledUser));
        }

        public Task WriteAsync(string id, int userId, string package, EnabledState state, CancellationToken token)
        {
            Check(id == "tv" && userId == 10);
            states[package] = state;
            Writes.Add(state);
            OnWrite?.Invoke(state);
            return Task.CompletedTask;
        }
    }
}
