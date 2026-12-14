using System.Windows.Input;

namespace H1R0.TV;

public sealed partial class MainViewModel
{
    private PerformanceSnapshot? baseline;
    private PerformanceSnapshot? repeat;
    private string performanceNote = "Выберите ТВ и сделайте исходный замер.";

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
        }, _ => active is null && baseline is not null);
    }

    private void ClearPerformance()
    {
        baseline = null;
        repeat = null;
        PerformanceNote = "Выберите ТВ и сделайте исходный замер.";
        Notify(nameof(PerformanceRows));
    }
}
