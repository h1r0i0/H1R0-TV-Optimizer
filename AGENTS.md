# H1R0 TV Optimizer

- Владелец определяет приоритеты, утверждает публикацию стабильных выпусков и проверяет сборки на ТВ. Веди CHANGELOG.md, архитектуру и матрицу проверок. Фиксируй завершённые этапы отдельными коммитами.
- C# и .NET 10 LTS, WPF/MVVM, SQLite для локальных данных. Добавляй тесты критического поведения и собирай x64 установщик и portable с SBOM и SHA-256.
- Все операции на ТВ адресуй явным идентификатором. Несекретные параметры передавай через ArgumentList, команды Android фиксируй в типизированном адаптере. Ограничивай время и поддерживай отмену. Храни ADB-ключи в профиле пользователя средствами ADB.
- 0.1 диагностирует. Для будущих изменений обязательны модель, точная прошивка, активный Android user ID, проверка ролей и зависимостей, исходное состояние, подтверждённый план, журнал до операции и проверка результата.
- Системные файлы и разделы, root, загрузчик, SELinux, Verified Boot и обновления безопасности исключены из стандартной оптимизации.
- Указывай отдельно тесты имитатора ADB, Android TV Emulator, физического ТВ и поддерживаемых Windows. Не публикуй отчёты с данными пользователя.
- Новые правила совместимости требуют проверяемого источника, статуса проверки и инструкции восстановления. Проверяй условия лицензий до заимствования. Не включай чужие базы пакетов или комплект Google Platform Tools в сборки без отдельной проверки.


## Mandatory universal H1R0 protocol v3.3
Read [the complete H1R0 development protocol](docs/H1R0_DEVELOPMENT_PROTOCOL.md) before planning, implementation or acceptance. It is the owner's mandatory cumulative standard: all 32 roles accounted for, separate ownership and branches, independent QA pairs and controllers, both 10/10 acceptance series, DQC/Animator and continuous visual review, preflight and visual reports. Apply project-specific instructions without silently weakening the universal standard. Record justified N/A roles or cases; preserve existing local requirements. Bridge-specific examples are not product requirements for this project.
