using System.Windows.Input;
using Microsoft.Win32;

namespace H1R0.TV;

public sealed partial class MainViewModel
{
    private string firmwareReview = "Выберите ТВ и JSON-файл профилей.";
    public string FirmwareReview { get => firmwareReview; private set => Set(ref firmwareReview, value); }

    public ICommand ReviewFirmware => reviewFirmware ??= new ActionCommand(_ => RunAsync(async token =>
    {
        FirmwareReview = "Проверка профиля…";
        try
        {
            var target = SelectedDevice!;
            var dialog = new OpenFileDialog { Filter = "Профили (*.json)|*.json", CheckFileExists = true };
            if (dialog.ShowDialog() != true)
            {
                FirmwareReview = "Выбор файла отменён.";
                Status = FirmwareReview;
                return;
            }

            var catalog = await FirmwareProfiles.LoadAsync(dialog.FileName, token);
            var device = new AndroidPackageDevice(adb!);
            var identity = await device.IdentifyAsync(target.Id, token);
            var board = await adb!.HardwareRevisionAsync(target.Id, token);
            var profile = catalog.Match(identity, board);
            if (profile is null)
            {
                FirmwareReview = "Для текущей модели, прошивки и ревизии нет подходящего профиля.";
                Status = "Доступна диагностика.";
                return;
            }

            var report = await new AndroidDiagnostics(adb).CollectAsync(target, token);
            if (SelectedDevice?.Id != target.Id || await device.IdentifyAsync(target.Id, token) != identity ||
                await adb.HardwareRevisionAsync(target.Id, token) != board)
                throw new InvalidOperationException("Устройство или прошивка изменились. Повторите проверку.");

            var lines = FirmwareProfiles.Review(profile, report.Packages).Select(item =>
                $"{item.Rule.Package} · {RiskLabel(item.Rule.Risk)} · {item.Status}\n{item.Rule.Purpose}\n" +
                $"Последствия: {item.Rule.Consequence}\n" +
                $"Зависимости: {string.Join(", ", item.Rule.Dependencies.DefaultIfEmpty("не указаны"))}\n" +
                $"Восстановление по данным автора: {item.Rule.Recovery}");
            FirmwareReview = $"Источник по данным автора: {profile.Source}\nДата проверки автором: {profile.ReviewedOn:yyyy-MM-dd}\n" +
                $"SHA-256 файла: {catalog.Sha256}\n\n" + string.Join("\n\n", lines);
            Status = "План исследования сформирован. Изменений на ТВ нет.";
        }
        catch
        {
            FirmwareReview = "Проверка прервана. Сформируйте план заново.";
            throw;
        }
    }), _ => ReadyForChange);

    private ICommand? reviewFirmware;

    private static string RiskLabel(ProfileRisk risk) => risk switch
    {
        ProfileRisk.Low => "Низкий риск",
        ProfileRisk.Moderate => "Средний риск",
        ProfileRisk.High => "Высокий риск",
        _ => "Критический риск"
    };
}
