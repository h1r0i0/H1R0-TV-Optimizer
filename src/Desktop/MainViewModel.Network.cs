using System.Windows.Input;
using System.Windows;

namespace H1R0.TV;

public sealed partial class MainViewModel
{
    private IReadOnlyList<DiagnosticSection> networkSections = [];
    private ICommand? diagnoseNetwork;
    private ICommand? prepareDns;
    private ICommand? applyDns;
    private ICommand? restoreDns;
    private ICommand? measureNetworkStability;
    private DnsPlan? dnsPlan;

    public ICommand MeasureNetworkStability => measureNetworkStability ??= new ActionCommand(_ => RunAsync(async token =>
    {
        var target = SelectedDevice!;
        var result = await new NetworkDiagnostics(adb!).MeasureStabilityAsync(target, token);
        if (SelectedDevice != target) return;
        NetworkSections = [
            new("Пять наблюдений сети Android", $"Интернет подтверждён: {result.Validated}; не подтверждён: {result.Unvalidated}; неизвестно: {result.Unknown}."),
            new("VPN в транспорте сети по умолчанию", $"Наблюдался: {result.DefaultVpn}/5; тип транспорта неизвестен: {result.DefaultVpnUnknown}/5."),
            new("Переключение VPN", "Отключите текущий клиент на ТВ, затем запустите другой и подтвердите запрос Android. Всегда включённый VPN и блокировку трафика меняйте только через настройки Android.")
        ];
        Status = "Сетевые наблюдения завершены.";
    }), _ => ReadyForChange);

    public string DnsPreview => dnsPlan is null ? "Эксперимент доступен для Android TV Emulator API 36." :
        $"Исходный режим: {dnsPlan.Original.Mode ?? "по умолчанию"} · провайдер: {dnsPlan.Original.Host ?? "не задан"}\n" +
        $"Новый провайдер: {DnsFiltering.FilterHost}. Android проверит доступ в интернет и частный DNS. " +
        "Работа DRM, обновлений и входа в аккаунт зависит от фильтра провайдера.";

    private bool DnsLabSelected => ReadyForChange && SelectedDevice?.Id == "emulator-5554";
    private DnsFiltering DnsService() => new(new AndroidDnsDevice(adb!), journal);

    public ICommand PrepareDns => prepareDns ??= new ActionCommand(_ => RunAsync(async token =>
    {
        ClearDnsPlan();
        var id = SelectedDevice!.Id;
        var proposed = await DnsService().PrepareAsync(id, token);
        if (SelectedDevice?.Id != id) throw new InvalidOperationException("Выбранное устройство изменилось.");
        dnsPlan = proposed;
        Notify(nameof(DnsPreview));
    }), _ => DnsLabSelected);

    public ICommand ApplyDns => applyDns ??= new ActionCommand(_ => RunAsync(async token =>
    {
        var confirmed = dnsPlan!;
        if (MessageBox.Show(DnsPreview, "Подтвердить изменение DNS", MessageBoxButton.YesNo,
            MessageBoxImage.Question, MessageBoxResult.No) != MessageBoxResult.Yes) return;
        ClearDnsPlan();
        NetworkSections = [];
        await DnsService().ApplyAsync(confirmed, token);
        Status = "Применение частного DNS подтверждено Android. Исходные параметры сохранены.";
    }), _ => DnsLabSelected && dnsPlan?.DeviceId == SelectedDevice?.Id);

    public ICommand RestoreDns => restoreDns ??= new ActionCommand(_ => RunAsync(async token =>
    {
        var id = SelectedDevice!.Id;
        if (MessageBox.Show("Восстановить сохранённую конфигурацию DNS на выбранном эмуляторе?", "Возврат DNS",
            MessageBoxButton.YesNo, MessageBoxImage.Question, MessageBoxResult.No) != MessageBoxResult.Yes) return;
        ClearDnsPlan();
        NetworkSections = [];
        await DnsService().RestoreAsync(id, token);
        Status = "Исходная конфигурация DNS и подключение подтверждены.";
    }), _ => DnsLabSelected);

    private void ClearDnsPlan()
    {
        dnsPlan = null;
        Notify(nameof(DnsPreview));
        CommandManager.InvalidateRequerySuggested();
    }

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
