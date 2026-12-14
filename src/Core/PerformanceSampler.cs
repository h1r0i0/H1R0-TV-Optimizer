using System.Globalization;
using System.Text.RegularExpressions;

namespace H1R0.TV;

public sealed record PerformanceSnapshot(TvIdentity Identity, DateTimeOffset CapturedAt,
    double? MemoryMiB, double? StorageMiB, double? CpuPercent);

public sealed record PerformanceDelta(string Name, string Before, string After, string Change);

public sealed class PerformanceSampler(AdbClient adb)
{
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
