namespace H1R0.TV;

public sealed record FirmwareReviewPlan(TvIdentity Identity, FirmwareProfile Profile,
    IReadOnlyList<ProfileReview> Entries, bool IsBundled, string Sha256);

public sealed class FirmwareReviewService(AdbClient adb)
{
    public async Task<FirmwareReviewPlan?> CreateAsync(Device target, FirmwareProfiles catalog, CancellationToken token)
    {
        var device = new AndroidPackageDevice(adb);
        var identity = await device.IdentifyAsync(target.Id, token);
        var revision = await adb.HardwareRevisionAsync(target.Id, token);
        var profile = catalog.Match(identity, revision);
        if (profile is null) return null;

        var report = await new AndroidDiagnostics(adb).CollectAsync(target, token);
        if (await device.IdentifyAsync(target.Id, token) != identity ||
            await adb.HardwareRevisionAsync(target.Id, token) != revision)
            throw new InvalidOperationException("Устройство или прошивка изменились. Повторите проверку.");
        return new(identity, profile, FirmwareProfiles.Review(profile, report.Packages), catalog.IsBundled, catalog.Sha256);
    }
}
