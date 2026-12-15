using System.Diagnostics;
using System.IO;
using System.Windows;
using System.Windows.Input;
using Microsoft.Win32;

namespace H1R0.TV;

public sealed partial class MainViewModel
{
    private AndroidApkTools? apkTools;
    private readonly AndroidAppHistory apkHistory = new(Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "H1R0", "TV Optimizer", "apk-history.db"));
    private AndroidAppPlan? appPlan;
    private string? downloadedHapp;
    private ICommand? inspectApp, installApp, downloadHapp, openHapp, vpnHelp, openVpnSettings;
    private string appManagerReport = "Выберите локальный APK или APKS. Для проверки нужны Android SDK Build Tools и JDK.";

    public string AppManagerReport { get => appManagerReport; private set => Set(ref appManagerReport, value); }

    public ICommand InspectApp => inspectApp ??= new ActionCommand(_ => RunAsync(async token =>
    {
        appPlan = null;
        var dialog = new OpenFileDialog { Filter = "Android APK и APKS|*.apk;*.apks", CheckFileExists = true,
            FileName = downloadedHapp is null ? "" : Path.GetFileName(downloadedHapp),
            InitialDirectory = downloadedHapp is null ? "" : Path.GetDirectoryName(downloadedHapp) };
        if (dialog.ShowDialog() != true) return;
        var tools = apkTools ??= ChooseApkTools();
        if (tools is null) return;
        var target = SelectedDevice!;
        var plan = await new AndroidAppManager(adb!, journal, tools, apkHistory).PrepareAsync(target, dialog.FileName, token);
        if (SelectedDevice != target) return;
        if (plan.Sha256 == OfficialAndroidApps.HappSha256 &&
            (plan.Package != OfficialAndroidApps.HappPackage || plan.Signers != OfficialAndroidApps.HappSigner))
            throw new InvalidDataException("Пакет или сертификат официального APK Happ отличается от ожидаемого.");
        appPlan = plan;
        AppManagerReport = $"ТВ {plan.Target.Model} · Android API {plan.DeviceSdk}\n{plan.Package} · версия {plan.Version} · " +
            $"установлено: {plan.InstalledVersion?.ToString() ?? "нет"}\nminSdk {plan.MinSdk} · ABI {plan.Abi} · частей {plan.PartCount}\n" +
            $"SHA-256 файла: {plan.Sha256}\nSHA-256 сертификата: {plan.Signers}";
        Status = "APK проверен. Сверьте источник и подтвердите установку.";
    }), _ => ReadyForChange);

    public ICommand InstallApp => installApp ??= new ActionCommand(_ => RunAsync(async token =>
    {
        var target = SelectedDevice!;
        if (appPlan is not { } plan || apkTools is null) return;
        if (MessageBox.Show($"Установить {plan.Package} версии {plan.Version} на {target.Label}?",
            "Подтверждение установки APK", MessageBoxButton.YesNo, MessageBoxImage.Question, MessageBoxResult.No) != MessageBoxResult.Yes) return;
        appPlan = null;
        await new AndroidAppManager(adb!, journal, apkTools, apkHistory).InstallAsync(target, plan, token);
        AppManagerReport = $"Android подтвердил установку {plan.Package} версии {plan.Version}.";
        Status = "Установка завершена.";
    }), _ => ReadyForChange && appPlan is not null && SelectedDevice?.Id == appPlan.DeviceId);

    public ICommand DownloadHapp => downloadHapp ??= new ActionCommand(_ => RunAsync(async token =>
    {
        var dialog = new SaveFileDialog { Filter = "Android APK|*.apk", FileName = $"Happ-{OfficialAndroidApps.HappVersion}.apk" };
        if (dialog.ShowDialog() != true) return;
        try { await OfficialAndroidApps.DownloadHappAsync(dialog.FileName, token); }
        catch (System.Net.Http.HttpRequestException) { throw new IOException("Официальный источник Happ недоступен. Повторите загрузку позже."); }
        downloadedHapp = dialog.FileName;
        AppManagerReport = $"Happ {OfficialAndroidApps.HappVersion} скачан, SHA-256 совпал. Выберите «Проверить APK или APKS» перед установкой.";
        Status = "Загрузка завершена.";
    }), _ => active is null);

    public ICommand OpenHapp => openHapp ??= new ActionCommand(_ => RunAsync(async token =>
    {
        await OfficialAndroidApps.OpenHappAsync(adb!, SelectedDevice!, token);
        AppManagerReport = "Управляйте подключением через интерфейс Happ на ТВ. Android запросит VPN-разрешение штатным диалогом. " +
            "Перед запуском второго клиента отключите первый в его интерфейсе. Состояние интернета проверьте на вкладке «Сеть».";
        Status = "Android подтвердил запуск Happ.";
    }), _ => ReadyForChange);

    public ICommand VpnHelp => vpnHelp ??= new ActionCommand(_ => RunAsync(_ =>
    {
        Process.Start(new ProcessStartInfo(OfficialAndroidApps.HappHelp) { UseShellExecute = true });
        return Task.CompletedTask;
    }), _ => active is null);

    public ICommand OpenVpnSettings => openVpnSettings ??= new ActionCommand(_ => RunAsync(async token =>
    {
        await OfficialAndroidApps.OpenVpnSettingsAsync(adb!, SelectedDevice!, token);
        Status = "Открыты штатные настройки VPN на ТВ.";
    }), _ => ReadyForChange);

    private static AndroidApkTools? ChooseApkTools()
    {
        var aapt = new OpenFileDialog { Title = "Выберите aapt2.exe из Android SDK Build Tools",
            Filter = "Android SDK aapt2|aapt2.exe", CheckFileExists = true };
        if (aapt.ShowDialog() != true) return null;
        var jar = Path.Combine(Path.GetDirectoryName(aapt.FileName)!, "lib", "apksigner.jar");
        if (!File.Exists(jar)) throw new InvalidDataException("В выбранном комплекте Android Build Tools отсутствует lib/apksigner.jar.");
        var java = new OpenFileDialog { Title = "Выберите java.exe из установленного JDK",
            Filter = "Java|java.exe", CheckFileExists = true };
        return java.ShowDialog() == true ? new(aapt.FileName, java.FileName, jar) : null;
    }
}
