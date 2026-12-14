using System.IO;
using System.Windows;
using System.Windows.Input;
using Microsoft.Win32;

namespace H1R0.TV;

public sealed partial class MainViewModel
{
    private static readonly string BundledLauncher = Path.Combine(AppContext.BaseDirectory, "H1R0-Launcher.apk");
    private HomePreview? launcherPreview;
    private string launcherSummary = "Выберите устройство. Для пробного запуска установите H1R0 Launcher из комплекта.";

    public string LauncherSummary { get => launcherSummary; private set => Set(ref launcherSummary, value); }

    private ICommand? installBundled, installExternal, openLauncherApp, previewHome, activateHome, restoreHome;
    public ICommand InstallBundledLauncher => installBundled ??= new ActionCommand(
        _ => RunAsync(token => InstallLauncherAsync(bundled: true, token)), _ => ReadyForChange && File.Exists(BundledLauncher));
    public ICommand InstallExternalApk => installExternal ??= new ActionCommand(
        _ => RunAsync(token => InstallLauncherAsync(bundled: false, token)), _ => ReadyForChange);
    public ICommand OpenLauncherApp => openLauncherApp ??= new ActionCommand(_ => RunAsync(async token =>
    {
        ClearLauncherPreview();
        var id = SelectedDevice!.Id;
        await CreateHomeSwitcher().OpenAppAsync(id, BundledLauncher, token);
        if (SelectedDevice?.Id != id) throw new InvalidOperationException("Выбор устройства изменился.");
        LauncherSummary = "H1R0 Launcher открыт как обычное приложение. Штатный HOME не менялся. Для возврата нажмите HOME на пульте.";
        Status = "Обычный запуск подтверждён через ADB.";
    }), _ => ReadyForChange && File.Exists(BundledLauncher));

    public ICommand PreviewHome => previewHome ??= new ActionCommand(_ => RunAsync(async token =>
    {
        ClearLauncherPreview();
        var id = SelectedDevice!.Id;
        var preview = await CreateHomeSwitcher().PreviewAsync(id, BundledLauncher, token);
        if (SelectedDevice?.Id != id) throw new InvalidOperationException("Выбор устройства изменился.");
        launcherPreview = preview;
        LauncherSummary = $"Устройство: {preview.Identity.Model} · {id}\nИсходный HOME: {preview.Original}\n" +
            "H1R0 Launcher открыт в пробном режиме. Проверьте кнопки пульта и оставьте экран открытым для подтверждения.";
        Status = "Пробный запуск подтверждён через ADB.";
    }), _ => ReadyForChange && File.Exists(BundledLauncher));

    public ICommand ActivateHome => activateHome ??= new ActionCommand(_ => RunAsync(async token =>
    {
        var preview = launcherPreview!;
        if (MessageBox.Show("Назначить H1R0 главным экраном, если это поддерживается прошивкой? Обычная сборка не отключает штатный лаунчер.",
                "Смена HOME", MessageBoxButton.YesNo, MessageBoxImage.Warning, MessageBoxResult.No) != MessageBoxResult.Yes)
        {
            Status = "Смена HOME отменена.";
            return;
        }
        ClearLauncherPreview();
        await CreateHomeSwitcher().ActivateAsync(preview, token);
        LauncherSummary = $"H1R0 Launcher выбран как HOME. Исходное состояние {preview.Original} сохранено в журнале. Используйте возврат штатного HOME.";
        Status = "Домашний экран переключён.";
    }), _ => ReadyForChange && launcherPreview is not null && SelectedDevice?.Id == launcherPreview.DeviceId);

    public ICommand RestoreHome => restoreHome ??= new ActionCommand(_ => RunAsync(async token =>
    {
        var id = SelectedDevice!.Id;
        if (MessageBox.Show("Вернуть сохранённый штатный домашний экран на выбранном устройстве?", "Домашний экран",
                MessageBoxButton.YesNo, MessageBoxImage.Question, MessageBoxResult.No) != MessageBoxResult.Yes)
        {
            Status = "Восстановление отменено.";
            return;
        }
        ClearLauncherPreview();
        await CreateHomeSwitcher().RestoreAsync(id, token);
        LauncherSummary = "Штатный домашний экран восстановлен и запущен.";
        Status = LauncherSummary;
    }), _ => ReadyForChange);

    private static readonly string HomeRecoveryFolder = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "H1R0", "TV Optimizer", "home");
    private DateTimeOffset nextHomeRecoveryAttempt = DateTimeOffset.MinValue;
    private async Task CheckInterruptedHomeAsync(CancellationToken token)
    {
        var id = SelectedDevice is { Ready: true } selected ? selected.Id : null;
        if (id != "emulator-5554") { nextHomeRecoveryAttempt = DateTimeOffset.MinValue; return; }
        if (DateTimeOffset.UtcNow < nextHomeRecoveryAttempt || !Directory.Exists(HomeRecoveryFolder) ||
            !Directory.EnumerateFiles(HomeRecoveryFolder, "*.json").Any()) return;
        // Rate-limit the retry instead of permanently suppressing recovery after
        // an interrupted ADB command or a transient journal-lock failure.
        nextHomeRecoveryAttempt = DateTimeOffset.UtcNow.AddSeconds(30);
        if (await CreateHomeSwitcher().RecoverPendingAsync(id, token) && SelectedDevice?.Id == id)
        {
            ClearLauncherPreview();
            LauncherSummary = "Незавершённая смена HOME отменена; исходный экран восстановлен.";
            Status = LauncherSummary;
        }
    }

    private HomeSwitcher CreateHomeSwitcher() => new(adb!, journal, HomeRecoveryFolder);

    private async Task InstallLauncherAsync(bool bundled, CancellationToken token)
    {
        var id = SelectedDevice!.Id;
        var path = BundledLauncher;
        if (!bundled)
        {
            var dialog = new OpenFileDialog { Filter = "Приложение Android (*.apk)|*.apk", CheckFileExists = true };
            if (dialog.ShowDialog() != true)
            {
                Status = "Установка отменена.";
                return;
            }
            path = dialog.FileName;
        }
        if (MessageBox.Show($"Установить {Path.GetFileName(path)} на {SelectedDevice!.Label}?", "Установка APK",
                MessageBoxButton.YesNo, MessageBoxImage.Question, MessageBoxResult.No) != MessageBoxResult.Yes)
        {
            Status = "Установка отменена.";
            return;
        }
        ClearLauncherPreview();
        await CreateHomeSwitcher().InstallAsync(id, path, token);
        LauncherSummary = "Android подтвердил установку. Для H1R0 Launcher из комплекта доступен пробный запуск.";
        Status = "APK установлен.";
    }

    private void ClearLauncherPreview()
    {
        launcherPreview = null;
        LauncherSummary = "Для смены HOME начните с пробного запуска. Для возврата используйте сохранённую запись.";
        CommandManager.InvalidateRequerySuggested();
    }
}
