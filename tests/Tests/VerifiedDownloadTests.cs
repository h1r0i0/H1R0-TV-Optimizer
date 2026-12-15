using System.Net;
using System.Security.Cryptography;
using H1R0.TV;

internal static class VerifiedDownloadTests
{
    internal static (string Name, Func<Task> Run)[] Cases =>
    [
        ("Verified download follows approved redirects and publishes exact bytes", Accept),
        ("Verified download preserves existing file on redirect, hash, length, size and HTTP failures", Reject),
        ("Verified download cancels mid-stream and removes the partial file", Cancel)
    ];

    private static readonly Uri Source = new("https://publisher.example/release.apk");
    private static readonly Uri Asset = new("https://assets.example/object");
    private static readonly byte[] Bytes = [1, 2, 3, 4];
    private static string Digest => Convert.ToHexString(SHA256.HashData(Bytes));
    private static bool Allowed(Uri uri) => uri == Source || uri == Asset;

    private static async Task Accept()
    {
        using var sandbox = new Sandbox();
        using var http = new HttpClient(new Handler(uri => uri == Source
            ? Redirect(Asset.AbsoluteUri) : Response(new ByteArrayContent(Bytes))));
        await VerifiedDownload.DownloadAsync(http, Source, sandbox.Target, Digest, 16, Allowed, default);
        Check((await File.ReadAllBytesAsync(sandbox.Target)).SequenceEqual(Bytes));
        Check(Directory.GetFiles(sandbox.Path).Length == 1);
    }

    private static async Task Reject()
    {
        var cases = new (Func<Uri, HttpResponseMessage> Response, long Limit)[]
        {
            (_ => Redirect("https://elsewhere.example/object"), 16),
            (_ => Redirect(Source.AbsoluteUri), 16),
            (_ => Response(new ByteArrayContent([1, 2, 3, 5])), 16),
            (_ => Response(new ByteArrayContent(Bytes)), 3),
            (_ => Response(new StreamContent(new UnknownLengthStream(Bytes))), 3),
            (_ => Response(new ByteArrayContent(Bytes) { Headers = { ContentLength = 6 } }), 16),
            (_ => Response(new ByteArrayContent(Bytes), HttpStatusCode.PartialContent), 16)
        };
        foreach (var item in cases)
        {
            using var sandbox = new Sandbox();
            using var http = new HttpClient(new Handler(uri =>
            {
                Check(Allowed(uri));
                return item.Response(uri);
            }));
            try
            {
                await VerifiedDownload.DownloadAsync(http, Source, sandbox.Target, Digest, item.Limit, Allowed, default);
                throw new Exception("Unsafe download was accepted.");
            }
            catch (Exception ex) when (ex is InvalidDataException or HttpRequestException) { }
            sandbox.CheckUnchanged();
        }
    }

    private static async Task Cancel()
    {
        using var sandbox = new Sandbox();
        using var cancellation = new CancellationTokenSource();
        using var http = new HttpClient(new Handler(_ => Response(new StreamContent(new CancelAfterFirstRead(cancellation)))));
        try
        {
            await VerifiedDownload.DownloadAsync(http, Source, sandbox.Target, Digest, 16, Allowed, cancellation.Token);
            throw new Exception("Cancelled download was accepted.");
        }
        catch (OperationCanceledException) when (cancellation.IsCancellationRequested) { }
        sandbox.CheckUnchanged();
    }

    private static HttpResponseMessage Response(HttpContent content, HttpStatusCode status = HttpStatusCode.OK) => new(status) { Content = content };
    private static HttpResponseMessage Redirect(string target) => new(HttpStatusCode.Found) { Headers = { Location = new Uri(target) } };

    private static void Check(bool success)
    {
        if (!success) throw new Exception("Verified download assertion failed.");
    }

    private sealed class Sandbox : IDisposable
    {
        internal string Path { get; } = Directory.CreateDirectory(
            System.IO.Path.Combine(AppContext.BaseDirectory, "h1r0-download-test-" + Guid.NewGuid().ToString("N"))).FullName;
        internal string Target => System.IO.Path.Combine(Path, "keep.apk");
        internal Sandbox() => File.WriteAllBytes(Target, [7]);
        internal void CheckUnchanged()
        {
            Check(File.ReadAllBytes(Target).SequenceEqual(new byte[] { 7 }));
            Check(Directory.GetFiles(Path).Length == 1);
        }
        public void Dispose() => Directory.Delete(Path, true);
    }

    private sealed class Handler(Func<Uri, HttpResponseMessage> response) : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken) =>
            Task.FromResult(response(request.RequestUri!));
    }

    private class UnknownLengthStream(byte[] content) : MemoryStream(content)
    {
        public override bool CanSeek => false;
    }

    private sealed class CancelAfterFirstRead(CancellationTokenSource cancellation) : UnknownLengthStream(Bytes)
    {
        private bool read;
        public override ValueTask<int> ReadAsync(Memory<byte> buffer, CancellationToken cancellationToken = default)
        {
            if (read) cancellation.Cancel();
            read = true;
            return base.ReadAsync(buffer[..1], cancellationToken);
        }
    }
}
