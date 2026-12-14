namespace H1R0.TV;

public sealed partial class MainViewModel
{
    private DateTimeOffset? lastDiagnosticAt;

    public string DashboardState => SelectedDevice?.State switch
    {
        "device" => "ТВ подключён и авторизован",
        "unauthorized" => "Подтвердите разрешение отладки на ТВ",
        "offline" => "Связь с ТВ потеряна",
        null => "Выберите ТВ во вкладке «Устройства»",
        _ => "Устройство пока недоступно"
    };

    public string DashboardDevice
    {
        get
        {
            var manufacturer = DashboardValue("Производитель").Value;
            var model = DashboardValue("Модель").Value;
            return (manufacturer, model) switch
            {
                (not null, not null) => $"{manufacturer} {model}",
                _ => SelectedDevice?.Label ?? "Устройство не выбрано"
            };
        }
    }

    public string DashboardUpdated => lastDiagnosticAt is { } time
        ? $"Диагностика обновлена {time.LocalDateTime:g}" : "Соберите диагностику для обзора";

    public IReadOnlyList<DiagnosticSection> DashboardMetrics =>
        new[] { "Android", "Обновление безопасности", "ОЗУ доступно", "Свободно на /data", "Главный экран", "Список пакетов" }
            .Select(DashboardValue).ToArray();

    private DiagnosticSection DashboardValue(string name) =>
        report?.Sections.FirstOrDefault(section => section.Name == name) ?? new(name, null);

    private void RefreshDashboard()
    {
        Notify(nameof(DashboardState));
        Notify(nameof(DashboardDevice));
        Notify(nameof(DashboardUpdated));
        Notify(nameof(DashboardMetrics));
    }
}
