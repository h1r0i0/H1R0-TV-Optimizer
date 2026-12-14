using H1R0.TV;

internal static class AndroidCapabilityTests
{
    public static IEnumerable<(string Name, Func<Task> Run)> Cases =>
    [
        ("Legacy capability scan selects PM resolver without treating syntax as write permission", () => Scan(false)),
        ("Modern capability scan observes role and DNS without changing device settings", () => Scan(true)),
        ("Capability scan rejects changed firmware and never uses serial fallback", () => Scan(true, changed: true)),
        ("Capability parsers reject ambiguous HOME and misleading help output", Parsers)
    ];

    private static async Task Scan(bool modern, bool changed = false)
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
        Read(["getprop", "ro.build.version.sdk"], modern ? "31" : "28");
        Read(["am", "get-current-user"], "0");
        Read(["pm", "list", "features"], "feature:android.software.leanback");
        Read(["pm", "list", "packages", "--user", "0"], "package:android\npackage:com.google.android.tvlauncher");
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
        Read(["getprop", "ro.build.fingerprint"], changed ? "another/build" : fp);
        Read(["am", "get-current-user"], "0");
        fake.Add(["-t", "7", "get-state"], "device");
        var service = new AndroidCapabilities(new AdbClient(fake));
        if (changed)
        {
            try { await service.CollectAsync(new("tv", "device", null), default); }
            catch (InvalidOperationException) { fake.Verify(); return; }
            throw new Exception("Changed firmware was accepted");
        }
        var snapshot = await service.CollectAsync(new("tv", "device", null), default);
        Check(snapshot.IdentityObserved && snapshot.Sdk == (modern ? 31 : 28) && snapshot.UserId == 0);
        Check(snapshot.HomeResolver == (modern ? HomeResolverMethod.CmdPackage : HomeResolverMethod.Pm));
        Check(snapshot.EvidenceFor("android-tv") == CapabilityEvidence.ObservedRead);
        Check(snapshot.EvidenceFor("package-disable-syntax") == CapabilityEvidence.AdvertisedOnly);
        Check(snapshot.EvidenceFor("home-role-read") == (modern ? CapabilityEvidence.ObservedRead : CapabilityEvidence.Unknown));
        Check(snapshot.EvidenceFor("private-dns-mode-read") == (modern ? CapabilityEvidence.ObservedRead : CapabilityEvidence.Unknown));
        Check(snapshot.EvidenceFor("unrecognized") == CapabilityEvidence.Unknown);
        fake.Verify();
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
