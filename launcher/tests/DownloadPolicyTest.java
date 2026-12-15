package org.h1r0.tv.launcher;

public final class DownloadPolicyTest {
    private static void check(boolean value) {
        if (!value) throw new AssertionError("Download policy");
    }
    private static void reject(Runnable action) {
        try { action.run(); } catch (IllegalArgumentException expected) { return; }
        throw new AssertionError("Unsafe link or name accepted");
    }
    public static void main(String[] args) {
        java.net.URI url = DownloadPolicy.https("https://example.org/releases/file.apk?token=example");
        check(DownloadPolicy.filename("", url).equals("file.apk"));
        check(DownloadPolicy.filename("Приложение.apk", url).equals("Приложение.apk"));
        check(DownloadPolicy.isApk("file.APK", null));
        check(DownloadPolicy.isApk("file", DownloadPolicy.APK));
        check(!DownloadPolicy.isApk("file.apks", null));
        check(!DownloadPolicy.isApk("file.xapk", null));
        reject(() -> DownloadPolicy.https("http://example.org/file.apk"));
        reject(() -> DownloadPolicy.https("file:///data/local/tmp/test.apk"));
        reject(() -> DownloadPolicy.https("https://name:password@example.org/file.apk"));
        reject(() -> DownloadPolicy.https("https://example.org:8080/file.apk"));
        reject(() -> DownloadPolicy.https("https://example.org/a#fragment"));
        reject(() -> DownloadPolicy.filename("../file.apk", url));
        reject(() -> DownloadPolicy.filename("folder/file.apk", url));
        reject(() -> DownloadPolicy.filename("file..apk", url));
        check(DownloadPolicy.filename("", DownloadPolicy.https("https://example.org/")).equals("download.bin"));
        System.out.println("PASS launcher download link and filename policy");
    }
}
