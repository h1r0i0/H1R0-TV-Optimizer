using H1R0.TV;

internal static class AndroidCapabilityTests
{
    public static IEnumerable<(string Name, Func<Task> Run)> Cases =>
    [
        ("Legacy capability scan selects PM resolver without treating syntax as write permission", () => Scan(false)),
        ("Modern capability scan observes role and DNS without changing device settings", () => Scan(true)),
        ("Capability scan rejects changed firmware and never uses serial fallback", () => Scan(true, changed: true)),
        ("Capability scan rejects transport replacement with identical firmware", () => Scan(true, replaced: true)),
        ("Capability scan falls back on legacy output and leaves denied features unknown", () => Scan(false, legacy: true)),
        ("Capability scan refuses unauthorized and ambiguous transports", RefusesTransport),
        ("Capability parsers reject ambiguous HOME and misleading help output", Parsers)
    ];

    private static async Task Scan(bool modern, bool changed = false, bool replaced = false, bool legacy = false)
    {
        var fake = new FakeAdb();
        fake.Add(["devices", "-l"], "tv device transport_id:7");
        fake.Add(["-t", "7", "get-state"], "device");
        void Read(string[] args, string value, int exit = 0) =>
            fake.Add(["-t", "7", "shell", .. args], value, exit);
        Read(["getprop", "ro.product.manufacturer"], "Xiaomi");
        Read(["getprop", "ro.product.model"], "MIBOX4");
        var fp = modern ? "Xiaomi/oneday/oneday:12/test/user/release-keys" : "Xiaomi/oneday/oneday:9/PI/3933:user/release-keys";
        Read(["getprop", "ro.build.fingerprint"], fp);
        Read(["getprop", "ro.serialno"], "physical-serial");
        Read(["getprop", "ro.build.version.sdk"], legacy ? "21" : modern ? "31" : "28");
        Read(["getprop", "ro.build.version.release"], legacy ? "5" : modern ? "12" : "9");
        Read(["getprop", "ro.build.display.id"], "test");
        Read(["getprop", "ro.product.device"], "oneday");
        Read(["getprop", "ro.product.name"], "oneday");
        Read(["getprop", "ro.boot.hardware.revision"], "");
        var userCommand = legacy ? new[] { "dumpsys", "activity", "users" } : ["am", "get-current-user"];
        var userOutput = legacy ? "ACTIVITY MANAGER USERS\r\n  mCurrentUserId=0\r\n" : "0";
        if (legacy)
        {
            Read(["am", "get-current-user"], "Unknown command");
            Read(["cmd", "activity", "get-current-user"], "/system/bin/sh: cmd: not found");
        }
        Read(userCommand, userOutput);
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
        Read(["df", "-k", "/data"], "Filesystem 1K-blocks Used Available Use% Mounted on\n/dev/test 102400 51200 51200 50% /data");
        Read(["cat", "/proc/stat"], legacy ? "cat: /proc/stat: Permission denied" : "cpu 1 2 3 4");
        Read(["ps", "-A"], legacy ? "bad option" : "USER PID PPID VSZ");
        if (legacy) Read(["ps"], "USER PID PPID VSZ");
        Read(["dumpsys", "thermalservice"], "Can't find service: thermalservice");
        Read(["dumpsys", "hardware_properties"], "Permission Denial");
        Read(["logcat", "-d", "-t", "1"], "--------- beginning of main");
        Read(["getprop", "ro.build.fingerprint"], changed ? "another/build" : fp);
        Read(["getprop", "ro.serialno"], "physical-serial");
        Read(userCommand, userOutput);
        fake.Add(["devices", "-l"], replaced ? "tv device transport_id:8" : "tv device transport_id:7");
        fake.Add(["-t", replaced ? "8" : "7", "get-state"], "device");
        var service = new AndroidCapabilities(new AdbClient(fake));
        if (changed || replaced)
        {
            try { await service.CollectAsync(new("tv", "device", null), default); }
            catch (InvalidOperationException) { fake.Verify(); return; }
            throw new Exception("Changed firmware was accepted");
        }
        var snapshot = await service.CollectAsync(new("tv", "device", null), default);
        Check(snapshot.IdentityObserved && snapshot.Sdk == (legacy ? 21 : modern ? 31 : 28) && snapshot.UserId == 0);
        Check(snapshot.ProductDevice == "oneday" && snapshot.ProductName == "oneday");
        Check(snapshot.HomeResolver == (modern ? HomeResolverMethod.CmdPackage : HomeResolverMethod.Pm));
        Check(snapshot.EvidenceFor("android-tv") == CapabilityEvidence.ObservedRead);
        Check(snapshot.EvidenceFor("package-disable-syntax") == CapabilityEvidence.AdvertisedOnly);
        Check(snapshot.EvidenceFor("home-role-read") == (modern ? CapabilityEvidence.ObservedRead : CapabilityEvidence.Unknown));
        Check(snapshot.EvidenceFor("private-dns-mode-read") == (modern ? CapabilityEvidence.ObservedRead : CapabilityEvidence.Unknown));
        Check(snapshot.EvidenceFor("unrecognized") == CapabilityEvidence.Unknown);
        Check(snapshot.EvidenceFor("package-inventory") == (legacy ? CapabilityEvidence.Unknown : CapabilityEvidence.ObservedRead));
        Check(snapshot.EvidenceFor("cpu") == (legacy ? CapabilityEvidence.Unknown : CapabilityEvidence.ObservedRead));
        Check(snapshot.Routes.Single(x => x.Feature == "processes").Method == (legacy ? "ps" : "ps -A"));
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
        return Task.CompletedTask;
    }

    private static void Check(bool condition)
    {
        if (!condition) throw new Exception("Capability assertion failed");
    }
}
