using System.Diagnostics;
using System.Globalization;
using System.Net;
using System.Net.Sockets;
using System.Text.RegularExpressions;

namespace H1R0.TV;

public record AdbResult(int ExitCode, string Output, string Error)
{
    public bool Success => ExitCode == 0;
}

public interface IAdbTransport
{
    Task<AdbResult> RunAsync(string[] arguments, CancellationToken token, string? input = null);
}

public sealed class AdbProcess : IAdbTransport
{
    private readonly string executable;

    public AdbProcess(string path)
    {
        var expectedName = OperatingSystem.IsWindows() ? "adb.exe" : "adb";
        if (!Path.IsPathFullyQualified(path) ||
            !string.Equals(Path.GetFileName(path), expectedName, StringComparison.OrdinalIgnoreCase) ||
            !File.Exists(path))
            throw new ArgumentException("Выберите adb.exe из официального комплекта Android Platform Tools.");
        executable = Path.GetFullPath(path);
    }

    public async Task<AdbResult> RunAsync(string[] arguments, CancellationToken token, string? input = null)
    {
        using var deadline = CancellationTokenSource.CreateLinkedTokenSource(token);
        var seconds = arguments switch
        {
            ["-s" or "-t", _, "install" or "install-multiple", ..] => 180,
            ["-s" or "-t", _, "shell", "am", "start", "-W", ..] => 45,
            _ => 15
        };
        deadline.CancelAfter(TimeSpan.FromSeconds(seconds));
        token.ThrowIfCancellationRequested();
        var info = new ProcessStartInfo(executable)
        {
            UseShellExecute = false, CreateNoWindow = true,
            RedirectStandardError = true, RedirectStandardOutput = true, RedirectStandardInput = true
        };
        // Require an explicit connect action for discovered services when this client starts the server.
        info.Environment["ADB_MDNS_AUTO_CONNECT"] = "0";
        foreach (var argument in arguments) info.ArgumentList.Add(argument);
        using var process = Process.Start(info) ?? throw new InvalidOperationException("Не удалось запустить ADB.");
        var stdout = BoundedProcessOutput.ReadAsync(process.StandardOutput, 1024 * 1024, deadline.Token);
        var stderr = BoundedProcessOutput.ReadAsync(process.StandardError, 128 * 1024, deadline.Token);
        try
        {
            if (input is not null) await process.StandardInput.WriteLineAsync(input.AsMemory(), deadline.Token);
            process.StandardInput.Close();
            await process.WaitForExitAsync(deadline.Token);
            var output = await stdout;
            var error = await stderr;
            return output is null || error is null
                ? new(-1, "", "Ответ ADB превышает допустимый размер.")
                : new(process.ExitCode, output, error);
        }
        catch (OperationCanceledException) when (!token.IsCancellationRequested)
        {
            throw new TimeoutException($"ADB не ответил за {seconds} секунд.");
        }
        finally
        {
            if (!process.HasExited)
            {
                try { process.Kill(); }
                catch (InvalidOperationException) when (process.HasExited) { }
            }
        }
    }
}

public record Device(string Id, string State, string? Model)
{
    internal string? TransportId { get; init; }
    public bool Ready => State == "device";
    public string Label => $"{Model ?? "Устройство"} · {Id} · {State switch
    {
        "device" => "Авторизовано", "offline" => "Нет связи", "unauthorized" => "Требуется подтверждение на ТВ",
        _ => "Диагностика недоступна"
    }}";
}

public record Discovery(string Name, string Service, string Endpoint)
{
    public bool Pairing => Service == "_adb-tls-pairing._tcp";
    public string Label => $"{Name} · {Endpoint} · {(Pairing ? "Сопряжение" : "Подключение")}";
}

public sealed class AdbClient(IAdbTransport transport)
{
    private static readonly Regex Serial = new(@"\A[A-Za-z0-9][A-Za-z0-9._:%\[\]-]{0,255}\z", RegexOptions.CultureInvariant);

    public static string Endpoint(string ip, string port)
    {
        ip = ip.Trim().TrimStart('[').TrimEnd(']');
        if (!IPAddress.TryParse(ip, out var address) ||
            (address.AddressFamily == AddressFamily.InterNetwork &&
             !string.Equals(ip, address.ToString(), StringComparison.Ordinal)) ||
            !ushort.TryParse(port.Trim(), NumberStyles.None, CultureInfo.InvariantCulture, out var number) || number == 0)
            throw new ArgumentException("Укажите IP-адрес и порт от 1 до 65535.");
        return address.AddressFamily == AddressFamily.InterNetworkV6 ? $"[{address}]:{number}" : $"{address}:{number}";
    }

    internal static string[] Lines(string output) =>
        output.Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);

    private static string[] Fields(string line) => line.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries);

    public async Task<IReadOnlyList<Device>> DevicesAsync(CancellationToken token)
    {
        var result = await transport.RunAsync(["devices", "-l"], token);
        EnsureSuccess(result, "Не удалось получить список устройств ADB.");
        return Lines(result.Output).Where(line => !line.StartsWith("List of devices"))
            .Select(Fields).Where(parts => parts.Length >= 2 && Serial.IsMatch(parts[0]) &&
                parts[1] is "device" or "offline" or "unauthorized" or "recovery" or "sideload" or "no")
            .Select(parts => new Device(parts[0], parts[1],
                parts.FirstOrDefault(x => x.StartsWith("model:", StringComparison.Ordinal))?[6..].Replace('_', ' '))
                { TransportId = ReadTransportId(parts) })
            .ToArray();
    }

    // Scope a transaction to the current authorized ADB transport.
    public async Task<(AdbClient Client, string TransportId)> PinAsync(string id, CancellationToken token)
    {
        if (!Serial.IsMatch(id)) throw new ArgumentException("Недопустимый идентификатор устройства.");
        var result = await transport.RunAsync(["devices", "-l"], token);
        EnsureSuccess(result, "Не удалось закрепить транспорт ADB.");
        var rows = Lines(result.Output).Select(Fields).Where(x => x.Length >= 2 && x[0] == id).ToArray();
        if (rows.Length != 1 || rows[0][1] != "device")
            throw new InvalidOperationException("Транспорт ADB недоступен или неоднозначен.");
        var transportId = ReadTransportId(rows[0]) ??
            throw new InvalidOperationException("ADB не подтвердил transport_id. Проверьте версию Platform Tools.");
        var pinned = new AdbClient(new PinnedTransport(transport, id, transportId));
        if (!await pinned.IsReadyAsync(id, token))
            throw new InvalidOperationException("Закреплённый транспорт ADB потерян.");
        return (pinned, transportId);
    }

    private static string? ReadTransportId(string[] fields)
    {
        var ids = fields.Where(x => x.StartsWith("transport_id:", StringComparison.Ordinal)).ToArray();
        return ids.Length == 1 && ulong.TryParse(ids[0]["transport_id:".Length..], NumberStyles.None,
            CultureInfo.InvariantCulture, out var number) && number > 0
            ? number.ToString(CultureInfo.InvariantCulture) : null;
    }

    private sealed class PinnedTransport(IAdbTransport underlying, string serial, string transportId) : IAdbTransport
    {
        public Task<AdbResult> RunAsync(string[] arguments, CancellationToken token, string? input = null)
        {
            if (arguments is not ["-s", var requested, ..] || requested != serial)
                throw new InvalidOperationException("Команда выходит за границы закреплённого транспорта ADB.");
            return underlying.RunAsync(["-t", transportId, .. arguments.Skip(2)], token, input);
        }
    }

    public async Task<IReadOnlyList<Discovery>> DiscoverAsync(CancellationToken token)
    {
        var response = await transport.RunAsync(["mdns", "services"], token);
        EnsureSuccess(response, "Не удалось прочитать список mDNS. Проверьте версию Platform Tools.");
        var services = new List<Discovery>();
        foreach (var fields in Lines(response.Output).Select(Fields))
        {
            if (fields.Length != 3 || fields[1] is not ("_adb-tls-pairing._tcp" or "_adb-tls-connect._tcp" or "_adb._tcp"))
                continue;
            int separator = fields[2].LastIndexOf(':');
            if (separator <= 0) continue;
            try { services.Add(new(fields[0], fields[1], Endpoint(fields[2][..separator], fields[2][(separator + 1)..]))); }
            catch (ArgumentException) { }
        }
        return services;
    }

    public async Task ConnectAsync(string ip, string port, CancellationToken token)
    {
        var endpoint = Endpoint(ip, port);
        var result = await transport.RunAsync(["connect", endpoint], token);
        EnsureSuccess(result, "Подключение не удалось. Проверьте адрес, порт и настройки ТВ.");
        if (!Lines(result.Output).Any(line => line == $"connected to {endpoint}" || line == $"already connected to {endpoint}"))
            throw new InvalidOperationException("ADB не подтвердил подключение. Проверьте порт подключения и подтвердите отладку на ТВ.");
    }

    public async Task PairAsync(string ip, string port, string code, CancellationToken token)
    {
        if (code.Length != 6 || !code.All(char.IsAsciiDigit))
            throw new ArgumentException("Введите шестизначный код с экрана ТВ.");
        var result = await transport.RunAsync(["pair", Endpoint(ip, port)], token, code);
        if (!result.Success || !Lines(result.Output).Any(line => line.Contains("Successfully paired to ", StringComparison.Ordinal)))
            throw new InvalidOperationException("Сопряжение не подтверждено. Проверьте код и порт сопряжения на ТВ.");
    }

    public async Task<string?> HardwareRevisionAsync(string id, CancellationToken token)
    {
        var result = await ReadAsync(id, token, "getprop", "ro.boot.hardware.revision");
        return result.Success && !string.IsNullOrWhiteSpace(result.Output) ? result.Output.Trim() : null;
    }

    internal Task<AdbResult> InstallAsync(string id, int user, string path, CancellationToken token)
    {
        if (!Serial.IsMatch(id)) throw new ArgumentException("Недопустимый идентификатор устройства.");
        return transport.RunAsync(["-s", id, "install", "-R", "--user",
            user.ToString(CultureInfo.InvariantCulture), path], token);
    }

    internal async Task<AdbResult> ReadAsync(string id, CancellationToken token, params string[] args)
    {
        if (!Serial.IsMatch(id)) throw new ArgumentException("Недопустимый идентификатор устройства.");
        return await transport.RunAsync(["-s", id, "shell", .. args], token);
    }

    internal Task<AdbResult> InstallPackageSetAsync(string id, int user, IReadOnlyList<string> paths, CancellationToken token)
    {
        if (!Serial.IsMatch(id) || user < 0 || paths.Count == 0) throw new ArgumentException("Некорректная цель установки.");
        return transport.RunAsync(["-s", id, paths.Count == 1 ? "install" : "install-multiple",
            "-r", "--user", user.ToString(CultureInfo.InvariantCulture), .. paths], token);
    }

    internal async Task<bool> IsReadyAsync(string id, CancellationToken token)
    {
        if (!Serial.IsMatch(id)) return false;
        var response = await transport.RunAsync(["-s", id, "get-state"], token);
        return response.Success && response.Output.Trim() == "device";
    }

    private static void EnsureSuccess(AdbResult result, string message)
    {
        if (!result.Success) throw new InvalidOperationException(message);
    }
}
