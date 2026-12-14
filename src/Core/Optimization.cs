using System.Globalization;
using System.Text.RegularExpressions;

namespace H1R0.TV;

public enum EnabledState { Default = 0, Enabled = 1, DisabledUser = 3 }

public sealed record TvIdentity(string Manufacturer, string Model, string Fingerprint, string Serial, int UserId);
public sealed record PackageState(string Name, string Revision, EnabledState State, bool EffectivelyEnabled = true);
public sealed record OptimizationPlan(string DeviceId, TvIdentity Identity, PackageState Package);
public enum AutomaticOptimizationMode { Safe, Extended }
public sealed record AutomaticOptimizationStep(OptimizationPlan Plan, ProfileRule Rule);
public sealed record AutomaticOptimizationPlan(string DeviceId, TvIdentity Identity, string? HardwareRevision,
    string CatalogSha256, AutomaticOptimizationMode Mode, IReadOnlyList<AutomaticOptimizationStep> Steps);
public sealed record RecoveryEntry(long Id, TvIdentity Identity, PackageState Package, string Status, DateTimeOffset Created)
{
    public string Label => $"{Package.Name} · {Created.ToLocalTime():g} · {Status switch
    {
        "pending" => "Требуется проверка и восстановление", "applied" => "Отключён", "restored" => "Восстановлен",
        _ => "Состояние недоступно"
    }}";
}

public interface IPackageDevice
{
    Task<TvIdentity> IdentifyAsync(string id, CancellationToken token);
    Task<string?> HardwareRevisionAsync(string id, CancellationToken token);
    Task<IReadOnlySet<string>> EnabledPackagesAsync(string id, int userId, bool thirdPartyOnly, CancellationToken token);
    Task<PackageState> InspectAsync(string id, TvIdentity identity, string package, CancellationToken token);
    Task WriteAsync(string id, int userId, string package, EnabledState state, CancellationToken token);
}

public sealed class AndroidPackageDevice(AdbClient adb) : IPackageDevice
{
    internal async Task<AndroidPackageDevice> PinAsync(string id, CancellationToken token)
    {
        var (pinned, _) = await adb.PinAsync(id, token);
        return new(pinned);
    }

    public Task<string?> HardwareRevisionAsync(string id, CancellationToken token) => adb.HardwareRevisionAsync(id, token);

    public async Task<IReadOnlySet<string>> EnabledPackagesAsync(string id, int userId, bool thirdPartyOnly, CancellationToken token)
    {
        string[] filter = thirdPartyOnly ? ["-3"] : [];
        var result = await Read(id, token,
            ["pm", "list", "packages", .. filter, "-e", "--user", userId.ToString(CultureInfo.InvariantCulture)]);
        return AdbClient.Lines(result).Where(line => line.StartsWith("package:", StringComparison.Ordinal))
            .Select(line => line["package:".Length..]).ToHashSet(StringComparer.Ordinal);
    }
    public async Task<TvIdentity> IdentifyAsync(string id, CancellationToken token)
    {
        if (!await adb.IsReadyAsync(id, token)) throw new InvalidOperationException("ADB недоступен. Подключите ТВ и подтвердите отладку.");
        var manufacturer = await Read(id, token, "getprop", "ro.product.manufacturer");
        var model = await Read(id, token, "getprop", "ro.product.model");
        var fingerprint = await Read(id, token, "getprop", "ro.build.fingerprint");
        var serial = await Read(id, token, "getprop", "ro.serialno");
        var user = await Read(id, token, "am", "get-current-user");
        if (new[] { manufacturer, model, fingerprint, serial }.Any(string.IsNullOrWhiteSpace) ||
            serial.Equals("unknown", StringComparison.OrdinalIgnoreCase) ||
            !int.TryParse(user, NumberStyles.None, CultureInfo.InvariantCulture, out var userId))
            throw new InvalidOperationException("ТВ не подтвердил модель, прошивку, серийный номер и пользователя Android.");
        var features = await Read(id, token, "pm", "list", "features");
        if (!AdbClient.Lines(features).Contains("feature:android.software.leanback"))
            throw new InvalidOperationException("Для изменения пакетов требуется Android TV или Google TV.");
        return new(manufacturer, model, fingerprint, serial, userId);
    }

    public async Task<PackageState> InspectAsync(string id, TvIdentity identity, string package, CancellationToken token)
    {
        PackageProtection.ValidateName(package);
        var user = identity.UserId.ToString(CultureInfo.InvariantCulture);
        var thirdParty = await Read(id, token, "pm", "list", "packages", "-3", "--user", user, package);
        var system = await Read(id, token, "pm", "list", "packages", "-s", "--user", user, package);
        PackageProtection.CheckInventory(package, thirdParty, system);

        var detail = await Read(id, token, "dumpsys", "package", "--all-components", package);
        var homes = await Read(id, token, "cmd", "package", "query-activities", "--brief", "--query-flags", "512",
            "--user", user, "-a", "android.intent.action.MAIN", "-c", "android.intent.category.HOME");
        var roles = await Read(id, token, "dumpsys", "role");
        var policy = await Read(id, token, "dumpsys", "device_policy");
        var secure = await Read(id, token, "settings", "--user", user, "list", "secure");
        var state = PackageProtection.Inspect(package, identity.UserId, detail, homes, roles, policy, secure);
        var enabled = await Read(id, token, "pm", "list", "packages", "-e", "--user", user, package);
        var disabled = await Read(id, token, "pm", "list", "packages", "-d", "--user", user, package);
        var isEnabled = AdbClient.Lines(enabled).Contains($"package:{package}");
        if (isEnabled == AdbClient.Lines(disabled).Contains($"package:{package}"))
            throw new InvalidOperationException("Не удалось подтвердить, доступен ли запуск пакета.");
        return state with { EffectivelyEnabled = isEnabled };
    }

    public async Task WriteAsync(string id, int userId, string package, EnabledState state, CancellationToken token)
    {
        PackageProtection.ValidateName(package);
        var action = state switch
        {
            EnabledState.DisabledUser => "disable-user", EnabledState.Default => "default-state",
            EnabledState.Enabled => "enable", _ => throw new ArgumentOutOfRangeException(nameof(state))
        };
        var result = await adb.ReadAsync(id, token, "pm", action, "--user", userId.ToString(CultureInfo.InvariantCulture), package);
        if (!result.Success || !result.Output.Contains($"{package} new state:", StringComparison.Ordinal))
            throw new InvalidOperationException("Package Manager не подтвердил выполнение. Проверьте запись восстановления.");
    }

    private async Task<string> Read(string id, CancellationToken token, params string[] args)
    {
        var result = await adb.ReadAsync(id, token, args);
        var output = result.Output.Trim();
        if (!result.Success || output.StartsWith("Error", StringComparison.OrdinalIgnoreCase) ||
            output.StartsWith("Can't find service", StringComparison.OrdinalIgnoreCase) ||
            output.StartsWith("Unknown argument", StringComparison.OrdinalIgnoreCase) ||
            output.StartsWith("Unknown option", StringComparison.OrdinalIgnoreCase) ||
            output.Contains("Permission Denial", StringComparison.OrdinalIgnoreCase) ||
            output.Contains("SecurityException", StringComparison.Ordinal))
            throw new InvalidOperationException("Android не подтвердил необходимые сведения о пакете или устройстве.");
        return output;
    }
}

public static partial class PackageProtection
{
    public static void ValidateName(string name)
    {
        if (name.Length > 255 || !PackageName().IsMatch(name))
            throw new ArgumentException("Недопустимый идентификатор пакета.");
    }

    public static void CheckInventory(string name, string thirdParty, string system)
    {
        ValidateName(name);
        if (!AdbClient.Lines(thirdParty).Contains($"package:{name}") ||
            AdbClient.Lines(system).Contains($"package:{name}") ||
            name == "android" || name.StartsWith("android.", StringComparison.Ordinal) ||
            name.StartsWith("com.android.", StringComparison.Ordinal))
            throw new InvalidOperationException("Изменить можно только подтверждённое стороннее приложение.");
    }

    public static PackageState Inspect(string name, int user, string dump, string homes, string roles, string policy, string settings)
    {
        ValidateName(name);
        if (!homes.Contains("activities found:", StringComparison.OrdinalIgnoreCase) ||
            !roles.Contains("roles", StringComparison.OrdinalIgnoreCase) ||
            !policy.Contains("Device Policy", StringComparison.OrdinalIgnoreCase) ||
            !settings.Contains('='))
            throw new InvalidOperationException("Проверку роли приложения невозможно подтвердить на этой прошивке.");

        var reference = new Regex($@"(?<![A-Za-z0-9_.]){Regex.Escape(name)}(?![A-Za-z0-9_.])");
        foreach (var (source, text) in new[] { ("HOME", homes), ("роли", roles), ("системные настройки", settings) })
        {
            if (reference.IsMatch(text))
                throw new InvalidOperationException($"Пакет защищён. Найдена ссылка в разделе «{source}».");
        }
        var adminComponent = new Regex($@"(?<![A-Za-z0-9_.]){Regex.Escape(name)}/[A-Za-z0-9_.$]+");
        if (adminComponent.IsMatch(policy) || AdbClient.Lines(policy).Any(line =>
            line.Contains("delegat", StringComparison.OrdinalIgnoreCase) && reference.IsMatch(line)))
            throw new InvalidOperationException("Пакет защищён. Найдена административная роль или делегированное право.");
        var component = ProtectedDetail().Match(dump);
        if (component.Success)
            throw new InvalidOperationException($"Пакет защищён. Package Manager указал признак «{component.Value.Trim()}».");
        var headers = PackageHeader().Matches(dump);
        if (headers.Count != 1 || headers[0].Groups[1].Value != name)
            throw new InvalidOperationException("Package Manager не подтвердил точный пакет.");
        var details = dump[headers[0].Index..];
        var path = CodePath().Match(details);
        var version = Version().Match(details);
        var users = UserHeader().Matches(details);
        var scopedUser = user.ToString(CultureInfo.InvariantCulture);
        var scope = users.Select((match, index) => (match, index))
            .Where(item => item.match.Groups[1].Value == scopedUser).ToArray();
        if (scope.Length != 1)
            throw new InvalidOperationException("Package Manager не подтвердил точного пользователя пакета.");
        var (header, userIndex) = scope[0];
        var afterHeader = header.Index + header.Length;
        var endOfUser = userIndex + 1 < users.Count ? users[userIndex + 1].Index : details.Length;
        var installed = InstalledTime().Match(details[afterHeader..endOfUser]);
        if (!installed.Success) installed = InstalledTime().Match(details[..users[0].Index]);
        var stateLine = header.Groups[2].Value;
        var userState = Regex.Match(stateLine, @"\benabled=([013])\b");
        if (!Regex.IsMatch(stateLine, @"\binstalled=true\b") ||
            Regex.IsMatch(stateLine, @"\b(?:hidden|suspended)=true\b"))
            throw new InvalidOperationException("Пакет скрыт, приостановлен или отсутствует у выбранного пользователя.");
        if (!path.Success || !version.Success || !installed.Success || !userState.Success)
            throw new InvalidOperationException("Не удалось установить происхождение пакета или точное состояние пользователя Android.");
        return new(name, $"{version.Groups[1].Value}|{installed.Groups[1].Value}|{path.Groups[1].Value}",
            (EnabledState)int.Parse(userState.Groups[1].Value, CultureInfo.InvariantCulture));
    }

    [GeneratedRegex(@"\A[A-Za-z][A-Za-z0-9_]*(?:\.[A-Za-z][A-Za-z0-9_]*)*\z")]
    private static partial Regex PackageName();
    [GeneratedRegex(@"(?m)^\s*Package \[([^\]]+)\] \(")]
    private static partial Regex PackageHeader();
    [GeneratedRegex(@"(?m)^\s*codePath=(/data/app/[^\r\n]+)")]
    private static partial Regex CodePath();
    [GeneratedRegex(@"(?m)^\s*versionCode=([0-9]+)\b")]
    private static partial Regex Version();
    [GeneratedRegex(@"(?m)^[ \t]*User ([0-9]+):([^\r\n]*\binstalled=(?:true|false)\b[^\r\n]*)")]
    private static partial Regex UserHeader();
    [GeneratedRegex(@"(?m)^\s*firstInstallTime=([^\r\n]+)")]
    private static partial Regex InstalledTime();
    [GeneratedRegex(
        @"(?m)^[ \t]*(?:Service Resolver Table:|Receiver Resolver Table:|Registered ContentProviders:|ContentProvider Authorities:|Instrumentation:|services:|receivers:|providers:|instrumentations:|sharedUser=|sharedUserId=|usesStaticLibraries:|libraryNames:)" +
        @"|^[ \t]*(?:flags|pkgFlags|privateFlags|privatePkgFlags)=\[[^\r\n\]]*\b(?:SYSTEM|PRIVILEGED|PERSISTENT)\b" +
        @"|^[ \t]*android\.permission\.(?:BIND_[A-Z_]+|WRITE_SECURE_SETTINGS|MANAGE_DEVICE_POLICY[A-Z_]*|REQUEST_INSTALL_PACKAGES)\b")]
    private static partial Regex ProtectedDetail();
}
