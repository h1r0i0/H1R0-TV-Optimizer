using System.Globalization;
using System.Text.RegularExpressions;

namespace H1R0.TV;

// Evidence describes a read-only probe, NOT authority to change a TV.
// Advertised syntax must never be treated as a successful write test.
public enum CapabilityEvidence { Unknown, AdvertisedOnly, ObservedRead }
public enum HomeResolverMethod { Unknown, CmdPackage, Pm }
public sealed record AndroidCapability(string Name, CapabilityEvidence Evidence);
public sealed record AndroidCapabilitySnapshot(string? Manufacturer, string? Model, string? Fingerprint,
    int? Sdk, int? UserId, bool IdentityObserved, HomeResolverMethod HomeResolver, string? ResolvedHome,
    IReadOnlyList<AndroidCapability> Capabilities)
{
    public CapabilityEvidence EvidenceFor(string name) =>
        Capabilities.FirstOrDefault(x => x.Name == name)?.Evidence ?? CapabilityEvidence.Unknown;
}

// No mutation commands, automatic authorization, persistent cache or serial
// fallback. Re-run after reconnect/update before consuming the information.
public sealed class AndroidCapabilities(AdbClient adb)
{
    public async Task<AndroidCapabilitySnapshot> CollectAsync(Device selected, CancellationToken token)
    {
        if (!selected.Ready) throw new InvalidOperationException("Сначала авторизуйте ADB на выбранном устройстве.");
        var (pinned, _) = await adb.PinAsync(selected.Id, token);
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
                        line.Contains("SecurityException", StringComparison.Ordinal)))
                    return null;
                return output;
            }
            catch (TimeoutException) { return null; }
        }

        var manufacturer = await Read("getprop", "ro.product.manufacturer");
        var model = await Read("getprop", "ro.product.model");
        var fingerprint = await Read("getprop", "ro.build.fingerprint");
        var sdk = ParseNumber(await Read("getprop", "ro.build.version.sdk"), 1);
        var user = ParseNumber(await Read("am", "get-current-user"), 0);
        var features = await Read("pm", "list", "features");
        var result = new List<AndroidCapability>();
        void Add(string name, bool observed, bool advertised = false) =>
            result.Add(new(name, observed ? CapabilityEvidence.ObservedRead :
                advertised ? CapabilityEvidence.AdvertisedOnly : CapabilityEvidence.Unknown));

        Add("android-tv", features is not null && AdbClient.Lines(features).Any(x =>
            x is "feature:android.software.leanback" or "feature:android.hardware.type.television"));
        string? home = null;
        var method = HomeResolverMethod.Unknown;
        if (user is int userId)
        {
            var userText = userId.ToString(CultureInfo.InvariantCulture);
            var inventory = await Read("pm", "list", "packages", "--user", userText);
            Add("package-inventory", inventory is not null && AdbClient.Lines(inventory).Any(x =>
                Regex.IsMatch(x, @"\Apackage:[A-Za-z0-9_]+(?:\.[A-Za-z0-9_]+)*\z")));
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
            HomeSwitcher.ParseHomeRole(roles, roleUser) is not null);
        Add("home-role-selection-syntax", false, Advertises(roleHelp, "add-role-holder"));

        var privateDns = await Read("settings", "get", "global", "private_dns_mode");
        Add("private-dns-mode-read", privateDns is "off" or "opportunistic" or "hostname");

        // A missing value does not prove a feature is unsupported. Incomplete
        // identity may be displayed as research, never reused for mutations.
        var finalFingerprint = await Read("getprop", "ro.build.fingerprint");
        var finalUser = ParseNumber(await Read("am", "get-current-user"), 0);
        if (!await pinned.IsReadyAsync(selected.Id, token) ||
            fingerprint != finalFingerprint || user != finalUser)
            throw new InvalidOperationException("Устройство или пользователь изменились во время проверки. Повторите диагностику.");
        bool identityObserved = manufacturer is not null && model is not null && fingerprint is not null && user is not null;
        return new(manufacturer, model, fingerprint, sdk, user, identityObserved, method, home, result.AsReadOnly());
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
}
