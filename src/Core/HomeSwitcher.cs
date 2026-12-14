using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace H1R0.TV;

public sealed record HomePreview(string DeviceId, TvIdentity Identity, string Original, string ApkSha256,
    int? StockState = null, bool Pending = false, string? OriginalRole = null, string? PreviewTransportId = null, string? InstanceHash = null);

public sealed partial class HomeSwitcher(AdbClient adb, RecoveryJournal journal, string recoveryFolder)
{
    public const string LauncherPackage = "org.h1r0.tv.launcher";
    public const string LauncherComponent = LauncherPackage + "/.HomeActivity";
    private const string VerifiedFingerprint = "google/sdk_google_atv64_x86_64/emu64xa:16/BT2A.260319.001/15058170:user/dev-keys";
    private readonly AndroidPackageDevice android = new(adb);
    private const string LabStock = "com.google.android.tvlauncher/.MainActivity";
    private const string LabPackage = "com.google.android.tvlauncher";
#if H1R0_HOME_LAB
    public const bool IsolationLabEnabled = true;
#else
    public const bool IsolationLabEnabled = false;
#endif

    public async Task InstallAsync(string id, string path, CancellationToken token)
    {
        using var gate = journal.Lock();
        var (pinned, _) = await adb.PinAsync(id, token);
        await new HomeSwitcher(pinned, journal, recoveryFolder).InstallCore(id, path, token);
    }

    private async Task InstallCore(string id, string path, CancellationToken token)
    {
        if (!Path.IsPathFullyQualified(path) || !Path.GetExtension(path).Equals(".apk", StringComparison.OrdinalIgnoreCase) ||
            !File.Exists(path) || new FileInfo(path).Length is <= 0 or > 512L * 1024 * 1024)
            throw new ArgumentException("Выберите локальный APK размером до 512 МиБ.");
        var identity = await android.IdentifyAsync(id, token);
        journal.RequireNoPendingOtherModules(identity);
        if (File.Exists(RecoveryPath(identity)))
            throw new InvalidOperationException("Сначала верните штатный HOME: установка APK заблокирована, пока существует запись восстановления.");
        await VerifyIdentity(id, identity, token);
        var result = await adb.InstallAsync(id, identity.UserId, path, token);
        await VerifyIdentity(id, identity, token);
        if (!result.Success || !AdbClient.Lines(result.Output).Contains("Success"))
            throw new InvalidOperationException(ApkInstallFailure(result.Output, result.Error));
    }

    internal static string ApkInstallFailure(string output, string error)
    {
        // Return known, bounded messages only; do not disclose raw ADB output.
        var codes = Regex.Matches(output + "\n" + error, @"\bINSTALL_(?:FAILED|PARSE_FAILED)_[A-Z0-9_]+\b")
            .Select(match => match.Value).Distinct(StringComparer.Ordinal).ToArray();
        if (codes.Length != 1)
            return "Android не подтвердил установку APK. Проверьте файл, соединение и настройки устройства.";
        return codes[0] switch
        {
            "INSTALL_FAILED_OLDER_SDK" => "APK требует более новую версию Android. Выберите совместимый официальный выпуск.",
            "INSTALL_FAILED_NO_MATCHING_ABIS" or "INSTALL_FAILED_CPU_ABI_INCOMPATIBLE" => "Архитектура APK несовместима с Android на приставке. Выберите подходящий ABI.",
            "INSTALL_FAILED_INSUFFICIENT_STORAGE" => "На приставке недостаточно места для установки APK.",
            "INSTALL_FAILED_UPDATE_INCOMPATIBLE" or "INSTALL_PARSE_FAILED_INCONSISTENT_CERTIFICATES" => "Подпись APK не совпадает с установленной версией. Не удаляйте приложение автоматически: это может уничтожить данные.",
            "INSTALL_FAILED_VERSION_DOWNGRADE" => "Android отклонил понижение версии. Выберите актуальный совместимый выпуск.",
            "INSTALL_FAILED_MISSING_SPLIT" => "Не хватает частей split APK. Нужен полный совместимый комплект или универсальный APK.",
            "INSTALL_FAILED_USER_RESTRICTED" => "Установка запрещена настройками Android или пользователя. Проверьте ограничения на экране приставки.",
            "INSTALL_FAILED_DEPRECATED_SDK_VERSION" => "Android блокирует APK со слишком старым целевым SDK. Используйте поддерживаемый официальный выпуск.",
            "INSTALL_PARSE_FAILED_NO_CERTIFICATES" or "INSTALL_FAILED_INVALID_APK" => "APK повреждён либо не прошёл проверку Android. Повторно скачайте официальный файл.",
            _ => "Android отклонил установку APK: " + codes[0] + "."
        };
    }

    // Ordinary application preview is separate from HOME activation. It is
    // intentionally available on Android TV devices without a trusted mutation profile.
    public async Task OpenAppAsync(string id, string apkPath, CancellationToken token)
    {
        using var gate = journal.Lock();
        var (pinned, _) = await adb.PinAsync(id, token);
        await new HomeSwitcher(pinned, journal, recoveryFolder).OpenAppCore(id, apkPath, token);
    }

    private async Task OpenAppCore(string id, string apkPath, CancellationToken token)
    {
        var identity = await android.IdentifyAsync(id, token);
        journal.RequireNoPendingOtherModules(identity);
        if (File.Exists(RecoveryPath(identity)))
            throw new InvalidOperationException("Сначала завершите восстановление HOME.");
        var original = await CurrentHome(id, identity.UserId, token);
        var hash = await HashFile(apkPath, token);
        await CheckInstalledApk(id, identity, hash, token);
        var activities = await Shell(id, token, "cmd", "package", "query-activities", "--brief", "--user", User(identity.UserId),
            "-a", "android.intent.action.MAIN", "-c", "android.intent.category.LEANBACK_LAUNCHER", "-p", LauncherPackage);
        if (AdbClient.Lines(activities).Count(line => TryNormalize(line, out var value) && value == LauncherComponent) != 1)
            throw new InvalidOperationException("Установленный APK не подтвердил обычную активность Android TV.");
        await VerifyIdentity(id, identity, token);
        await StartAndCheck(id, identity.UserId, LauncherComponent, token, preview: true);
        await VerifyIdentity(id, identity, token);
        if (await CurrentHome(id, identity.UserId, token) != original)
            throw new InvalidOperationException("Системный HOME изменился вне пробного запуска. Проверьте настройки ТВ.");
    }

    public async Task<HomePreview> PreviewAsync(string id, string apkPath, CancellationToken token)
    {
        using var gate = journal.Lock();
        var (pinned, transportId) = await adb.PinAsync(id, token);
        return await new HomeSwitcher(pinned, journal, recoveryFolder).PreviewCore(id, apkPath, transportId, token);
    }

    private async Task<HomePreview> PreviewCore(string id, string apkPath, string transportId, CancellationToken token)
    {
        var identity = await EligibleIdentity(id, token);
        var savedPath = RecoveryPath(identity);
        if (File.Exists(savedPath))
        {
            var saved = await ReadRecovery(savedPath, token);
            if (saved.Pending)
            {
                await RestoreCore(id, saved, savedPath, token);
                throw new InvalidOperationException("Незавершённая смена HOME отменена. Повторите пробный запуск.");
            }
            throw new InvalidOperationException("Сначала завершите сохранённое восстановление домашнего экрана.");
        }
        var instanceHash = await ReadInstanceHash(id, identity.UserId, token);
        var original = await CurrentHome(id, identity.UserId, token);
        await CheckStock(id, identity, original, token);
        var originalRole = await ReadHomeRole(id, identity.UserId, token);
        // An implicit/empty HOME role is not equivalent to an explicit stock
        // assignment. Until exact restoration is proven, reject that case.
        if (originalRole != original.Split('/')[0])
            throw new InvalidOperationException("Исходная роль HOME не назначена явно штатному пакету. Смена заблокирована; настройки не изменены.");
        var hash = await HashFile(apkPath, token);
        await CheckLauncher(id, identity, hash, token);
        // Preview as an ordinary TV app. A HOME-category launch before selecting
        // the default HOME may be replaced by Android with the current stock home.
        await StartAndCheck(id, identity.UserId, LauncherComponent, token, preview: true);
        return new(id, identity, original, hash, OriginalRole: originalRole, PreviewTransportId: transportId, InstanceHash: instanceHash);
    }

    public async Task ActivateAsync(HomePreview preview, CancellationToken token)
    {
        using var gate = journal.Lock();
        var (pinned, transportId) = await adb.PinAsync(preview.DeviceId, token);
        if (preview.PreviewTransportId != transportId)
            throw new InvalidOperationException("Транспорт изменился после пробного запуска. Повторите проверку.");
        await new HomeSwitcher(pinned, journal, recoveryFolder).ActivateCore(preview, token);
    }

    private async Task ActivateCore(HomePreview preview, CancellationToken token)
    {
        var identity = await EligibleIdentity(preview.DeviceId, token);
        if (identity != preview.Identity || await CurrentHome(preview.DeviceId, identity.UserId, token) != preview.Original)
            throw new InvalidOperationException("Телевизор, пользователь или штатный HOME изменился. Повторите пробный запуск.");
        await VerifyInstance(preview.DeviceId, identity.UserId, preview.InstanceHash, token);
        journal.RequireNoPendingOtherModules(identity);
        if (journal.ReadDns(identity.Serial) is not null)
            throw new InvalidOperationException("Сначала верните исходный DNS перед сменой HOME.");
        var path = RecoveryPath(identity);
        if (File.Exists(path)) throw new InvalidOperationException("Сначала завершите ожидающее восстановление.");
        await CheckStock(preview.DeviceId, identity, preview.Original, token);
        if (preview.OriginalRole != preview.Original.Split('/')[0] ||
            await ReadHomeRole(preview.DeviceId, identity.UserId, token) != preview.OriginalRole)
            throw new InvalidOperationException("Исходная роль HOME изменилась или не подтверждена.");
        await CheckLauncher(preview.DeviceId, identity, preview.ApkSha256, token);
        var candidates = await Shell(preview.DeviceId, token, "cmd", "package", "query-activities", "--user", User(identity.UserId),
            "-a", "android.intent.action.MAIN", "-c", "android.intent.category.HOME");
        bool isolate = RequiresIsolation(candidates, preview.Original, LauncherComponent);
        int? stockState = null;
        if (isolate)
        {
            await RequireLab(preview.DeviceId, identity, preview.Original, token);
            stockState = await ReadStockState(preview.DeviceId, identity, token);
            if (stockState is not (0 or 1))
                throw new InvalidOperationException("Штатный HOME не находится в ожидаемом включённом состоянии.");
        }
        await CheckForeground(preview.DeviceId, identity.UserId, LauncherComponent, token);
        await VerifyIdentity(preview.DeviceId, identity, token);
        token.ThrowIfCancellationRequested();

        await VerifyInstance(preview.DeviceId, identity.UserId, preview.InstanceHash, token);
        var recovery = preview with { StockState = stockState, Pending = true };
        SaveRecovery(path, recovery, overwrite: false);
        try
        {
            if (isolate)
            {
                await RequireLab(preview.DeviceId, identity, preview.Original, token);
                if (await ReadStockState(preview.DeviceId, identity, token) != stockState)
                    throw new InvalidOperationException("Состояние штатного HOME изменилось после подготовки.");
                await CheckLauncher(preview.DeviceId, identity, preview.ApkSha256, token);
                await VerifyIdentity(preview.DeviceId, identity, token);
                await VerifyInstance(preview.DeviceId, identity.UserId, preview.InstanceHash, token);
                if (await ReadHomeRole(preview.DeviceId, identity.UserId, token) != preview.OriginalRole)
                    throw new InvalidOperationException("Роль HOME изменилась перед отключением штатного пакета.");
#if H1R0_HOME_LAB
                await Shell(preview.DeviceId, token, "pm", "disable-user", "--user", User(identity.UserId), LabPackage);
                if (await ReadStockState(preview.DeviceId, identity, token) != 3)
                    throw new InvalidOperationException("Android не подтвердил отключение штатного HOME.");
#else
                throw new InvalidOperationException("Отключение штатного HOME отсутствует в обычной сборке.");
#endif
            }
            await SetHome(preview.DeviceId, identity, LauncherComponent, token);
            await StartResolvedHome(preview.DeviceId, identity.UserId, LauncherComponent, token);
            await VerifyIdentity(preview.DeviceId, identity, token);
            SaveRecovery(path, recovery with { Pending = false }, overwrite: true);
        }
        catch (Exception exception) when (exception is InvalidOperationException or TimeoutException or OperationCanceledException or IOException)
        {
            using var deadline = new CancellationTokenSource(TimeSpan.FromSeconds(90));
            try { await RestoreCore(preview.DeviceId, recovery, path, deadline.Token); }
            catch (Exception restoreError) when (restoreError is InvalidOperationException or TimeoutException or OperationCanceledException or IOException)
            {
                throw new InvalidOperationException("Смена HOME не подтверждена. Подключите тот же ТВ и выберите «Вернуть штатный HOME». Запись сохранена.", exception);
            }
            throw new InvalidOperationException("Смена HOME не подтверждена. Штатный HOME восстановлен.", exception);
        }
    }

    public async Task RestoreAsync(string id, CancellationToken token)
    {
        using var gate = journal.Lock();
        var (pinned, _) = await adb.PinAsync(id, token);
        await new HomeSwitcher(pinned, journal, recoveryFolder).RestoreSavedCore(id, token);
    }

    private async Task RestoreSavedCore(string id, CancellationToken token)
    {
        var identity = await EligibleIdentity(id, token);
        var path = RecoveryPath(identity);
        if (!File.Exists(path)) throw new InvalidOperationException("Для этого устройства и пользователя нет сохранённой смены HOME.");
        var snapshot = await ReadRecovery(path, token);
        if (snapshot.Identity != identity)
            throw new InvalidOperationException("Устройство или пользователь не совпадают с записью.");
        await VerifyInstance(id, identity.UserId, snapshot.InstanceHash, token);
        SaveRecovery(path, snapshot with { Pending = true }, overwrite: true);
        await RestoreCore(id, snapshot, path, token);
    }

    public async Task<bool> RecoverPendingAsync(string id, CancellationToken token)
    {
        using var gate = journal.Lock();
        var (pinned, _) = await adb.PinAsync(id, token);
        return await new HomeSwitcher(pinned, journal, recoveryFolder).RecoverPendingCore(id, token);
    }

    private async Task<bool> RecoverPendingCore(string id, CancellationToken token)
    {
        var identity = await EligibleIdentity(id, token);
        var path = RecoveryPath(identity);
        if (!File.Exists(path)) return false;
        var snapshot = await ReadRecovery(path, token);
        if (!snapshot.Pending) return false;
        await RestoreCore(id, snapshot, path, token);
        return true;
    }

    private static async Task<HomePreview> ReadRecovery(string path, CancellationToken token)
    {
        if (new FileInfo(path).Length > 8192) throw new InvalidDataException("Запись восстановления HOME повреждена.");
        return JsonSerializer.Deserialize<HomePreview>(await File.ReadAllBytesAsync(path, token))
            ?? throw new InvalidDataException("Запись восстановления HOME повреждена.");
    }

    private static void SaveRecovery(string path, HomePreview snapshot, bool overwrite)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        var temporary = path + "." + Guid.NewGuid().ToString("N") + ".tmp";
        try
        {
            using (var file = new FileStream(temporary, FileMode.CreateNew, FileAccess.Write, FileShare.None))
            {
                file.Write(JsonSerializer.SerializeToUtf8Bytes(snapshot));
                file.Flush(flushToDisk: true);
            }
            File.Move(temporary, path, overwrite);
        }
        finally { if (File.Exists(temporary)) File.Delete(temporary); }
    }

    private async Task RestoreCore(string id, HomePreview snapshot, string path, CancellationToken token)
    {
        var identity = await EligibleIdentity(id, token);
        if (identity != snapshot.Identity)
            throw new InvalidOperationException("Устройство, прошивка или пользователь не совпадают с записью восстановления.");
        await VerifyInstance(id, identity.UserId, snapshot.InstanceHash, token);
        if (!TryNormalize(snapshot.Original, out var original) || original == LauncherComponent ||
            snapshot.OriginalRole != original.Split('/')[0])
            throw new InvalidDataException("Исходная роль HOME не записана или не подтверждена. Для старой записи требуется ручная проверка; изменения не выполнялись.");
        var currentRole = await ReadHomeRole(id, identity.UserId, token);
        var current = await ResolveHome(id, identity.UserId, token);
        // A missing role can occur after isolation but before assignment. Do
        // not treat an unrelated HOME selection as an interrupted transaction.
        bool interruptedEmptyRole = snapshot.Pending && snapshot.StockState is (0 or 1) && currentRole == "";
        if ((currentRole != snapshot.OriginalRole && currentRole != LauncherPackage && !interruptedEmptyRole) ||
            (current is not null && current != snapshot.Original && current != LauncherComponent))
            throw new InvalidOperationException("HOME изменён вне H1R0 или ещё не доступен. Автоматический откат остановлен до изменения пакетов.");
        if (snapshot.StockState is { } originalState)
        {
            await RequireLab(id, identity, snapshot.Original, token);
            if (originalState is not (0 or 1))
                throw new InvalidDataException("Недопустимое исходное состояние HOME.");
            var currentState = await ReadStockState(id, identity, token);
            if (currentState != originalState)
            {
                if (currentState != 3)
                    throw new InvalidOperationException("Штатный пакет изменён вне H1R0; требуется ручная проверка.");
                await Shell(id, token, "pm", originalState == 0 ? "default-state" : "enable",
                    "--user", User(identity.UserId), LabPackage);
            }
            if (await ReadStockState(id, identity, token) != originalState)
                throw new InvalidOperationException("Android не подтвердил исходное состояние штатного пакета.");
        }
        await CheckStock(id, identity, snapshot.Original, token);
        // Recheck the role after reenabling stock; the resolver alone is not
        // proof that Android has restored the original explicit assignment.
        var roleBeforeRestore = await ReadHomeRole(id, identity.UserId, token);
        if (roleBeforeRestore != snapshot.OriginalRole && roleBeforeRestore != LauncherPackage &&
            !(interruptedEmptyRole && roleBeforeRestore == ""))
            throw new InvalidOperationException("Роль HOME изменилась во время отката; запись сохранена.");
        await SetHome(id, identity, snapshot.Original, token);
        await StartResolvedHome(id, identity.UserId, snapshot.Original, token);
        if (await ReadHomeRole(id, identity.UserId, token) != snapshot.OriginalRole)
            throw new InvalidOperationException("Исходная роль HOME не восстановлена; запись сохранена.");
        await VerifyIdentity(id, identity, token);
        File.Delete(path);
    }

    // Extra local device/user binding; not a cryptographic attestation of an
    // AVD. A byte-for-byte clone can still share this value.
    public static string? HashAndroidId(string value)
    {
        var text = value.Trim();
        if (!Regex.IsMatch(text, @"\A[0-9a-fA-F]{1,16}\z") ||
            !ulong.TryParse(text, NumberStyles.AllowHexSpecifier, CultureInfo.InvariantCulture, out var number) ||
            number == 0)
            return null;
        var canonical = number.ToString("x16", CultureInfo.InvariantCulture);
        return Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes("H1R0 HOME identity v1\n" + canonical)));
    }

    private async Task<string> ReadInstanceHash(string id, int user, CancellationToken token) =>
        HashAndroidId(await Shell(id, token, "settings", "--user", User(user), "get", "secure", "android_id"))
        ?? throw new InvalidOperationException("Android не подтвердил локальный идентификатор экземпляра. HOME не изменён.");

    private async Task VerifyInstance(string id, int user, string? expected, CancellationToken token)
    {
        if (expected is null || !Regex.IsMatch(expected, @"\A[0-9A-F]{64}\z"))
            throw new InvalidDataException("Запись HOME не содержит подтверждённой идентичности экземпляра. Сохраните журнал; требуется ручная проверка.");
        if (!string.Equals(await ReadInstanceHash(id, user, token), expected, StringComparison.Ordinal))
            throw new InvalidOperationException("Экземпляр Android изменился. Откат на другом устройстве заблокирован.");
    }

    private async Task<TvIdentity> EligibleIdentity(string id, CancellationToken token)
    {
        var identity = await android.IdentifyAsync(id, token);
        if (identity.Fingerprint != VerifiedFingerprint || identity.Manufacturer != "Google" ||
            identity.Model != "sdk_google_atv64_x86_64")
            throw new InvalidOperationException("Смена HOME в этой версии проверена только на профиле Android TV Emulator API 36.");
        return identity;
    }

    private async Task RequireLab(string id, TvIdentity identity, string original, CancellationToken token)
    {
#if H1R0_HOME_LAB
        if (id != "emulator-5554" || identity.UserId != 0 || original != LabStock ||
            identity.Fingerprint != VerifiedFingerprint || identity.Manufacturer != "Google" ||
            identity.Model != "sdk_google_atv64_x86_64" ||
            await Shell(id, token, "getprop", "ro.kernel.qemu") != "1")
            throw new InvalidOperationException("Обратимое отключение штатного HOME разрешено только для точного профиля SDK-эмулятора. Физические ТВ заблокированы.");
        await VerifyIdentity(id, identity, token);
#else
        await Task.CompletedTask;
        throw new InvalidOperationException("Экспериментальная изоляция HOME доступна только в лабораторной сборке тестов.");
#endif
    }

    private async Task<int> ReadStockState(string id, TvIdentity identity, CancellationToken token)
    {
        var packages = await Shell(id, token, "pm", "list", "packages", "-s", "--user", User(identity.UserId), LabPackage);
        if (!AdbClient.Lines(packages).Contains("package:" + LabPackage))
            throw new InvalidOperationException("Штатный системный пакет не подтверждён.");
        var detail = await Shell(id, token, "dumpsys", "package", LabPackage);
        return ParseStockState(detail) ?? throw new InvalidOperationException("Состояние штатного пакета не определено однозначно.");
    }

    public static int? ParseStockState(string output)
    {
        var states = StockUserState().Matches(output);
        return states.Count == 1 && int.TryParse(states[0].Groups[1].Value, CultureInfo.InvariantCulture, out int value)
            ? value : null;
    }

    private async Task VerifyIdentity(string id, TvIdentity expected, CancellationToken token)
    {
        if (await android.IdentifyAsync(id, token) != expected)
            throw new InvalidOperationException("Идентичность устройства или активный пользователь изменились.");
    }

    private string RecoveryPath(TvIdentity identity)
    {
        var hash = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes($"{identity.Serial}\n{identity.UserId}")));
        return Path.Combine(recoveryFolder, hash + ".json");
    }

    private async Task CheckStock(string id, TvIdentity identity, string component, CancellationToken token)
    {
        if (!TryNormalize(component, out var normalized) || normalized == LauncherComponent)
            throw new InvalidOperationException("Штатный компонент HOME не определён.");
        var pkg = normalized.Split('/')[0];
        var system = await Shell(id, token, "pm", "list", "packages", "-s", "-e", "--user", User(identity.UserId), pkg);
        if (!AdbClient.Lines(system).Contains($"package:{pkg}") ||
            !await QueryHome(id, identity.UserId, pkg, normalized, token))
            throw new InvalidOperationException("Штатный HOME больше не доступен для восстановления.");
    }

    private async Task CheckLauncher(string id, TvIdentity identity, string expectedHash, CancellationToken token)
    {
        await CheckInstalledApk(id, identity, expectedHash, token);
        if (!await QueryHome(id, identity.UserId, LauncherPackage, LauncherComponent, token))
            throw new InvalidOperationException("Установленный HOME не совпадает с Launcher APK из комплекта.");
    }

    private async Task CheckInstalledApk(string id, TvIdentity identity, string expectedHash, CancellationToken token)
    {
        var paths = AdbClient.Lines(await Shell(id, token, "pm", "path", "--user", User(identity.UserId), LauncherPackage));
        if (paths.Length != 1 || !paths[0].StartsWith("package:", StringComparison.Ordinal) ||
            !ApkPath().IsMatch(paths[0][8..]))
            throw new InvalidOperationException("Установите APK H1R0 Launcher из комплекта 0.5 Beta.");
        var actual = (await Shell(id, token, "sha256sum", paths[0][8..])).Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries);
        if (actual.Length != 2 || !string.Equals(actual[0], expectedHash, StringComparison.OrdinalIgnoreCase))
            throw new InvalidOperationException("Установленный APK не совпадает с H1R0 Launcher из комплекта.");
    }

    internal static async Task<string> HashFile(string path, CancellationToken token)
    {
        await using var file = File.OpenRead(path);
        return Convert.ToHexString(await SHA256.HashDataAsync(file, token)).ToLowerInvariant();
    }

    private async Task<string> CurrentHome(string id, int user, CancellationToken token) =>
        await ResolveHome(id, user, token)
            ?? throw new InvalidOperationException("Android не подтвердил единственный текущий HOME.");

    private async Task<string?> ResolveHome(string id, int user, CancellationToken token)
    {
        var result = await Shell(id, token, "cmd", "package", "resolve-activity", "--brief", "--user", User(user),
            "-a", "android.intent.action.MAIN", "-c", "android.intent.category.HOME");
        var home = AdbClient.Lines(result).LastOrDefault();
        if (home is not null && TryNormalize(home, out var normalized) &&
            !normalized.EndsWith("ResolverActivity", StringComparison.Ordinal))
            return normalized;
        return null;
    }

    private async Task<bool> QueryHome(string id, int user, string pkg, string expected, CancellationToken token)
    {
        var result = await Shell(id, token, "cmd", "package", "query-activities", "--brief", "--user", User(user),
            "-a", "android.intent.action.MAIN", "-c", "android.intent.category.HOME", "-p", pkg);
        return AdbClient.Lines(result).Count(line => TryNormalize(line, out var value) && value == expected) == 1;
    }

    // Parse only an unambiguous role-service dump for the selected Android
    // user. Empty string means an explicitly observed role with no holder;
    // null means unknown/ambiguous format or more than one holder.
    public static string? ParseHomeRole(string output, int user)
    {
        var sections = Regex.Split(output, @"(?m)^[ \t]*user_states=\{[ \t]*\r?$").Skip(1)
            .Where(section => Regex.IsMatch(section,
                @"(?m)^[ \t]*user_id=" + User(user) + @"[ \t]*\r?$")).ToArray();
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

    private async Task<string> ReadHomeRole(string id, int user, CancellationToken token) =>
        ParseHomeRole(await Shell(id, token, "dumpsys", "role"), user)
        ?? throw new InvalidOperationException("Android не подтвердил роль HOME; изменение заблокировано.");

    private async Task SetHome(string id, TvIdentity identity, string expected, CancellationToken token)
    {
        await Shell(id, token, "cmd", "package", "set-home-activity", "--user", User(identity.UserId), expected);
        string? actual = null;
        string? role = null;
        var expectedRole = expected.Split('/')[0];
        for (int attempt = 0; attempt < 5; attempt++)
        {
            actual = await ResolveHome(id, identity.UserId, token);
            role = await ReadHomeRole(id, identity.UserId, token);
            if (actual == expected && role == expectedRole) break;
            if (attempt < 4) await Task.Delay(TimeSpan.FromMilliseconds(500), token);
        }
        if (actual != expected || role != expectedRole)
            throw new InvalidOperationException($"Android не подтвердил HOME: ожидается {expected}, resolver={actual ?? "не определён"}, role={role ?? "не определена"}.");
        await VerifyIdentity(id, identity, token);
    }

    private async Task StartResolvedHome(string id, int user, string expected, CancellationToken token)
    {
        var resolved = await Shell(id, token, "cmd", "package", "resolve-activity", "--brief", "--user", User(user),
            "-a", "android.settings.SETTINGS");
        var component = AdbClient.Lines(resolved).LastOrDefault();
        if (component is null || !TryNormalize(component, out var settings) || settings == expected ||
            settings.EndsWith("ResolverActivity", StringComparison.Ordinal))
            throw new InvalidOperationException("Android не подтвердил компонент настроек для проверки HOME.");
        var response = await Shell(id, token, "am", "start", "--user", User(user), "-a", "android.settings.SETTINGS", "-n", settings);
        if (!AdbClient.Lines(response).Any(x => x.StartsWith("Starting: Intent", StringComparison.Ordinal)))
            throw new InvalidOperationException("Android не принял запуск настроек.");
        await CheckForeground(id, user, settings, token);
        await Shell(id, token, "input", "keyevent", "KEYCODE_HOME");
        await CheckForeground(id, user, expected, token);
    }

    private async Task StartAndCheck(string id, int user, string component, CancellationToken token, bool preview = false)
    {
        // ActivityManager's -W may hang even when the activity becomes visible.
        // Send once and require the actual resumed component, not just acceptance.
        var output = await Shell(id, token, "am", "start", "--user", User(user), "-a", "android.intent.action.MAIN",
            "-c", preview ? "android.intent.category.LEANBACK_LAUNCHER" : "android.intent.category.HOME", "-n", component);
        if (!AdbClient.Lines(output).Any(x => x.StartsWith("Starting: Intent", StringComparison.Ordinal)))
            throw new InvalidOperationException("Android не принял запуск домашнего экрана.");
        await CheckForeground(id, user, component, token);
    }

    private async Task CheckForeground(string id, int user, string component, CancellationToken token)
    {
        string[] observed = [];
        for (int attempt = 0; attempt < 20; attempt++)
        {
            var output = await Shell(id, token, "dumpsys", "activity", "activities");
            observed = ForegroundComponents(output, user);
            if (ForegroundMatches(output, user, component)) return;
            if (attempt < 19) await Task.Delay(750, token);
        }
        var actual = observed.Length == 0 ? "не определено" : string.Join(", ", observed.Take(4));
        throw new InvalidOperationException($"Экран не стал активным. Ожидался {component}, активное окно: {actual}. Проверьте системные диалоги на ТВ, затем повторите запуск.");
    }

    public static void VerifyHomePriorities(string output, string original, string target)
    {
        if (RequiresIsolation(output, original, target))
            throw new InvalidOperationException("Прошивка отдаёт приоритет штатному HOME. Роль сохранена.");
    }

    private static bool RequiresIsolation(string output, string original, string target)
    {
        if (!TryNormalize(original, out _) || !TryNormalize(target, out _))
            throw new InvalidOperationException("Android не подтвердил кандидатов HOME.");
        var candidates = CandidatePriority().Matches(output);
        int? PriorityOf(string component)
        {
            var package = component.Split('/')[0];
            var matches = candidates.Where(match => match.Groups[2].Value == package).ToArray();
            return matches.Length == 1 && int.TryParse(matches[0].Groups[1].Value, CultureInfo.InvariantCulture, out int priority)
                ? priority : null;
        }
        var originalPriority = PriorityOf(original);
        var targetPriority = PriorityOf(target);
        if (originalPriority is null || targetPriority is null)
            throw new InvalidOperationException("Приоритеты HOME недоступны. Роль сохранена.");
        return originalPriority > targetPriority;
    }

    public static string[] ForegroundComponents(string output, int user) =>
        AdbClient.Lines(output).Select(line => Resumed().Match(line))
            .Where(match => match.Success && match.Groups[1].Value == User(user))
            .Select(match => TryNormalize(match.Groups[2].Value, out var component) ? component : null)
            .OfType<string>().Distinct(StringComparer.Ordinal).ToArray();

    public static bool ForegroundMatches(string output, int user, string expected) =>
        ForegroundComponents(output, user) is [var component] && component == expected;

    public static bool TryNormalize(string input, out string component)
    {
        component = "";
        if (!ComponentPattern().IsMatch(input)) return false;
        int split = input.IndexOf('/');
        var package = input[..split];
        var activity = input[(split + 1)..];
        if (activity.StartsWith(package + ".", StringComparison.Ordinal)) activity = activity[package.Length..];
        component = $"{package}/{activity}";
        return true;
    }

    private async Task<string> Shell(string id, CancellationToken token, params string[] args)
    {
        var result = await adb.ReadAsync(id, token, args);
        var output = result.Output.Trim();
        if (!result.Success || AdbClient.Lines(output).Any(line =>
            line.StartsWith("Error", StringComparison.OrdinalIgnoreCase) ||
            line.StartsWith("Failure", StringComparison.OrdinalIgnoreCase) ||
            line.Contains("SecurityException", StringComparison.Ordinal)))
            throw new InvalidOperationException("ADB или Android отклонил операцию домашнего экрана.");
        return output;
    }

    private static string User(int id) => id.ToString(CultureInfo.InvariantCulture);

    [GeneratedRegex(@"\A[A-Za-z][A-Za-z0-9_]*(?:\.[A-Za-z][A-Za-z0-9_]*)*/\.?[A-Za-z_][A-Za-z0-9_.$]*\z")]
    private static partial Regex ComponentPattern();
    [GeneratedRegex(@"\A/data/app/[A-Za-z0-9_./~+=-]+/base\.apk\z")]
    private static partial Regex ApkPath();
    [GeneratedRegex(@"^(?:topResumedActivity|mResumedActivity)\s*[:=]\s*ActivityRecord\{[^\r\n]*?\bu([0-9]+)\s+([^\s}]+)")]
    private static partial Regex Resumed();
    [GeneratedRegex(@"(?m)^[ \t]*priority=(-?[0-9]+)\b[^\r\n]*\r?\n(?:(?![ \t]*priority=)[^\r\n]*\r?\n)*?[ \t]*packageName=([A-Za-z0-9_.]+)\b")]
    private static partial Regex CandidatePriority();
    [GeneratedRegex(@"(?m)^[ \t]*User 0:[^\r\n]*\binstalled=true\b[^\r\n]*\benabled=([0-9]+)\b")]
    private static partial Regex StockUserState();
}
