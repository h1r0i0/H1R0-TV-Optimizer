# Матрица проверок

## Поиск образа для смены HOME

LineageOS TV x86 21.0 от 31 марта 2026 года запущена в изолированной QEMU-ВМ после проверки SHA-256. С виртуальной USB-клавиатурой сочетание Win+F11 прошло экран поиска Bluetooth-пульта. После выбора языка мастер остановился на странице LineageOS features. Проверенные клавиши не перевели фокус на следующий экран. Авторизованная ADB-сессия не появилась. Команды установки APK, смены и возврата HOME не выполнялись. [ISO и SHA-256](https://sourceforge.net/projects/lineageos-tv-x86/files/lineage-21.0/x86_64_tv/) [Виртуальная клавиатура](https://github.com/h1r0i0/H1R0-TV-Optimizer/actions/runs/49208331078) [Мастер настройки](https://github.com/h1r0i0/H1R0-TV-Optimizer/actions/runs/49210668534)

| Среда | Результат |
| --- | --- |
| Android TV SDK API 28, 29 и 31 | Штатный HOME сохранился. Возврат роли, действие кнопки HOME и включённое состояние штатного пакета проверены. [API 28–29](https://github.com/h1r0i0/H1R0-TV-Optimizer/actions/runs/49198101626) [API 31](https://github.com/h1r0i0/H1R0-TV-Optimizer/actions/runs/49198587326) |
| Android TV SDK API 30, 34 и 36, Google TV SDK API 36 | Штатный лаунчер с приоритетом 2 сохранил HOME при приоритете H1R0 0. Возврат штатного HOME подтверждён без отключения пакета. [Матрица](https://github.com/h1r0i0/H1R0-TV-Optimizer/actions/runs/49197087976) [Android TV 36](https://github.com/h1r0i0/H1R0-TV-Optimizer/actions/runs/49190899790) |
| Android TV SDK API 26 и 27 | Package Manager сохранил штатный HOME. В повторном прогоне кнопка HOME из настроек не открыла H1R0, а полная проверка возврата на Oreo не прошла. [Прогон](https://github.com/h1r0i0/H1R0-TV-Optimizer/actions/runs/49199531336) |
| Android TV SDK API 33 | Пробный запуск не подтвердил активное окно. Назначение HOME не выполнялось. [Прогон](https://github.com/h1r0i0/H1R0-TV-Optimizer/actions/runs/49199531336) |
| Android TV SDK API 36 x86 | APK установлен, пробный запуск прошёл. Package Manager сохранил штатный HOME с приоритетом 2, а кнопка HOME из настроек не открыла H1R0. Команда возврата принята, итоговая проверка отката не прошла. [Прогон](https://github.com/h1r0i0/H1R0-TV-Optimizer/actions/runs/49204186243) |
| Waydroid TV Vanilla на Ubuntu 22.04 | Модуль binder загружен из пакета для ядра runner. LXC не смог запустить контейнер, авторизованная ADB-сессия не появилась. [Прогон](https://github.com/h1r0i0/H1R0-TV-Optimizer/actions/runs/49204097719) |
| Waydroid TV Vanilla | Образ загружен. Контейнер LXC на GitHub Actions не запустился, проверка HOME не выполнялась. [Прогон](https://github.com/h1r0i0/H1R0-TV-Optimizer/actions/runs/49198757676) |

Для допуска сборки нужны фактическое открытие H1R0 по кнопке HOME, проверка штатного HOME после возврата и подтверждение, что штатный пакет оставался включённым. Успешное завершение диагностического прогона может означать, что несовместимость выявлена и исходное состояние проверено. Поддержка физических ТВ требует отдельного стенда.

## 0.5.0-beta — проверка в процессе

Windows CI коммита `430a3f0` прошёл. [Android TV CI](https://github.com/h1r0i0/H1R0-TV-Optimizer/actions/runs/49179446684) завершился ошибкой: при пробном запуске UIAutomator обнаруживал штатный Google TV Launcher; в журнале также зафиксировано падение SystemUI и портретная геометрия виртуального устройства. Исправление разделяет пробный запуск и назначение HOME, а также задаёт ТВ-профиль AVD. До нового успешного прогона навигация и смена HOME не считаются проверенными.

## Кандидат 0.5 Beta

- Windows CI завершился успешно. Установщик, portable, APK, SBOM и SHA-256 собраны локально. Portable запущен с диска Z: по пути с кириллицей. [Windows CI](https://github.com/h1r0i0/H1R0-TV-Optimizer/actions/runs/49190899782) [Кандидат в черновике](https://github.com/h1r0i0/H1R0-TV-Optimizer/releases/tag/untagged-27429eb60dcc92c96dad)
- На Android TV Emulator прошли установка APK, пробный запуск, D-pad и проверка возврата штатного HOME. Положительный тест назначения не прошёл. Штатный компонент с приоритетом 2 остался активным при приоритете H1R0 0. [Эмулятор](https://github.com/h1r0i0/H1R0-TV-Optimizer/actions/runs/49190899790)

## 0.3.0-alpha

| Среда | Что проверено | Результат |
| --- | --- | --- |
| Локальные тесты | Точное сопоставление прошивки и ревизии, строгий JSON, разграничение встроенных и загруженных профилей, ADB и журнал восстановления | 22 из 22 |
| Android TV Emulator API 36 x86_64 | Встроенный каталог и точное совпадение fingerprint, план исследования, защита системного пакета, обратимое отключение и восстановление тестового APK через реальный ADB | [Пройдено](https://github.com/h1r0i0/H1R0-TV-Optimizer/actions/runs/49173436040) |
| Windows Server 2025 x64 | Сборка, аудит NuGet, упаковка, установка, запуск и удаление в путях с кириллицей | [Пройдено](https://github.com/h1r0i0/H1R0-TV-Optimizer/actions/runs/49173436011) |
| Windows 10 22H2 и физические ТВ | Запуск на конкретной ОС, подключение и совместимость конкретных прошивок | Требуется отдельный стенд |

Установщик, portable, SBOM и SHA-256 находятся в [черновике релиза](https://github.com/h1r0i0/H1R0-TV-Optimizer/releases/tag/untagged-13447532fc3ca43841ef). Контрольные суммы загруженных файлов сверены с локальными. Загрузка через GitHub Actions включается переменной `UPLOAD_BUILD_ARTIFACTS`.

## 0.2.0-alpha

| Среда | Что проверяется | Результат |
| --- | --- | --- |
| Имитация ADB и временная SQLite | Адресация устройства, авторизация, отказ опасному или неизвестному пакету, сохранение исходного состояния до записи, обрыв связи, перезапуск, повторный откат, смена прошивки, импорт и кириллица | 18 тестов прошли |
| Android TV Emulator API 36 x86_64 | Реальный ADB, диагностика и список пакетов, отказ системному пакету, отключение тестового APK и точный возврат исходного состояния | Пройдено. [Прогон Android TV Emulator](https://github.com/h1r0i0/H1R0-TV-Optimizer/actions/runs/49164840929) |
| Windows 11 x64 | Контрольный запуск portable с диска Z: по пути с пробелами и кириллицей | Пройдено локально |
| Windows Server 2025 x64 | Сборка, аудит NuGet, установка, запуск и удаление в тестовой папке с кириллицей | Пройдено. Выгрузку артефактов ограничила квота GitHub Actions. [Прогон Windows CI](https://github.com/h1r0i0/H1R0-TV-Optimizer/actions/runs/49164840926) |
| Windows 10 22H2 x64 | Самостоятельная установка, масштабирование и ADB | Требуется отдельный стенд |
| Физические Android TV и Google TV | USB, mDNS, повторное сопряжение, особенности Package Manager и откат на конкретном fingerprint | Требуются отдельные устройства и прошивки |

Испытания эмулятора используют одноразовый APK проекта. Состояние пакета сверяется после команды отключения и после отката. Результат применим к этому образу и тестируемому типу пакета. [Состояния Package Manager](https://developer.android.com/reference/android/content/pm/PackageManager)

## 0.1.0-alpha

Диагностика, список пакетов и ADB-подключение прошли тесты имитатора и Android TV Emulator API 36. Windows-сборка и тест установки в пути с кириллицей прошли. Публикацию артефактов CI заблокировала квота GitHub Actions. [Android TV](https://github.com/h1r0i0/H1R0-TV-Optimizer/actions/runs/49161597295) [Windows CI](https://github.com/h1r0i0/H1R0-TV-Optimizer/actions/runs/49161597388)
