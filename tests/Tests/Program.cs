using H1R0.TV;

if (args is ["--android-capabilities", var capabilityAdb, var capabilitySerial, var expectedSdk])
{
    using var deadline = new CancellationTokenSource(TimeSpan.FromMinutes(3));
    var client = new AdbClient(new AdbProcess(capabilityAdb));
    var selected = (await client.DevicesAsync(deadline.Token)).Single(x => x.Id == capabilitySerial && x.Ready);
    var snapshot = await new AndroidCapabilities(client).CollectAsync(selected, deadline.Token);
    Console.WriteLine($"Android {snapshot.AndroidVersion}, SDK {snapshot.Sdk}, {snapshot.ProductDevice}, HOME: {snapshot.HomeResolver}");
    foreach (var capability in snapshot.Capabilities)
        Console.WriteLine($"{capability.Name}: {capability.Evidence}");
    foreach (var route in snapshot.Routes)
        Console.WriteLine($"{route.Feature}: {route.Method}");
    var model = (await client.ReadAsync(selected.Id, deadline.Token, "getprop", "ro.product.model")).Output.Trim();
    var fingerprint = (await client.ReadAsync(selected.Id, deadline.Token, "getprop", "ro.build.fingerprint")).Output.Trim();
    var manufacturer = (await client.ReadAsync(selected.Id, deadline.Token, "getprop", "ro.product.manufacturer")).Output.Trim();
    if (manufacturer is "" or "unknown")
        manufacturer = (await client.ReadAsync(selected.Id, deadline.Token, "getprop", "ro.product.vendor.manufacturer")).Output.Trim();
    var fixtureManufacturer = manufacturer is "" or "unknown" ? null : manufacturer;
    if (snapshot.Sdk != int.Parse(expectedSdk) || !snapshot.InstanceMarkerObserved ||
        snapshot.Model is null || snapshot.Model != model || snapshot.Fingerprint is null || snapshot.Fingerprint != fingerprint ||
        snapshot.Manufacturer != fixtureManufacturer || snapshot.IdentityObserved != (fixtureManufacturer is not null))
        throw new InvalidOperationException("The selected TV image did not provide the expected SDK and identity evidence.");
    foreach (var feature in new[] { "android-tv", "current-user", "package-inventory", "network-interfaces", "memory", "storage", "processes" })
        if (snapshot.EvidenceFor(feature) != CapabilityEvidence.ObservedRead)
            throw new InvalidOperationException($"Required TV read probe failed: {feature}.");
    Console.WriteLine("PASS official TV image: read-only capability discovery");
    return 0;
}

if (args is ["--android-tv", var adbPath, var serial, var launcherApk, var mode])
{
    Check(mode is "standard" or "lab");
    Check(HomeSwitcher.IsolationLabEnabled == (mode == "lab"));
    using var deadline = new CancellationTokenSource(TimeSpan.FromMinutes(10));
    var token = deadline.Token;
    var transport = new AdbProcess(adbPath);
    var client = new AdbClient(transport);
    var selected = (await client.DevicesAsync(token)).Single(device => device.Id == serial && device.Ready);
    var features = await transport.RunAsync(["-s", selected.Id, "shell", "pm", "list", "features"], token);
    Check(features.Success && features.Output.Contains("feature:android.software.leanback", StringComparison.Ordinal));
    var report = await new AndroidDiagnostics(client).CollectAsync(selected, token);
    Check(report.Packages.Any(x => x.Name == "android" && x.Kind == "Системный"));
    Check(report.Sections.Single(x => x.Name == "Build fingerprint").Value is not null);
    Check(report.Sections.Single(x => x.Name == "ОЗУ доступно").Value is not null);
    Console.WriteLine("PASS Android TV Emulator: real ADB discovery, diagnostics and package enumeration");
    var catalog = await FirmwareProfiles.LoadBundledAsync(token);
    var review = await new FirmwareReviewService(client).CreateAsync(selected, catalog, token);
    Check(review is { IsBundled: true });
    Check(review!.Entries.Any(entry => entry.Rule.Package == OptimizationTests.FixturePackage &&
        entry.Status == "Кандидат для ручного исследования"));
    Check(review.Entries.Any(entry => entry.Rule.Package == "android" && entry.Rule.Risk == ProfileRisk.Critical));
    Check(catalog.Match(review.Identity with { Fingerprint = "different/firmware" }, null) is null);
    Console.WriteLine("PASS Android TV Emulator: trusted firmware profile, exact identity match and read-only review");

    var folder = Path.Combine(AppContext.BaseDirectory, $"tv-integration-{Guid.NewGuid():N}");
    Directory.CreateDirectory(folder);
    try
    {
        var journal = new RecoveryJournal(Path.Combine(folder, "recovery.db"));
        var device = new AndroidPackageDevice(client);
        var service = new OptimizationService(device, journal);
        const string fixture = OptimizationTests.FixturePackage;
        await Throws<InvalidOperationException>(() => service.PlanAsync(serial, "android", token));
        var plan = await service.PlanAsync(serial, fixture, token);
        await service.ApplyAsync(plan, token);
        Check(journal.List().Single().Status == "applied");
        var disabled = await device.InspectAsync(serial, plan.Identity, fixture, token);
        Check(disabled.State == EnabledState.DisabledUser && !disabled.EffectivelyEnabled);
        await service.RestoreAsync(serial, journal.List().Single().Id, token);
        Check(await device.InspectAsync(serial, plan.Identity, fixture, token) == plan.Package);
        Check(journal.List().Single().Status == "restored");
        Console.WriteLine("PASS Android TV Emulator: package guard, reversible disable and exact rollback");
        var home = new HomeSwitcher(client, journal, Path.Combine(folder, "home"));
        await home.InstallAsync(serial, launcherApk, token);
        var nativeHomeBefore = await transport.RunAsync(["-s", serial, "shell", "cmd", "package", "resolve-activity",
            "--brief", "--user", "0", "-a", "android.intent.action.MAIN", "-c", "android.intent.category.HOME"], token);
        await home.OpenAppAsync(serial, launcherApk, token);
        var nativeHomeAfter = await transport.RunAsync(["-s", serial, "shell", "cmd", "package", "resolve-activity",
            "--brief", "--user", "0", "-a", "android.intent.action.MAIN", "-c", "android.intent.category.HOME"], token);
        Check(nativeHomeBefore.Success && nativeHomeAfter.Success && nativeHomeBefore.Output == nativeHomeAfter.Output);
        Check(!Directory.Exists(Path.Combine(folder, "home")) ||
            !Directory.EnumerateFiles(Path.Combine(folder, "home"), "*.json").Any());
        Console.WriteLine("PASS Android TV Emulator: ordinary H1R0 app launch preserves native HOME");
        var trial = await home.PreviewAsync(serial, launcherApk, token);
        await VerifyLauncherNavigation(transport, serial, trial.Identity.UserId, token);
        var stockPackage = trial.Original.Split('/')[0];
        async Task<int?> StockState()
        {
            var dump = await transport.RunAsync(["-s", serial, "shell", "dumpsys", "package", stockPackage], token);
            Check(dump.Success);
            return HomeSwitcher.ParseStockState(dump.Output);
        }
        var initialState = await StockState();
        Check(initialState is 0 or 1);
        if (mode == "standard")
        {
            await ReportLauncherMemory(transport, serial, "foreground", token);
            await VerifyLauncherScreens(transport, serial, trial.Identity.UserId, token);
            // This exact image prefers the stock HOME. A production build
            // must refuse isolation before writing a recovery record.
            var roleBefore = await transport.RunAsync(["-s", serial, "shell", "dumpsys", "role"], token);
            Check(roleBefore.Success && HomeSwitcher.ParseHomeRole(roleBefore.Output, trial.Identity.UserId) == trial.OriginalRole);
            bool refused = false;
            try { await home.ActivateAsync(trial, token); }
            catch (InvalidOperationException ex) when (ex.Message ==
                "Экспериментальная изоляция HOME доступна только в лабораторной сборке тестов.")
            { refused = true; }
            Check(refused);
            Check(await StockState() == initialState);
            var roleAfter = await transport.RunAsync(["-s", serial, "shell", "dumpsys", "role"], token);
            Check(roleAfter.Success && HomeSwitcher.ParseHomeRole(roleAfter.Output, trial.Identity.UserId) == trial.OriginalRole);
            var resolverAfter = await transport.RunAsync(["-s", serial, "shell", "cmd", "package", "resolve-activity",
                "--brief", "--user", "0", "-a", "android.intent.action.MAIN", "-c", "android.intent.category.HOME"], token);
            Check(resolverAfter.Success && resolverAfter.Output == nativeHomeBefore.Output);
            Check(!Directory.Exists(Path.Combine(folder, "home")) ||
                !Directory.EnumerateFiles(Path.Combine(folder, "home"), "*.json").Any());
            Check((await transport.RunAsync(["-s", serial, "shell", "input", "keyevent", "KEYCODE_HOME"], token)).Success);
            bool stockVisible = false;
            for (int attempt = 0; attempt < 20; attempt++)
            {
                var foreground = await transport.RunAsync(["-s", serial, "shell", "dumpsys", "activity", "activities"], token);
                if (foreground.Success && HomeSwitcher.ForegroundMatches(foreground.Output, trial.Identity.UserId, trial.Original))
                { stockVisible = true; break; }
                await Task.Delay(750, token);
            }
            Check(stockVisible);
            await ReportLauncherMemory(transport, serial, "background after native HOME", token);
            Console.WriteLine("PASS standard Android TV build: stock priority refusal, untouched role/package, native HOME key, no recovery record");
            return 0;
        }
        await home.ActivateAsync(trial, token);
        Check(await StockState() == 3);
        await VerifyLauncherNavigation(transport, serial, trial.Identity.UserId, token);
        var recoveryPath = Directory.EnumerateFiles(Path.Combine(folder, "home"), "*.json").Single();
        var recovery = System.Text.Json.JsonSerializer.Deserialize<HomePreview>(await File.ReadAllBytesAsync(recoveryPath, token))!;
        Check(recovery.StockState == initialState && !recovery.Pending &&
            recovery.OriginalRole == stockPackage);
        var reopened = new HomeSwitcher(client, new RecoveryJournal(Path.Combine(folder, "recovery.db")), Path.Combine(folder, "home"));
        Check(!await reopened.RecoverPendingAsync(serial, token));
        await reopened.RestoreAsync(serial, token);
        Check(await StockState() == initialState);
        // A simulated interrupted commit must recover the same state after service restart.
        var trial2 = await home.PreviewAsync(serial, launcherApk, token);
        await home.ActivateAsync(trial2, token);
        recoveryPath = Directory.EnumerateFiles(Path.Combine(folder, "home"), "*.json").Single();
        recovery = System.Text.Json.JsonSerializer.Deserialize<HomePreview>(await File.ReadAllBytesAsync(recoveryPath, token))!;
        await File.WriteAllBytesAsync(recoveryPath, System.Text.Json.JsonSerializer.SerializeToUtf8Bytes(recovery with { Pending = true }), token);
        Check(await reopened.RecoverPendingAsync(serial, token));
        Check(await StockState() == initialState);
        Console.WriteLine("PASS Android TV Emulator: interrupted journal recovery after service restart");
        // A real reboot on the disposable CI emulator, never on a user device.
        var trial3 = await home.PreviewAsync(serial, launcherApk, token);
        await home.ActivateAsync(trial3, token);
        try
        {
            var boot = await transport.RunAsync(["-s", serial, "shell", "cat", "/proc/sys/kernel/random/boot_id"], token);
            Check(boot.Success && Guid.TryParse(boot.Output.Trim(), out _));
            Check((await transport.RunAsync(["-s", serial, "reboot"], token)).Success);
            bool booted = false;
            string lastReady = "";
            string lastUserState = "";
            for (int attempt = 0; attempt < 90; attempt++)
            {
                await Task.Delay(2000, token);
                try
                {
                    var ready = await transport.RunAsync(["-s", serial, "shell", "getprop", "sys.boot_completed"], token);
                    var bootId = await transport.RunAsync(["-s", serial, "shell", "cat", "/proc/sys/kernel/random/boot_id"], token);
                    var userState = await transport.RunAsync(["-s", serial, "shell", "am", "get-started-user-state",
                        trial3.Identity.UserId.ToString(System.Globalization.CultureInfo.InvariantCulture)], token);
                    lastReady = ready.Output.Trim();
                    lastUserState = userState.Output.Trim();
                    if (ready.Success && lastReady == "1" && bootId.Success &&
                        Guid.TryParse(bootId.Output.Trim(), out _) && bootId.Output.Trim() != boot.Output.Trim() &&
                        userState.Success && lastUserState == "RUNNING_UNLOCKED")
                    { booted = true; break; }
                }
                catch (TimeoutException) { }
            }
            if (!booted)
                throw new InvalidOperationException($"Reboot readiness failed: boot_completed={lastReady}; user={lastUserState}");
            // Read the actual state after Android's user is unlocked. Never
            // re-disable stock or reassign HOME to manufacture a passing test.
            await Task.Delay(5000, token);
            var afterBootState = await StockState();
            var resolved = await transport.RunAsync(["-s", serial, "shell", "cmd", "package", "resolve-activity",
                "--brief", "--user", trial3.Identity.UserId.ToString(System.Globalization.CultureInfo.InvariantCulture),
                "-a", "android.intent.action.MAIN", "-c", "android.intent.category.HOME"], token);
            Console.WriteLine($"HOME after real reboot: stock state={afterBootState?.ToString() ?? "unknown"}; resolver={resolved.Output.Trim()}");
            if (afterBootState != 3)
                throw new InvalidOperationException($"Stock HOME did not remain disabled after unlocked reboot: state={afterBootState?.ToString() ?? "unknown"}.");
            var homeLine = resolved.Output.Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).LastOrDefault();
            Check(resolved.Success && homeLine is not null && HomeSwitcher.TryNormalize(homeLine, out var actualHome) &&
                actualHome == HomeSwitcher.LauncherComponent);
            Check((await transport.RunAsync(["-s", serial, "shell", "input", "keyevent", "KEYCODE_WAKEUP"], token)).Success);
            var settings = await transport.RunAsync(["-s", serial, "shell", "am", "start", "-W", "-a", "android.settings.SETTINGS"], token);
            Check(settings.Success && settings.Output.Contains("Status: ok", StringComparison.Ordinal));
            var beforeKey = await transport.RunAsync(["-s", serial, "shell", "dumpsys", "activity", "activities"], token);
            Check(beforeKey.Success && !HomeSwitcher.ForegroundMatches(beforeKey.Output, trial3.Identity.UserId, HomeSwitcher.LauncherComponent));
            Check((await transport.RunAsync(["-s", serial, "shell", "input", "keyevent", "KEYCODE_HOME"], token)).Success);
            await VerifyLauncherNavigation(transport, serial, trial.Identity.UserId, token);
        }
        catch
        {
            // A failed persistence check must remain a failed test even when
            // the independent rollback succeeds.
            using var recoveryDeadline = new CancellationTokenSource(TimeSpan.FromSeconds(90));
            try
            {
                await reopened.RestoreAsync(serial, recoveryDeadline.Token);
                Console.WriteLine("PASS recovery after failed reboot test; persistence remains unverified");
            }
            catch (Exception ex)
            {
                Console.Error.WriteLine($"Reboot test rollback incomplete: {ex.Message}; recovery record retained.");
            }
            throw;
        }
        await reopened.RestoreAsync(serial, token);
        Check(await StockState() == initialState);
        Console.WriteLine("PASS Android TV Emulator: real reboot, persistent H1R0 HOME and exact rollback");
        var stock = await transport.RunAsync(["-s", serial, "shell", "dumpsys", "activity", "activities"], token);
        Check(stock.Success && HomeSwitcher.ForegroundMatches(stock.Output, trial.Identity.UserId, trial.Original));
        Check(!Directory.EnumerateFiles(Path.Combine(folder, "home"), "*.json").Any());
        Console.WriteLine("PASS Android TV Emulator: launcher install, D-pad focus, HOME switch and stock restoration");
    }
    finally
    {
        var homes = Path.Combine(folder, "home");
        if (Directory.Exists(homes) && Directory.EnumerateFiles(homes, "*.json").Any())
            Console.Error.WriteLine("HOME recovery record remains in the test directory: " + folder);
        else Directory.Delete(folder, recursive: true);
    }
    return 0;
}

var cases = new (string Name, Func<Task> Run)[]
{
    ("Launcher memory measurement requires a unique positive TOTAL PSS", () =>
    {
        Check(ParseLauncherPss("  TOTAL PSS: 24576 TOTAL RSS: 42000") == 24576);
        Check(ParseLauncherPss("TOTAL PSS: 0") is null);
        Check(ParseLauncherPss("TOTAL RSS: 42000") is null);
        Check(ParseLauncherPss("TOTAL PSS: 100\nTOTAL PSS: 200") is null);
        Check(ParseLauncherPss("No process found for package") is null);
        return Task.CompletedTask;
    }),
    ("Standard Core build excludes the stock HOME isolation experiment", () =>
    {
        Check(!HomeSwitcher.IsolationLabEnabled);
        return Task.CompletedTask;
    }),
    ("HOME instance binding rejects unavailable and changed Android IDs", () =>
    {
        var first = HomeSwitcher.HashAndroidId("0123456789abcdef");
        Check(first is { Length: 64 });
        Check(first == HomeSwitcher.HashAndroidId("123456789ABCDEF\r\n"));
        Check(first != HomeSwitcher.HashAndroidId("0123456789abcdee"));
        foreach (var invalid in new[] { "", "null", "0", "0000000000000000", "Permission denied", "1234;id", "123456789abcdef00" })
            Check(HomeSwitcher.HashAndroidId(invalid) is null);
        return Task.CompletedTask;
    }),
    ("Pinned ADB transport never falls back to serial after disconnect", async () =>
    {
        var fake = new FakeAdb();
        fake.Add(["devices", "-l"], "tvA device transport_id:7\ntvB device transport_id:8");
        fake.Add(["-t", "7", "get-state"], "device");
        fake.Add(["-t", "7", "shell", "getprop", "ro.boot.hardware.revision"], "rev1");
        fake.Add(["-t", "7", "shell", "getprop", "ro.boot.hardware.revision"], "", 1);
        var (bound, transportId) = await new AdbClient(fake).PinAsync("tvA", default);
        Check(transportId == "7");
        Check(await bound.HardwareRevisionAsync("tvA", default) == "rev1");
        await Throws<InvalidOperationException>(() => bound.HardwareRevisionAsync("tvB", default));
        Check(await bound.HardwareRevisionAsync("tvA", default) is null);
        fake.Verify();
    }),
    ("ADB pin rejects duplicate and missing transport identities", async () =>
    {
        var fake = new FakeAdb();
        fake.Add(["devices", "-l"], "tvA device transport_id:7\ntvA device transport_id:8");
        fake.Add(["devices", "-l"], "tvA device model:TV");
        fake.Add(["devices", "-l"], "tvA device transport_id:7 transport_id:8");
        fake.Add(["devices", "-l"], "tvA unauthorized transport_id:7");
        var adb = new AdbClient(fake);
        for (int i = 0; i < 4; i++)
            await Throws<InvalidOperationException>(() => adb.PinAsync("tvA", default));
        fake.Verify();
    }),
    ("HOME role parser distinguishes explicit holder, empty role and ambiguous dumps", () =>
    {
        const string role = """
            {
              user_states={
                user_id=0
                version=1
                roles=[
                  {
                    name=android.app.role.HOME
                    fallback_enabled=true
                    holders=com.google.android.tvlauncher
                  }
                ]
              }
              user_states={
                user_id=10
                roles=[
                  {
                    name=android.app.role.HOME
                    fallback_enabled=true
                    holders=org.h1r0.tv.launcher
                  }
                ]
              }
            }
            """;
        Check(HomeSwitcher.ParseHomeRole(role, 0) == "com.google.android.tvlauncher");
        Check(HomeSwitcher.ParseHomeRole(role, 10) == HomeSwitcher.LauncherPackage);
        Check(HomeSwitcher.ParseHomeRole(role, 1) is null);
        Check(HomeSwitcher.ParseHomeRole(role.Replace("holders=com.google.android.tvlauncher", ""), 0) == "");
        Check(HomeSwitcher.ParseHomeRole(role.Replace("holders=com.google.android.tvlauncher",
            "holders=com.google.android.tvlauncher\nholders=org.h1r0.tv.launcher"), 0) is null);
        Check(HomeSwitcher.ParseHomeRole(role.Replace("holders=com.google.android.tvlauncher", "holders=bad;id"), 0) is null);
        Check(HomeSwitcher.ParseHomeRole("Permission denied", 0) is null);
        return Task.CompletedTask;
    }),
    ("HOME stock state parser rejects ambiguous and non-installed records", () =>
    {
        Check(HomeSwitcher.ParseStockState("  User 0: installed=true hidden=false enabled=0 instant=false") == 0);
        Check(HomeSwitcher.ParseStockState("  User 0: installed=true hidden=false enabled=3 instant=false") == 3);
        Check(HomeSwitcher.ParseStockState("  User 10: installed=true enabled=1") is null);
        Check(HomeSwitcher.ParseStockState("  User 0: installed=false enabled=1") is null);
        Check(HomeSwitcher.ParseStockState("  User 0: installed=true enabled=1\n  User 0: installed=true enabled=0") is null);
        return Task.CompletedTask;
    }),
    ("Higher-priority stock HOME blocks mutation", async () =>
    {
        const string stock = "com.google.android.tvlauncher/.MainActivity";
        const string candidates = """
            priority=2 preferredOrder=0 match=0x108000 specificIndex=-1 isDefault=true
              ActivityInfo:
                name=com.google.android.tvlauncher.MainActivity
                packageName=com.google.android.tvlauncher
            priority=0 preferredOrder=0 match=0x108000 specificIndex=-1 isDefault=true
              ActivityInfo:
                name=org.h1r0.tv.launcher.HomeActivity
                packageName=org.h1r0.tv.launcher
            """;
        await Throws<InvalidOperationException>(() =>
        {
            HomeSwitcher.VerifyHomePriorities(candidates, stock, HomeSwitcher.LauncherComponent);
            return Task.CompletedTask;
        });
        HomeSwitcher.VerifyHomePriorities(candidates.Replace("priority=2", "priority=0"), stock, HomeSwitcher.LauncherComponent);
    }),

    ("Foreground verification rejects ambiguous resumed activities and reports system dialog", () =>
    {
        const string dialog = "topResumedActivity=ActivityRecord{123 u0 com.google.android.tvlauncher/.dialog.ShowDialogsActivity t11}";
        const string own = "mResumedActivity=ActivityRecord{456 u0 org.h1r0.tv.launcher/.HomeActivity t12}";
        Check(HomeSwitcher.ForegroundComponents(dialog, 0).SequenceEqual(["com.google.android.tvlauncher/.dialog.ShowDialogsActivity"]));
        Check(!HomeSwitcher.ForegroundMatches(dialog + "\n" + own, 0, HomeSwitcher.LauncherComponent));
        Check(HomeSwitcher.ForegroundMatches(own + "\n" + own, 0, HomeSwitcher.LauncherComponent));
        return Task.CompletedTask;
    }),
    ("HOME component parsing enforces shell-safe canonical names and exact foreground user", () =>
    {
        Check(HomeSwitcher.TryNormalize("org.h1r0.tv.launcher/org.h1r0.tv.launcher.HomeActivity", out var home));
        Check(home == HomeSwitcher.LauncherComponent);
        Check(!HomeSwitcher.TryNormalize("org.h1r0.tv.launcher/.Home;id", out _));
        const string dump = "topResumedActivity=ActivityRecord{abcd u10 org.h1r0.tv.launcher/.HomeActivity t1}";
        Check(HomeSwitcher.ForegroundMatches(dump, 10, HomeSwitcher.LauncherComponent));
        Check(!HomeSwitcher.ForegroundMatches(dump, 0, HomeSwitcher.LauncherComponent));
        return Task.CompletedTask;
    }),
    ("Performance metrics parse available memory, /data and CPU counters", () =>
    {
        Check(PerformanceSampler.ParseMemory("MemTotal: 1048576 kB\nMemAvailable: 262144 kB\n") == 256);
        Check(PerformanceSampler.ParseMemory("MemFree: 999 kB") is null);
        Check(PerformanceSampler.ParseStorage("Filesystem 1K-blocks Used Available Use% Mounted on\n/dev/block/dm-1 100000 67232 32768 67% /data") == 32);
        Check(PerformanceSampler.ParseStorage("Permission denied") is null);
        var before = PerformanceSampler.ParseCpu("cpu  100 0 0 100 0 0 0 0 99 0\ncpu0 100 0 0 100");
        var after = PerformanceSampler.ParseCpu("cpu  125 0 0 175 0 0 0 0 999 0");
        Check(PerformanceSampler.CpuUsage(before, after) == 25);
        Check(PerformanceSampler.CpuUsage(after, before) is null);
        Check(PerformanceSampler.CpuUsage(before, before) is null);
        Check(PerformanceSampler.ParseCpu("cpu 1 2") is null);
        Check(PerformanceSampler.Median(new double[] { 9, 2, 4 }) == 4);
        Check(PerformanceSampler.Median(new double[] { 2, 4 }) is null);
        return Task.CompletedTask;
    }),
    ("Performance comparison preserves unavailable values and rejects another firmware", async () =>
    {
        var identity = new TvIdentity("Test", "TV", "firmware", "serial", 0);
        var before = new PerformanceSnapshot(identity, DateTimeOffset.UtcNow, 256, null, 25);
        var after = before with { CapturedAt = before.CapturedAt.AddSeconds(1), MemoryMiB = 300, CpuPercent = 20 };
        var rows = PerformanceSampler.Compare(before, after);
        Check(rows.Count == 3 && rows[1].Change == "Недоступно" && rows[2].Change.EndsWith("п.п."));
        await Throws<InvalidOperationException>(() => Task.Run(() =>
            PerformanceSampler.Compare(before, after with { Identity = identity with { Fingerprint = "other" } })));
    }),
    ("SQLite persists the selected ADB path with Unicode and spaces", async () =>
    {
        var path = Path.Combine(AppContext.BaseDirectory, $"Параметры {Guid.NewGuid():N}.db");
        try
        {
            var store = new LocalSettings(path);
            Check(await store.GetAdbPathAsync(default) is null);
            var expected = Path.Combine(AppContext.BaseDirectory, "Инструменты Android", "adb.exe");
            await store.SetAdbPathAsync(expected, default);
            Check(await new LocalSettings(path).GetAdbPathAsync(default) == expected);
            await store.SetAdbPathAsync(expected + ".new", default);
            Check(await store.GetAdbPathAsync(default) == expected + ".new");
        }
        finally { File.Delete(path); }
    }),
    ("No devices", async () =>
    {
        var fake = new FakeAdb();
        fake.Add(["devices", "-l"], "List of devices attached\r\n");
        Check((await new AdbClient(fake).DevicesAsync(default)).Count == 0);
        fake.Verify();
    }),
    ("Multiple devices, offline and unauthorized", async () =>
    {
        var fake = new FakeAdb();
        fake.Add(["devices", "-l"], "List of devices attached\ntvA device model:Test_TV\ntvB offline\ntvC unauthorized\n");
        var devices = await new AdbClient(fake).DevicesAsync(default);
        Check(devices.Count == 3 && devices[0] == new Device("tvA", "device", "Test TV"));
        Check(!devices[1].Ready && !devices[2].Ready);
        await Throws<InvalidOperationException>(() => new AndroidDiagnostics(new(fake)).CollectAsync(devices[2], default));
        fake.Verify();
    }),
    ("Endpoint validation", () =>
    {
        Check(AdbClient.Endpoint("192.168.10.5", "5555") == "192.168.10.5:5555");
        Check(AdbClient.Endpoint("fe80::1", "1234") == "[fe80::1]:1234");
        try { AdbClient.Endpoint("127.1", "1"); throw new Exception("Abbreviated IPv4 accepted"); }
        catch (ArgumentException) { }
        try { AdbClient.Endpoint("192.168.1.1", "5555; reboot"); throw new Exception("Invalid port accepted"); }
        catch (ArgumentException) { }
        return Task.CompletedTask;
    }),
    ("mDNS separates pairing and connect ports", async () =>
    {
        var fake = new FakeAdb();
        fake.Add(["mdns", "services"], "List of discovered mdns services\ntv _adb-tls-pairing._tcp 192.168.1.2:30000\ntv _adb-tls-connect._tcp [fd00::1]:5555\nrogue _adb-tls-connect._tcp example.net:5555");
        var discovered = await new AdbClient(fake).DiscoverAsync(default);
        Check(discovered.Count == 2 && discovered[0].Pairing && !discovered[1].Pairing);
        Check(discovered[1].Endpoint == "[fd00::1]:5555");
        fake.Verify();
    }),
    ("Pairing sends code over stdin", async () =>
    {
        var fake = new FakeAdb();
        fake.Add(["pair", "192.168.1.2:30000"], "Enter pairing code: Successfully paired to 192.168.1.2:30000", input: "123456");
        await new AdbClient(fake).PairAsync("192.168.1.2", "30000", "123456", default);
        await Throws<ArgumentException>(() => new AdbClient(fake).PairAsync("192.168.1.2", "30000", "1;4567", default));
        fake.Verify();
    }),
    ("Connect fails on ADB textual error with exit 0", async () =>
    {
        var fake = new FakeAdb();
        fake.Add(["connect", "192.168.1.2:5555"], "failed to connect");
        await Throws<InvalidOperationException>(() => new AdbClient(fake).ConnectAsync("192.168.1.2", "5555", default));
        fake.Add(["connect", "192.168.1.2:5555"], "already connected to 192.168.1.2:5555");
        await new AdbClient(fake).ConnectAsync("192.168.1.2", "5555", default);
        fake.Verify();
    }),
    ("Read-only report scoped to chosen device and active user", async () =>
    {
        var fake = new FakeAdb();
        AddReport(fake);
        var report = await new AndroidDiagnostics(new(fake)).CollectAsync(new("tv", "device", null), default);
        Check(report.Sections.Single(x => x.Name == "ОЗУ доступно").Value == "256 МиБ");
        Check(report.Sections.Single(x => x.Name == "Процессор").Value is null);
        Check(report.Sections.Single(x => x.Name == "Главный экран").Value == "com.tv.home/.Home");
        Check(report.Sections.Single(x => x.Name == "Причина загрузки по данным Android").Value == "watchdog");
        var failures = report.Sections.Single(x => x.Name == "Признаки зависаний и перезагрузок").Value!;
        Check(failures.Contains("Строк в выборке: 1") && failures.Contains("срабатывание watchdog"));
        Check(report.Packages.SequenceEqual(new PackageInfo[]
        {
            new("android", "Системный", "Включён"), new("com.example.tv", "Пользовательский", "Отключён")
        }));
        fake.Verify();
    }),
    ("App launch timing verifies component and does not compare unlike measurements", () =>
    {
        const string component = "org.test.tv/.Main";
        const string result = "Status: ok\nLaunchState: HOT\nActivity: org.test.tv/org.test.tv.Main\nTotalTime: 0\nWaitTime: 43";
        Check(PerformanceSampler.ParseAppLaunch(result, component) == new AppLaunchSample("HOT", "WaitTime", 43));
        Check(PerformanceSampler.ParseAppLaunch(result.Replace("org.test.tv", "org.other.tv"), component) is null);
        Check(PerformanceSampler.ParseAppLaunch(result + "\nLaunchState: COLD", component) is null);
        var before = new AppLaunchSnapshot(new("Test", "TV", "test/fp", "serial", 0), component, "3", "HOT", "WaitTime", [40, 42, 43]);
        Check(before.Milliseconds == 42 && PerformanceSampler.Comparable(before, before with { Samples = [20, 23, 24] }));
        Check(!PerformanceSampler.Comparable(before, before with { Metric = "TotalTime" }));
        Check(!PerformanceSampler.Comparable(before, before with { Version = "4" }));
        return Task.CompletedTask;
    }),
    ("Network snapshot uses only the selected TV and ignores other networks for validation", async () =>
    {
        var fake = new FakeAdb();
        void Shell(string[] args, string answer, int code = 0) => fake.Add(["-s", "tv", "shell", .. args], answer, code);
        fake.Add(["-s", "tv", "get-state"], "device");
        Shell(["ip", "-brief", "address"], "eth0 UP 192.0.2.3/24");
        Shell(["ip", "-4", "route", "show", "table", "all"], "default via 192.0.2.1 dev eth0");
        Shell(["ip", "-6", "route", "show", "table", "all"], "Operation not permitted", 1);
        Shell(["dumpsys", "connectivity"],
            "Active default network: 10\nNetworkAgentInfo{network{12} [ Capabilities: INTERNET&VALIDATED ]}\n" +
            "NetworkAgentInfo{network{10} [ Capabilities: INTERNET ]}");
        Shell(["settings", "get", "global", "private_dns_mode"], "hostname");
        Shell(["settings", "get", "global", "private_dns_specifier"], "dns.example.test");
        fake.Add(["-s", "tv", "get-state"], "device");
        var result = await new NetworkDiagnostics(new(fake)).CollectAsync(new("tv", "device", null), default);
        Check(result.Single(x => x.Name == "Маршруты IPv6 по умолчанию").Value is null);
        Check(result.Single(x => x.Name == "Имя провайдера частного DNS").Value == "dns.example.test");
        Check(result.Single(x => x.Name == "Проверка интернета системой Android").Value!.Contains("не подтвердил"));
        fake.Verify();
    }),
    ("Connection lost mid-report", async () =>
    {
        var fake = new FakeAdb();
        fake.Add(["-s", "tv", "get-state"], "device");
        fake.Add(["-s", "tv", "shell", "getprop", "ro.product.manufacturer"], "", exit: 1);
        fake.Add(["-s", "tv", "get-state"], "", exit: 1);
        await Throws<InvalidOperationException>(() => new AndroidDiagnostics(new(fake)).CollectAsync(new("tv", "device", null), default));
        fake.Verify();
    }),
    ("Malformed device identifier rejected", async () =>
    {
        var fake = new FakeAdb();
        await Throws<InvalidOperationException>(() => new AndroidDiagnostics(new(fake)).CollectAsync(new("tv; reboot", "device", null), default));
        fake.Verify();
    }),
    ("Cancellation reaches the transport", async () =>
    {
        var fake = new FakeAdb();
        using var source = new CancellationTokenSource();
        source.Cancel();
        await Throws<OperationCanceledException>(() => new AdbClient(fake).DevicesAsync(source.Token));
        fake.Verify();
    })
};

cases = cases.Concat(OptimizationTests.Cases).Concat(FirmwareProfileTests.Cases).Concat(DnsFilteringTests.Cases)
    .Concat(AiDiagnosticTests.Cases).Concat(AndroidCapabilityTests.Cases).ToArray();

int failures = 0;
foreach (var (name, run) in cases)
{
    try { await run(); Console.WriteLine($"PASS {name}"); }
    catch (Exception exception) { failures++; Console.Error.WriteLine($"FAIL {name}: {exception}"); }
}
Console.WriteLine($"{cases.Length - failures}/{cases.Length} passed");
return failures == 0 ? 0 : 1;

static long? ParseLauncherPss(string output)
{
    var matches = System.Text.RegularExpressions.Regex.Matches(output,
        @"(?m)^[ \t]*TOTAL PSS:[ \t]+([0-9]+)(?:[ \t]+[^\r\n]*)?\r?$");
    return matches.Count == 1 && long.TryParse(matches[0].Groups[1].Value,
        System.Globalization.NumberStyles.None, System.Globalization.CultureInfo.InvariantCulture, out long value)
        && value > 0 ? value : null;
}

static async Task ReportLauncherMemory(IAdbTransport adb, string id, string phase, CancellationToken token)
{
    var values = new List<double>();
    for (int i = 0; i < 3; i++)
    {
        await Task.Delay(TimeSpan.FromSeconds(1), token);
        try
        {
            var result = await adb.RunAsync(["-s", id, "shell", "dumpsys", "meminfo", "-s", HomeSwitcher.LauncherPackage], token);
            if (result.Success && ParseLauncherPss(result.Output) is long kib) values.Add(kib / 1024d);
        }
        catch (TimeoutException) { }
    }
    var median = PerformanceSampler.Median(values);
    // Missing process or inaccessible metric is unknown, not zero memory.
    Console.WriteLine(median is double mib
        ? $"H1R0 RAM PSS {phase}: {mib:F2} MiB median (3 samples)"
        : $"H1R0 RAM PSS {phase}: unavailable ({values.Count}/3 samples)");
}

static async Task VerifyLauncherNavigation(IAdbTransport adb, string id, int user, CancellationToken token)
{
    async Task<AdbResult> Shell(params string[] args) =>
        await adb.RunAsync(["-s", id, "shell", .. args], token);

    async Task<string> Focused()
    {
        const string path = "/data/local/tmp/h1r0-launcher-test.xml";
        string evidence = "No UI snapshot";
        // UIAutomator may briefly capture a transition, a system window or an
        // earlier focus state. Require the actual launcher and a focused control,
        // never accept another package or skip the assertion.
        for (int attempt = 0; attempt < 4; attempt++)
        {
            token.ThrowIfCancellationRequested();
            await Shell("rm", "-f", path);
            var dump = await Shell("uiautomator", "dump", path);
            if (dump.Success && dump.Output.Contains(path, StringComparison.Ordinal))
            {
                var tree = await Shell("cat", path);
                if (tree.Success)
                {
                    try
                    {
                        var nodes = System.Xml.Linq.XDocument.Parse(tree.Output).Descendants("node").ToArray();
                        var own = nodes.Where(node => (string?)node.Attribute("package") == HomeSwitcher.LauncherPackage).ToArray();
                        var focused = own.SingleOrDefault(node => (string?)node.Attribute("focused") == "true");
                        var bounds = (string?)focused?.Attribute("bounds");
                        var activity = await Shell("dumpsys", "activity", "activities");
                        if (activity.Success && HomeSwitcher.ForegroundMatches(activity.Output, user, HomeSwitcher.LauncherComponent) &&
                            own.Any(node => (string?)node.Attribute("text") == "H1R0 Launcher") &&
                            !string.IsNullOrWhiteSpace(bounds) && (string?)focused?.Attribute("focusable") == "true")
                            return bounds;
                        evidence = $"UI packages: {string.Join(", ", nodes.Select(node => (string?)node.Attribute("package")).Distinct())}; " +
                            $"launcher nodes: {own.Length}; focused: {(string?)focused?.Attribute("text")}; bounds: {bounds}";
                    }
                    catch (System.Xml.XmlException ex) { evidence = $"Invalid UI XML: {ex.Message}"; }
                }
                else evidence = $"Cannot read UI snapshot: {tree.Output}";
            }
            else evidence = $"UIAutomator: {dump.Output}";
            if (attempt < 3) await Task.Delay(350, token);
        }
        throw new InvalidOperationException($"Launcher UI/focus was not verified: {evidence}");
    }

    var activity = await Shell("dumpsys", "activity", "activities");
    Check(activity.Success && HomeSwitcher.ForegroundMatches(activity.Output, user, HomeSwitcher.LauncherComponent));
    var initial = await Focused();
    Check((await Shell("input", "keyevent", "KEYCODE_DPAD_UP")).Success);
    var before = await Focused();
    Check((await Shell("input", "keyevent", "KEYCODE_DPAD_RIGHT")).Success);
    var after = await Focused();
    if (after == before)
    {
        Check((await Shell("input", "keyevent", "KEYCODE_DPAD_LEFT")).Success);
        after = await Focused();
    }
    if (after == before)
        throw new InvalidOperationException($"D-pad did not move focus: initial={initial}; before={before}; after={after}");
    Console.WriteLine($"PASS Launcher D-pad focus: {before} -> {after}");
}

static async Task VerifyLauncherScreens(IAdbTransport adb, string id, int user, CancellationToken token)
{
    async Task<AdbResult> Shell(params string[] args) =>
        await adb.RunAsync(["-s", id, "shell", .. args], token);
    async Task Key(string key)
    {
        Check((await Shell("input", "keyevent", key)).Success);
        await Task.Delay(250, token);
    }

    async Task<(string Focus, string[] Labels)> ReadScreen(string component, string marker)
    {
        string evidence = "";
        for (int attempt = 0; attempt < 4; attempt++)
        {
            const string path = "/data/local/tmp/h1r0-screen-test.xml";
            await Shell("rm", "-f", path);
            var dump = await Shell("uiautomator", "dump", path);
            var xml = await Shell("cat", path);
            var activity = await Shell("dumpsys", "activity", "activities");
            if (dump.Success && xml.Success && activity.Success &&
                HomeSwitcher.ForegroundMatches(activity.Output, user, component))
            {
                try
                {
                    var own = System.Xml.Linq.XDocument.Parse(xml.Output).Descendants("node")
                        .Where(x => (string?)x.Attribute("package") == HomeSwitcher.LauncherPackage).ToArray();
                    var labels = own.Select(x => (string?)x.Attribute("text") ?? "").ToArray();
                    var focused = own.FirstOrDefault(x => (string?)x.Attribute("focused") == "true");
                    string focus = (string?)focused?.Attribute("text") ?? "";
                    if (focus.Length == 0) focus = (string?)focused?.Attribute("content-desc") ?? "";
                    evidence = string.Join(" | ", labels.Where(x => x.Length > 0).Take(20));
                    if (focused is not null && labels.Contains(marker)) return (focus, labels);
                }
                catch (System.Xml.XmlException) { }
            }
            await Task.Delay(300, token);
        }
        throw new InvalidOperationException($"Expected screen '{marker}' not verified; labels: {evidence}");
    }

    async Task Capture(string filename)
    {
        var destination = Environment.GetEnvironmentVariable("H1R0_UI_CAPTURE_DIR");
        if (string.IsNullOrWhiteSpace(destination)) return;
        Directory.CreateDirectory(destination);
        const string remote = "/data/local/tmp/h1r0-ci-screen.png";
        try
        {
            Check((await Shell("screencap", "-p", remote)).Success);
            string local = Path.Combine(destination, filename);
            Check((await adb.RunAsync(["-s", id, "pull", remote, local], token)).Success);
            using var png = File.OpenRead(local);
            byte[] signature = new byte[8];
            Check(png.Read(signature, 0, signature.Length) == 8 &&
                signature.SequenceEqual(new byte[] {137,80,78,71,13,10,26,10}));
        }
        finally { await Shell("rm", "-f", remote); }
    }

    async Task FocusToolbar(string target)
    {
        var screen = await ReadScreen(HomeSwitcher.LauncherComponent, "H1R0 Launcher");
        for (int i = 0; i < 4 && screen.Focus != target; i++)
        {
            if (screen.Focus is "Настройки" or "Загрузки" or "Центр управления")
            {
                if (target == "Настройки" || screen.Focus == "Центр управления")
                    await Key("KEYCODE_DPAD_LEFT");
                else await Key("KEYCODE_DPAD_RIGHT");
            }
            else await Key("KEYCODE_DPAD_UP");
            screen = await ReadScreen(HomeSwitcher.LauncherComponent, "H1R0 Launcher");
        }
        Check(screen.Focus == target);
    }

    await FocusToolbar("Настройки");
    await Capture("01-home.png");
    await Key("KEYCODE_DPAD_CENTER");
    var settings = await ReadScreen(HomeSwitcher.LauncherComponent, "Настройки");
    Check(settings.Labels.Contains("Оформление") && settings.Labels.Contains("Экономия памяти"));
    Check(settings.Focus == "Оформление");
    await Key("KEYCODE_DPAD_RIGHT");
    settings = await ReadScreen(HomeSwitcher.LauncherComponent, "Настройки");
    Check(settings.Focus.StartsWith("Тема", StringComparison.Ordinal));
    await Capture("02-settings.png");
    await Key("KEYCODE_BACK");
    await FocusToolbar("Загрузки");
    await Key("KEYCODE_DPAD_CENTER");
    const string downloads = "org.h1r0.tv.launcher/.DownloadsActivity";
    var screen = await ReadScreen(downloads, "Приложения и загрузки");
    Check(screen.Labels.Contains("Google Play") && screen.Labels.Contains("Скачать файл") &&
        screen.Labels.Contains("Установить APK из файлов"));
    await Capture("03-downloads.png");
    await Key("KEYCODE_BACK");
    await ReadScreen(HomeSwitcher.LauncherComponent, "H1R0 Launcher");
    Console.WriteLine("PASS remote navigation: settings, detail focus, downloads and return to HOME");
}

static void Check(bool condition)
{
    if (!condition) throw new Exception("Unexpected result");
}

static async Task Throws<T>(Func<Task> run) where T : Exception
{
    try { await run(); }
    catch (T) { return; }
    throw new Exception($"Expected {typeof(T).Name}");
}

static void AddReport(FakeAdb fake)
{
    void Shell(string[] args, string answer, int exit = 0) => fake.Add(["-s", "tv", "shell", .. args], answer, exit);
    fake.Add(["-s", "tv", "get-state"], "device");
    foreach (var (key, value) in new (string, string)[]
    {
        ("ro.product.manufacturer", "Test"), ("ro.product.model", "TV"), ("ro.build.version.release", "14"),
        ("ro.build.display.id", "Build"), ("ro.build.fingerprint", "test/fingerprint"),
        ("ro.build.version.security_patch", "2026-01-01"), ("ro.soc.model", ""), ("ro.product.cpu.abilist", "arm64-v8a")
    }) Shell(["getprop", key], value);
    Shell(["cat", "/proc/meminfo"], "MemTotal: 1048576 kB\nMemAvailable: 262144 kB");
    Shell(["df", "-k", "/data"], "df");
    Shell(["top", "-b", "-n", "1"], "top");
    Shell(["ip", "-brief", "address"], "", 1);
    fake.Add(["-s", "tv", "get-state"], "device");
    Shell(["ip", "address"], "eth0");
    Shell(["dumpsys", "thermalservice"], "Temperature{mValue=51}");
    Shell(["am", "get-current-user"], "10");
    Shell(["cmd", "package", "resolve-activity", "--brief", "--user", "10",
        "-a", "android.intent.action.MAIN", "-c", "android.intent.category.HOME"], "com.tv.home/.Home");
    Shell(["logcat", "-d", "-t", "100", "*:E"],
        "--------- beginning of main\nE ActivityManager: ANR in com.example.tv\nE ExampleApp: ANR in sample text");
    Shell(["getprop", "sys.boot.reason"], "watchdog");
    Shell(["pm", "list", "packages", "--user", "10"], "package:android\npackage:com.example.tv\npackage:bad;command");
    Shell(["pm", "list", "packages", "-s", "--user", "10"], "package:android");
    Shell(["pm", "list", "packages", "-d", "--user", "10"], "package:com.example.tv");
    Shell(["pm", "list", "packages", "-e", "--user", "10"], "package:android");
    fake.Add(["-s", "tv", "get-state"], "device");
}

sealed class FakeAdb : IAdbTransport
{
    private readonly Queue<(string[] Args, string? Input, AdbResult Result)> responses = new();

    public void Add(string[] args, string response, int exit = 0, string? input = null) =>
        responses.Enqueue((args, input, new(exit, response, "")));

    public Task<AdbResult> RunAsync(string[] arguments, CancellationToken token, string? input = null)
    {
        token.ThrowIfCancellationRequested();
        if (!responses.TryDequeue(out var next) || !arguments.SequenceEqual(next.Args) || input != next.Input)
            throw new Exception($"Unexpected ADB call: {string.Join(" ", arguments)}");
        return Task.FromResult(next.Result);
    }

    public void Verify()
    {
        if (responses.Count > 0) throw new Exception($"{responses.Count} expected ADB calls were skipped");
    }
}
