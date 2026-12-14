using System.Globalization;
using System.Text.RegularExpressions;

namespace H1R0.TV;

public record PackageInfo(string Name, string Kind, string Status);
public record DiagnosticSection(string Name, string? Value)
{
    public string Display => Value ?? "Недоступно";
}
public record Report(IReadOnlyList<DiagnosticSection> Sections, IReadOnlyList<PackageInfo> Packages, DiagnosticEvidence? Evidence = null);
public sealed record DiagnosticEvidence(bool? AnrObserved, bool? WatchdogObserved, bool? KernelPanicReported,
    bool? AvailableMemoryUnder256MiB, bool? FreeStorageUnder512MiB);

public interface IDeviceDiagnostics
{
    Task<Report> CollectAsync(Device device, CancellationToken token);
}

public sealed class AndroidDiagnostics(AdbClient adb) : IDeviceDiagnostics
{
    private static readonly (string Key, string Label)[] Properties =
    [
        ("ro.product.manufacturer", "Производитель"), ("ro.product.model", "Модель"),
        ("ro.build.version.release", "Android"), ("ro.build.display.id", "Прошивка"),
        ("ro.build.fingerprint", "Build fingerprint"), ("ro.build.version.security_patch", "Обновление безопасности"),
        ("ro.soc.model", "Процессор"), ("ro.product.cpu.abilist", "Архитектура")
    ];

    public async Task<Report> CollectAsync(Device device, CancellationToken token)
    {
        if (!device.Ready || !await adb.IsReadyAsync(device.Id, token))
            throw new InvalidOperationException("Устройство недоступно. Проверьте подключение и разрешение отладки.");
        var sections = new List<DiagnosticSection>();
        async Task<string?> Read(params string[] args)
        {
            AdbResult response;
            try { response = await adb.ReadAsync(device.Id, token, args); }
            catch (TimeoutException)
            {
                if (!await adb.IsReadyAsync(device.Id, token))
                    throw new InvalidOperationException("Связь потеряна. Повторите подключение и диагностику.");
                return null;
            }
            if (!response.Success && !await adb.IsReadyAsync(device.Id, token))
                throw new InvalidOperationException("Связь потеряна. Повторите подключение и диагностику.");
            var value = response.Output.Trim();
            return response.Success && value.Length > 0 &&
                !value.StartsWith("Permission Denial", StringComparison.OrdinalIgnoreCase) &&
                !value.StartsWith("Error:", StringComparison.OrdinalIgnoreCase) ? value : null;
        }
        foreach (var (key, label) in Properties)
            sections.Add(new(label, await Read("getprop", key)));

        var memory = await Read("cat", "/proc/meminfo");
        sections.Add(new("ОЗУ всего", Memory(memory, "MemTotal")));
        sections.Add(new("ОЗУ доступно", Memory(memory, "MemAvailable")));
        var storage = await Read("df", "-k", "/data");
        sections.Add(new("Свободно на /data", PerformanceSampler.ParseStorage(storage) is { } free ? $"{free:N0} МиБ" : null));
        sections.Add(new("Накопитель /data", storage));
        var top = await Read("top", "-b", "-n", "1");
        sections.Add(new("Нагрузка CPU и процессы", top));
        sections.Add(new("Сетевые интерфейсы", await Read("ip", "-brief", "address") ?? await Read("ip", "address")));
        var thermal = await Read("dumpsys", "thermalservice");
        sections.Add(new("Температурные датчики", thermal is null ? null :
            NonEmpty(string.Join(Environment.NewLine, AdbClient.Lines(thermal).Where(x => x.Contains("Temperature{"))))));
        var user = await Read("am", "get-current-user");
        bool validUser = uint.TryParse(user, NumberStyles.None, CultureInfo.InvariantCulture, out _);
        sections.Add(new("Активный пользователь Android", validUser ? user : null));
        var home = validUser ? await Read("cmd", "package", "resolve-activity", "--brief", "--user", user!,
            "-a", "android.intent.action.MAIN", "-c", "android.intent.category.HOME") : null;
        sections.Add(new("Главный экран", home is null ? null : AdbClient.Lines(home).LastOrDefault(x =>
            Regex.IsMatch(x, @"\A[A-Za-z0-9_.]+/[A-Za-z0-9_.$]+\z") &&
            !x.EndsWith("ResolverActivity", StringComparison.Ordinal))));
        var errors = await Read("logcat", "-d", "-t", "100", "*:E");
        var bootReason = await Read("getprop", "sys.boot.reason");
        sections.Add(new("Причина загрузки по данным Android", bootReason));
        sections.Add(new("Признаки зависаний и перезагрузок", ExplainFailures(errors, bootReason)));
        sections.Add(new("Системные ошибки · последние 100 записей буфера",
            errors is null ? null : NonEmpty(string.Join(Environment.NewLine,
                AdbClient.Lines(errors).Where(x => !x.StartsWith("--------- beginning of")))) ?? "Ошибок в выборке нет"));

        IReadOnlyList<PackageInfo> packages = [];
        if (validUser)
        {
            var installed = await Read("pm", "list", "packages", "--user", user!);
            var system = await Read("pm", "list", "packages", "-s", "--user", user!);
            var disabled = await Read("pm", "list", "packages", "-d", "--user", user!);
            var enabled = await Read("pm", "list", "packages", "-e", "--user", user!);
            sections.Add(new("Список пакетов", installed is null ? null : $"{ParsePackages(installed).Count}"));
            packages = Classify(installed, system, disabled, enabled);
        }
        else sections.Add(new("Список пакетов", null));
        if (!await adb.IsReadyAsync(device.Id, token))
            throw new InvalidOperationException("Связь потеряна. Повторите подключение и диагностику.");
        var (anr, watchdog) = FailureSignals(errors);
        var boot = bootReason?.Split(',', 2)[0].ToLowerInvariant();
        return new(sections, packages, new(
            errors is null ? null : anr > 0,
            boot == "watchdog" || watchdog ? true : errors is null && boot is null ? null : false,
            boot is null ? null : boot == "kernel_panic",
            PerformanceSampler.ParseMemory(memory) is { } available ? available < 256 : null,
            PerformanceSampler.ParseStorage(storage) is { } disk ? disk < 512 : null));
    }

    private static string? Memory(string? output, string key)
    {
        if (output is null) return null;
        var match = Regex.Match(output, $@"(?m)^{key}:[ \t]+([0-9]+)[ \t]+kB");
        return match.Success && long.TryParse(match.Groups[1].Value, out var kib) ? $"{kib / 1024d:N0} МиБ" : null;
    }

    private static string? NonEmpty(string value) => string.IsNullOrWhiteSpace(value) ? null : value;

    internal static string? ExplainFailures(string? log, string? bootReason)
    {
        var signals = new List<string>();
        switch (bootReason?.Split(',', 2)[0].ToLowerInvariant())
        {
            case "watchdog":
                signals.Add("Android указал срабатывание watchdog при загрузке.");
                break;
            case "kernel_panic":
                signals.Add("Android указал аварийную остановку ядра при загрузке.");
                break;
        }
        var (anr, watchdog) = FailureSignals(log);
        if (anr > 0) signals.Add($"ActivityManager сообщил об отсутствии ответа приложений. Строк в выборке: {anr}.");
        if (watchdog)
            signals.Add("В журнале есть сообщение watchdog об остановке системного процесса.");
        if (signals.Count > 0)
            return string.Join(Environment.NewLine, signals) + "\nПервопричину нужно уточнить по журналу и обстоятельствам сбоя.";
        return log is null ? null : "В доступной выборке нет распознанных признаков ANR или watchdog.";
    }

    private static (int Anr, bool Watchdog) FailureSignals(string? log)
    {
        var lines = AdbClient.Lines(log ?? "");
        return (lines.Count(line => line.Contains("ActivityManager:", StringComparison.Ordinal) &&
            line.Contains("ANR in ", StringComparison.Ordinal)),
            lines.Any(line => line.Contains("WATCHDOG KILLING SYSTEM PROCESS", StringComparison.Ordinal)));
    }

    private static HashSet<string> ParsePackages(string? raw) => raw is null ? [] :
        AdbClient.Lines(raw).Where(line => Regex.IsMatch(line, @"\Apackage:[A-Za-z0-9_]+(?:\.[A-Za-z0-9_]+)*\z"))
            .Select(line => line[8..]).ToHashSet(StringComparer.Ordinal);

    private static PackageInfo[] Classify(string? installed, string? system, string? disabled, string? enabled)
    {
        var systemSet = ParsePackages(system);
        var disabledSet = ParsePackages(disabled);
        var enabledSet = ParsePackages(enabled);
        return ParsePackages(installed).Order(StringComparer.Ordinal)
            .Select(name => new PackageInfo(name,
                systemSet.Contains(name) ? "Системный" : system is not null ? "Пользовательский" : "Недоступно",
                (disabledSet.Contains(name), enabledSet.Contains(name)) switch
                {
                    (true, false) => "Отключён", (false, true) => "Включён", _ => "Недоступно"
                })).ToArray();
    }
}
