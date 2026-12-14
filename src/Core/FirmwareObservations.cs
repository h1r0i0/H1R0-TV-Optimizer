namespace H1R0.TV;

public sealed record FirmwareObservation(string Manufacturer, string Model, string ReportedFirmware, string Package,
    string Category, string Finding, string Recovery, string Source);

public static class FirmwareObservations
{
    private static readonly FirmwareObservation[] Reports =
    [
        new("TCL", "G09", "Android 12 · V8-T800T02-LF1V157 · G09_4K_GB", "com.tcl.tvinput", "HDMI и тюнер",
            "На описанном экземпляре пакет обслуживает HDMI и тюнер. Отключение может лишить доступа к источникам.",
            "Оставить включённым. При потере входов после изменения восстановить исходное состояние по журналу инструмента.",
            "https://github.com/amfakh/tcl-g09-debloat"),
        new("TCL", "G09", "Android 12 · V8-T800T02-LF1V157 · G09_4K_GB", "com.google.android.tungsten.setupwraith", "Настройка и Wi-Fi",
            "Автор отчёта связывает пакет настройки с сохранённой сетью на своей прошивке.",
            "Оставить включённым. При потере связи после сторонних изменений сначала проверить восстановление через интерфейс ТВ.",
            "https://github.com/amfakh/tcl-g09-debloat"),
        new("TCL", "43P735", "Google TV · точный fingerprint не указан", "com.tcl.bi", "Предполагаемая аналитика",
            "Владелец отнёс пакет к телеметрии. Его отключение отдельно от остальных изменений не проверялось.",
            "Для этого пакета нет подтверждённого метода восстановления на данной сборке. Изменение не предлагается.",
            "https://www.reddit.com/r/cleanyourtv/comments/1y8ad3s/cleaned_my_tcl_google_tv_with_cleanyourtv_11_tips/"),
        new("TCL", "43P735", "Google TV · точный fingerprint не указан", "com.tcl.logkit", "Предполагаемая диагностика",
            "Владелец включил пакет в общий список телеметрии. Отдельных замеров и проверки зависимостей нет.",
            "Для этого пакета нет подтверждённого метода восстановления на данной сборке. Изменение не предлагается.",
            "https://www.reddit.com/r/cleanyourtv/comments/1y8ad3s/cleaned_my_tcl_google_tv_with_cleanyourtv_11_tips/"),
        new("TCL", "65C8L", "Точный fingerprint не указан", "com.google.android.apps.tv.launcherx", "Системные функции пульта",
            "Пользователь 4PDA сообщил о потере быстрых настроек на пульте после изменения системных пакетов. Влияние отдельных пакетов не изолировано.",
            "Оставить системные пакеты включёнными. Для диагностики проверить кнопку настроек на штатном интерфейсе.",
            "https://4pda.to/forum/index.php?showtopic=1120701&st=240")
    ];

    public static IReadOnlyList<FirmwareObservation> ForModel(string manufacturer, string model) =>
        Reports.Where(report => report.Manufacturer.Equals(manufacturer, StringComparison.OrdinalIgnoreCase) &&
            report.Model.Equals(model, StringComparison.OrdinalIgnoreCase)).ToArray();
}
