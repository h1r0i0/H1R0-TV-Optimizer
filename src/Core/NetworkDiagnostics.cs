using System.Text.RegularExpressions;

namespace H1R0.TV;

public sealed partial class NetworkDiagnostics(AdbClient adb)
{
    public async Task<NetworkStability> MeasureStabilityAsync(Device target, CancellationToken token)
    {
        await RequireReadyAsync(target, token);
        var (pinned, id) = await adb.PinAsync(target.Id, token);
        if (target.TransportId is not null && target.TransportId != id)
            throw new InvalidOperationException("ТВ переподключён. Повторите выбор.");
        var probe = new NetworkDiagnostics(pinned);
        var observations = new List<(bool? Validated, bool? Vpn)>();
        for (int i = 0; i < 5; i++)
        {
            if (i > 0) await Task.Delay(TimeSpan.FromSeconds(2), token);
            observations.Add(ParseSample(await probe.ReadAsync(target.Id, token, "dumpsys", "connectivity")));
        }
        var (_, finalId) = await adb.PinAsync(target.Id, token);
        if (id != finalId) throw new InvalidOperationException("Подключение изменилось во время сетевых замеров.");
        return new(observations.Count(x => x.Validated == true), observations.Count(x => x.Validated == false),
            observations.Count(x => x.Validated is null), observations.Count(x => x.Vpn == true),
            observations.Count(x => x.Vpn is null));
    }

    internal static (bool? Validated, bool? Vpn) ParseSample(string? output)
    {
        var (agent, hasDefault) = FindDefaultNetwork(output);
        if (hasDefault == false) return (false, null);
        var transports = Regex.Match(agent ?? "", @"\bTransports:\s*([A-Z_]+(?:\|[A-Z_]+)*)(?=\s|\])");
        return (IsValidated(agent), transports.Success
            ? transports.Groups[1].Value.Split('|').Contains("VPN", StringComparer.Ordinal) : null);
    }

    public async Task<IReadOnlyList<DiagnosticSection>> CollectAsync(Device target, CancellationToken token)
    {
        await RequireReadyAsync(target, token);
        var addresses = await ReadAsync(target.Id, token, "ip", "-brief", "address") ??
            await ReadAsync(target.Id, token, "ip", "address");
        var ipv4 = await ReadAsync(target.Id, token, "ip", "-4", "route", "show", "table", "all");
        var ipv6 = await ReadAsync(target.Id, token, "ip", "-6", "route", "show", "table", "all");
        var connectivity = await ReadAsync(target.Id, token, "dumpsys", "connectivity");
        var mode = await ReadAsync(target.Id, token, "settings", "get", "global", "private_dns_mode");
        var provider = mode == "hostname"
            ? await ReadAsync(target.Id, token, "settings", "get", "global", "private_dns_specifier")
            : null;
        await RequireReadyAsync(target, token);

        return [
            new("Сетевые интерфейсы ТВ", addresses),
            new("Маршруты IPv4 по умолчанию", DefaultRoutes(ipv4)),
            new("Маршруты IPv6 по умолчанию", DefaultRoutes(ipv6)),
            new("Проверка интернета системой Android", DefaultNetworkValidation(connectivity)),
            new("Настройка частного DNS", mode switch
            {
                "off" => "Выключен",
                "opportunistic" => "Автоматически",
                "hostname" => "Указан провайдер DNS-over-TLS",
                "null" => "Используется значение по умолчанию прошивки",
                _ => null
            }),
            new("Имя провайдера частного DNS", provider is not null && ValidHostname().IsMatch(provider) ? provider : null)
        ];
    }

    private async Task RequireReadyAsync(Device target, CancellationToken token)
    {
        if (!target.Ready || !await adb.IsReadyAsync(target.Id, token))
            throw new InvalidOperationException("ADB недоступен. Проверьте подключение выбранного ТВ.");
    }

    private async Task<string?> ReadAsync(string id, CancellationToken token, params string[] args)
    {
        try
        {
            var response = await adb.ReadAsync(id, token, args);
            return response.Success && !AdbClient.Lines(response.Output).Any(line => line.StartsWith("Error", StringComparison.OrdinalIgnoreCase) ||
                line.Contains("Permission Denial", StringComparison.OrdinalIgnoreCase) || line.Contains("SecurityException", StringComparison.Ordinal))
                ? response.Output.Trim() : null;
        }
        catch (TimeoutException) { return null; }
    }

    private static string? DefaultRoutes(string? output)
    {
        if (output is null) return null;
        var routes = AdbClient.Lines(output).Where(line => line.StartsWith("default ", StringComparison.Ordinal))
            .Distinct(StringComparer.Ordinal).ToArray();
        return routes.Length == 0 ? "Маршруты в ответе отсутствуют" : string.Join(Environment.NewLine, routes);
    }

    private static string? DefaultNetworkValidation(string? output)
    {
        var (agent, hasDefault) = FindDefaultNetwork(output);
        if (hasDefault == false) return "Нет активной сети по умолчанию";
        return IsValidated(agent) switch
        {
            true => "Android подтвердил доступ в интернет на сети по умолчанию",
            false => "Android не подтвердил доступ в интернет на сети по умолчанию",
            _ => null
        };
    }

    internal static bool HasVerifiedPrivateDns(string? output, string host)
    {
        var (agent, _) = FindDefaultNetwork(output);
        return IsValidated(agent) == true &&
            agent!.Contains("UsePrivateDns: true", StringComparison.Ordinal) &&
            Regex.IsMatch(agent!, $@"\bPrivateDnsServerName:\s*{Regex.Escape(host)}(?=\s|[\]}}])",
                RegexOptions.IgnoreCase | RegexOptions.CultureInvariant) &&
            Regex.IsMatch(agent!, @"\bValidatedPrivateDnsAddresses:\s*\[\s*[^\]\s]");
    }

    private static bool? IsValidated(string? agent)
    {
        if (agent is null) return null;
        var capabilities = NativeCapabilities().Match(agent);
        return capabilities.Success
            ? capabilities.Groups[1].Value.Split('&', StringSplitOptions.TrimEntries).Contains("VALIDATED", StringComparer.Ordinal)
            : null;
    }

    private static (string? Agent, bool? HasDefault) FindDefaultNetwork(string? output)
    {
        var lines = AdbClient.Lines(output ?? "");
        var defaults = lines.Where(line => line.StartsWith("Active default network: ", StringComparison.Ordinal)).ToArray();
        if (defaults.Length != 1) return (null, null);
        var id = defaults[0]["Active default network: ".Length..];
        if (id == "none") return (null, false);
        if (!uint.TryParse(id, out _)) return (null, null);
        var agents = lines.Where(line => line.StartsWith("NetworkAgentInfo{", StringComparison.Ordinal) &&
            line.Contains($"network{{{id}}}", StringComparison.Ordinal)).ToArray();
        return (agents.Length == 1 ? agents[0] : null, true);
    }

    internal static bool HasValidatedInternet(string? output) => IsValidated(FindDefaultNetwork(output).Agent) == true;
    internal static bool IsValidHostname(string value) => ValidHostname().IsMatch(value);

    [GeneratedRegex(@"\bCapabilities:\s*([A-Z0-9_&]+)(?:\s|\])")]
    private static partial Regex NativeCapabilities();

    [GeneratedRegex(@"\A(?=.{1,253}\z)(?:[A-Za-z0-9](?:[A-Za-z0-9-]{0,61}[A-Za-z0-9])?\.)+[A-Za-z0-9](?:[A-Za-z0-9-]{0,61}[A-Za-z0-9])?\z")]
    private static partial Regex ValidHostname();
}

public sealed record NetworkStability(int Validated, int Unvalidated, int Unknown, int DefaultVpn, int DefaultVpnUnknown);
