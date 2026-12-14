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
            "https://4pda.to/forum/index.php?showtopic=1120701&st=240"),
        new("Sony", "KD-55XH9096", "BRAVIA_VH1_EU · Android 12 · STT2.230505.001.S137", "tv.samba.ssm", "Предполагаемый ACR", "Пользовательский список связывает пакет с распознаванием просматриваемого контента. Отдельной проверки сетевого трафика нет.", "Проверить настройки конфиденциальности ТВ. Автоматическое отключение недоступно.", "https://github.com/Gathin23/cleanyourtv/blob/main/examples/sony-bravia-4k-vh1/debloat.txt"),
        new("Sony", "KD-55XH9096", "BRAVIA_VH1_EU · Android 12 · STT2.230505.001.S137", "com.sony.dtv.promos", "Предполагаемые рекомендации", "Пакет включён в список промоматериалов производителя; эффект одного пакета не измерялся.", "Не отключать по одному только имени. Требуется исследование конкретной сборки.", "https://github.com/Gathin23/cleanyourtv/blob/main/examples/sony-bravia-4k-vh1/debloat.txt"),
        new("Sony", "KD-55XH9096", "BRAVIA_VH1_EU · Android 12 · STT2.230505.001.S137", "com.sony.dtv.tvx", "Тюнер и источники", "В отчёте пакет используется для доступа к эфирному ТВ.", "Сохранять доступ к эфирному ТВ и проверять HDMI на штатном интерфейсе.", "https://github.com/Gathin23/cleanyourtv/blob/main/examples/sony-bravia-4k-vh1/debloat.txt"),
        new("Sony", "KD-65XH9296", "BRAVIA_VH1_EU · Android 12 · S137", "com.youview.poa", "Критическая зависимость региональных сервисов", "Автор сообщил, что после отключения исчезли британские сервисы catch-up TV; после включения они вернулись.", "Сохранять пакет. При стороннем изменении проверить доступность региональных приложений после восстановления.", "https://github.com/Gathin23/cleanyourtv/blob/main/examples/sony-bravia-4k-vh1/debloat.txt"),
        new("Sony", "XBR-65X900H", "BRAVIA_VH1_UC · Android 12 · STT2.230505.001.S159", "tv.samba.ssm.ui", "Предполагаемый ACR", "На этом экземпляре автор обнаружил дополнительный компонент Samba TV, которого не было в ранней американской сборке.", "Не переносить списки между ревизиями; проверить настройки конфиденциальности.", "https://github.com/Gathin23/cleanyourtv/blob/main/examples/sony-bravia-4k-vh1/debloat.txt"),
        new("Xiaomi", "MiTV4I", "magnolia · Android TV 9 · PI.3698", "com.miui.tv.analytics", "Предполагаемая аналитика", "В пользовательском списке пакет отнесён к аналитике. Измерения относятся к группе изменений, а не этому пакету.", "Не обещать отдельный прирост памяти; отключение не проверено H1R0.", "https://github.com/Gathin23/cleanyourtv/blob/main/examples/xiaomi-mitv4i-magnolia/debloat.txt"),
        new("Xiaomi", "MiTV4I", "magnolia · Android TV 9 · PI.3698", "com.xiaomi.statistic", "Предполагаемая телеметрия", "Пакет включён в пользовательский список статистики без отдельного анализа сети.", "Изучить фактические зависимости; автоматическое действие недоступно.", "https://github.com/Gathin23/cleanyourtv/blob/main/examples/xiaomi-mitv4i-magnolia/debloat.txt"),
        new("Xiaomi", "MiTV4I", "magnolia · Android TV 9 · PI.3698", "com.mitv.tvhome.mitvplus", "Предполагаемые промоматериалы", "В источнике связан с дополнительным контентом PatchWall. Изолированное влияние не проверено.", "Сохранить штатный интерфейс до испытаний на точной модели.", "https://github.com/Gathin23/cleanyourtv/blob/main/examples/xiaomi-mitv4i-magnolia/debloat.txt"),
        new("Xiaomi", "MiTV4I", "magnolia · Android TV 9 · PI.3698", "com.droidlogic.tvinput", "HDMI и AV", "Источник относит пакет к обработке внешних входов.", "Не отключать. Проверять доступность источников сигнала.", "https://github.com/Gathin23/cleanyourtv/blob/main/examples/xiaomi-mitv4i-magnolia/debloat.txt"),
        new("Xiaomi", "MiTV4I", "magnolia · Android TV 9 · PI.3698", "com.xiaomi.android.tvsetup.partnercustomizer", "Риск потери функций пульта", "Автор предупреждает, что родственные Xiaomi используют пакет для клавиш быстрого доступа и сопряжения. Для этой модели точное влияние не выделено.", "Сохранить пакет; отдельно проверить клавиши и Bluetooth-пульт.", "https://github.com/Gathin23/cleanyourtv/blob/main/examples/xiaomi-mitv4i-magnolia/debloat.txt"),
        new("TCL", "32S6200", "T221T01 · V8-T221T01-LF1V019.000036", "com.tcl.ttvs", "Предполагаемые магазин и аналитика", "Автор отчёта относит службу к магазину и аналитике на данной сборке. Идентичное имя на других прошивках может обозначать иной функционал.", "Не переносить рекомендацию на другие модели; проверить обновления и магазин.", "https://github.com/darel919/tcl-smarttv-debloat"),
        new("TCL", "32S6200", "T221T01 · V8-T221T01-LF1V019.000036", "com.tcl.guard", "Фоновая служба управления", "Владелец сообщил, что процесс оставался активным после удаления для пользователя до перезагрузки. Это не проверка безопасного отключения H1R0.", "Не отключать по этому отчёту. Проверять живые процессы отдельно от списка пакетов.", "https://github.com/darel919/tcl-smarttv-debloat"),
        new("TCL", "32S6200", "T221T01 · V8-T221T01-LF1V019.000036", "com.tcl.dashboard", "Предполагаемые промоматериалы", "Автор отчёта связывает пакет с панелью рекомендаций; изменение проводилось в группе.", "Не считать групповой результат доказательством безопасности отдельного пакета.", "https://github.com/darel919/tcl-smarttv-debloat")
    ];

    public static IReadOnlyList<FirmwareObservation> ForModel(string manufacturer, string model) =>
        Reports.Where(report => report.Manufacturer.Equals(manufacturer, StringComparison.OrdinalIgnoreCase) &&
            report.Model.Equals(model, StringComparison.OrdinalIgnoreCase)).ToArray();
}
