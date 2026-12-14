using System.IO;
using System.Windows;
using System.Windows.Input;
using Microsoft.Win32;

namespace H1R0.TV;

public sealed partial class MainViewModel
{
    private readonly RecoveryJournal journal = new(Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "H1R0", "TV Optimizer", "recovery.db"));
    private OptimizationPlan? plan;
    private AutomaticOptimizationPlan? automaticPlan;
    private RecoveryEntry? selectedRecovery;
    private string optimizationPackage = "";
    private int optimizationModeIndex;

    public int OptimizationModeIndex
    {
        get => optimizationModeIndex;
        set
        {
            if (Set(ref optimizationModeIndex, value)) ClearPlan();
        }
    }

    public ICommand PrepareOptimization { get; private set; } = null!;
    public ICommand ApplyOptimization { get; private set; } = null!;
    public ICommand PrepareAutomaticOptimization { get; private set; } = null!;
    public ICommand ApplyAutomaticOptimization { get; private set; } = null!;
    public ICommand RefreshRecovery { get; private set; } = null!;
    public ICommand RestoreChange { get; private set; } = null!;
    public ICommand RestoreLatest { get; private set; } = null!;
    public ICommand ExportRecovery { get; private set; } = null!;
    public ICommand ImportRecovery { get; private set; } = null!;

    public IReadOnlyList<RecoveryEntry> RecoveryItems { get; private set; } = [];
    public RecoveryEntry? SelectedRecovery
    {
        get => selectedRecovery;
        set
        {
            if (Set(ref selectedRecovery, value)) CommandManager.InvalidateRequerySuggested();
        }
    }

    public string OptimizationPackage
    {
        get => optimizationPackage;
        set
        {
            if (!Set(ref optimizationPackage, value)) return;
            ClearPlan();
        }
    }

    public string OptimizationPreview => plan is null ? "Введите идентификатор приложения из раздела «Приложения» и проверьте его." :
        $"ТВ: {plan.Identity.Manufacturer} {plan.Identity.Model} · {plan.DeviceId}\n" +
        $"Прошивка: {plan.Identity.Fingerprint}\nПользователь Android: {plan.Identity.UserId}\n" +
        $"Пакет: {plan.Package.Name}\n" +
        $"Исходное состояние: {(plan.Package.State == EnabledState.Default ? "по манифесту" : "явно включён")}\n" +
        "Действие: отключить пакет для указанного пользователя. Приложение перестанет запускаться до отката.";

    private bool ReadyForChange => CanUseAdb && SelectedDevice?.Ready == true;

    public string AutomaticOptimizationPreview => automaticPlan switch
    {
        null => "Проверьте выбранный ТВ по встроенному каталогу.",
        { Steps.Count: 0 } => "Для этой прошивки нет доступных подтверждённых действий.",
        var proposed => $"{proposed.Identity.Manufacturer} {proposed.Identity.Model} · {proposed.Identity.Fingerprint}\n" +
            $"Ревизия: {proposed.HardwareRevision ?? "не указана"} · Пользователь Android: {proposed.Identity.UserId}\n" +
            string.Join("\n\n", proposed.Steps.Select((step, index) =>
                $"{index + 1}. Отключить {step.Plan.Package.Name} · {(step.Rule.Risk == ProfileRisk.Low ? "низкий риск" : "средний риск")}\n" +
                $"{step.Rule.Purpose}\nПоследствия: {step.Rule.Consequence}\n" +
                $"Исходно: {(step.Plan.Package.State == EnabledState.Default ? "по манифесту" : "явно включён")}\n" +
                $"Зависимости: {string.Join(", ", step.Rule.Dependencies.DefaultIfEmpty("нет в профиле"))}\n" +
                $"Возврат: {step.Rule.Recovery}")) +
            "\nИсходное состояние каждого пакета сохраняется в журнале. При ошибке выполнение остановится."
    };

    private void InitializeOptimization()
    {
        PrepareAutomaticOptimization = new ActionCommand(_ => RunAsync(async token =>
        {
            ClearPlan();
            var target = SelectedDevice!.Id;
            var service = new OptimizationService(new AndroidPackageDevice(adb!), journal);
            var modeIndex = OptimizationModeIndex;
            var mode = modeIndex == 1 ? AutomaticOptimizationMode.Extended : AutomaticOptimizationMode.Safe;
            var proposed = await service.PlanAutomaticAsync(target, token, mode);
            if (SelectedDevice?.Id != target || OptimizationModeIndex != modeIndex)
                throw new InvalidOperationException("Устройство или режим изменились. Сформируйте план заново.");
            automaticPlan = proposed;
            Notify(nameof(AutomaticOptimizationPreview));
            CommandManager.InvalidateRequerySuggested();
            Status = proposed.Steps.Count == 0 ? AutomaticOptimizationPreview : "Проверьте план и подтвердите изменения.";
        }), _ => ReadyForChange && OptimizationModeIndex is 0 or 1);

        ApplyAutomaticOptimization = new ActionCommand(_ => RunAsync(async token =>
        {
            var confirmed = automaticPlan!;
            ClearPlan();
            SetReport(null);
            try
            {
                await new OptimizationService(new AndroidPackageDevice(adb!), journal).ApplyAutomaticAsync(confirmed, token);
                Status = $"Подтверждённых изменений: {confirmed.Steps.Count}. Исходные состояния сохранены в журнале.";
            }
            finally { LoadRecovery(); }
        }), _ => ReadyForChange && automaticPlan is { Steps.Count: > 0 } && SelectedDevice?.Id == automaticPlan.DeviceId);

        PrepareOptimization = new ActionCommand(_ => RunAsync(async token =>
        {
            ClearPlan();
            var target = SelectedDevice!.Id;
            var package = OptimizationPackage.Trim();
            var service = new OptimizationService(new AndroidPackageDevice(adb!), journal);
            var proposed = await service.PlanAsync(target, package, token);
            if (SelectedDevice?.Id != target || OptimizationPackage.Trim() != package || OptimizationModeIndex != 2)
                throw new InvalidOperationException("Устройство, пакет или режим изменились. Проверьте план повторно.");
            plan = proposed;
            Notify(nameof(OptimizationPreview));
            Status = "Проверьте план перед отключением.";
        }), _ => ReadyForChange && OptimizationModeIndex == 2 && !string.IsNullOrWhiteSpace(OptimizationPackage));

        ApplyOptimization = new ActionCommand(_ => RunAsync(async token =>
        {
            var confirmed = plan!;
            ClearPlan();
            try
            {
                await new OptimizationService(new AndroidPackageDevice(adb!), journal).ApplyAsync(confirmed, token);
                SetReport(null);
                Status = "Пакет отключён. Его исходное состояние сохранено в журнале.";
            }
            finally { LoadRecovery(); }
        }), _ => ReadyForChange && plan is not null && SelectedDevice?.Id == plan.DeviceId);

        RefreshRecovery = new ActionCommand(_ => RunAsync(_ =>
        {
            LoadRecovery();
            Status = $"Записей журнала: {RecoveryItems.Count}.";
            return Task.CompletedTask;
        }), _ => active is null);

        RestoreChange = new ActionCommand(_ => RunAsync(async token =>
        {
            var entry = SelectedRecovery!;
            var target = SelectedDevice!.Id;
            if (ConfirmRecovery(entry)) await RestoreAsync(target, entry, token);
            else Status = "Восстановление отменено.";
        }), _ => ReadyForChange && SelectedRecovery is { Status: not "restored" });

        RestoreLatest = new ActionCommand(_ => RunAsync(async token =>
        {
            var target = SelectedDevice!.Id;
            var identity = await new AndroidPackageDevice(adb!).IdentifyAsync(target, token);
            var entries = journal.LatestOptimization(identity);
            if (entries.Count == 0)
                throw new InvalidOperationException("Для этого телевизора и прошивки нет активных записей восстановления.");
            if (SelectedDevice?.Id != target) throw new InvalidOperationException("Выбор телевизора изменился.");
            var response = MessageBox.Show($"Восстановить в указанном порядке на {identity.Manufacturer} {identity.Model}, " +
                $"пользователь Android {identity.UserId}?\n\n" + string.Join("\n", entries.Select(entry => entry.Package.Name)),
                "Откат последней оптимизации", MessageBoxButton.YesNo, MessageBoxImage.Question, MessageBoxResult.No);
            if (response != MessageBoxResult.Yes) { Status = "Восстановление отменено."; return; }
            ClearPlan();
            SetReport(null);
            try
            {
                var service = new OptimizationService(new AndroidPackageDevice(adb!), journal);
                await service.RestoreLatestAsync(target, identity, entries.Select(entry => entry.Id).ToArray(), token);
                Status = $"Восстановлено исходных состояний: {entries.Count}.";
            }
            finally { LoadRecovery(); }
        }), _ => ReadyForChange);

        ExportRecovery = new ActionCommand(_ => RunAsync(async token =>
        {
            var dialog = new SaveFileDialog { Filter = "Журнал H1R0 (*.json)|*.json", FileName = $"h1r0-recovery-{DateTime.Now:yyyyMMdd-HHmmss}.json" };
            if (dialog.ShowDialog() != true) { Status = "Экспорт отменён."; return; }
            await journal.ExportAsync(dialog.FileName, token);
            Status = "Журнал экспортирован.";
        }), _ => active is null);

        ImportRecovery = new ActionCommand(_ => RunAsync(async token =>
        {
            var dialog = new OpenFileDialog { Filter = "Журнал H1R0 (*.json)|*.json", CheckFileExists = true };
            if (dialog.ShowDialog() != true) { Status = "Импорт отменён."; return; }
            var count = await journal.ImportAsync(dialog.FileName, token);
            LoadRecovery();
            Status = $"Добавлено записей для проверки: {count}.";
        }), _ => active is null);
    }

    private static bool ConfirmRecovery(RecoveryEntry entry) => MessageBox.Show(
        $"Восстановить {entry.Package.Name} на {entry.Identity.Manufacturer} {entry.Identity.Model} для пользователя Android {entry.Identity.UserId}?",
        "Восстановление", MessageBoxButton.YesNo, MessageBoxImage.Question, MessageBoxResult.No) == MessageBoxResult.Yes;

    private async Task RestoreAsync(string id, RecoveryEntry entry, CancellationToken token)
    {
        ClearPlan();
        try
        {
            await new OptimizationService(new AndroidPackageDevice(adb!), journal).RestoreAsync(id, entry.Id, token);
            SetReport(null);
            Status = "Исходное состояние пакета подтверждено.";
        }
        finally { LoadRecovery(); }
    }

    private void LoadRecovery()
    {
        var id = SelectedRecovery?.Id;
        RecoveryItems = journal.List();
        Notify(nameof(RecoveryItems));
        SelectedRecovery = RecoveryItems.FirstOrDefault(x => x.Id == id);
    }

    private void ClearPlan()
    {
        plan = null;
        automaticPlan = null;
        Notify(nameof(OptimizationPreview));
        Notify(nameof(AutomaticOptimizationPreview));
        CommandManager.InvalidateRequerySuggested();
    }
}
