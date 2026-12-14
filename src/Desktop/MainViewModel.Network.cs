using System.Windows.Input;

namespace H1R0.TV;

public sealed partial class MainViewModel
{
    private IReadOnlyList<DiagnosticSection> networkSections = [];
    private ICommand? diagnoseNetwork;

    public IReadOnlyList<DiagnosticSection> NetworkSections
    {
        get => networkSections;
        private set => Set(ref networkSections, value);
    }

    public ICommand DiagnoseNetwork => diagnoseNetwork ??= new ActionCommand(_ => RunAsync(async token =>
    {
        NetworkSections = [];
        var target = SelectedDevice!;
        var values = await new NetworkDiagnostics(adb!).CollectAsync(target, token);
        if (SelectedDevice?.Id != target.Id || SelectedDevice?.Ready != true)
            throw new InvalidOperationException("Выбранное устройство изменилось. Соберите сетевые данные повторно.");
        NetworkSections = values;
        Status = "Сетевые сведения обновлены.";
    }), _ => ReadyForChange);
}
