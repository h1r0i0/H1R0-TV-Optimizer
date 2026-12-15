using System.Diagnostics;
using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;

namespace H1R0.TV;

public sealed record ApkManifest(string Package, long Version, string? Split, int MinSdk, string[] Abis, string[] Signers)
{
    public string LaunchMode { get; init; } = "unknown";
}
public sealed record AndroidAppPlan(string File, string Sha256, string Package, long Version, int MinSdk,
    string Abi, string Signers, int PartCount, long Bytes, long? InstalledVersion, TvIdentity Target,
    string DeviceId, string TransportId, int DeviceSdk)
{
    public string LaunchMode { get; init; } = "unknown";
    public string NativeAbis { get; init; } = "";
    internal string? InstanceHash { get; init; }
}

public sealed class AndroidApkTools(string aapt2, string java, string apksignerJar)
{
    internal async Task<ApkManifest> InspectAsync(string file, int deviceSdk, CancellationToken token)
    {
        var executableSuffix = OperatingSystem.IsWindows() ? ".exe" : "";
        if (!Path.GetFileName(aapt2).Equals("aapt2" + executableSuffix, StringComparison.OrdinalIgnoreCase) ||
            !Path.GetFileName(java).Equals("java" + executableSuffix, StringComparison.OrdinalIgnoreCase) ||
            !Path.GetFileName(apksignerJar).Equals("apksigner.jar", StringComparison.OrdinalIgnoreCase) ||
            !Path.IsPathFullyQualified(apksignerJar) || !File.Exists(apksignerJar))
            throw new ArgumentException("Выберите aapt2 и apksigner из Android Build Tools и java из JDK.");
        var badging = await Execute(aapt2, ["dump", "badging", file], token);
        if (ReadMinSdk(AdbClient.Lines(badging)) > deviceSdk)
            throw new InvalidDataException("Для APK нужна более новая версия Android.");
        var certs = await Execute(java, ["-jar", apksignerJar, "verify", "--min-sdk-version",
            deviceSdk.ToString(CultureInfo.InvariantCulture), "--max-sdk-version",
            deviceSdk.ToString(CultureInfo.InvariantCulture), "--print-certs", file], token);
        return Parse(badging, certs);
    }

    internal static ApkManifest Parse(string badging, string certs)
    {
        var lines = AdbClient.Lines(badging);
        string header = lines.FirstOrDefault(x => x.StartsWith("package: ")) ?? "";
        string? Attr(string name) => Regex.Match(header, $@"\b{name}='([^']+)'") is { Success: true } match ? match.Groups[1].Value : null;
        var package = Attr("name");
        var version = Attr("versionCode");
        var major = Attr("versionCodeMajor");
        var signers = AdbClient.Lines(certs).Select(x => Regex.Match(x, @"\ASigner #\d+ certificate SHA-256 digest: ([0-9a-fA-F]{64})\z"))
            .Where(x => x.Success).Select(x => x.Groups[1].Value.ToLowerInvariant()).Distinct().Order().ToArray();
        if (package is null || !Regex.IsMatch(package, @"\A[A-Za-z][A-Za-z0-9_]*(?:\.[A-Za-z][A-Za-z0-9_]*)+\z") ||
            !uint.TryParse(version, NumberStyles.None, CultureInfo.InvariantCulture, out var low) ||
            !int.TryParse(major ?? "0", NumberStyles.None, CultureInfo.InvariantCulture, out var high) || signers.Length == 0)
            throw new InvalidDataException("APK: не удалось подтвердить манифест или сертификат.");
        var abis = lines.Where(x => x.StartsWith("native-code:"))
            .SelectMany(x => Regex.Matches(x, "'([^']+)'").Select(m => m.Groups[1].Value)).Distinct().Order().ToArray();
        var launchMode = lines.Any(line => line.StartsWith("leanback-launchable-activity:", StringComparison.Ordinal))
            ? "leanback"
            : lines.Any(line => line.StartsWith("launchable-activity:", StringComparison.Ordinal)) ? "mobile" : "unknown";
        return new(package, ((long)high << 32) | low, Attr("split"), ReadMinSdk(lines), abis, signers) { LaunchMode = launchMode };
    }

    internal static int ReadMinSdk(string[] lines)
    {
        var declared = lines.Where(x => x.StartsWith("sdkVersion:", StringComparison.Ordinal) ||
            x.StartsWith("minSdkVersion:", StringComparison.Ordinal)).ToArray();
        if (declared.Length == 0) return 1;
        if (declared is [var line] && line.Split('\'') is [_, var value, ""] &&
            AndroidCapabilities.ParseNumber(value, 1) is int sdk) return sdk;
        throw new InvalidDataException("APK содержит неподтверждённое значение minSdk.");
    }

    private static async Task<string> Execute(string executable, string[] args, CancellationToken token)
    {
        if (!Path.IsPathFullyQualified(executable) || !File.Exists(executable))
            throw new ArgumentException("Укажите инструменты из Android SDK Build Tools и JDK.");
        using var limit = CancellationTokenSource.CreateLinkedTokenSource(token);
        limit.CancelAfter(TimeSpan.FromSeconds(45));
        var info = new ProcessStartInfo(executable) { UseShellExecute = false, CreateNoWindow = true,
            RedirectStandardOutput = true, RedirectStandardError = true };
        foreach (var arg in args) info.ArgumentList.Add(arg);
        using var process = Process.Start(info) ?? throw new InvalidOperationException("Не удалось запустить инструмент APK.");
        var output = ReadToolOutput(process.StandardOutput, limit.Token);
        var errors = process.StandardError.BaseStream.CopyToAsync(Stream.Null, limit.Token);
        try
        {
            await process.WaitForExitAsync(limit.Token);
            await errors;
            if (process.ExitCode != 0) throw new InvalidDataException("Android SDK отклонил манифест или подпись APK.");
            return await output ?? throw new InvalidDataException("Отчёт инструмента APK превысил допустимый размер.");
        }
        catch (OperationCanceledException) when (!token.IsCancellationRequested)
        {
            throw new TimeoutException("Инструмент проверки APK не ответил.");
        }
        finally
        {
            if (!process.HasExited)
            {
                try { process.Kill(entireProcessTree: true); }
                catch (InvalidOperationException) when (process.HasExited) { }
            }
        }
    }

    private static async Task<string?> ReadToolOutput(StreamReader reader, CancellationToken token)
    {
        const int maxChars = 512 * 1024;
        var output = new StringBuilder();
        var buffer = new char[8192];
        bool oversized = false;
        int count;
        while ((count = await reader.ReadAsync(buffer, token)) > 0)
        {
            if (count > maxChars - output.Length) oversized = true;
            if (!oversized) output.Append(buffer, 0, count);
        }
        return oversized ? null : output.ToString();
    }
}

public sealed class AndroidAppManager(AdbClient adb, RecoveryJournal journal, AndroidApkTools tools, AndroidAppHistory history)
{
    public async Task<AndroidAppPlan> PrepareAsync(Device selected, string file, CancellationToken token)
    {
        if (!selected.Ready) throw new InvalidOperationException("Подтвердите ADB на ТВ.");
        var (pinned, transportId) = await adb.PinAsync(selected.Id, token);
        CheckSelection(selected, transportId);
        using var staged = await StagedApks.CreateAsync(file, token);
        return await InspectAsync(pinned, selected.Id, transportId, staged, token);
    }

    public async Task InstallAsync(Device selected, AndroidAppPlan confirmed, CancellationToken token)
    {
        if (!selected.Ready || selected.Id != confirmed.DeviceId)
            throw new InvalidOperationException("Выбранный ТВ изменился.");
        using var gate = journal.Lock();
        var (pinned, transportId) = await adb.PinAsync(selected.Id, token);
        CheckSelection(selected, transportId);
        if (transportId != confirmed.TransportId) throw new InvalidOperationException("Подключение изменилось. Повторите анализ APK.");
        using var staged = await StagedApks.CreateAsync(confirmed.File, token);
        if (await InspectAsync(pinned, selected.Id, transportId, staged, token) != confirmed)
            throw new InvalidOperationException("APK, версия приложения или ТВ изменились. Повторите анализ.");
        journal.RequireNoPendingOtherModules(confirmed.Target);
        var attempt = history.Begin(confirmed);
        AdbResult result;
        try
        {
            result = await pinned.InstallPackageSetAsync(selected.Id, confirmed.Target.UserId, staged.Paths, token);
        }
        catch (TimeoutException)
        {
            throw new InvalidOperationException("Время установки истекло. Android мог завершить операцию. Проверьте версию вручную перед повтором.");
        }
        if (!InstallationSucceeded(result))
            throw new InvalidOperationException(InstallError(result.Output + "\n" + result.Error));
        if (await new AndroidPackageDevice(pinned).IdentifyAsync(selected.Id, token) != confirmed.Target ||
            await ReadInstanceHashAsync(pinned, selected.Id, confirmed.Target.UserId, token) != confirmed.InstanceHash ||
            await InstalledVersion(pinned, selected.Id, confirmed.Target.UserId, confirmed.Package, token) != confirmed.Version)
            throw new InvalidOperationException("Android принял установку, но результат не подтверждён. Обновите список приложений.");
        if (confirmed.PartCount > 1)
        {
            var installedPaths = await Read(pinned, selected.Id, token, "pm", "path", "--user",
                confirmed.Target.UserId.ToString(CultureInfo.InvariantCulture), confirmed.Package);
            if (AdbClient.Lines(installedPaths).Where(x => x.StartsWith("package:", StringComparison.Ordinal))
                .Distinct(StringComparer.Ordinal).Count() != confirmed.PartCount)
                throw new InvalidOperationException("Android не подтвердил наличие всех установленных частей.");
        }
        history.Confirm(attempt);
    }

    private static void CheckSelection(Device device, string transportId)
    {
        if (device.TransportId is not null && device.TransportId != transportId)
            throw new InvalidOperationException("ТВ переподключён. Обновите выбор.");
    }

    private async Task<AndroidAppPlan> InspectAsync(AdbClient pinned, string id, string transportId, StagedApks staged, CancellationToken token)
    {
        var device = new AndroidPackageDevice(pinned);
        var identity = await device.IdentifyAsync(id, token);
        var instance = await ReadInstanceHashAsync(pinned, id, identity.UserId, token);
        var sdk = AndroidCapabilities.ParseNumber(await Read(pinned, id, token, "getprop", "ro.build.version.sdk"), 1)
            ?? throw new InvalidOperationException("Уровень API Android неизвестен.");
        var abiList = await Read(pinned, id, token, "getprop", "ro.product.cpu.abilist");
        if (AndroidCapabilities.ParseAbis(abiList).Count == 0)
        {
            var primary = await Read(pinned, id, token, "getprop", "ro.product.cpu.abi");
            var secondary = await Read(pinned, id, token, "getprop", "ro.product.cpu.abi2");
            abiList = primary + "," + secondary;
        }
        var manifests = new List<ApkManifest>();
        foreach (var path in staged.Paths) manifests.Add(await tools.InspectAsync(path, sdk, token));
        var (apk, abi) = ValidateSet(manifests, sdk, AndroidCapabilities.ParseAbis(abiList).ToArray());
        if (apk.Package == "org.h1r0.tv.launcher")
            throw new InvalidOperationException("Для H1R0 Launcher используйте его отдельный менеджер.");
        var installed = await InstalledVersion(pinned, id, identity.UserId, apk.Package, token);
        if (installed > apk.Version) throw new InvalidOperationException("На ТВ уже есть более новая версия.");
        var storage = (await pinned.ReadAsync(id, token, "df", "-k", "/data")) is { Success: true } df ? df.Output : "";
        var free = AndroidCapabilities.HasKiBStorage(storage) ? PerformanceSampler.ParseStorage(storage) :
            AndroidCapabilities.ParseAvailableStorage(await Read(pinned, id, token, "stat", "-f", "-c", "%a:%S", "/data"));
        RequireFreeSpace(free, staged.Bytes);
        if (await device.IdentifyAsync(id, token) != identity ||
            await ReadInstanceHashAsync(pinned, id, identity.UserId, token) != instance)
            throw new InvalidOperationException("Идентичность ТВ изменилась.");
        var plan = new AndroidAppPlan(staged.Source, staged.Sha256, apk.Package, apk.Version, manifests.Max(m => m.MinSdk), abi,
            string.Join(", ", apk.Signers), staged.Paths.Count, staged.Bytes, installed, identity, id, transportId, sdk)
        {
            LaunchMode = manifests.Any(part => part.LaunchMode == "leanback") ? "leanback" :
                manifests.Any(part => part.LaunchMode == "mobile") ? "mobile" : "unknown",
            NativeAbis = string.Join(",", manifests.SelectMany(part => part.Abis).Distinct(StringComparer.Ordinal).Order(StringComparer.Ordinal)),
            InstanceHash = instance
        };
        OfficialAndroidApps.ValidateKnownRelease(plan);
        return plan;
    }

    private static async Task<string?> ReadInstanceHashAsync(AdbClient device, string id, int user, CancellationToken token)
    {
        var boot = await device.ReadAsync(id, token, "cat", "/proc/sys/kernel/random/boot_id");
        var android = await device.ReadAsync(id, token, "settings", "--user", user.ToString(CultureInfo.InvariantCulture),
            "get", "secure", "android_id");
        return InstanceHash(boot, android);
    }

    internal static string? InstanceHash(AdbResult boot, AdbResult android)
    {
        var bootId = boot.Success && Guid.TryParseExact(boot.Output.Trim(), "D", out var parsed) && parsed != Guid.Empty
            ? parsed.ToString("D") : "";
        var candidate = android.Success ? android.Output.Trim().ToLowerInvariant() : "";
        var androidId = candidate.Length == 16 && candidate.All(char.IsAsciiHexDigit) && candidate.Any(c => c != '0')
            ? candidate : "";
        return bootId.Length + androidId.Length == 0 ? null :
            Convert.ToHexString(SHA256.HashData(Encoding.ASCII.GetBytes(bootId + ":" + androidId)));
    }

    internal static void RequireFreeSpace(double? freeMiB, long bytes)
    {
        if (freeMiB is not double free || !double.IsFinite(free))
            throw new InvalidOperationException("Android не подтвердил свободное место на /data.");
        if (free * 1048576 < bytes * 2 + 64 * 1048576)
            throw new InvalidOperationException("Недостаточно места для APK и временных данных установки.");
    }

    internal static (ApkManifest Base, string Abi) ValidateSet(IReadOnlyList<ApkManifest> parts, int sdk, string[] deviceAbis)
    {
        var bases = parts.Where(m => m.Split is null).ToArray();
        if (bases is not [var apk] || parts.Select(x => x.Split).Distinct().Count() != parts.Count ||
            parts.Any(x => x.Package != apk.Package || x.Version != apk.Version || !x.Signers.SequenceEqual(apk.Signers)))
            throw new InvalidDataException("APK-комплект неоднозначен либо части отличаются по пакету, версии или подписи.");
        if (parts.Any(x => x.MinSdk > sdk)) throw new InvalidDataException("Комплект требует более новую версию Android.");
        var groups = parts.Where(x => x.Abis.Length != 0).ToArray();
        var abi = deviceAbis.FirstOrDefault(x => groups.All(m => m.Abis.Contains(x, StringComparer.Ordinal)));
        if (groups.Length != 0 && abi is null)
            throw new InvalidDataException("Нативные библиотеки APK несовместимы с ABI выбранного ТВ.");
        return (apk, groups.Length == 0 ? "Без нативных библиотек" : abi!);
    }

    private static async Task<long?> InstalledVersion(AdbClient device, string id, int user, string package, CancellationToken token)
    {
        var dump = await Read(device, id, token, "dumpsys", "package", package);
        return ParseInstalledVersion(dump, user, package);
    }

    internal static long? ParseInstalledVersion(string dump, int user, string package)
    {
        var rows = AdbClient.Lines(dump);
        if (rows.Contains("Unable to find package: " + package)) return null;
        var versions = Regex.Matches(dump, @"(?m)^\s*versionCode=(\d+)\b");
        var flags = rows.Where(x => x.StartsWith("flags=[")).ToArray();
        var owners = rows.Where(x => Regex.IsMatch(x, @"\AUser \d+:.*\binstalled=true\b")).ToArray();
        if (versions.Count != 1 || !long.TryParse(versions[0].Groups[1].Value, CultureInfo.InvariantCulture, out var code) ||
            flags.Length != 1 || !owners.Any(x => x.StartsWith($"User {user}:", StringComparison.Ordinal)))
            throw new InvalidOperationException("Исходное состояние пакета для текущего пользователя не подтверждено.");
        if (owners.Length != 1)
            throw new InvalidOperationException("Пакет используется несколькими профилями. Обновление общего APK через менеджер заблокировано.");
        if (Regex.IsMatch(flags[0], @"\b(?:SYSTEM|UPDATED_SYSTEM_APP)\b"))
            throw new InvalidOperationException("Обновление системных пакетов через менеджер заблокировано.");
        return code;
    }

    private static async Task<string> Read(AdbClient device, string id, CancellationToken token, params string[] command)
    {
        var result = await device.ReadAsync(id, token, command);
        if (!result.Success) throw new InvalidOperationException("ТВ не подтвердил данные для установки APK.");
        return result.Output.Trim();
    }

    internal static bool InstallationSucceeded(AdbResult result) =>
        result.Success && AdbClient.Lines(result.Output).Contains("Success") &&
        !Regex.IsMatch(result.Output + "\n" + result.Error, @"(?im)^\s*(?:adb:|error:|failure\[)|\bINSTALL_(?:FAILED|PARSE_FAILED)_");

    internal static string InstallFailureKind(string output)
    {
        var codes = Regex.Matches(output, @"\bINSTALL_(?:FAILED|PARSE_FAILED)_[A-Z_]+\b")
            .Select(match => match.Value).Distinct(StringComparer.Ordinal).ToArray();
        return codes is [var code] ? code switch
        {
            "INSTALL_FAILED_UPDATE_INCOMPATIBLE" => "signature_conflict",
            "INSTALL_FAILED_MISSING_SPLIT" => "missing_split",
            "INSTALL_FAILED_INSUFFICIENT_STORAGE" => "insufficient_storage",
            "INSTALL_FAILED_NO_MATCHING_ABIS" => "abi_mismatch",
            "INSTALL_FAILED_OLDER_SDK" => "sdk_too_low",
            "INSTALL_FAILED_VERSION_DOWNGRADE" => "version_downgrade",
            "INSTALL_FAILED_USER_RESTRICTED" => "blocked_by_policy",
            "INSTALL_PARSE_FAILED_NO_CERTIFICATES" => "invalid_signature",
            _ => "unconfirmed"
        } : "unconfirmed";
    }

    internal static string InstallError(string output) => InstallFailureKind(output) switch
    {
        "signature_conflict" => "Подпись установленного пакета несовместима. Существующее приложение сохранено.",
        "missing_split" => "Android обнаружил отсутствующую обязательную часть APK.",
        "insufficient_storage" => "Android сообщил о недостатке места.",
        "abi_mismatch" => "Android не нашёл подходящий ABI.",
        "sdk_too_low" => "Для APK нужна более новая версия Android.",
        "version_downgrade" => "Android отклонил понижение версии приложения.",
        "blocked_by_policy" => "Установка запрещена настройками пользователя или политикой Android.",
        "invalid_signature" => "Android не смог подтвердить подпись APK.",
        _ => "Package Manager отклонил или не подтвердил установку. Проверьте APK и его состояние на ТВ."
    };
}
