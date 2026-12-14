using System.Text.RegularExpressions;

namespace H1R0.TV;

public sealed partial class NetworkDiagnostics(AdbClient adb)
{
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
        var lines = AdbClient.Lines(output ?? "");
        var defaults = lines.Where(line => line.StartsWith("Active default network: ", StringComparison.Ordinal)).ToArray();
        if (defaults.Length != 1) return null;
        var id = defaults[0]["Active default network: ".Length..];
        if (id == "none") return "Нет активной сети по умолчанию";
        if (!uint.TryParse(id, out _)) return null;
        var agents = lines.Where(line => line.StartsWith("NetworkAgentInfo{", StringComparison.Ordinal) &&
            line.Contains($"network{{{id}}}", StringComparison.Ordinal)).ToArray();
        if (agents.Length != 1) return null;
        var capabilities = NativeCapabilities().Match(agents[0]);
        if (!capabilities.Success) return null;
        return capabilities.Groups[1].Value.Split('&', StringSplitOptions.TrimEntries).Contains("VALIDATED", StringComparer.Ordinal)
            ? "Android подтвердил доступ в интернет на сети по умолчанию"
            : "Android не подтвердил доступ в интернет на сети по умолчанию";
    }

    [GeneratedRegex(@"\bCapabilities:\s*([A-Z0-9_&]+)(?:\s|\])")]
    private static partial Regex NativeCapabilities();

    [GeneratedRegex(@"\A(?=.{1,253}\z)(?:[A-Za-z0-9](?:[A-Za-z0-9-]{0,61}[A-Za-z0-9])?\.)+[A-Za-z0-9](?:[A-Za-z0-9-]{0,61}[A-Za-z0-9])?\z")]
    private static partial Regex ValidHostname();
}
