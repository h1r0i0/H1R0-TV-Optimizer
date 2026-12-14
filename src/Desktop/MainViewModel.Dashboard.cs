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

    public IReadOnlyList<FirmwareObservation> PrivacyObservations
    {
        get
        {
            var manufacturer = DashboardValue("Производитель").Value;
            var model = DashboardValue("Модель").Value;
            if (report is null || manufacturer is null || model is null) return [];
            var installed = report.Packages.Select(package => package.Name).ToHashSet(StringComparer.Ordinal);
            return FirmwareObservations.ForModel(manufacturer, model)
                .Where(item => installed.Contains(item.Package) &&
                    item.Category is "Предполагаемая аналитика" or "Предполагаемая диагностика" or "Предполагаемый ACR" or
                        "Предполагаемые рекомендации" or "Предполагаемая телеметрия" or "Предполагаемые промоматериалы" or
                        "Предполагаемые магазин и аналитика" or "Предполагаемая рекламная аналитика" or
                        "PatchWall и рекомендации" or "Дополнительный контент" or "Рекомендации Android TV")
                .ToArray();
        }
    }

    public string PrivacySummary => report is null ? "Соберите диагностику, чтобы сверить установленные пакеты." :
        PrivacyObservations.Count == 0 ? "Для пакетов в отчёте совпадений с исследовательской базой нет." :
        $"Наблюдений по установленным пакетам: {PrivacyObservations.Count}. Сведения о модели не подтверждают возможность отключения.";

    private DiagnosticSection DashboardValue(string name) =>
        report?.Sections.FirstOrDefault(section => section.Name == name) ?? new(name, null);

    private void RefreshDashboard()
    {
        Notify(nameof(DashboardState));
        Notify(nameof(DashboardDevice));
        Notify(nameof(DashboardUpdated));
        Notify(nameof(DashboardMetrics));
        Notify(nameof(PrivacyObservations));
        Notify(nameof(PrivacySummary));
    }
}
