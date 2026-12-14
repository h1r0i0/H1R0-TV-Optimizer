using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace H1R0.TV;

public sealed record HomePreview(string DeviceId, TvIdentity Identity, string Original, string ApkSha256);

public sealed partial class HomeSwitcher(AdbClient adb, RecoveryJournal journal, string recoveryFolder)
{
    public const string LauncherPackage = "org.h1r0.tv.launcher";
    public const string LauncherComponent = LauncherPackage + "/.HomeActivity";
    private const string VerifiedFingerprint = "google/sdk_google_atv64_x86_64/emu64xa:16/BT2A.260319.001/15058170:user/dev-keys";
    private readonly AndroidPackageDevice android = new(adb);

    public async Task InstallAsync(string id, string path, CancellationToken token)
    {
        if (!Path.IsPathFullyQualified(path) || !Path.GetExtension(path).Equals(".apk", StringComparison.OrdinalIgnoreCase) ||
            !File.Exists(path) || new FileInfo(path).Length is <= 0 or > 512L * 1024 * 1024)
            throw new ArgumentException("Выберите локальный APK размером до 512 МиБ.");
        var identity = await android.IdentifyAsync(id, token);
        var result = await adb.InstallAsync(id, identity.UserId, path, token);
        await VerifyIdentity(id, identity, token);
        if (!result.Success || !AdbClient.Lines(result.Output).Contains("Success"))
            throw new InvalidOperationException("Android не подтвердил установку APK. Проверьте формат, совместимость и наличие предыдущей версии.");
    }

    public async Task<HomePreview> PreviewAsync(string id, string apkPath, CancellationToken token)
    {
        using var gate = journal.Lock();
        var identity = await EligibleIdentity(id, token);
        if (File.Exists(RecoveryPath(identity)))
            throw new InvalidOperationException("Сначала завершите сохранённое восстановление домашнего экрана.");
        var original = await CurrentHome(id, identity.UserId, token);
        await CheckStock(id, identity, original, token);
        var hash = await HashFile(apkPath, token);
        await CheckLauncher(id, identity, hash, token);
        // Preview as an ordinary TV app. A HOME-category launch before selecting
        // the default HOME may be replaced by Android with the current stock home.
        await StartAndCheck(id, identity.UserId, LauncherComponent, token, preview: true);
        return new(id, identity, original, hash);
    }

    public async Task ActivateAsync(HomePreview preview, CancellationToken token)
    {
        using var gate = journal.Lock();
        var identity = await EligibleIdentity(preview.DeviceId, token);
        if (identity != preview.Identity || await CurrentHome(preview.DeviceId, identity.UserId, token) != preview.Original)
            throw new InvalidOperationException("Телевизор, пользователь или штатный HOME изменился. Повторите пробный запуск.");
        var path = RecoveryPath(identity);
        if (File.Exists(path)) throw new InvalidOperationException("Сначала завершите ожидающее восстановление.");
        await CheckStock(preview.DeviceId, identity, preview.Original, token);
        await CheckLauncher(preview.DeviceId, identity, preview.ApkSha256, token);
        var candidates = await Shell(preview.DeviceId, token, "cmd", "package", "query-activities", "--user", User(identity.UserId),
            "-a", "android.intent.action.MAIN", "-c", "android.intent.category.HOME");
        VerifyHomePriorities(candidates, preview.Original, LauncherComponent);
        await CheckForeground(preview.DeviceId, identity.UserId, LauncherComponent, token);
        await VerifyIdentity(preview.DeviceId, identity, token);
        token.ThrowIfCancellationRequested();

        Directory.CreateDirectory(recoveryFolder);
        var temporary = path + ".tmp";
        var snapshot = JsonSerializer.SerializeToUtf8Bytes(preview);
        using (var file = new FileStream(temporary, FileMode.Create, FileAccess.Write, FileShare.None))
        {
            file.Write(snapshot);
            file.Flush(flushToDisk: true);
        }
        File.Move(temporary, path);
        try
        {
            await SetHome(preview.DeviceId, identity, LauncherComponent, token);
            await StartResolvedHome(preview.DeviceId, identity.UserId, LauncherComponent, token);
        }
        catch (Exception exception) when (exception is InvalidOperationException or TimeoutException or OperationCanceledException or IOException)
        {
            using var deadline = new CancellationTokenSource(TimeSpan.FromSeconds(30));
            try { await RestoreCore(preview.DeviceId, preview, path, deadline.Token); }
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
        var identity = await EligibleIdentity(id, token);
        var path = RecoveryPath(identity);
        if (!File.Exists(path)) throw new InvalidOperationException("Для этого устройства и пользователя нет сохранённой смены HOME.");
        if (new FileInfo(path).Length > 8192) throw new InvalidDataException("Запись восстановления HOME повреждена.");
        var snapshot = JsonSerializer.Deserialize<HomePreview>(await File.ReadAllBytesAsync(path, token))
            ?? throw new InvalidDataException("Запись восстановления HOME повреждена.");
        await RestoreCore(id, snapshot, path, token);
    }

    private async Task RestoreCore(string id, HomePreview snapshot, string path, CancellationToken token)
    {
        var identity = await EligibleIdentity(id, token);
        if (identity != snapshot.Identity)
            throw new InvalidOperationException("Устройство, прошивка или пользователь не совпадают с записью восстановления.");
        await CheckStock(id, identity, snapshot.Original, token);
        var current = await ResolveHome(id, identity.UserId, token);
        if (current is not null && current != snapshot.Original && current != LauncherComponent)
            throw new InvalidOperationException("HOME изменён вне H1R0. Выберите штатный экран в настройках Android.");
        // The resolver can still show stock even after Android accepted a different HOME role.
        await SetHome(id, identity, snapshot.Original, token);
        await StartResolvedHome(id, identity.UserId, snapshot.Original, token);
        await VerifyIdentity(id, identity, token);
        File.Delete(path);
    }

    private async Task<TvIdentity> EligibleIdentity(string id, CancellationToken token)
    {
        var identity = await android.IdentifyAsync(id, token);
        if (identity.Fingerprint != VerifiedFingerprint || identity.Manufacturer != "Google" ||
            identity.Model != "sdk_google_atv64_x86_64")
            throw new InvalidOperationException("Смена HOME в этой версии проверена только на профиле Android TV Emulator API 36.");
        return identity;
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
        var paths = AdbClient.Lines(await Shell(id, token, "pm", "path", "--user", User(identity.UserId), LauncherPackage));
        if (paths.Length != 1 || !paths[0].StartsWith("package:", StringComparison.Ordinal) ||
            !ApkPath().IsMatch(paths[0][8..]))
            throw new InvalidOperationException("Установите APK H1R0 Launcher из комплекта 0.5 Beta.");
        var actual = (await Shell(id, token, "sha256sum", paths[0][8..])).Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries);
        if (actual.Length != 2 || !string.Equals(actual[0], expectedHash, StringComparison.OrdinalIgnoreCase) ||
            !await QueryHome(id, identity.UserId, LauncherPackage, LauncherComponent, token))
            throw new InvalidOperationException("Установленный HOME не совпадает с Launcher APK из комплекта.");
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

    private async Task SetHome(string id, TvIdentity identity, string expected, CancellationToken token)
    {
        await Shell(id, token, "cmd", "package", "set-home-activity", "--user", User(identity.UserId), expected);
        string? actual = null;
        for (int attempt = 0; attempt < 5; attempt++)
        {
            actual = await ResolveHome(id, identity.UserId, token);
            if (actual == expected) break;
            if (attempt < 4) await Task.Delay(TimeSpan.FromMilliseconds(500), token);
        }
        if (actual != expected)
            throw new InvalidOperationException($"Android не подтвердил выбранный HOME. Ожидался {expected}, фактически: {actual ?? "не определён"}.");
        await VerifyIdentity(id, identity, token);
    }

    private async Task StartResolvedHome(string id, int user, string expected, CancellationToken token)
    {
        await Shell(id, token, "input", "keyevent", "KEYCODE_HOME");
        await CheckForeground(id, user, expected, token);
    }

    private async Task StartAndCheck(string id, int user, string component, CancellationToken token, bool preview = false)
    {
        var output = await Shell(id, token, "am", "start", "-W", "--user", User(user), "-a", "android.intent.action.MAIN",
            "-c", preview ? "android.intent.category.LEANBACK_LAUNCHER" : "android.intent.category.HOME", "-n", component);
        if (!AdbClient.Lines(output).Contains("Status: ok"))
            throw new InvalidOperationException("Android не подтвердил запуск домашнего экрана.");
        await CheckForeground(id, user, component, token);
    }

    private async Task CheckForeground(string id, int user, string component, CancellationToken token)
    {
        for (int attempt = 0; attempt < 4; attempt++)
        {
            var output = await Shell(id, token, "dumpsys", "activity", "activities");
            if (ForegroundMatches(output, user, component)) return;
            if (attempt < 3) await Task.Delay(350, token);
        }
        throw new InvalidOperationException("Домашний экран не стал активным. Откройте пробный запуск и проверьте пульт.");
    }

    public static void VerifyHomePriorities(string output, string original, string target)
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
        if (originalPriority > targetPriority)
            throw new InvalidOperationException($"Прошивка отдаёт приоритет штатному HOME ({originalPriority} против {targetPriority}). Роль сохранена.");
    }

    public static bool ForegroundMatches(string output, int user, string expected) =>
        AdbClient.Lines(output).Any(line =>
        {
            var match = Resumed().Match(line);
            return match.Success && match.Groups[1].Value == User(user) &&
                TryNormalize(match.Groups[2].Value, out var component) && component == expected;
        });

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
}
