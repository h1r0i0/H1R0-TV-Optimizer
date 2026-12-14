using H1R0.TV;

internal static class DnsFilteringTests
{
    public static IEnumerable<(string Name, Func<Task> Run)> Cases =>
    [
        ("Real DNS transaction rejects missing transport and never falls back to serial", () => WithJournal(async (_, journal) =>
        {
            var fake = new FakeAdb();
            fake.Add(["devices", "-l"], "tv device model:TV");
            var service = new DnsFiltering(new AndroidDnsDevice(new AdbClient(fake)), journal);
            var identity = new TvIdentity("Test", "TV", "test/fp", "serial", 0);
            var plan = new DnsPlan("tv", identity, new(null, null), new("hostname", DnsFiltering.FilterHost));
            await Rejected(() => service.ApplyAsync(plan, default));
            Check(journal.ReadDns(identity.Serial) is null);
            fake.Verify();

            var scoped = new FakeAdb();
            scoped.Add(["devices", "-l"], "tv device transport_id:7");
            scoped.Add(["-t", "7", "get-state"], "device");
            scoped.Add(["-t", "7", "shell", "settings", "get", "global", "private_dns_mode"], "", 1);
            var bound = await new AndroidDnsDevice(new AdbClient(scoped)).PinAsync("tv", default);
            await Rejected(() => bound.ReadAsync("tv", default));
            scoped.Verify();
        })),
        ("DNS rollback preserves absent settings after a verified change", () => WithJournal(async (path, journal) =>
        {
            var tv = new FakeDns(new(null, null));
            var service = new DnsFiltering(tv, journal);
            await service.ApplyAsync(await service.PrepareAsync("tv", default), default);
            Check(tv.Settings == new DnsSettings("hostname", DnsFiltering.FilterHost));
            await new DnsFiltering(tv, new RecoveryJournal(path)).RestoreAsync("tv", default);
            Check(tv.Settings == new DnsSettings(null, null));
        })),
        ("DNS apply leaves retained HOME recovery and DNS unchanged", () => WithJournal(async (path, journal) =>
        {
            var tv = new FakeDns(new(null, null));
            var service = new DnsFiltering(tv, journal);
            var plan = await service.PrepareAsync("tv", default);
            var folder = Directory.CreateDirectory(Path.Combine(Path.GetDirectoryName(path)!, "home"));
            var key = Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(
                System.Text.Encoding.UTF8.GetBytes($"{plan.Identity.Serial}\n{plan.Identity.UserId}")));
            var record = Path.Combine(folder.FullName, key + ".json");
            File.WriteAllText(record, "old journal");
            await Rejected(() => service.ApplyAsync(plan, default));
            Check(tv.Settings == plan.Original && File.Exists(record));
        })),
        ("DNS recovery resumes after an interrupted write and refuses unrelated changes", () => WithJournal(async (path, journal) =>
        {
            var original = new DnsSettings("hostname", "prior.example.net");
            var tv = new FakeDns(original) { FailAfterWrite = true };
            var service = new DnsFiltering(tv, journal);
            var plan = await service.PrepareAsync("tv", default);
            await Rejected(() => service.ApplyAsync(plan, default));
            Check(tv.Settings.Host == DnsFiltering.FilterHost);
            tv.Offline = false;
            tv.Settings = new("hostname", "other.example.net");
            var reopened = new DnsFiltering(tv, new RecoveryJournal(path));
            await Rejected(() => reopened.RestoreAsync("tv", default));
            Check(tv.Settings.Host == "other.example.net");
            tv.Settings = plan.Proposed;
            await reopened.RestoreAsync("tv", default);
            Check(tv.Settings == original);
        }))
    ];

    private static async Task WithJournal(Func<string, RecoveryJournal, Task> test)
    {
        var folder = Directory.CreateTempSubdirectory("h1r0-dns-");
        var path = Path.Combine(folder.FullName, "recovery.db");
        try { await test(path, new(path)); }
        finally { folder.Delete(recursive: true); }
    }

    private static async Task Rejected(Func<Task> operation)
    {
        try { await operation(); }
        catch (InvalidOperationException) { return; }
        throw new Exception("Expected a rejected DNS operation");
    }

    private static void Check(bool condition)
    {
        if (!condition) throw new Exception("Unexpected DNS result");
    }

    private sealed class FakeDns(DnsSettings original) : IDnsDevice
    {
        public DnsSettings Settings { get; set; } = original;
        public bool FailAfterWrite { get; set; }
        public bool Offline { get; set; }

        public Task<TvIdentity> IdentifyLabAsync(string id, CancellationToken token) => Offline
            ? throw new InvalidOperationException("ADB unavailable")
            : Task.FromResult(new TvIdentity("Test", "TV", "test/fingerprint", "test-serial", 0));
        public Task<DnsSettings> ReadAsync(string id, CancellationToken token) => Task.FromResult(Settings);
        public Task<bool> IsOnlineAsync(string id, string? privateDnsHost, CancellationToken token) =>
            Task.FromResult(!Offline && (privateDnsHost is null || Settings.Mode == "hostname" && Settings.Host == privateDnsHost));

        public Task WriteAsync(string id, bool host, string? value, CancellationToken token)
        {
            Settings = host ? Settings with { Host = value } : Settings with { Mode = value };
            if (FailAfterWrite)
            {
                FailAfterWrite = false;
                Offline = true;
                throw new TimeoutException();
            }
            return Task.CompletedTask;
        }
    }
}
