using System.IO;
using System.Net.Http;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;

namespace H1R0.TV;

public sealed partial class MainViewModel
{
    private ICommand? analyzeAi;
    private string aiEndpoint = "https://api.openai.com/v1/chat/completions";
    private string aiModel = "";
    private string aiResult = "";
    private string packageLookup = "";

    public string AiEndpoint { get => aiEndpoint; set => Set(ref aiEndpoint, value); }
    public string AiModel { get => aiModel; set => Set(ref aiModel, value); }
    public string AiResult { get => aiResult; private set => Set(ref aiResult, value); }
    public string AiPreview => report?.Evidence is { } evidence
        ? AiDiagnostics.Preview(evidence) : "Сначала соберите диагностику ТВ.";

    public string LocalDiagnosticSummary => report?.Evidence is { } evidence
        ? AiDiagnostics.AnalyzeLocally(evidence) : "Соберите диагностику ТВ. Локальный анализ не требует подключения к провайдеру.";

    public string PackageLookup
    {
        get => packageLookup;
        set
        {
            if (Set(ref packageLookup, value)) Notify(nameof(PackageExplanation));
        }
    }

    public string PackageExplanation
    {
        get
        {
            var name = PackageLookup.Trim();
            if (name.Length == 0) return "Введите идентификатор пакета из списка приложений.";
            if (report is null) return "Сначала соберите диагностику ТВ.";
            var package = report.Packages.FirstOrDefault(item => item.Name == name);
            if (package is null) return "Пакет отсутствует в текущем отчёте.";
            var manufacturer = report.Sections.FirstOrDefault(section => section.Name == "Производитель")?.Value;
            var model = report.Sections.FirstOrDefault(section => section.Name == "Модель")?.Value;
            var observation = manufacturer is null || model is null ? null :
                FirmwareObservations.ForModel(manufacturer, model).FirstOrDefault(item => item.Package == name);
            return observation is null ? $"{package.Kind} · {package.Status}. Подтверждённое назначение неизвестно." :
                $"{package.Kind} · {package.Status}. Опубликованное наблюдение: {observation.Finding}\n{observation.Source}";
        }
    }

    public ICommand AnalyzeAi => analyzeAi ??= new ActionCommand(parameter => RunAsync(async token =>
    {
        var observed = report;
        if (observed?.Evidence is not { } evidence) return;
        var model = AiModel.Trim();
        if (!Uri.TryCreate(AiEndpoint.Trim(), UriKind.Absolute, out var endpoint) || endpoint.Scheme != "https")
        {
            Status = "Укажите HTTPS-адрес провайдера диагностики.";
            return;
        }
        if (MessageBox.Show($"Получатель: {endpoint.IdnHost}\nМодель: {model}\n\n" +
                "Будут переданы указанные признаки и публичные ссылки на справочные материалы. " +
                "Провайдер также увидит IP подключения.\n\n" + AiDiagnostics.Preview(evidence),
                "Отправить диагностические признаки провайдеру?", MessageBoxButton.YesNo,
                MessageBoxImage.Question, MessageBoxResult.No) != MessageBoxResult.Yes) return;
        if (!ReferenceEquals(report, observed)) return;
        var passwordBox = parameter as PasswordBox;
        var key = passwordBox?.Password ?? "";
        passwordBox?.Clear();
        AiResult = "";
        try
        {
            var result = await new AiDiagnostics().AnalyzeAsync(endpoint, model, key, evidence, confirmed: true, token);
            if (!ReferenceEquals(report, observed)) return;
            var entries = result.Findings.Select(finding =>
                $"{finding.Explanation}\nОценка провайдера: {(finding.Confidence == "medium" ? "средняя" : "низкая")}\n" +
                string.Join("\n", finding.Sources.Select(id => AiDiagnostics.Sources.Single(source => source.Id == id))
                    .Select(source => $"{source.Title} · {source.Url}")));
            AiResult = result.Summary + "\n\n" + string.Join("\n\n", entries);
            Status = "Диагностический ответ получен.";
        }
        catch (AiProviderException ex)
        {
            AiResult = ex.Message;
            Status = AiResult;
        }
        catch (Exception ex) when (ex is HttpRequestException or InvalidDataException or System.Text.Json.JsonException or IOException or
            InvalidOperationException or ArgumentException or OperationCanceledException)
        {
            AiResult = "Отчёт не получен или формат ответа не подтверждён.";
            Status = ex is OperationCanceledException ? "Запрос отменён или истекло время ожидания." : AiResult;
        }
    }), _ => active is null && report?.Evidence is not null);
}
