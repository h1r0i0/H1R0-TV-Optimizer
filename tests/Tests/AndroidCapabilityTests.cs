using H1R0.TV;

internal static class AndroidCapabilityTests
{
    public static IEnumerable<(string Name, Func<Task> Run)> Cases =>
    [
        ("Legacy capability scan selects PM resolver without treating syntax as write permission", () => Scan(false)),
        ("Modern capability scan observes role and DNS without changing device settings", () => Scan(true)),
        ("Capability scan rejects changed firmware and never uses serial fallback", () => Scan(true, changed: true)),
        ("Capability scan rejects transport replacement with identical firmware", () => Scan(true, replaced: true)),
        ("Capability scan rejects restart when ADB reuses a transport ID", () => Scan(true, restarted: true)),
        ("Capability scan checks the Android instance when hardware reports a placeholder serial", () => Scan(false, instanceChanged: true)),
        ("Firmware freshness check detects a later change without reusing snapshot evidence", () => Scan(true, freshness: true)),
        ("Capability scan falls back on legacy output and leaves denied features unknown", () => Scan(false, legacy: true)),
        ("Capability scan refuses unauthorized and ambiguous transports", RefusesTransport),
        ("Capability parsers reject ambiguous HOME and misleading help output", Parsers)
    ];

    private static async Task Scan(bool modern, bool changed = false, bool replaced = false, bool legacy = false,
        bool restarted = false, bool instanceChanged = false, bool freshness = false)
    {
        var fake = new FakeAdb();
        fake.Add(["devices", "-l"], "tv device transport_id:7");
        fake.Add(["-t", "7", "get-state"], "device");
        void Read(string[] args, string value, int exit = 0) =>
            fake.Add(["-t", "7", "shell", .. args], value, exit);
        var fp = modern ? "Xiaomi/oneday/oneday:12/test/user/release-keys" : "Xiaomi/oneday/oneday:9/PI/3933:user/release-keys";
        void Identify(string fingerprint)
        {
            Read(["getprop", "ro.product.manufacturer"], "Xiaomi");
            Read(["getprop", "ro.product.model"], "MIBOX4");
            Read(["getprop", "ro.build.fingerprint"], fingerprint);
            Read(["getprop", "ro.serialno"], instanceChanged ? "0123456789ABCDEF" : "physical-serial");
            if (instanceChanged) Read(["getprop", "ro.boot.serialno"], "UNKNOWN");
            Read(["getprop", "ro.product.device"], "oneday");
            Read(["getprop", "ro.product.name"], "oneday");
            Read(["getprop", "ro.boot.hardware.revision"], "");
        }
        Identify(fp);
        Read(["cat", "/proc/sys/kernel/random/boot_id"], legacy ? "Permission denied" : "90cbd69f-98bd-447b-8340-b40fcf884dd2");
        Read(["getprop", "ro.build.version.sdk"], legacy ? "21" : modern ? "31" : "28");
        Read(["getprop", "ro.build.version.release"], legacy ? "5" : modern ? "12" : "9");
        Read(["getprop", "ro.build.display.id"], "test");
        Read(["getprop", "ro.product.cpu.abilist"], legacy ? "" : "armeabi-v7a,armeabi");
        if (legacy)
        {
            Read(["getprop", "ro.product.cpu.abi"], "armeabi-v7a");
            Read(["getprop", "ro.product.cpu.abi2"], "armeabi");
        }
        Read(["getprop", "ro.product.board"], "oneday");
        var userCommand = legacy ? new[] { "dumpsys", "activity", "processes" } : ["am", "get-current-user"];
        var userOutput = legacy
            ? "ACTIVITY MANAGER RUNNING PROCESSES (dumpsys activity processes)\r\n  mStartedUserArray: [0]\r\n  mUserLru: [0]\r\n  mStartedUserArray: [0]"
            : "0";
        if (legacy)
        {
            Read(["am", "get-current-user"], "Unknown command");
            Read(["cmd", "activity", "get-current-user"], "/system/bin/sh: cmd: not found");
            Read(["dumpsys", "activity", "users"], "No activities match: users");
        }
        Read(userCommand, userOutput);
        Read(["settings", "--user", "0", "get", "secure", "android_id"], "01234567a1b2c3d4");
        Read(["pm", "list", "features"], "feature:android.software.leanback");
        Read(["pm", "list", "packages", "--user", "0"], legacy ? "Permission Denial" : "package:android\npackage:com.google.android.tvlauncher");
        if (legacy) Read(["cmd", "package", "list", "packages", "--user", "0"], "Unknown command");
        string[] resolver = ["resolve-activity", "--brief", "--user", "0", "-a", "android.intent.action.MAIN", "-c", "android.intent.category.HOME"];
        Read(["cmd", "package", .. resolver], modern ? "com.google.android.tvlauncher/.MainActivity" : "Unknown command", modern ? 0 : 1);
        if (!modern) Read(["pm", .. resolver], "com.google.android.tvlauncher/.MainActivity");
        Read(["cmd", "package", "help"], modern ? "  set-home-activity [--user USER] TARGET\n  disable-user PACKAGE" : "Unknown command", modern ? 0 : 1);
        Read(["pm", "help"], "  disable-user [--user USER] PACKAGE\n  default-state PACKAGE");
        Read(["cmd", "role", "help"], modern ? "  add-role-holder ROLE PACKAGE" : "Can't find service: role");
        Read(["dumpsys", "role"], modern ? """
            user_states={
              user_id=0
              roles=[
                {
                  name=android.app.role.HOME
                  fallback_enabled=true
                  holders=com.google.android.tvlauncher
                }
              ]
            }
            """ : "Can't find service: role");
        Read(["settings", "get", "global", "private_dns_mode"], modern ? "opportunistic" : "null");
        Read(["ip", "-brief", "address"], legacy ? "Unknown option" : "eth0 UP 192.0.2.1/24");
        if (legacy) Read(["ip", "address"], "2: eth0: <UP>\r\n    inet 192.0.2.1/24");
        Read(["ip", "-4", "route", "show"], "default via 192.0.2.254 dev eth0");
        Read(["ip", "-6", "route", "show"], "fe80::/64 dev eth0");
        Read(["cat", "/proc/meminfo"], "MemTotal: 1048576 kB");
        Read(["df", "-k", "/data"], legacy
            ? "Filesystem 512-blocks Used Available Use% Mounted on\n/dev/test 102400 51200 51200 50% /data"
            : "Filesystem 1K-blocks Used Available Use% Mounted on\n/dev/test 102400 51200 51200 50% /data");
        if (legacy)
        {
            Read(["df", "-P", "-k", "/data"], "Unknown option");
            Read(["stat", "-f", "-c", "%a:%S", "/data"], "12800:4096");
        }
        Read(["cat", "/proc/stat"], legacy ? "cat: /proc/stat: Permission denied" : "cpu 1 2 3 4 5 6 7 8");
        Read(["ps", "-A"], legacy ? "USER PID PPID VSZ" : "USER PID PPID VSZ\nroot 1 0 65536");
        if (legacy) Read(["ps"], "USER PID PPID VSZ\r\nroot 1 0 65536");
        Read(["dumpsys", "thermalservice"], "Can't find service: thermalservice");
        Read(["dumpsys", "hardware_properties"], "Permission Denial");
        Read(["logcat", "-d", "-t", "1"], "--------- beginning of main");
        Identify(changed ? "another/build" : fp);
        Read(["cat", "/proc/sys/kernel/random/boot_id"], restarted ? "4d235c7a-4fdb-4574-bb5b-1e7dbf7fef62" :
            legacy ? "Permission denied" : "90cbd69f-98bd-447b-8340-b40fcf884dd2");
        Read(userCommand, userOutput);
        Read(["settings", "--user", "0", "get", "secure", "android_id"],
            instanceChanged ? "abcdef0123456789" : "01234567a1b2c3d4");
        fake.Add(["devices", "-l"], replaced ? "tv device transport_id:8" : "tv device transport_id:7");
        fake.Add(["-t", replaced ? "8" : "7", "get-state"], "device");
        if (freshness)
        {
            foreach (var build in new[] { fp, "new/fingerprint" })
            {
                fake.Add(["devices", "-l"], "tv device transport_id:7");
                fake.Add(["-t", "7", "get-state"], "device");
                Read(["getprop", "ro.build.fingerprint"], build);
            }
        }
        var service = new AndroidCapabilities(new AdbClient(fake));
        if (changed || replaced || restarted || instanceChanged)
        {
            try { await service.CollectAsync(new("tv", "device", null), default); }
            catch (InvalidOperationException) { fake.Verify(); return; }
            throw new Exception("Changed firmware was accepted");
        }
        var snapshot = await service.CollectAsync(new("tv", "device", null), default);
        Check(snapshot.IdentityObserved && snapshot.Sdk == (legacy ? 21 : modern ? 31 : 28) && snapshot.UserId == 0);
        Check(snapshot.ProductDevice == "oneday" && snapshot.ProductName == "oneday");
        Check(snapshot.Board == "oneday" && snapshot.SupportedAbis.SequenceEqual(["armeabi-v7a", "armeabi"]));
        Check(snapshot.HomeResolver == (modern ? HomeResolverMethod.CmdPackage : HomeResolverMethod.Pm));
        Check(snapshot.EvidenceFor("android-tv") == CapabilityEvidence.ObservedRead);
        Check(snapshot.EvidenceFor("package-disable-syntax") == CapabilityEvidence.AdvertisedOnly);
        Check(snapshot.EvidenceFor("home-role-read") == (modern ? CapabilityEvidence.ObservedRead : CapabilityEvidence.Unknown));
        Check(snapshot.EvidenceFor("private-dns-mode-read") == (modern ? CapabilityEvidence.ObservedRead : CapabilityEvidence.Unknown));
        Check(snapshot.EvidenceFor("unrecognized") == CapabilityEvidence.Unknown);
        Check(snapshot.EvidenceFor("package-inventory") == (legacy ? CapabilityEvidence.Unknown : CapabilityEvidence.ObservedRead));
        Check(snapshot.EvidenceFor("cpu") == (legacy ? CapabilityEvidence.Unknown : CapabilityEvidence.ObservedRead));
        Check(snapshot.Routes.Single(x => x.Feature == "processes").Method == (legacy ? "ps" : "ps -A"));
        if (freshness)
        {
            Check(!await service.IsFirmwareCurrentAsync(new("another-tv", "device", null), snapshot, default));
            Check(await service.IsFirmwareCurrentAsync(new("tv", "device", null), snapshot, default));
            Check(!await service.IsFirmwareCurrentAsync(new("tv", "device", null), snapshot, default));
        }
        fake.Verify();
    }

    private static async Task RefusesTransport()
    {
        foreach (var rows in new[] { "tv unauthorized transport_id:7", "tv device", "tv device transport_id:7\ntv device transport_id:8" })
        {
            var fake = new FakeAdb();
            fake.Add(["devices", "-l"], rows);
            try { await new AndroidCapabilities(new AdbClient(fake)).CollectAsync(new("tv", "device", null), default); }
            catch (InvalidOperationException) { fake.Verify(); continue; }
            throw new Exception("Untrusted ADB transport was accepted");
        }
        var replaced = new FakeAdb();
        replaced.Add(["devices", "-l"], "tv device transport_id:7");
        replaced.Add(["devices", "-l"], "tv device transport_id:8");
        replaced.Add(["-t", "8", "get-state"], "device");
        var client = new AdbClient(replaced);
        var selected = (await client.DevicesAsync(default)).Single();
        try { await new AndroidCapabilities(client).CollectAsync(selected, default); }
        catch (InvalidOperationException) { replaced.Verify(); return; }
        throw new Exception("Stale selection was accepted");
    }

    private static Task Parsers()
    {
        Check(AndroidCapabilities.ParseResolvedHome("a.b/.Main\nc.d/.Main") is null);
        Check(AndroidCapabilities.ParseResolvedHome("android/.ResolverActivity") is null);
        Check(AndroidCapabilities.ParseResolvedHome("priority=0\ncom.example/.Main") == "com.example/.Main");
        Check(!AndroidCapabilities.Advertises("some documentation mentions disable-user", "disable-user"));
        Check(!AndroidCapabilities.Advertises("disable-user-other", "disable-user"));
        Check(AndroidCapabilities.Advertises("  disable-user [--user USER] PACKAGE", "disable-user"));
        Check(AndroidCapabilities.ParseNumber("unknown", 1) is null && AndroidCapabilities.ParseNumber("0", 1) is null);
        Check(AndroidCapabilities.ParseCurrentUser("ACTIVITY MANAGER USERS\r\n  mCurrentUserId=10") == 10);
        const string legacy = "ACTIVITY MANAGER RUNNING PROCESSES (dumpsys activity processes)\n";
        Check(AndroidCapabilities.ParseCurrentUser(legacy + "mStartedUserArray: [0, 10]\nmUserLru: [0, 10]") is null);
        Check(AndroidCapabilities.ParseCurrentUser(legacy + "mStartedUserArray: [0]\nmUserLru: [10]") is null);
        Check(PerformanceSampler.ParseCpu("cpu 1 2 3 4") is null);
        Check(!AndroidCapabilities.HasProcessRows("USER PID PPID VSZ"));
        Check(!AndroidCapabilities.HasProcessRows("USER PID PPID VSZ\nroot X 0 65536"));
        Check(AndroidCapabilities.HasProcessRows("PID USER COMMAND\n1 root /init"));
        const string data = "\n/dev/test 102400 51200 51200 50% /data";
        Check(AndroidCapabilities.HasKiBStorage("Filesystem 1K-blocks Used Available Use% Mounted on" + data));
        Check(!AndroidCapabilities.HasKiBStorage("Filesystem 512-blocks Used Available Use% Mounted on" + data));
        Check(!AndroidCapabilities.HasKiBStorage(data));
        Check(AndroidCapabilities.ParseAvailableStorage("12800:4096") == 50);
        Check(AndroidCapabilities.ParseAvailableStorage("12800:0") is null);
        Check(AndroidCapabilities.HasToolboxStorage("Filesystem Size Used Free Blksize\r\n/data 1.0G 512M 512M 4096"));
        Check(AndroidCapabilities.HasToolboxStorage("/data: 2048K total, 1024K used, 1024K available (block size 4096)"));
        Check(!AndroidCapabilities.HasToolboxStorage("Filesystem Size Used Free Blksize\n/system 1.0G 512M 512M 4096"));
        return Task.CompletedTask;
    }

    private static void Check(bool condition)
    {
        if (!condition) throw new Exception("Capability assertion failed");
    }
}
