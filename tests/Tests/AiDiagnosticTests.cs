using System.Net;
using System.Text.Json;
using H1R0.TV;

internal static class AiDiagnosticTests
{
    public static IEnumerable<(string Name, Func<Task> Run)> Cases =>
    [
        ("AI Diagnostics requires prior consent and sends only projected evidence", async () =>
        {
            var evidence = new DiagnosticEvidence(true, null, false, false, true);
            var handler = new FakeProvider();
            using var client = new HttpClient(handler);
            var endpoint = new Uri("https://provider.example/v1/chat/completions");
            try
            {
                await AiDiagnostics.AnalyzeAsync(client, endpoint, "test-model", "test-token", evidence, false, default);
                throw new Exception("Consent required");
            }
            catch (InvalidOperationException) { }
            Check(handler.Count == 0);
            var result = await AiDiagnostics.AnalyzeAsync(client, endpoint, "test-model", "test-token", evidence, true, default);
            Check(handler.Count == 1 && result.Findings.Single().Sources.Single() == "anr");
        }),
        ("Offline diagnostic rules distinguish observed, absent and unknown signals", () =>
        {
            var mixed = AiDiagnostics.AnalyzeLocally(new(true, null, false, true, null));
            Check(mixed.Contains("Признаков в выборке: 2 из 5; неизвестно: 2."));
            Check(mixed.Contains("Watchdog: Нет достаточных данных"));
            Check(mixed.Contains("Kernel panic: В доступной выборке признак не подтверждён."));
            Check(mixed.Contains("Данные не отправляются."));
            var unknown = AiDiagnostics.AnalyzeLocally(new(null, null, null, null, null));
            Check(unknown.Contains("Признаков в выборке: 0 из 5; неизвестно: 5."));
            Check(!unknown.Contains("В доступной выборке признак не подтверждён."));
            var all = AiDiagnostics.AnalyzeLocally(new(true, true, true, true, true));
            Check(all.Contains("Признаков в выборке: 5 из 5; неизвестно: 0."));
            Check(all.Contains("не разрешение на изменение системных пакетов"));
            return Task.CompletedTask;
        }),
        ("AI Diagnostics rejects non-catalog sources", () =>
        {
            try
            {
                AiDiagnostics.ParseResult("""{"summary":"Test","findings":[{"explanation":"Test","confidence":"low","sources":["unknown"]}]}""");
                throw new Exception("Source validation required");
            }
            catch (InvalidDataException) { }
            return Task.CompletedTask;
        })
    ];

    private static void Check(bool condition)
    {
        if (!condition) throw new Exception("Unexpected AI diagnostics result");
    }

    private sealed class FakeProvider : HttpMessageHandler
    {
        public int Count { get; private set; }

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken token)
        {
            Count++;
            Check(request.RequestUri!.Host == "provider.example" && request.Headers.Authorization?.Parameter == "test-token");
            using var outgoing = JsonDocument.Parse(await request.Content!.ReadAsStringAsync(token));
            Check(!outgoing.RootElement.TryGetProperty("tools", out _));
            using var content = JsonDocument.Parse(outgoing.RootElement.GetProperty("messages")[1].GetProperty("content").GetString()!);
            var keys = content.RootElement.GetProperty("evidence").EnumerateObject().Select(field => field.Name).ToHashSet();
            Check(keys.SetEquals(["anrObserved", "watchdogObserved", "kernelPanicReported", "availableMemoryUnder256MiB", "freeStorageUnder512MiB"]));
            var reply = """{"summary":"Диагностика","findings":[{"explanation":"Обнаружен сигнал ANR.","confidence":"medium","sources":["anr"]}]}""";
            return new(HttpStatusCode.OK)
            {
                Content = new StringContent(JsonSerializer.Serialize(new { choices = new[] { new { message = new { content = reply } } } }))
            };
        }
    }
}
