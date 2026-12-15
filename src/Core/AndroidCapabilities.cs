using System.Globalization;
using System.Text.RegularExpressions;

namespace H1R0.TV;

// Evidence describes a read-only probe, NOT authority to change a TV.
// Advertised syntax must never be treated as a successful write test.
public enum CapabilityEvidence { Unknown, AdvertisedOnly, ObservedRead }
public enum HomeResolverMethod { Unknown, CmdPackage, Pm }
public sealed record AndroidCapability(string Name, CapabilityEvidence Evidence);
public sealed record AndroidReadRoute(string Feature, string Method);
public sealed record AndroidCapabilitySnapshot(string? Manufacturer, string? Model, string? Fingerprint,
    int? Sdk, int? UserId, bool IdentityObserved, HomeResolverMethod HomeResolver, string? ResolvedHome,
    IReadOnlyList<AndroidCapability> Capabilities)
{
    public string? AndroidVersion { get; init; }
    public string? BuildDisplay { get; init; }
    public string? ProductDevice { get; init; }
    public string? ProductName { get; init; }
    public string? HardwareRevision { get; init; }
    public bool InstanceMarkerObserved { get; init; }
    public IReadOnlyList<string> SupportedAbis { get; init; } = [];
    public string? Board { get; init; }
    public IReadOnlyList<AndroidReadRoute> Routes { get; init; } = [];
    internal string? TransportId { get; init; }
    internal string? SelectedId { get; init; }
    public CapabilityEvidence EvidenceFor(string name) =>
        Capabilities.FirstOrDefault(x => x.Name == name)?.Evidence ?? CapabilityEvidence.Unknown;
}

// No mutation commands, automatic authorization, persistent cache or serial
// fallback. Re-run after reconnect/update before consuming the information.
public sealed class AndroidCapabilities(AdbClient adb)
{
    private sealed record ProductIdentity(string? Manufacturer, string? Model, string? Fingerprint,
        string? Serial, string? Device, string? Name, string? Revision);

    // Checks whether a displayed snapshot still belongs to the observed
    // transport and build. Consumers needing fresh evidence collect again.
    public async Task<bool> IsFirmwareCurrentAsync(Device selected, AndroidCapabilitySnapshot snapshot, CancellationToken token)
    {
        if (!selected.Ready || selected.Id != snapshot.SelectedId || snapshot.TransportId is null || snapshot.Fingerprint is null)
            return false;
        var (pinned, transportId) = await adb.PinAsync(selected.Id, token);
        if (transportId != snapshot.TransportId || (selected.TransportId is not null && transportId != selected.TransportId))
            return false;
        var result = await pinned.ReadAsync(selected.Id, token, "getprop", "ro.build.fingerprint");
        return result.Success && result.Output.Trim() == snapshot.Fingerprint;
    }

    public async Task<AndroidCapabilitySnapshot> CollectAsync(Device selected, CancellationToken token)
    {
        if (!selected.Ready) throw new InvalidOperationException("Сначала авторизуйте ADB на выбранном устройстве.");
        using var deadline = CancellationTokenSource.CreateLinkedTokenSource(token);
        deadline.CancelAfter(TimeSpan.FromMinutes(2));
        token = deadline.Token;
        var (pinned, transportId) = await adb.PinAsync(selected.Id, token);
        if (selected.TransportId is not null && selected.TransportId != transportId)
            throw new InvalidOperationException("ТВ переподключён. Обновите список устройств и повторите проверку.");
        async Task<string?> Read(params string[] args)
        {
            token.ThrowIfCancellationRequested();
            try
            {
                var response = await pinned.ReadAsync(selected.Id, token, args);
                var output = response.Output.Trim();
                if (!response.Success || output.Length == 0 || output.Length > 512 * 1024 ||
                    AdbClient.Lines(output).Any(line => line.StartsWith("Error:", StringComparison.OrdinalIgnoreCase) ||
                        line.StartsWith("Permission Denial", StringComparison.OrdinalIgnoreCase) ||
                        line.StartsWith("Permission denied", StringComparison.OrdinalIgnoreCase) ||
                        line.StartsWith("Unknown command", StringComparison.OrdinalIgnoreCase) ||
                        line.StartsWith("Can't find service", StringComparison.OrdinalIgnoreCase) ||
                        line.Contains("SecurityException", StringComparison.OrdinalIgnoreCase) ||
                        line.Contains(": Permission denied", StringComparison.OrdinalIgnoreCase) ||
                        line.Contains(": not found", StringComparison.OrdinalIgnoreCase)))
                    return null;
                return output;
            }
            catch (TimeoutException) { return null; }
        }

        async Task<string?> Property(string key)
        {
            var value = await Read("getprop", key);
            return value is null || value.Any(char.IsControl) ||
                new[] { "unknown", "null", "none", "n/a", "0123456789ABCDEF" }.Contains(value, StringComparer.OrdinalIgnoreCase)
                ? null : value;
        }

        async Task<ProductIdentity> Identify() => new(
            await Property("ro.product.manufacturer") ?? await Property("ro.product.vendor.manufacturer"),
            await Property("ro.product.model") ?? await Property("ro.product.vendor.model"),
            await Property("ro.build.fingerprint"),
            await Property("ro.serialno") ?? await Property("ro.boot.serialno"),
            await Property("ro.product.device"), await Property("ro.product.name"),
            await Property("ro.boot.hardware.revision"));

        var product = await Identify();
        var bootId = ParseBootId(await Read("cat", "/proc/sys/kernel/random/boot_id"));
        var sdk = ParseNumber(await Read("getprop", "ro.build.version.sdk"), 1);
        var androidVersion = await Property("ro.build.version.release");
        var buildDisplay = await Property("ro.build.display.id");
        var supportedAbis = ParseAbis(await Property("ro.product.cpu.abilist"));
        if (supportedAbis.Count == 0)
            supportedAbis = ParseAbis($"{await Property("ro.product.cpu.abi")},{await Property("ro.product.cpu.abi2")}");
        var board = await Property("ro.product.board");
        var result = new List<AndroidCapability>();
        var routes = new List<AndroidReadRoute>();
        void Add(string name, bool observed, bool advertised = false) =>
            result.Add(new(name, observed ? CapabilityEvidence.ObservedRead :
                advertised ? CapabilityEvidence.AdvertisedOnly : CapabilityEvidence.Unknown));

        async Task<string?> Probe(string feature, Func<string, bool> accepts, params string[][] methods)
        {
            foreach (var args in methods)
            {
                var output = await Read(args);
                if (output is not null && accepts(output))
                {
                    routes.Add(new(feature, string.Join(" ", args)));
                    Add(feature, true);
                    return output;
                }
            }
            Add(feature, false);
            return null;
        }

        var rawUser = await Probe("current-user", value => ParseCurrentUser(value) is not null,
            ["am", "get-current-user"], ["cmd", "activity", "get-current-user"],
            ["dumpsys", "activity", "users"], ["dumpsys", "activity", "processes"]);
        var user = ParseCurrentUser(rawUser);
        async Task<string?> ReadAndroidId(int? currentUser)
        {
            if (currentUser is not int id) return null;
            var value = await Read("settings", "--user", id.ToString(CultureInfo.InvariantCulture), "get", "secure", "android_id");
            return value is not null && Regex.IsMatch(value, @"\A[0-9a-f]{16}\z", RegexOptions.IgnoreCase) &&
                value != "0000000000000000" ? value : null;
        }
        var androidId = await ReadAndroidId(user);
        var features = await Probe("package-features", value => AdbClient.Lines(value).Any(x => x.StartsWith("feature:")),
            ["pm", "list", "features"], ["cmd", "package", "list", "features"]);
        Add("android-tv", features is not null && AdbClient.Lines(features).Any(x =>
            x is "feature:android.software.leanback" or "feature:android.software.leanback_only" or "feature:android.hardware.type.television"));
        string? home = null;
        var method = HomeResolverMethod.Unknown;
        if (user is int userId)
        {
            var userText = userId.ToString(CultureInfo.InvariantCulture);
            await Probe("package-inventory", value => AdbClient.Lines(value).All(x =>
                Regex.IsMatch(x, @"\Apackage:[A-Za-z0-9_]+(?:\.[A-Za-z0-9_]+)*\z")),
                ["pm", "list", "packages", "--user", userText],
                ["cmd", "package", "list", "packages", "--user", userText]);
            var args = new[] { "resolve-activity", "--brief", "--user", userText,
                "-a", "android.intent.action.MAIN", "-c", "android.intent.category.HOME" };
            home = ParseResolvedHome(await Read(["cmd", "package", .. args]));
            if (home is not null) method = HomeResolverMethod.CmdPackage;
            else
            {
                home = ParseResolvedHome(await Read(["pm", .. args]));
                if (home is not null) method = HomeResolverMethod.Pm;
            }
        }
        else Add("package-inventory", false);
        Add("home-resolver", home is not null);

        var cmdHelp = await Read("cmd", "package", "help");
        var pmHelp = await Read("pm", "help");
        Add("package-disable-syntax", false, Advertises(cmdHelp, "disable-user") || Advertises(pmHelp, "disable-user"));
        Add("package-default-state-syntax", false, Advertises(cmdHelp, "default-state") || Advertises(pmHelp, "default-state"));
        Add("home-selection-syntax", false, Advertises(cmdHelp, "set-home-activity") || Advertises(pmHelp, "set-home-activity"));
        var roleHelp = await Read("cmd", "role", "help");
        var roles = user is not null ? await Read("dumpsys", "role") : null;
        Add("home-role-read", roles is not null && user is int roleUser &&
            ParseHomeRole(roles, roleUser) is not null);
        Add("home-role-selection-syntax", false, Advertises(roleHelp, "add-role-holder"));

        var privateDns = await Read("settings", "get", "global", "private_dns_mode");
        Add("private-dns-mode-read", privateDns is "off" or "opportunistic" or "hostname");
        await Probe("network-interfaces", HasInterfaceRows, ["ip", "-brief", "address"], ["ip", "address"], ["netcfg"]);
        await Probe("network-ipv4-routes", HasRouteRows, ["ip", "-4", "route", "show"], ["ip", "route"]);
        await Probe("network-ipv6-routes", HasRouteRows, ["ip", "-6", "route", "show"]);
        await Probe("memory", value => Regex.IsMatch(value, @"(?m)^MemTotal:\s+[1-9]\d*\s+kB\b"),
            ["cat", "/proc/meminfo"]);
        await Probe("storage", value => HasKiBStorage(value) || HasToolboxStorage(value) ||
            ParseAvailableStorage(value) is not null,
            ["df", "-k", "/data"], ["df", "-P", "-k", "/data"],
            ["stat", "-f", "-c", "%a:%S", "/data"], ["df", "/data"]);
        await Probe("cpu", value => PerformanceSampler.ParseCpu(value) is not null, ["cat", "/proc/stat"]);
        await Probe("processes", HasProcessRows, ["ps", "-A"], ["ps"]);
        await Probe("thermal", value => value.Contains("Temperature{", StringComparison.Ordinal),
            ["dumpsys", "thermalservice"], ["dumpsys", "hardware_properties"]);
        await Probe("system-log", value => Regex.IsMatch(value, @"(?m)^\s*(?:--------- beginning of \w+|\d\d-\d\d \d\d:\d\d:\d\d)"),
            ["logcat", "-d", "-t", "1"]);

        // A missing value does not prove a feature is unsupported. Incomplete
        // identity may be displayed as research, never reused for mutations.
        var finalProduct = await Identify();
        var finalBootId = ParseBootId(await Read("cat", "/proc/sys/kernel/random/boot_id"));
        var userRoute = routes.FirstOrDefault(x => x.Feature == "current-user");
        var finalUser = userRoute is null ? null : ParseCurrentUser(await Read(userRoute.Method.Split(' ')));
        var finalAndroidId = await ReadAndroidId(finalUser);
        var (_, finalTransportId) = await adb.PinAsync(selected.Id, token);
        if (transportId != finalTransportId || product != finalProduct ||
            bootId != finalBootId || user != finalUser || androidId != finalAndroidId)
            throw new InvalidOperationException("Устройство или пользователь изменились во время проверки. Повторите диагностику.");
        bool instanceMarkerObserved = product.Serial is not null || androidId is not null || bootId is not null;
        bool identityObserved = product is { Manufacturer: not null, Model: not null, Fingerprint: not null } &&
            user is not null && instanceMarkerObserved;
        return new(product.Manufacturer, product.Model, product.Fingerprint, sdk, user, identityObserved, method, home, result.AsReadOnly())
        {
            AndroidVersion = androidVersion, BuildDisplay = buildDisplay, ProductDevice = product.Device,
            ProductName = product.Name, HardwareRevision = product.Revision, InstanceMarkerObserved = instanceMarkerObserved,
            SupportedAbis = supportedAbis, Board = board, Routes = routes.AsReadOnly(), TransportId = transportId, SelectedId = selected.Id
        };
    }

    internal static IReadOnlyList<string> ParseAbis(string? value) => (value ?? "")
        .Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
        .Where(x => x is "armeabi" or "armeabi-v7a" or "arm64-v8a" or "x86" or "x86_64" or "mips" or "mips64" or "riscv64")
        .Distinct(StringComparer.Ordinal).ToList().AsReadOnly();

    private static Guid? ParseBootId(string? value) =>
        Guid.TryParseExact(value, "D", out var id) && id != Guid.Empty ? id : null;

    internal static int? ParseCurrentUser(string? output)
    {
        if (ParseNumber(output, 0) is int direct) return direct;
        if (output is null) return null;
        var matches = Regex.Matches(output, @"(?m)^[ \t]*(?:mCurrentUser(?:Id)?=|Current user:\s*)(\d+)[ \t]*\r?$");
        if (matches.Count == 1) return ParseNumber(matches[0].Groups[1].Value, 0);
        if (matches.Count > 1 || !AdbClient.Lines(output).Contains("ACTIVITY MANAGER RUNNING PROCESSES (dumpsys activity processes)"))
            return null;
        var started = Regex.Matches(output, @"(?m)^[ \t]*mStartedUserArray: \[([^\]\r\n]*)\][ \t]*\r?$")
            .Select(x => x.Groups[1].Value).Distinct(StringComparer.Ordinal).ToArray();
        var recent = Regex.Matches(output, @"(?m)^[ \t]*mUserLru: \[([^\]\r\n]*)\][ \t]*\r?$");
        return started is [var current] && recent.Count == 1 && current == recent[0].Groups[1].Value
            ? ParseNumber(current, 0) : null;
    }

    private static bool HasInterfaceRows(string value) => Regex.IsMatch(value,
        @"(?m)^(?:\d+:\s+[\w.@-]+:|[\w.@-]+\s+(?:UP|DOWN|UNKNOWN|DORMANT|LOWERLAYERDOWN)\b)");

    private static bool HasRouteRows(string value) => Regex.IsMatch(value,
        @"(?m)^(?:default|[0-9a-fA-F:.]+(?:/\d+)?)[ \t]+(?:via|dev|from|proto|src)\b");

    internal static bool HasKiBStorage(string output) =>
        Regex.IsMatch(output, @"\AFilesystem[ \t]+(?:1K|1024)-blocks\b", RegexOptions.IgnoreCase) &&
        PerformanceSampler.ParseStorage(output) is not null;

    internal static bool HasToolboxStorage(string output)
    {
        if (Regex.IsMatch(output, @"\A/data:\s+\d+K total,\s+\d+K used,\s+\d+K available \(block size [1-9]\d*\)\z"))
            return true;
        var lines = AdbClient.Lines(output);
        return lines.Length > 1 && Regex.IsMatch(lines[0], @"\AFilesystem\s+Size\s+Used\s+Free\s+Blksize\z") &&
            lines.Skip(1).Count(line =>
                Regex.IsMatch(line, @"\A/data[ \t]+(?:\d+(?:\.\d+)?[KMGT][ \t]+){3}[1-9]\d*\z")) == 1;
    }

    internal static double? ParseAvailableStorage(string output)
    {
        var fields = output.Split(':');
        return fields.Length == 2 &&
            ulong.TryParse(fields[0], NumberStyles.None, CultureInfo.InvariantCulture, out var blocks) &&
            uint.TryParse(fields[1], NumberStyles.None, CultureInfo.InvariantCulture, out var bytes) && bytes > 0
            ? blocks * (double)bytes / (1024 * 1024) : null;
    }

    internal static bool HasProcessRows(string output)
    {
        var lines = AdbClient.Lines(output);
        var header = lines.FirstOrDefault()?.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries) ?? [];
        var pidColumn = Array.IndexOf(header, "PID");
        return pidColumn >= 0 && lines.Skip(1).Any(line =>
        {
            var columns = line.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries);
            return columns.Length >= header.Length && ParseNumber(columns[pidColumn], 1) is not null;
        });
    }

    internal static int? ParseNumber(string? value, int minimum) =>
        int.TryParse(value, NumberStyles.None, CultureInfo.InvariantCulture, out var number) &&
        number >= minimum ? number : null;

    internal static bool Advertises(string? help, string command) => help is not null &&
        AdbClient.Lines(help).Any(line => line == command ||
            line.StartsWith(command + " ", StringComparison.Ordinal) ||
            line.StartsWith(command + "\t", StringComparison.Ordinal));

    internal static string? ParseResolvedHome(string? output)
    {
        if (output is null) return null;
        var components = AdbClient.Lines(output)
            .Select(line => HomeSwitcher.TryNormalize(line, out var component) ? component : null)
            .OfType<string>().Distinct(StringComparer.Ordinal).ToArray();
        return components is [var home] && !home.EndsWith("ResolverActivity", StringComparison.Ordinal)
            ? home : null;
    }
    internal static string? ParseHomeRole(string output, int user)
    {
        var sections = Regex.Split(output, @"(?m)^[ \t]*user_states=\{[ \t]*\r?$").Skip(1)
            .Where(section => Regex.IsMatch(section,
                @"(?m)^[ \t]*user_id=" + user.ToString(CultureInfo.InvariantCulture) + @"[ \t]*\r?$")).ToArray();
        if (sections.Length != 1) return null;
        var role = Regex.Matches(sections[0],
            @"(?m)^[ \t]*name=android\.app\.role\.HOME[ \t]*\r?\n(?<body>(?:(?![ \t]*[{}][ \t]*\r?$)[^\r\n]*\r?\n)*)[ \t]*\}[ \t]*\r?$");
        if (role.Count != 1) return null;
        var body = AdbClient.Lines(role[0].Groups["body"].Value);
        if (body.Count(x => x is "fallback_enabled=true" or "fallback_enabled=false") != 1 ||
            body.Any(x => !x.StartsWith("holders=", StringComparison.Ordinal) &&
                x is not ("fallback_enabled=true" or "fallback_enabled=false")))
            return null;
        var holders = body.Where(x => x.StartsWith("holders=", StringComparison.Ordinal)).ToArray();
        if (holders.Length == 0) return "";
        if (holders.Length != 1) return null;
        var package = holders[0]["holders=".Length..];
        return Regex.IsMatch(package, @"\A[A-Za-z][A-Za-z0-9_]*(?:\.[A-Za-z][A-Za-z0-9_]*)+\z") ? package : null;
    }
}
