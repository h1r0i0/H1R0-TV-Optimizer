using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Text.RegularExpressions;

namespace H1R0.TV;

public sealed record DiagnosticSource(string Id, string Title, string Url);
public sealed record AiFinding(string Explanation, string Confidence, string[] Sources);
public sealed record AiDiagnosticResult(string Summary, AiFinding[] Findings);
public sealed class AiProviderException(string message) : Exception(message);

public sealed partial class AiDiagnostics
{
    private const int ResponseLimit = 256 * 1024;
    private static readonly HttpClient Client = new(new HttpClientHandler
    {
        AllowAutoRedirect = false,
        UseCookies = false
    });
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web)
    {
        PropertyNameCaseInsensitive = false,
        AllowDuplicateProperties = false,
        UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow,
        MaxDepth = 12
    };
    private static readonly DiagnosticSource[] SourceList =
    [
        new("anr", "Android Developers · ANR", "https://developer.android.com/topic/performance/vitals/anr"),
        new("lmk", "Android Developers · расход памяти", "https://developer.android.com/topic/performance/issues/lmk"),
        new("startup", "Android Developers · запуск приложения", "https://developer.android.com/topic/performance/vitals/launch-time"),
        new("boot", "AOSP · причины загрузки", "https://source.android.com/docs/core/architecture/bootloader/boot-reason")
    ];

    public static IReadOnlyList<DiagnosticSource> Sources { get; } = Array.AsReadOnly(SourceList);

    public static string Preview(DiagnosticEvidence evidence) => JsonSerializer.Serialize(evidence, Json);

    // Offline, deterministic guidance. No provider, device command or network.
    // False describes only the collected sample; null remains unknown.
    public static string AnalyzeLocally(DiagnosticEvidence evidence)
    {
        var rows = new (string Name, bool? Signal, string Recommendation)[]
        {
            ("ANR", evidence.AnrObserved, "В выборке есть признак зависания приложения. Проверьте повторяемость и обновления конкретного приложения."),
            ("Watchdog", evidence.WatchdogObserved, "Есть признак срабатывания watchdog. Сопоставьте с журналом, температурой и моментом перезагрузки; причина не установлена."),
            ("Kernel panic", evidence.KernelPanicReported, "Причина загрузки содержит признак kernel panic. Сохраните локальный отчёт и проверьте официальную поддержку; не перепрошивайте наугад."),
            ("Свободная ОЗУ < 256 МиБ", evidence.AvailableMemoryUnder256MiB, "Доступной памяти мало по ориентировочному порогу. Повторите замеры при одинаковой нагрузке, проверьте сторонние приложения."),
            ("Свободное место < 512 МиБ", evidence.FreeStorageUnder512MiB, "Мало свободного места на /data. Проверьте ненужные загрузки и приложения через штатные настройки; не удаляйте системные файлы.")
        };
        var positive = rows.Count(row => row.Signal == true);
        var unknown = rows.Count(row => row.Signal is null);
        return "Локальный анализ по правилам (без ИИ-провайдера). Данные не отправляются.\n" +
            $"Признаков в выборке: {positive} из {rows.Length}; неизвестно: {unknown}.\n\n" +
            string.Join("\n\n", rows.Select(row => row.Name + ": " + (row.Signal switch
            {
                true => row.Recommendation,
                false => "В доступной выборке признак не подтверждён.",
                null => "Нет достаточных данных; повторите диагностику."
            }))) +
            "\n\nЭто не диагноз причины неисправности и не разрешение на изменение системных пакетов.";
    }

    public Task<AiDiagnosticResult> AnalyzeAsync(Uri endpoint, string model, string key, DiagnosticEvidence evidence,
        bool confirmed, CancellationToken token) => AnalyzeAsync(Client, endpoint, model, key, evidence, confirmed, token);

    internal static async Task<AiDiagnosticResult> AnalyzeAsync(HttpClient client, Uri endpoint, string model, string key,
        DiagnosticEvidence evidence, bool confirmed, CancellationToken token)
    {
        if (!confirmed) throw new InvalidOperationException("Передача отчёта требует подтверждения.");
        if (!endpoint.IsAbsoluteUri || endpoint.Scheme != "https" || endpoint.UserInfo.Length != 0 ||
            endpoint.Query.Length != 0 || endpoint.Fragment.Length != 0 ||
            !endpoint.AbsolutePath.EndsWith("/chat/completions", StringComparison.Ordinal) || !ModelName().IsMatch(model))
            throw new ArgumentException("Укажите HTTPS-адрес /chat/completions и идентификатор модели.");
        if (key.Length > 4096 || key.Any(c => c <= ' ' || c >= 127))
            throw new ArgumentException("Недопустимый формат ключа провайдера.");

        using var request = new HttpRequestMessage(HttpMethod.Post, endpoint);
        if (key.Length > 0) request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", key);
        var input = new
        {
            model,
            messages = new[]
            {
                new { role = "system", content = "Ты анализируешь ограниченные признаки Android TV. Отвечай на русском. " +
                    "Не выводи команды и инструкции, меняющие систему. Не определяй точную причину по одному признаку. " +
                    "null означает отсутствие данных, а пороги памяти и диска являются ориентиром. " +
                    "Верни только JSON: {\"summary\":\"...\",\"findings\":[{\"explanation\":\"...\",\"confidence\":\"low|medium\",\"sources\":[\"id\"]}]}. " +
                    "Используй только идентификаторы источников из запроса, укажи недостаток подтверждений." },
                new { role = "user", content = JsonSerializer.Serialize(new { evidence, sources = SourceList }, Json) }
            }
        };
        request.Content = JsonContent.Create(input);
        using var deadline = CancellationTokenSource.CreateLinkedTokenSource(token);
        deadline.CancelAfter(TimeSpan.FromSeconds(45));
        HttpResponseMessage response;
        try { response = await client.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, deadline.Token); }
        catch (HttpRequestException) { throw new AiProviderException("HTTPS-соединение с провайдером не установлено."); }
        using (response)
        {
            if (!response.IsSuccessStatusCode)
                throw new AiProviderException((int)response.StatusCode switch
                {
                    401 or 403 => "Провайдер отклонил ключ или доступ к модели.",
                    404 => "Провайдер не нашёл указанный маршрут API или модель.",
                    429 => "Достигнут лимит запросов или исчерпана квота провайдера.",
                    >= 500 => "Провайдер временно недоступен.",
                    _ => $"Провайдер диагностики отклонил запрос (HTTP {(int)response.StatusCode})."
                });
            await using var stream = await response.Content.ReadAsStreamAsync(deadline.Token);
            var buffer = new byte[ResponseLimit + 1];
            var length = await stream.ReadAtLeastAsync(buffer, buffer.Length, false, deadline.Token);
            if (length > ResponseLimit) throw new InvalidDataException("Ответ диагностики превышает допустимый размер.");
            using var document = JsonDocument.Parse(buffer.AsMemory(0, length));
            if (!document.RootElement.TryGetProperty("choices", out var choices) || choices.ValueKind != JsonValueKind.Array ||
                choices.GetArrayLength() != 1 || !choices[0].TryGetProperty("message", out var message) ||
                message.ValueKind != JsonValueKind.Object || !message.TryGetProperty("content", out var content) ||
                content.ValueKind != JsonValueKind.String || message.TryGetProperty("tool_calls", out _) ||
                message.TryGetProperty("function_call", out _))
                throw new InvalidDataException("Провайдер не вернул один текстовый отчёт.");
            return ParseResult(content.GetString()!);
        }
    }

    internal static AiDiagnosticResult ParseResult(string content)
    {
        var result = JsonSerializer.Deserialize<AiDiagnosticResult>(content, Json);
        if (result is null || !ValidText(result.Summary, 1800) || result.Findings is not { Length: <= 6 } ||
            result.Findings.Any(item => item is null || !ValidText(item.Explanation, 900) ||
                item.Confidence is not ("low" or "medium") || item.Sources is not { Length: > 0 and <= 4 } ||
                item.Sources.Distinct(StringComparer.Ordinal).Count() != item.Sources.Length ||
                item.Sources.Any(source => !SourceList.Any(known => known.Id == source))))
            throw new InvalidDataException("Формат диагностического отчёта или его источников не подтверждён.");
        return result;
    }

    private static bool ValidText(string? value, int limit) => value is { Length: > 0 } &&
        value.Length <= limit && !string.IsNullOrWhiteSpace(value);

    [GeneratedRegex(@"\A[a-zA-Z0-9][a-zA-Z0-9._:/-]{0,127}\z")]
    private static partial Regex ModelName();
}
