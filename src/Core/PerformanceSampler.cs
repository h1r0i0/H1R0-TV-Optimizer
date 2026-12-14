using System.Globalization;
using System.Text.RegularExpressions;

namespace H1R0.TV;

public sealed record PerformanceSnapshot(TvIdentity Identity, DateTimeOffset CapturedAt,
    double? MemoryMiB, double? StorageMiB, double? CpuPercent);

public sealed record PerformanceDelta(string Name, string Before, string After, string Change);
public sealed record AppLaunchSample(string State, string Metric, double Milliseconds);
public sealed record AppLaunchSnapshot(TvIdentity Identity, string Component, string Version,
    string State, string Metric, IReadOnlyList<double> Samples)
{
    public double Milliseconds => PerformanceSampler.Median(Samples)!.Value;
}

public sealed class PerformanceSampler(AdbClient adb)
{
    public async Task<AppLaunchSnapshot> CaptureAppLaunchAsync(string id, string package, CancellationToken token)
    {
        PackageProtection.ValidateName(package);
        var device = new AndroidPackageDevice(adb);
        var identity = await device.IdentifyAsync(id, token);
        string user = identity.UserId.ToString(CultureInfo.InvariantCulture);
        const string main = "android.intent.action.MAIN";
        const string tv = "android.intent.category.LEANBACK_LAUNCHER";
        var output = await Read(id, token, "cmd", "package", "resolve-activity", "--brief", "--user", user, "-a", main, "-c", tv, "-p", package);
        var component = AdbClient.Lines(output ?? "").LastOrDefault();
        if (component is null || !HomeSwitcher.TryNormalize(component, out var target) ||
            !target.StartsWith(package + "/", StringComparison.Ordinal))
            throw new InvalidOperationException("Android не подтвердил точку входа выбранного ТВ-приложения.");
        if (HomeSwitcher.LauncherPackage == package)
            throw new InvalidOperationException("Выберите отдельное ТВ-приложение для измерения.");
        var version = await VersionAsync(id, package, token);
        var samples = new List<AppLaunchSample>();
        await StartAsync(target, measured: false);
        for (int attempt = 0; attempt < 3; attempt++)
        {
            if (await device.IdentifyAsync(id, token) != identity)
                throw new InvalidOperationException("Устройство или пользователь изменились во время замера.");
            var settings = await Read(id, token, "am", "start", "-W", "--user", user, "-a", "android.settings.SETTINGS");
            var settingsLines = AdbClient.Lines(settings ?? "");
            var settingsActivity = settingsLines.SingleOrDefault(line => line.StartsWith("Activity: ", StringComparison.Ordinal));
            if (!settingsLines.Contains("Status: ok") || settingsActivity is null ||
                !HomeSwitcher.TryNormalize(settingsActivity["Activity: ".Length..], out var foreground) || foreground == target ||
                !HomeSwitcher.ForegroundMatches(await Read(id, token, "dumpsys", "activity", "activities") ?? "", identity.UserId, foreground))
                throw new InvalidOperationException("Перед повтором не удалось вывести измеряемое приложение из активного окна.");
            await Task.Delay(TimeSpan.FromSeconds(1), token);
            await StartAsync(target, measured: true);
        }
        var first = samples[0];
        if (samples.Any(sample => sample.State != first.State || sample.Metric != first.Metric) ||
            await device.IdentifyAsync(id, token) != identity || await VersionAsync(id, package, token) != version)
            throw new InvalidOperationException("Условия запуска различаются. Сравнимый замер не получен.");
        return new(identity, target, version, first.State, first.Metric, samples.Select(sample => sample.Milliseconds).ToArray());

        async Task StartAsync(string activity, bool measured)
        {
            var response = await Read(id, token, "am", "start", "-W", "--user", user, "-a", main, "-c", tv, "-n", activity);
            if (!AdbClient.Lines(response ?? "").Contains("Status: ok"))
                throw new InvalidOperationException("Android не подтвердил запуск приложения.");
            if (measured) samples.Add(ParseAppLaunch(response, activity) ??
                throw new InvalidOperationException("Android не вернул подтверждённое время запуска выбранной активности."));
        }
    }

    private async Task<string> VersionAsync(string id, string package, CancellationToken token)
    {
        var dump = await Read(id, token, "dumpsys", "package", package);
        var versions = Regex.Matches(dump ?? "", @"(?m)^\s*versionCode=(\d+)\b");
        return versions.Count != 1 ? throw new InvalidOperationException("Не удалось однозначно определить версию приложения.") :
            versions[0].Groups[1].Value;
    }

    public static AppLaunchSample? ParseAppLaunch(string? output, string target)
    {
        var lines = AdbClient.Lines(output ?? "");
        var activity = Field("Activity: ");
        var state = Field("LaunchState: ");
        if (!lines.Contains("Status: ok") || activity is null || !HomeSwitcher.TryNormalize(activity, out var actual) ||
            actual != target || state is not ("COLD" or "WARM" or "HOT")) return null;
        if (Milliseconds("TotalTime: ") is { } display) return new(state, "TotalTime", display);
        return Milliseconds("WaitTime: ") is { } waited ? new(state, "WaitTime", waited) : null;

        string? Field(string prefix)
        {
            var matches = lines.Where(line => line.StartsWith(prefix, StringComparison.Ordinal)).Take(2).ToArray();
            return matches.Length == 1 ? matches[0][prefix.Length..] : null;
        }

        int? Milliseconds(string prefix) => int.TryParse(Field(prefix), NumberStyles.None, CultureInfo.InvariantCulture, out var time) &&
            time is > 0 and <= 60_000 ? time : null;
    }

    public static bool Comparable(AppLaunchSnapshot before, AppLaunchSnapshot after) =>
        before.Identity == after.Identity && before.Component == after.Component && before.Version == after.Version &&
        before.State == after.State && before.Metric == after.Metric;

    public async Task<PerformanceSnapshot> CaptureAsync(string id, CancellationToken token)
    {
        var device = new AndroidPackageDevice(adb);
        var identity = await device.IdentifyAsync(id, token);
        var memory = new List<double>();
        var storage = new List<double>();
        var cpu = new List<double>();
        for (int i = 0; i < 3; i++)
        {
            var first = ParseCpu(await Read(id, token, "cat", "/proc/stat"));
            var available = ParseMemory(await Read(id, token, "cat", "/proc/meminfo"));
            var disk = ParseStorage(await Read(id, token, "df", "-k", "/data"));
            await Task.Delay(TimeSpan.FromSeconds(1), token);
            var second = ParseCpu(await Read(id, token, "cat", "/proc/stat"));
            if (available is { } m) memory.Add(m);
            if (disk is { } d) storage.Add(d);
            if (CpuUsage(first, second) is { } c) cpu.Add(c);
        }
        if (await device.IdentifyAsync(id, token) != identity)
            throw new InvalidOperationException("Устройство, прошивка или пользователь изменились во время замера.");
        return new(identity, DateTimeOffset.Now, Median(memory), Median(storage), Median(cpu));
    }

    private async Task<string?> Read(string id, CancellationToken token, params string[] args)
    {
        try
        {
            var result = await adb.ReadAsync(id, token, args);
            if (result.Success) return result.Output;
        }
        catch (TimeoutException) { }
        if (!await adb.IsReadyAsync(id, token))
            throw new InvalidOperationException("Связь с ТВ потеряна во время замера.");
        return null;
    }

    public static double? ParseMemory(string? text)
    {
        var m = Regex.Match(text ?? "", @"(?m)^MemAvailable:[ \t]+([0-9]+)[ \t]+kB[ \t]*\r?$");
        return m.Success && ulong.TryParse(m.Groups[1].Value, NumberStyles.None, CultureInfo.InvariantCulture, out var k)
            ? k / 1024d : null;
    }

    public static double? ParseStorage(string? text)
    {
        var rows = AdbClient.Lines(text ?? "").Select(line =>
            line.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries))
            .Where(fields => fields.Length == 6 && fields[5] == "/data").ToArray();
        if (rows.Length != 1) return null;
        return ulong.TryParse(rows[0][3], NumberStyles.None, CultureInfo.InvariantCulture, out var k)
            ? k / 1024d : null;
    }

    public static ulong[]? ParseCpu(string? text)
    {
        var line = AdbClient.Lines(text ?? "").FirstOrDefault(x => x.StartsWith("cpu ", StringComparison.Ordinal) ||
            x.StartsWith("cpu\t", StringComparison.Ordinal));
        if (line is null) return null;
        var fields = line.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries);
        if (fields.Length < 9) return null;
        var counters = new ulong[8];
        for (int i = 0; i < counters.Length; i++)
            if (!ulong.TryParse(fields[i + 1], NumberStyles.None, CultureInfo.InvariantCulture, out counters[i]))
                return null;
        return counters; // guest and guest_nice are already included in user/nice.
    }

    public static double? CpuUsage(ulong[]? before, ulong[]? after)
    {
        if (before is not { Length: 8 } || after is not { Length: 8 }) return null;
        decimal total = 0, idle = 0;
        for (int i = 0; i < 8; i++)
        {
            if (after[i] < before[i]) return null; // reboot/reset/unstable iowait
            decimal delta = after[i] - before[i];
            total += delta;
            if (i is 3 or 4) idle += delta;
        }
        return total > 0 ? (double)((total - idle) * 100 / total) : null;
    }

    public static double? Median(IReadOnlyCollection<double> values)
    {
        // Do not present an incomplete three-sample measurement as comparable.
        if (values.Count != 3 || values.Any(x => !double.IsFinite(x))) return null;
        return values.Order().ElementAt(1);
    }

    public static IReadOnlyList<PerformanceDelta> Compare(PerformanceSnapshot before, PerformanceSnapshot after)
    {
        if (before.Identity != after.Identity)
            throw new InvalidOperationException("Сравнивать можно только тот же ТВ, прошивку и пользователя.");
        if (after.CapturedAt < before.CapturedAt)
            throw new InvalidOperationException("Повторный замер предшествует исходному.");
        return [
            Row("Доступная ОЗУ", before.MemoryMiB, after.MemoryMiB, "МиБ", "МиБ"),
            Row("Свободно на /data", before.StorageMiB, after.StorageMiB, "МиБ", "МиБ"),
            Row("Загрузка CPU", before.CpuPercent, after.CpuPercent, "%", "п.п.")
        ];
    }

    private static PerformanceDelta Row(string name, double? before, double? after, string unit, string deltaUnit) =>
        new(name, Format(before, unit), Format(after, unit),
            before.HasValue && after.HasValue ? $"{after.Value - before.Value:+0.0;-0.0;0.0} {deltaUnit}" : "Недоступно");

    private static string Format(double? value, string unit) =>
        value.HasValue ? $"{value.Value:0.0} {unit}" : "Недоступно";
}
