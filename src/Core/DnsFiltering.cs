namespace H1R0.TV;

public sealed record DnsSettings(string? Mode, string? Host);
public sealed record DnsPlan(string DeviceId, TvIdentity Identity, DnsSettings Original, DnsSettings Proposed);

public interface IDnsDevice
{
    Task<TvIdentity> IdentifyLabAsync(string id, CancellationToken token);
    Task<DnsSettings> ReadAsync(string id, CancellationToken token);
    Task WriteAsync(string id, bool host, string? value, CancellationToken token);
    Task<bool> IsOnlineAsync(string id, string? privateDnsHost, CancellationToken token);
}

public sealed class AndroidDnsDevice(AdbClient adb) : IDnsDevice
{
    internal async Task<AndroidDnsDevice> PinAsync(string id, CancellationToken token)
    {
        var (pinned, _) = await adb.PinAsync(id, token);
        return new(pinned);
    }

    public async Task<TvIdentity> IdentifyLabAsync(string id, CancellationToken token)
    {
        var identity = await new AndroidPackageDevice(adb).IdentifyAsync(id, token);
        if (id != "emulator-5554" || identity.UserId != 0 || identity.Manufacturer != "Google" ||
            identity.Model != "sdk_google_atv64_x86_64" ||
            identity.Fingerprint != "google/sdk_google_atv64_x86_64/emu64xa:16/BT2A.260319.001/15058170:user/dev-keys" ||
            await ShellAsync(id, token, "getprop", "ro.kernel.qemu") != "1")
            throw new InvalidOperationException("DNS-фильтрация доступна только в лаборатории Android TV Emulator API 36.");
        return identity;
    }

    public async Task<DnsSettings> ReadAsync(string id, CancellationToken token)
    {
        var mode = await ShellAsync(id, token, "settings", "get", "global", Key(host: false));
        var host = await ShellAsync(id, token, "settings", "get", "global", Key(host: true));
        if (mode is not ("null" or "off" or "opportunistic" or "hostname") ||
            (host != "null" && !NetworkDiagnostics.IsValidHostname(host)) || (mode == "hostname" && host == "null"))
            throw new InvalidOperationException("Исходные параметры частного DNS невозможно безопасно восстановить.");
        return new(mode == "null" ? null : mode, host == "null" ? null : host);
    }

    public async Task WriteAsync(string id, bool host, string? value, CancellationToken token)
    {
        if (value is not null && !(host ? NetworkDiagnostics.IsValidHostname(value) : value is "off" or "opportunistic" or "hostname"))
            throw new InvalidDataException("Параметр DNS имеет недопустимое значение.");
        if (value is null) await ShellAsync(id, token, "settings", "delete", "global", Key(host));
        else await ShellAsync(id, token, "settings", "put", "global", Key(host), value);
    }

    public async Task<bool> IsOnlineAsync(string id, string? privateDnsHost, CancellationToken token)
    {
        var response = await ShellAsync(id, token, "dumpsys", "connectivity");
        return privateDnsHost is null ? NetworkDiagnostics.HasValidatedInternet(response) :
            NetworkDiagnostics.HasVerifiedPrivateDns(response, privateDnsHost);
    }

    private async Task<string> ShellAsync(string id, CancellationToken token, params string[] args)
    {
        var result = await adb.ReadAsync(id, token, args);
        if (!result.Success || result.Output.Contains("Exception", StringComparison.OrdinalIgnoreCase) ||
            result.Output.Contains("Permission Denial", StringComparison.OrdinalIgnoreCase) ||
            result.Output.StartsWith("Error", StringComparison.OrdinalIgnoreCase))
            throw new InvalidOperationException("Android не подтвердил сетевую операцию.");
        return result.Output.Trim();
    }

    private static string Key(bool host) => host ? "private_dns_specifier" : "private_dns_mode";
}

public sealed class DnsFiltering(IDnsDevice device, RecoveryJournal journal)
{
    public const string FilterHost = "dns.adguard-dns.com";

    private async Task<DnsFiltering> BoundAsync(string id, CancellationToken token) =>
        device is AndroidDnsDevice android
            ? new(await android.PinAsync(id, token), journal) : this;

    public async Task<DnsPlan> PrepareAsync(string id, CancellationToken token)
    {
        var identity = await device.IdentifyLabAsync(id, token);
        var original = await device.ReadAsync(id, token);
        var proposed = new DnsSettings("hostname", FilterHost);
        if (original == proposed || !await device.IsOnlineAsync(id, original.Mode == "hostname" ? original.Host : null, token))
            throw new InvalidOperationException("Фильтр уже выбран либо Android не подтвердил исходное подключение.");
        return new(id, identity, original, proposed);
    }

    public async Task ApplyAsync(DnsPlan plan, CancellationToken token)
    {
        using var gate = journal.Lock();
        var scoped = await BoundAsync(plan.DeviceId, token);
        await scoped.ApplyCoreAsync(plan, token);
    }

    private async Task ApplyCoreAsync(DnsPlan plan, CancellationToken token)
    {
        if (await PrepareAsync(plan.DeviceId, token) != plan)
            throw new InvalidOperationException("Устройство или настройки DNS изменились. Проверьте план заново.");
        journal.RequireNoPendingOtherModules(plan.Identity);
        journal.RequireNoHomeRecord(plan.Identity);
        if (journal.ReadDns(plan.Identity.Serial) is not null)
            throw new InvalidOperationException("Сначала верните исходный DNS на этом ТВ.");
        token.ThrowIfCancellationRequested();
        journal.UpdateDns(plan, pending: true, add: true);
        try
        {
            await WriteAsync(plan, host: true, plan.Proposed.Host, token);
            await WriteAsync(plan, host: false, plan.Proposed.Mode, token);
            await VerifyAsync(plan, plan.Proposed, token);
            journal.UpdateDns(plan, pending: false);
        }
        catch (Exception error) when (error is InvalidOperationException or TimeoutException or OperationCanceledException or IOException)
        {
            using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(110));
            try { await RestoreCoreAsync(plan, timeout.Token); }
            catch (Exception recovery) when (recovery is InvalidOperationException or TimeoutException or OperationCanceledException or IOException)
            {
                throw new InvalidOperationException("Откат DNS не подтверждён. Запись сохранена. Подключите ADB и повторите восстановление.",
                    new AggregateException(error, recovery));
            }
            throw new InvalidOperationException("Изменение DNS не подтверждено. Исходная конфигурация восстановлена.", error);
        }
    }

    public async Task RestoreAsync(string id, CancellationToken token)
    {
        using var gate = journal.Lock();
        var scoped = await BoundAsync(id, token);
        await scoped.RestoreSavedCoreAsync(id, token);
    }

    private async Task RestoreSavedCoreAsync(string id, CancellationToken token)
    {
        var identity = await device.IdentifyLabAsync(id, token);
        var saved = journal.ReadDns(identity.Serial)
            ?? throw new InvalidOperationException("Для этого устройства нет записи восстановления DNS.");
        await RestoreCoreAsync(saved.Plan with { DeviceId = id }, token);
    }

    private async Task RestoreCoreAsync(DnsPlan plan, CancellationToken token)
    {
        await CheckIdentityAsync(plan, token);
        var current = await device.ReadAsync(plan.DeviceId, token);
        if ((current.Mode != plan.Original.Mode && current.Mode != plan.Proposed.Mode) ||
            (current.Host != plan.Original.Host && current.Host != plan.Proposed.Host))
            throw new InvalidOperationException("DNS изменён вне H1R0. Запись восстановления сохранена.");
        journal.UpdateDns(plan, pending: true);
        if (current != plan.Original)
        {
            if (plan.Original.Mode == "hostname")
            {
                if (current.Host != plan.Original.Host) await WriteAsync(plan, host: true, plan.Original.Host, token);
                if (current.Mode != plan.Original.Mode) await WriteAsync(plan, host: false, plan.Original.Mode, token);
            }
            else
            {
                if (current.Mode != plan.Original.Mode) await WriteAsync(plan, host: false, plan.Original.Mode, token);
                if (current.Host != plan.Original.Host) await WriteAsync(plan, host: true, plan.Original.Host, token);
            }
        }
        await VerifyAsync(plan, plan.Original, token);
        journal.UpdateDns(plan, pending: null);
    }

    private async Task WriteAsync(DnsPlan plan, bool host, string? value, CancellationToken token)
    {
        await CheckIdentityAsync(plan, token);
        await device.WriteAsync(plan.DeviceId, host, value, token);
    }

    private async Task VerifyAsync(DnsPlan plan, DnsSettings expected, CancellationToken token)
    {
        await CheckIdentityAsync(plan, token);
        var host = expected.Mode == "hostname" ? expected.Host : null;
        if (await device.ReadAsync(plan.DeviceId, token) == expected)
        {
            for (int attempt = 0; attempt < 5; attempt++)
            {
                if (await device.IsOnlineAsync(plan.DeviceId, host, token))
                {
                    await CheckIdentityAsync(plan, token);
                    if (await device.ReadAsync(plan.DeviceId, token) == expected) return;
                    break;
                }
                if (attempt != 4) await Task.Delay(TimeSpan.FromSeconds(2), token);
            }
        }
        throw new InvalidOperationException("DNS или подключение не подтверждены. Проверьте запись восстановления.");
    }

    private async Task CheckIdentityAsync(DnsPlan plan, CancellationToken token)
    {
        if (await device.IdentifyLabAsync(plan.DeviceId, token) != plan.Identity)
            throw new InvalidOperationException("Устройство или прошивка изменились. Запись восстановления сохранена.");
    }
}
