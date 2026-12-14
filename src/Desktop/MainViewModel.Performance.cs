using System.Windows.Input;

namespace H1R0.TV;

public sealed partial class MainViewModel
{
    private PerformanceSnapshot? baseline;
    private PerformanceSnapshot? repeat;
    private string performanceNote = "Выберите ТВ и сделайте исходный замер.";
    private AppLaunchSnapshot? launchBaseline;
    private AppLaunchSnapshot? launchRepeat;
    private string launchPackage = "";
    private ICommand? startLaunchBaseline;
    private ICommand? startLaunchRepeat;

    public string LaunchPackage
    {
        get => launchPackage;
        set
        {
            if (Set(ref launchPackage, value)) ClearLaunchComparison();
        }
    }

    public string LaunchComparison => launchBaseline is not { } before ? "Выберите идентификатор ТВ-приложения." :
        launchRepeat is not { } after
            ? $"{before.Component} · {before.State} · {before.Metric}\nДо: {before.Milliseconds:0} мс."
            : $"{before.Component} · {before.State} · {before.Metric}\nДо: {before.Milliseconds:0} мс · " +
              $"После: {after.Milliseconds:0} мс · Разница: {after.Milliseconds - before.Milliseconds:+0;-0;0} мс.";
    public double LaunchBeforeBar => RelativeLaunchBar(launchBaseline);
    public double LaunchAfterBar => RelativeLaunchBar(launchRepeat);

    public ICommand CaptureLaunchBaseline => startLaunchBaseline ??= LaunchCommand(compare: false);
    public ICommand CaptureLaunchRepeat => startLaunchRepeat ??= LaunchCommand(compare: true);

    private ICommand LaunchCommand(bool compare) => new ActionCommand(_ => RunAsync(async token =>
    {
        var id = SelectedDevice!.Id;
        var package = LaunchPackage.Trim();
        var original = launchBaseline;
        var sample = await new PerformanceSampler(adb!).CaptureAppLaunchAsync(id, package, token);
        if (SelectedDevice?.Id != id || LaunchPackage.Trim() != package || original != launchBaseline)
            throw new InvalidOperationException("Приложение или устройство изменилось во время замера.");
        if (compare)
        {
            if (!PerformanceSampler.Comparable(original!, sample))
                throw new InvalidOperationException("Версия приложения, тип запуска или метрика изменились. Сравнение недоступно.");
            launchRepeat = sample;
        }
        else
        {
            launchBaseline = sample;
            launchRepeat = null;
        }
        RefreshLaunchComparison();
        Status = "Медиана трёх сопоставимых запусков сохранена.";
    }), _ => ReadyForChange && !string.IsNullOrWhiteSpace(LaunchPackage) && (!compare || launchBaseline is not null));

    private double RelativeLaunchBar(AppLaunchSnapshot? value) => value is null ? 0 :
        100 * value.Milliseconds / Math.Max(launchBaseline?.Milliseconds ?? 0, launchRepeat?.Milliseconds ?? 0);

    private void ClearLaunchComparison()
    {
        launchBaseline = null;
        launchRepeat = null;
        RefreshLaunchComparison();
    }

    private void RefreshLaunchComparison()
    {
        Notify(nameof(LaunchComparison));
        Notify(nameof(LaunchBeforeBar));
        Notify(nameof(LaunchAfterBar));
        CommandManager.InvalidateRequerySuggested();
    }

    public ICommand CaptureBaseline { get; private set; } = null!;
    public ICommand CaptureRepeat { get; private set; } = null!;
    public ICommand ResetPerformance { get; private set; } = null!;
    public string PerformanceNote { get => performanceNote; private set => Set(ref performanceNote, value); }
    public IReadOnlyList<PerformanceDelta> PerformanceRows => baseline is null ? [] :
        PerformanceSampler.Compare(baseline, repeat ?? baseline).Select(row =>
            repeat is null ? row with { After = "—", Change = "—" } : row).ToArray();

    private void InitializePerformance()
    {
        CaptureBaseline = new ActionCommand(_ => RunAsync(async token =>
        {
            var target = SelectedDevice!.Id;
            var result = await new PerformanceSampler(adb!).CaptureAsync(target, token);
            if (SelectedDevice?.Id != target)
                throw new InvalidOperationException("Выбор ТВ изменился. Повторите замер.");
            baseline = result;
            repeat = null;
            PerformanceNote = $"Исходный замер · {result.CapturedAt.LocalDateTime:g} · {result.Identity.Model}.";
            Notify(nameof(PerformanceRows));
            Status = "Исходный замер сохранён в текущем сеансе.";
        }), _ => ReadyForChange);
        CaptureRepeat = new ActionCommand(_ => RunAsync(async token =>
        {
            var original = baseline!;
            var target = SelectedDevice!.Id;
            var result = await new PerformanceSampler(adb!).CaptureAsync(target, token);
            if (SelectedDevice?.Id != target || baseline != original)
                throw new InvalidOperationException("Выбор ТВ или исходный замер изменились.");
            PerformanceSampler.Compare(original, result);
            repeat = result;
            PerformanceNote = $"До: {original.CapturedAt.LocalDateTime:g} · После: {result.CapturedAt.LocalDateTime:g} · {result.Identity.Model}.";
            Notify(nameof(PerformanceRows));
            Status = "Сравнение готово. Разница не доказывает причинную связь с оптимизацией.";
        }), _ => ReadyForChange && baseline is not null);
        ResetPerformance = new ActionCommand(_ =>
        {
            ClearPerformance();
            return Task.CompletedTask;
        }, _ => active is null && (baseline is not null || launchBaseline is not null));
    }

    private void ClearPerformance()
    {
        baseline = null;
        repeat = null;
        PerformanceNote = "Выберите ТВ и сделайте исходный замер.";
        Notify(nameof(PerformanceRows));
        ClearLaunchComparison();
    }
}
