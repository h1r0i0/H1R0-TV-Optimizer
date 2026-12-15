using H1R0.TV;

internal static class AndroidAppManagerTests
{
    internal static (string Name, Func<Task> Run)[] Cases =>
    [
        ("APK native ABI, SDK, package and signing checks", Validate),
        ("APKS extracts under generated names and rejects duplicate entries", Stage),
        ("Happ source and Android install errors are narrow", Sources),
        ("APK updates protect system and multi-user package code", Installed),
        ("APK journal survives restart and records confirmation separately", History)
    ];

    private static Task History()
    {
        var folder = Directory.CreateTempSubdirectory("h1r0-apk-history-");
        try
        {
            var path = Path.Combine(folder.FullName, "history.db");
            var plan = new AndroidAppPlan("demo.apk", new string('A', 64), "org.h1r0.test", 7, 24, "x86",
                "cert", 1, 200, 6, new("maker", "model", "build", "private-serial", 0), "device", "3", 31);
            var id = new AndroidAppHistory(path).Begin(plan);
            using var connection = new Microsoft.Data.Sqlite.SqliteConnection($"Data Source={path};Pooling=False");
            connection.Open();
            using var query = connection.CreateCommand();
            query.CommandText = "SELECT status || ':' || original_version || ':' || (device_hash != 'private-serial') FROM apk_attempt";
            Check((string?)query.ExecuteScalar() == "pending:6:1");
            new AndroidAppHistory(path).Confirm(id);
            Check((string?)query.ExecuteScalar() == "confirmed:6:1");
            return Task.CompletedTask;
        }
        finally { folder.Delete(true); }
    }

    private static Task Validate()
    {
        const string signature = "397e98abed03c5f263ffaf4e8a1043b2a59f538b99e75cf152fa05a7e8007d8d";
        var apk = AndroidApkTools.Parse("""
            package: name='su.happ.proxyutility' versionCode='1773'
            minSdkVersion:'24'
            native-code: 'arm64-v8a' 'armeabi-v7a'
            """, "Signer #1 certificate SHA-256 digest: " + signature);
        Check(apk.MinSdk == 24 && apk.Version == 1773);
        Check(AndroidAppManager.ValidateSet([apk], 28, ["armeabi-v7a"]).Abi == "armeabi-v7a");
        Reject(() => AndroidAppManager.ValidateSet([apk], 23, ["armeabi-v7a"]));
        Reject(() => AndroidAppManager.ValidateSet([apk], 31, ["x86"]));
        Reject(() => AndroidAppManager.ValidateSet([apk, apk], 31, ["arm64-v8a"]));
        Reject(() => AndroidAppManager.ValidateSet([apk, apk with { Split = "cfg", Signers = ["other"] }], 31, ["arm64-v8a"]));
        Reject(() => AndroidAppManager.ValidateSet([apk, apk with { Split = "cfg", Version = 1200 }], 31, ["arm64-v8a"]));
        Check(AndroidAppManager.ValidateSet([apk, apk with { Split = "cfg" }], 31, ["arm64-v8a"]).Base == apk);
        return Task.CompletedTask;
    }

    private static Task Installed()
    {
        const string package = "org.h1r0.test";
        const string installed = "versionCode=5 minSdk=28\nflags=[ HAS_CODE ]\nUser 0: installed=true";
        Check(AndroidAppManager.ParseInstalledVersion(installed, 0, package) == 5);
        Check(AndroidAppManager.ParseInstalledVersion("Unable to find package: " + package, 0, package) is null);
        foreach (var dump in new[] { installed + "\nUser 10: installed=true", installed.Replace("HAS_CODE", "SYSTEM") })
        {
            try { AndroidAppManager.ParseInstalledVersion(dump, 0, package); }
            catch (InvalidOperationException) { continue; }
            throw new Exception("Unsafe update was accepted");
        }
        return Task.CompletedTask;
    }

    private static async Task Stage()
    {
        var dir = Directory.CreateTempSubdirectory("h1r0-apk-test-").FullName;
        try
        {
            var archive = Path.Combine(dir, "bundle.apks");
            void Build(string[] names)
            {
                if (File.Exists(archive)) File.Delete(archive);
                using var zip = System.IO.Compression.ZipFile.Open(archive, System.IO.Compression.ZipArchiveMode.Create);
                foreach (var name in names)
                {
                    using var data = zip.CreateEntry(name).Open();
                    data.WriteByte(42);
                }
            }
            Build(["../../base.apk", "nested/config.apk"]);
            using (var result = await StagedApks.CreateAsync(archive, default))
            {
                Check(result.Bytes == 2 && result.Paths.Select(Path.GetFileName).SequenceEqual(["part-0.apk", "part-1.apk"]));
            }
            Build(["base.apk", "BASE.APK"]);
            try { using var bad = await StagedApks.CreateAsync(archive, default); }
            catch (InvalidDataException) { return; }
            throw new Exception("Duplicate entries accepted");
        }
        finally { Directory.Delete(dir, true); }
    }

    private static Task Sources()
    {
        Check(OfficialAndroidApps.AllowedSource(new(OfficialAndroidApps.HappReleases + "/download/4.13.0/Happ.apk")));
        Check(OfficialAndroidApps.AllowedSource(new("https://github.com/romanvht/ByeByeDPI/releases/download/v.1.8.3/ByeByeDPI-v1.8.3-universal-release.apk")));
        Check(!OfficialAndroidApps.AllowedSource(new("https://github.com.evil.example/Happ.apk")));
        Check(!OfficialAndroidApps.AllowedSource(new("http://release-assets.githubusercontent.com/sample")));
        Check(AndroidAppManager.InstallError("INSTALL_FAILED_UPDATE_INCOMPATIBLE").Contains("Подпись"));
        return Task.CompletedTask;
    }

    private static void Reject(Action action)
    {
        try { action(); }
        catch (InvalidDataException) { return; }
        throw new Exception("Incompatible APK accepted");
    }

    private static void Check(bool success)
    {
        if (!success) throw new Exception("APK manager assertion failed");
    }
}
