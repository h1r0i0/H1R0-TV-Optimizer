using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using System.Text.Json;
using H1R0.TV;

internal static class AndroidPlatformPolicyTests
{
    internal static (string Name, Func<Task> Run)[] Cases =>
    [
        ("Firmware manifest requires pinned trust, exact board and authenticated HTTPS origin", VerifyFirmware),
        ("Network stability keeps missing and denied observations unknown", Network),
        ("Network diagnostics stops before reading a replaced device", NetworkReplacement),
        ("Process output discards oversized responses instead of trusting a prefix", BoundedOutput)
    ];

    private static async Task BoundedOutput()
    {
        using var exact = new StringReader("Success");
        using var oversized = new StringReader("Success\n" + new string('x', 32768));
        Check(await BoundedProcessOutput.ReadAsync(exact, 7, default) == "Success");
        Check(await BoundedProcessOutput.ReadAsync(oversized, 16, default) is null);
        Check(oversized.Peek() == -1);
    }

    private static Task VerifyFirmware()
    {
        using var key = RSA.Create(2048);
        var request = new CertificateRequest("CN=H1R0 disposable fixture", key, HashAlgorithmName.SHA256, RSASignaturePadding.Pkcs1);
        using var cert = request.CreateSelfSigned(DateTimeOffset.UtcNow.AddMinutes(-1), DateTimeOffset.UtcNow.AddMinutes(2));
        var pin = cert.GetCertHashString(HashAlgorithmName.SHA256);
        var target = new OtaTarget(new("Xiaomi", "MIBOX4", "example/fingerprint", "fixture", 0), "v1", "oneday", "123")
            { Board = "oneday", Region = "GLOBAL" };
        var file = new FirmwareArtifact("Xiaomi", "MIBOX4", "oneday", "oneday", "GLOBAL", "v1",
            "example/fingerprint", "123", new("https://bigota.d.miui.com/example.zip"), new string('A', 64));
        byte[] Bytes(FirmwareArtifact artifact) => JsonSerializer.SerializeToUtf8Bytes(artifact,
            new JsonSerializerOptions { PropertyNamingPolicy = JsonNamingPolicy.CamelCase });
        byte[] Sign(byte[] bytes) => key.SignData(bytes, HashAlgorithmName.SHA256, RSASignaturePadding.Pss);
        var data = Bytes(file);
        var sig = Sign(data);
        Check(TrustedFirmwareDownload.Verify(data, sig, cert, pin, target).Summary.Contains("bigota.d.miui.com"));
        Reject(() => TrustedFirmwareDownload.Verify(data, sig, cert, pin, target with { Region = "CN" }));
        Reject(() => TrustedFirmwareDownload.Verify(data, sig, cert, pin, target with { HardwareRevision = null }));
        Reject(() => TrustedFirmwareDownload.Verify(data, sig, cert, new string('0', 64), target));
        sig[0] ^= 0x80;
        Reject(() => TrustedFirmwareDownload.Verify(data, sig, cert, pin, target));
        var outside = Bytes(file with { Url = new("https://bigota.d.miui.com.example.org/example.zip") });
        Reject(() => TrustedFirmwareDownload.Verify(outside, Sign(outside), cert, pin, target));
        return Task.CompletedTask;
    }

    private static Task Network()
    {
        Check(NetworkDiagnostics.ParseSample(null) == (null, null));
        Check(NetworkDiagnostics.ParseSample("Permission Denial") == (null, null));
        Check(NetworkDiagnostics.ParseSample("Active default network: 10\n" +
            "NetworkAgentInfo{network{10} [ Transports: VPN Capabilities: INTERNET&VALIDATED ]}") == (true, true));
        Check(NetworkDiagnostics.ParseSample("Active default network: 10\n" +
            "NetworkAgentInfo{network{10} [ Transports: WIFI Capabilities: INTERNET ]}") == (false, false));
        Check(NetworkDiagnostics.ParseSample("Active default network: 10\n" +
            "NetworkAgentInfo{network{10} [ Transports: WIFI | VPN Capabilities: INTERNET&VALIDATED ]}") == (true, true));
        return Task.CompletedTask;
    }

    private static async Task NetworkReplacement()
    {
        var fake = new FakeAdb();
        fake.Add(["devices", "-l"], "tv device transport_id:9");
        fake.Add(["-t", "9", "get-state"], "device");
        try
        {
            await new NetworkDiagnostics(new(fake)).CollectAsync(new Device("tv", "device", null) { TransportId = "8" }, default);
        }
        catch (InvalidOperationException) { fake.Verify(); return; }
        throw new Exception("Changed transport was accepted.");
    }

    private static void Reject(Action action)
    {
        try { action(); }
        catch (InvalidDataException) { return; }
        throw new Exception("Unsafe firmware accepted");
    }

    private static void Check(bool success)
    {
        if (!success) throw new Exception("Android platform assertion failed");
    }
}
