using System.IO;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using System.Windows;
using System.Windows.Input;
using Microsoft.Win32;

namespace H1R0.TV;

public sealed partial class MainViewModel
{
    private ICommand? downloadTrustedFirmware;
    private string otaSignerSha256 = "";

    public string OtaSignerSha256 { get => otaSignerSha256; set => Set(ref otaSignerSha256, value); }

    public ICommand DownloadTrustedFirmware => downloadTrustedFirmware ??= new ActionCommand(_ => RunAsync(async token =>
    {
        var pin = OtaSignerSha256.Trim();
        if (pin.Length != 64 || !pin.All(char.IsAsciiHexDigit))
            throw new ArgumentException("Введите доверенный SHA-256 сертификата из независимого официального источника.");
        var manifest = Choose("Подписанный каталог OTA", "JSON|*.json");
        if (manifest is null) return;
        var signature = Choose("Отдельная подпись каталога RSA-PSS/SHA-256", "Подпись|*.sig");
        if (signature is null) return;
        var certificate = Choose("Сертификат подписанта каталога", "Сертификат DER|*.cer");
        if (certificate is null) return;
        var target = SelectedDevice!;
        var observed = await OtaInspector.ReadTargetAsync(adb!, target.Id, token);
        TrustedFirmwareDownload download;
        try
        {
            using var signer = X509CertificateLoader.LoadCertificate(await ReadBounded(certificate, 32 * 1024, token));
            download = TrustedFirmwareDownload.Verify(await ReadBounded(manifest, 32 * 1024, token),
                await ReadBounded(signature, 1024, token), signer, pin, observed);
        }
        catch (CryptographicException) { throw new InvalidDataException("Сертификат каталога повреждён или имеет неподдерживаемый формат."); }
        if (MessageBox.Show(download.Summary, "Скачать проверяемый OTA на компьютер?",
            MessageBoxButton.YesNo, MessageBoxImage.Question, MessageBoxResult.No) != MessageBoxResult.Yes) return;
        var dialog = new SaveFileDialog { Filter = "Android OTA ZIP|*.zip", FileName = "firmware.zip" };
        if (dialog.ShowDialog() != true) return;
        if (SelectedDevice != target || await OtaInspector.ReadTargetAsync(adb!, target.Id, token) != observed)
            throw new InvalidOperationException("ТВ изменился. Повторите проверку каталога.");
        try
        {
            var result = await download.DownloadAsync(dialog.FileName, token);
            OtaReport = $"Загружен OTA для {observed.Identity.Model} · {observed.Region}.\nSHA-256: {result.Sha256}\n" +
                "Подпись внешнего каталога, хеш файла и метаданные проверены. Установка прошивки выполняется только штатными средствами производителя.";
            Status = "OTA сохранён на компьютере.";
        }
        catch (System.Net.Http.HttpRequestException) { throw new IOException("Официальный источник прошивки недоступен."); }
    }), _ => ReadyForChange);

    private static string? Choose(string title, string filter)
    {
        var dialog = new OpenFileDialog { Title = title, Filter = filter, CheckFileExists = true };
        return dialog.ShowDialog() == true ? dialog.FileName : null;
    }

    private static async Task<byte[]> ReadBounded(string path, int max, CancellationToken token)
    {
        await using var input = File.OpenRead(path);
        if (input.Length is <= 0 || input.Length > max) throw new InvalidDataException("Размер документа превышает лимит.");
        var bytes = new byte[(int)input.Length];
        await input.ReadExactlyAsync(bytes, token);
        return bytes;
    }
}
