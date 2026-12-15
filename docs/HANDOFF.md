# H1R0 TV Optimizer · передача Android TV

## Ветки и выпуск

Рабочая ветка оптимизатора — `main`. Лаунчер и HOME ведутся в `chatgpt/launcher-home-fix`. Коммиты исследовательских данных и общий контракт журнала перенесены в `main` отдельно от кода лаунчера. Результаты независимой проверки находятся в [LAUNCHER_REVIEW.md](LAUNCHER_REVIEW.md).

Внутренняя сборка предназначена для проверки Windows x64. Статус стабильного выпуска требует успешной интеграции HOME и испытаний профилей на физических ТВ. Разработка Tizen, webOS и VIDAA отложена до завершения Android TV.

## Матрица 12 модулей

| Модуль | Что доступно | Что осталось | Входные файлы |
| --- | --- | --- | --- |
| Подключение | USB, авторизованный ADB, mDNS, сопряжение и подключение по адресу, ограниченное переподключение | Проверка на разных физических ТВ и при изменении порта беспроводной отладки | `src/Core/Adb.cs`, `src/Desktop/MainViewModel.cs` |
| Диагностика | Отчёт о прошивке, памяти, диске, CPU, датчиках, пакетах и признаках ANR/watchdog | Проверить доступность датчиков и журналов на прошивках производителей | `src/Core/Diagnostics.cs` |
| База совместимости | Точное сопоставление проверенного JSON и отдельные наблюдения Sony, Xiaomi и TCL | Подтвердить правила на физических ТВ и пополнить исполняемый каталог | `src/Core/FirmwareProfiles.cs`, `src/Core/FirmwareObservations.cs`, `docs/FIRMWARE_PROFILES.md` |
| Оптимизация | Безопасный, расширенный и ручной режимы, зависимости, предварительный план, сверка результата | Автоматический допуск подтверждён только для тестового APK. Нужны аппаратные прогоны HDMI, DRM, пульта и обновлений для каждого нового профиля | `src/Core/Optimization.cs`, `src/Core/RecoveryJournal.cs`, `src/Desktop/MainViewModel.Optimization.cs` |
| Восстановление | SQLite, исходные состояния, обратный порядок группового отката, продолжение после сбоя, экспорт пакетных записей, общий lock и проверка записей HOME | Найти проверенный способ восстановить старые записи HOME из лабораторной ветки. DNS-записи восстанавливаются локально | `src/Core/RecoveryJournal.cs`, `src/Core/DnsFiltering.cs`, `docs/ARCHITECTURE.md` |
| Производительность | Медианы CPU, памяти, диска и запусков, сравнение при сопоставимых условиях и полосы времени | Проверить замеры запуска на физическом ТВ, добавить время загрузки ТВ | `src/Core/PerformanceSampler.cs`, `src/Desktop/MainViewModel.Performance.cs` |
| Сеть | Интерфейсы, маршруты и Private DNS, экспериментальный фильтр с сохранением исходного состояния и проверкой отката | Подтвердить внешний DoT и работу авторизации, DRM и обновлений. Физические ТВ заблокированы | `src/Core/NetworkDiagnostics.cs`, `src/Core/DnsFiltering.cs` |
| Реклама и данные | Отчёт по установленным пакетам из исследовательских наблюдений, переход к подготовке DNS | Нет проверенных правил отключения рекламных компонентов на физическом ТВ. Реклама внутри приложений требует отдельной проверки | `src/Core/FirmwareObservations.cs`, `src/Desktop/MainViewModel.Dashboard.cs` |
| AI Diagnostics | Минимальная проекция отчёта, явное согласие, настраиваемый HTTPS-провайдер, справочные источники и оценка уверенности | Приёмка с живым провайдером и поиск подтверждённых решений для конкретных прошивок | `src/Core/AiDiagnostics.cs`, `src/Desktop/MainViewModel.Ai.cs` |
| Прошивки | Ссылки на поддержку известных моделей, ограниченное чтение локального OTA, проверка SHA-256 и предпосылок метаданных | Нужны доверенные подписи производителя и независимая проверка аппаратных ревизий. Установка прошивки недоступна | `src/Core/OtaInspection.cs`, `src/Desktop/MainViewModel.Firmware.cs` |
| Windows и упаковка | Фиолетовый интерфейс, главная, мастера, Inno Setup, portable и SPDX SBOM | Приёмка Windows 10 22H2, полный цикл DPI и анимаций. Оригинальный WebM не предоставлен | `src/Desktop/MainWindow.xaml`, `src/Desktop/App.xaml`, `scripts/Package.ps1` |
| Лаунчер и HOME | APK и пробный запуск. В отдельной ветке сохраняются роль и состояние, остаются проверки реального foreground и отката | Интеграционный HOME после перезагрузки и подтверждение восстановления на конкретном AVD. Проверки физических ТВ не выполнялись | `launcher/`, `src/Core/HomeSwitcher.cs`, `docs/LAUNCHER_REVIEW.md` |

## Известные ограничения и CI

- Собрана внутренняя версия 0.5 Beta из `9e279da982d8f35403107f8afcf42c07e2a07f50`. Локально прошли 41 из 41 автоматических тестов. Установщик, portable, APK из существующего комплекта, SPDX SBOM, SHA-256 и полный SHA исходников находятся в `artifacts/optimizer-9e279da/H1R0-TV-Optimizer-0.5.0-beta`. Portable запущен с диска Z: по пути с кириллицей, контрольные суммы всех файлов из манифеста совпали.
- Прогоны для SHA сборки: [Windows CI](https://github.com/h1r0i0/H1R0-TV-Optimizer/actions/runs/49295108932) и [Android TV CI](https://github.com/h1r0i0/H1R0-TV-Optimizer/actions/runs/49295108869). В ветке лаунчера [Windows CI](https://github.com/h1r0i0/H1R0-TV-Optimizer/actions/runs/49294583321) для `d2876a8` прошёл, [Android TV CI](https://github.com/h1r0i0/H1R0-TV-Optimizer/actions/runs/49294583346) проверяется отдельно.
- На `55eea7c` проверка первой активности лаунчера завершилась ошибкой foreground после успешных проверок ADB, каталога и отката пакета. [CI лаунчера](https://github.com/h1r0i0/H1R0-TV-Optimizer/actions/runs/49292751008)
- Достоверное измерение рекламной фильтрации, DRM и OTA невозможно заменить результатом диагностического чтения или имитатором ADB.
- SHA сборки, автоматические тесты и ссылки на актуальные прогоны приведены в [VERIFICATION.md](VERIFICATION.md).

## Передача движка Android TV

- Точка входа: `src/Core/AndroidCapabilities.cs`, выбор транспорта: `src/Core/Adb.cs`.
- Windows: «Диагностика» → «Проверить возможности ADB», отрисовка в `src/Desktop/MainViewModel.cs`.
- Автотесты: `tests/Tests/AndroidCapabilityTests.cs`. Образы TV: отдельный флаг `H1R0_CAPABILITY_PROBE` в `scripts/Test-AndroidTv.sh` и [Android TV Capabilities](https://github.com/h1r0i0/H1R0-TV-Optimizer/actions/workflows/android-capabilities.yml).
- Интерфейс и ограничения: [ADAPTIVE_COMPATIBILITY.md](ADAPTIVE_COMPATIBILITY.md). Независимые замечания по ветке ChatGPT: [LAUNCHER_REVIEW.md](LAUNCHER_REVIEW.md).
- API 26 и 28 прошли первичный прогон `d11e874`. На API 31 и 36 первичный прогон прошёл до чтения накопителя, затем завершился ошибкой. Добавлены проверки `df -P -k` и `stat -f` с явным размером блока. Физические Xiaomi Mi Box S на Android 9 и 12 остаются отдельным этапом. [Первый прогон](https://github.com/h1r0i0/H1R0-TV-Optimizer/actions/runs/49402656877)

### Проверки сборки движка

- `e41912a`, Windows x64: 50/50 тестов. Установщик и portable прошли CI-проверку в путях с кириллицей, дополнительно собраны локально со SPDX SBOM и перепроверенными SHA-256. Внутренний локальный каталог `artifacts/optimizer-e41912a/H1R0-TV-Optimizer-0.5.0-beta`; `SOURCE_SHA.txt` находится в родительской папке. Загрузка артефакта Actions в этом проекте отключена условием workflow. [Windows CI](https://github.com/h1r0i0/H1R0-TV-Optimizer/actions/runs/49404862316)
- Повтор API 31 и API 36 подтвердил доступность накопителя через `stat -f` при недоступном для разбора результате `df`. На API 26 и API 28 сам Android сообщил `unknown` как производителя. Проверка AVD теперь различает этот штатный пробел и смену экземпляра; она сверяет реальные свойства образа и по-прежнему требует все основные пробы чтения. [Повторный прогон](https://github.com/h1r0i0/H1R0-TV-Optimizer/actions/runs/49403861300)
- В первом прогоне API 21 AVD завершился до вызова ADB: текущий эмулятор искал `kernel-ranchu`, архив SDK содержит `kernel-qemu`. В `63bf858` добавлен запуск с собственным ядром этого образа. [Диагностика старта](https://github.com/h1r0i0/H1R0-TV-Optimizer/actions/runs/49404861179) · [Прогон с явным ядром](https://github.com/h1r0i0/H1R0-TV-Optimizer/actions/runs/49405260384)

### Текущий результат

- `1b896b3`: 51/51 локальных автотестов, WPF Release собран без предупреждений. Автоматическое обновление отчёта после переподключения и изменения fingerprint проверено имитатором. [Коммит](https://github.com/h1r0i0/H1R0-TV-Optimizer/commit/1b896b3)
- `e41912a`: все четыре обязательных пробы на официальных образах Android TV API 26, 28, 31 и Google TV API 36 прошли. Прогон Android TV API 25 также прошёл отдельно. [Основная матрица](https://github.com/h1r0i0/H1R0-TV-Optimizer/actions/runs/49404861891) [API 25](https://github.com/h1r0i0/H1R0-TV-Optimizer/actions/runs/49404861179/job/152064196650)
- На API 21 архив SDK Tools 25.2.5 скачался и прошёл проверку хеша. Классический эмулятор отклонил стандартный экран 1080p при отключённой GPU. В `1b896b3` для этой пробы задан размер 720×480. Совместимость API 21 остаётся открытой до полноценного запуска гостя. [Журнал AVD](https://github.com/h1r0i0/H1R0-TV-Optimizer/actions/runs/49405734274/job/152067305166)
- GitHub отказался запускать Windows и обе матрицы `1b896b3`: аннотации задач указывают на платежи или лимит расходов авторизованного аккаунта. Проверки не дошли до раннера. После восстановления Actions запустить Windows, обе матрицы и штатный Android TV CI. [Windows](https://github.com/h1r0i0/H1R0-TV-Optimizer/actions/runs/49406328780) [Основная матрица](https://github.com/h1r0i0/H1R0-TV-Optimizer/actions/runs/49406328670) [Legacy](https://github.com/h1r0i0/H1R0-TV-Optimizer/actions/runs/49406329103)
- Открытая проверка физических MDZ-22-AB / MIBOX4 / oneday с Android 9 и 12. Положительные результаты имитатора и AVD в каталог разрешённых модификаций не переносятся.

В ветке `codex/android-app-platform` менеджер APK, Happ, сетевые наблюдения и OTA подготовлены отдельно от работ HOME и дизайна. Результаты CI, SHA сборки, ограничения и инструкция по объединению приведены в [ANDROID_APP_PLATFORM.md](ANDROID_APP_PLATFORM.md).

Текущий этап Android App Platform передан через [план объединения, аудит и подтверждённые CI](ANDROID_PLATFORM_INTEGRATION.md). Штатный и лабораторный HOME относятся к отдельной ветке и сохраняются при интеграции.
