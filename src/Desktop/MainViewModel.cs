using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Runtime.CompilerServices;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Threading;
using Microsoft.Win32;

namespace H1R0.TV;

public sealed partial class MainViewModel : INotifyPropertyChanged
{
    private readonly DispatcherTimer timer = new() { Interval = TimeSpan.FromSeconds(5) };
    private readonly LocalSettings settings = new(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
        "H1R0", "TV Optimizer", "settings.db"));
    private CancellationTokenSource? active;
    private AdbClient? adb;
    private bool closed;
    private bool updatingDevices;
    private (string Ip, string Port, string Id)? reconnectTarget;
    private int reconnectAttempts;
    private Device? selectedDevice;
    private Discovery? selectedService;
    private Report? report;
    private IReadOnlyList<DiagnosticSection> capabilitySections = [];
    private AndroidCapabilitySnapshot? capabilitySnapshot;
    private string? capabilityTarget;
    private DateTimeOffset nextCapabilityCheck;
    private string search = "";
    private string status = "Выберите официальные Android Platform Tools.";
    private string adbPath = "Путь к ADB не указан.";
    private string ip = "";
    private string port = "";
    private string pairPort = "";

    public event PropertyChangedEventHandler? PropertyChanged;
    public ICommand ChooseAdb { get; }
    public ICommand OpenTools { get; }
    public ICommand Refresh { get; }
    public ICommand Discover { get; }
    public ICommand Connect { get; }
    public ICommand Pair { get; }
    public ICommand Diagnose { get; }
    public ICommand DiagnoseCapabilities { get; }
    public ICommand Cancel { get; }

    public IReadOnlyList<Device> Devices { get; private set; } = [];
    public IReadOnlyList<Discovery> Services { get; private set; } = [];
    public IEnumerable<DiagnosticSection> Sections => capabilitySections.Concat(report?.Sections ?? []);
    public IEnumerable<PackageInfo> FilteredPackages => report?.Packages
        .Where(x => x.Name.Contains(Search.Trim(), StringComparison.OrdinalIgnoreCase)) ?? [];
    public string ReportOwner => report is null ? "Выберите устройство и соберите диагностику." :
        $"Отчёт · {SelectedDevice?.Label}";

    public string Status { get => status; private set => Set(ref status, value); }
    public string AdbPath { get => adbPath; private set => Set(ref adbPath, value); }
    public string Ip { get => ip; set => Set(ref ip, value); }
    public string Port { get => port; set => Set(ref port, value); }
    public string PairPort { get => pairPort; set => Set(ref pairPort, value); }
    public string Search
    {
        get => search;
        set { if (Set(ref search, value)) Notify(nameof(FilteredPackages)); }
    }

    public Device? SelectedDevice
    {
        get => selectedDevice;
        set
        {
            if (updatingDevices) return;
            var previous = selectedDevice;
            if (!Set(ref selectedDevice, value)) return;
            if (value is not null && value.Id != capabilityTarget) capabilityTarget = null;
            ClearCapabilities();
            nextCapabilityCheck = DateTimeOffset.MinValue;
            if (previous != value || value?.Ready != true)
            {
                SetReport(null);
                ClearPlan();
                ClearLauncherPreview();
                ClearPerformance();
                NetworkSections = [];
                ClearDnsPlan();
                FirmwareReview = "Выберите ТВ и источник профилей.";
                OtaReport = "Выберите локальный ZIP Android OTA.";
            }
            RefreshDashboard();
            CommandManager.InvalidateRequerySuggested();
        }
    }

    public Discovery? SelectedService
    {
        get => selectedService;
        set
        {
            if (!Set(ref selectedService, value) || value is null) return;
            var separator = value.Endpoint.LastIndexOf(':');
            Ip = value.Endpoint[..separator];
            if (value.Pairing) PairPort = value.Endpoint[(separator + 1)..];
            else Port = value.Endpoint[(separator + 1)..];
        }
    }

    public MainViewModel()
    {
        ChooseAdb = new ActionCommand(_ => RunAsync(SelectAdbAsync), _ => active is null);
        OpenTools = new ActionCommand(_ =>
        {
            try { Process.Start(new ProcessStartInfo("https://developer.android.com/tools/releases/platform-tools") { UseShellExecute = true }); }
            catch (Win32Exception) { Status = "Не удалось открыть браузер."; }
            return Task.CompletedTask;
        });
        Refresh = new ActionCommand(_ => RunAsync(token => RefreshAsync(token, true)), _ => CanUseAdb);
        Discover = new ActionCommand(_ => RunAsync(async token =>
        {
            Services = await adb!.DiscoverAsync(token);
            Notify(nameof(Services));
            Status = Services.Count == 0 ? "Службы mDNS не найдены. Проверьте сеть и отладку на ТВ." : $"Найдено служб mDNS: {Services.Count}.";
        }), _ => CanUseAdb);
        Connect = new ActionCommand(_ => RunAsync(async token =>
        {
            var ip = Ip;
            var port = Port;
            var endpoint = AdbClient.Endpoint(ip, port);
            await adb!.ConnectAsync(ip, port, token);
            reconnectTarget = (ip, port, endpoint);
            reconnectAttempts = 0;
            await RefreshAsync(token, false);
            var device = Devices.FirstOrDefault(x => x.Id == endpoint);
            if (device is not null) SelectedDevice = device;
            Status = device?.Label ?? "ADB подтвердил подключение. Дождитесь появления устройства в списке.";
        }), _ => CanUseAdb);
        Pair = new ActionCommand(parameter => RunAsync(async token =>
        {
            if (parameter is not PasswordBox box) return;
            var code = box.Password;
            box.Clear();
            await adb!.PairAsync(Ip, PairPort, code, token);
            await RefreshAsync(token, false);
            Status = "Сопряжение завершено. Если ТВ ещё отсутствует в списке, подключитесь через порт подключения.";
        }), _ => CanUseAdb);
        Diagnose = new ActionCommand(_ => RunAsync(async token =>
        {
            var device = SelectedDevice!;
            SetReport(null);
            var result = await new AndroidDiagnostics(adb!).CollectAsync(device, token);
            token.ThrowIfCancellationRequested();
            if (SelectedDevice?.Id != device.Id || SelectedDevice?.Ready != true)
            {
                Status = "Выбор устройства или его состояние изменилось. Запустите диагностику повторно.";
                return;
            }
            SetReport(result);
            Status = $"Диагностика завершена. Пакетов в отчёте: {result.Packages.Count}.";
        }), _ => CanUseAdb && SelectedDevice?.Ready == true);
        DiagnoseCapabilities = new ActionCommand(_ => RunAsync(async token =>
        {
            var device = SelectedDevice!;
            capabilityTarget = device.Id;
            await RefreshCapabilitiesAsync(token, force: true);
        }), _ => CanUseAdb && SelectedDevice?.Ready == true);
        Cancel = new ActionCommand(_ => { active?.Cancel(); return Task.CompletedTask; }, _ => active is not null);

        InitializeOptimization();
        InitializePerformance();

        timer.Tick += async (_, _) =>
        {
            if (CanUseAdb) await RunAsync(PollAsync, background: true);
        };
    }

    private bool CanUseAdb => adb is not null && active is null && !closed;

    public async void Start()
    {
        timer.Start();
        await RunAsync(async token =>
        {
            if (await settings.GetAdbPathAsync(token) is not { } path) return;
            SetAdb(path);
            await RefreshAsync(token, true);
        });
        await RunAsync(_ =>
        {
            LoadRecovery();
            return Task.CompletedTask;
        }, background: true);
    }
    public void Stop()
    {
        closed = true;
        timer.Stop();
        active?.Cancel();
    }

    private async Task SelectAdbAsync(CancellationToken token)
    {
        var dialog = new OpenFileDialog { Filter = "Android Debug Bridge (adb.exe)|adb.exe", CheckFileExists = true };
        if (dialog.ShowDialog() != true) { Status = "Выбор файла отменён."; return; }
        SetAdb(dialog.FileName);

        await settings.SetAdbPathAsync(dialog.FileName, token);
        await RefreshAsync(token, true);
    }

    private void SetAdb(string path)
    {
        adb = new AdbClient(new AdbProcess(path));
        capabilityTarget = null;
        ClearCapabilities();
        reconnectTarget = null;
        reconnectAttempts = 0;
        AdbPath = path;
        Devices = [];
        Services = [];
        SelectedDevice = null;
        SelectedService = null;
        Notify(nameof(Devices));
        Notify(nameof(Services));
    }

    private async Task RefreshAsync(CancellationToken token, bool announce)
    {
        var devices = await adb!.DevicesAsync(token);
        if (!Devices.SequenceEqual(devices))
        {
            var previousId = SelectedDevice?.Id;
            Devices = devices;
            updatingDevices = true;
            try { Notify(nameof(Devices)); }
            finally { updatingDevices = false; }
            SelectedDevice = Devices.FirstOrDefault(x => x.Id == previousId);
            Notify(nameof(SelectedDevice));
        }
        if (announce)
            Status = Devices.Count == 0 ? "Устройства отсутствуют. Проверьте подключение и отладку на ТВ." :
                $"Устройств в списке: {Devices.Count}. Выберите нужное ТВ.";
    }

    private async Task PollAsync(CancellationToken token)
    {
        await RefreshAsync(token, false);
        await CheckInterruptedHomeAsync(token);
        await RefreshCapabilitiesAsync(token);
        if (reconnectTarget is not { } target) return;
        var state = Devices.FirstOrDefault(x => x.Id == target.Id);
        if (state?.Ready == true) { reconnectAttempts = 0; return; }
        if (state is { State: not "offline" } || reconnectAttempts >= 3) return;
        if (SelectedDevice is not null && SelectedDevice.Id != target.Id) return;

        reconnectAttempts++;
        Status = $"Восстановление связи с {target.Id} · попытка {reconnectAttempts} из 3.";
        try { await adb!.ConnectAsync(target.Ip, target.Port, token); }
        catch (Exception ex) when (ex is InvalidOperationException or TimeoutException or IOException)
        {
            Status = reconnectAttempts >= 3
                ? "Три попытки переподключения не удались. Проверьте адрес и порт отладки на ТВ."
                : $"ТВ пока недоступен. Следующая попытка при обновлении списка ({reconnectAttempts} из 3).";
            return;
        }
        await RefreshAsync(token, false);
        if (SelectedDevice is not null && SelectedDevice.Id != target.Id) return;
        if (Devices.FirstOrDefault(x => x.Id == target.Id) is { Ready: true } recovered)
        {
            SelectedDevice = recovered;
            reconnectAttempts = 0;
            Status = $"Связь восстановлена · {recovered.Label}.";
        }
        else if (Devices.FirstOrDefault(x => x.Id == target.Id)?.State == "unauthorized")
            Status = "Подтвердите разрешение отладки на ТВ.";
        else if (reconnectAttempts >= 3)
            Status = "ADB не подтвердил готовность ТВ. Проверьте адрес и порт отладки на ТВ.";
    }

    private async Task RunAsync(Func<CancellationToken, Task> action, bool background = false)
    {
        if (active is not null || closed) return;
        using var operation = new CancellationTokenSource();
        active = operation;
        if (!background) Status = "Выполняется операция…";
        CommandManager.InvalidateRequerySuggested();
        try { await action(operation.Token); }
        catch (OperationCanceledException) { Status = "Операция отменена."; }
        catch (Exception ex) when (ex is System.Text.Json.JsonException or Microsoft.Data.Sqlite.SqliteException or IOException or InvalidDataException or ArgumentException or InvalidOperationException or TimeoutException or Win32Exception or UnauthorizedAccessException)
        {
            SetReport(null);
            Status = ex.Message;
        }
        finally
        {
            active = null;
            CommandManager.InvalidateRequerySuggested();
        }
    }

    private void SetReport(Report? value)
    {
        report = value;
        lastDiagnosticAt = value is null ? null : DateTimeOffset.Now;
        RefreshDashboard();
        Notify(nameof(Sections));
        Notify(nameof(FilteredPackages));
        Notify(nameof(ReportOwner));
        Notify(nameof(AiPreview));
        Notify(nameof(LocalDiagnosticSummary));
        Notify(nameof(PackageExplanation));
        AiResult = "";
    }

    private void SetCapabilities(IReadOnlyList<DiagnosticSection> value)
    {
        capabilitySections = value;
        Notify(nameof(Sections));
    }

    private void ClearCapabilities()
    {
        capabilitySnapshot = null;
        SetCapabilities([]);
    }

    private async Task RefreshCapabilitiesAsync(CancellationToken token, bool force = false)
    {
        if (SelectedDevice is not { Ready: true } device || device.Id != capabilityTarget ||
            (!force && DateTimeOffset.Now < nextCapabilityCheck)) return;
        nextCapabilityCheck = DateTimeOffset.Now.AddSeconds(30);
        var service = new AndroidCapabilities(adb!);
        try
        {
            if (!force && capabilitySnapshot is { } current &&
                await service.IsFirmwareCurrentAsync(device, current, token)) return;
            ClearCapabilities();
            var snapshot = await service.CollectAsync(device, token);
            if (SelectedDevice != device) return;
            capabilitySnapshot = snapshot;
            SetCapabilities(DescribeCapabilities(snapshot));
            if (force) Status = "Проверка возможностей завершена.";
        }
        catch (Exception ex) when (ex is InvalidOperationException or TimeoutException or IOException)
        {
            ClearCapabilities();
            if (force) Status = ex.Message;
        }
        catch (OperationCanceledException)
        {
            ClearCapabilities();
            if (token.IsCancellationRequested) throw;
            if (force) Status = "Проверка возможностей превысила допустимое время.";
        }
        finally
        {
            nextCapabilityCheck = DateTimeOffset.Now.AddSeconds(30);
        }
    }

    private static DiagnosticSection[] DescribeCapabilities(AndroidCapabilitySnapshot snapshot)
    {
        var limits = snapshot.IdentityObserved ? "Идентификация наблюдалась" : "Идентификация неполная";
        var methods = snapshot.Routes.ToDictionary(route => route.Feature, route => route.Method);
        return [
            new("Проверка возможностей ADB", $"{DateTimeOffset.Now:g} · {limits}"),
            new("Производитель и модель", snapshot.Model is { } model ? $"{snapshot.Manufacturer} {model}".Trim() : null),
            new("Версия Android", snapshot.AndroidVersion is { } version ? $"{version} · API {snapshot.Sdk}" : null),
            new("Прошивка", snapshot.BuildDisplay),
            new("Build fingerprint", snapshot.Fingerprint),
            new("Продукт и код устройства", string.Join(" / ", new[] { snapshot.ProductName, snapshot.ProductDevice }.OfType<string>())),
            new("Аппаратная ревизия", snapshot.HardwareRevision),
            new("Главный экран", snapshot.ResolvedHome is { } home ? $"{home} ({snapshot.HomeResolver})" : null),
            .. snapshot.Capabilities.Select(item => new DiagnosticSection(item.Name, item.Evidence switch
            {
                CapabilityEvidence.ObservedRead => methods.TryGetValue(item.Name, out var method)
                    ? $"Чтение подтверждено · {method}" : "Чтение подтверждено",
                CapabilityEvidence.AdvertisedOnly => "Синтаксис указан в справке",
                _ => "Возможность не подтверждена"
            }))
        ];
    }

    private bool Set<T>(ref T field, T value, [CallerMemberName] string? name = null)
    {
        if (EqualityComparer<T>.Default.Equals(field, value)) return false;
        field = value;
        Notify(name);
        return true;
    }

    private void Notify([CallerMemberName] string? name = null) =>
        PropertyChanged?.Invoke(this, new(name));

    private sealed class ActionCommand(Func<object?, Task> execute, Predicate<object?>? canExecute = null) : ICommand
    {
        public event EventHandler? CanExecuteChanged
        {
            add => CommandManager.RequerySuggested += value;
            remove => CommandManager.RequerySuggested -= value;
        }

        public bool CanExecute(object? parameter) => canExecute?.Invoke(parameter) ?? true;
        public async void Execute(object? parameter) => await execute(parameter);
    }
}
