using System.Windows.Input;
using Microsoft.Win32;

namespace H1R0.TV;

public sealed partial class MainViewModel
{
    private string firmwareReview = "Выберите ТВ и источник профилей.";
    private ICommand? importFirmware;
    private ICommand? bundledFirmware;

    public string FirmwareReview { get => firmwareReview; private set => Set(ref firmwareReview, value); }

    public ICommand ReviewBundledFirmware => bundledFirmware ??=
        new ActionCommand(_ => RunAsync(token => ReviewCatalogAsync(bundled: true, token)), _ => ReadyForChange);

    public ICommand ReviewFirmware => importFirmware ??=
        new ActionCommand(_ => RunAsync(token => ReviewCatalogAsync(bundled: false, token)), _ => ReadyForChange);

    private async Task ReviewCatalogAsync(bool bundled, CancellationToken token)
    {
        FirmwareReview = "Проверка профиля…";
        try
        {
            var target = SelectedDevice!;
            FirmwareProfiles catalog;
            if (bundled)
            {
                catalog = await FirmwareProfiles.LoadBundledAsync(token);
            }
            else
            {
                var dialog = new OpenFileDialog { Filter = "Профили (*.json)|*.json", CheckFileExists = true };
                if (dialog.ShowDialog() != true)
                {
                    FirmwareReview = "Выбор файла отменён.";
                    Status = FirmwareReview;
                    return;
                }
                catalog = await FirmwareProfiles.LoadAsync(dialog.FileName, token);
            }

            var plan = await new FirmwareReviewService(adb!).CreateAsync(target, catalog, token);
            if (SelectedDevice?.Id != target.Id)
                throw new InvalidOperationException("Выбранное устройство изменилось. Повторите проверку.");
            if (plan is null)
            {
                FirmwareReview = "Для текущей модели, прошивки и ревизии нет подходящего профиля.";
                if (bundled)
                {
                    var identity = await new AndroidPackageDevice(adb!).IdentifyAsync(target.Id, token);
                    var observations = FirmwareObservations.ForModel(identity.Manufacturer, identity.Model);
                    if (observations.Count > 0)
                    {
                        var report = await new AndroidDiagnostics(adb!).CollectAsync(target, token);
                        if (SelectedDevice?.Id != target.Id ||
                            await new AndroidPackageDevice(adb!).IdentifyAsync(target.Id, token) != identity)
                            throw new InvalidOperationException("Устройство или прошивка изменились. Повторите проверку.");
                        var installed = report.Packages.Select(package => package.Name).ToHashSet(StringComparer.Ordinal);
                        var notes = observations.Select(item =>
                            $"{item.Package} · {item.Category} · {(installed.Contains(item.Package) ? "есть в отчёте ТВ" : "не найден в отчёте ТВ")}\n" +
                            $"Опубликованное наблюдение · {item.ReportedFirmware}\n{item.Finding}\n{item.Recovery}\nИсточник: {item.Source}");
                        FirmwareReview += "\n\n" + string.Join("\n\n", notes);
                    }
                }
                Status = "Доступна диагностика.";
                return;
            }

            var entries = plan.Entries.Select(item =>
                $"{item.Rule.Package} · {RiskLabel(item.Rule.Risk)} · {item.Status}\n{item.Rule.Purpose}\n" +
                $"Последствия: {item.Rule.Consequence}\n" +
                $"Зависимости: {string.Join(", ", item.Rule.Dependencies.DefaultIfEmpty("не указаны"))}\n" +
                $"Восстановление: {item.Rule.Recovery}");
            var origin = plan.IsBundled ? "Встроенный каталог H1R0" : "Внешний файл · сведения предоставил автор";
            FirmwareReview = $"{origin}\nИсточник: {plan.Profile.Source}\nДата проверки: {plan.Profile.ReviewedOn:yyyy-MM-dd}\n" +
                $"SHA-256 файла: {plan.Sha256}\n\n" + string.Join("\n\n", entries);
            Status = "План исследования сформирован. Изменений на ТВ нет.";
        }
        catch
        {
            FirmwareReview = "Проверка прервана. Сформируйте план заново.";
            throw;
        }
    }

    private static string RiskLabel(ProfileRisk risk) => risk switch
    {
        ProfileRisk.Low => "Низкий риск",
        ProfileRisk.Moderate => "Средний риск",
        ProfileRisk.High => "Высокий риск",
        _ => "Критический риск"
    };
}
