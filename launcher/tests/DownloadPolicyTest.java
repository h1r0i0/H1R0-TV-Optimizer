package org.h1r0.tv.launcher;

public final class DownloadPolicyTest {
    private static void check(boolean value) {
        if (!value) throw new AssertionError("Download policy");
    }
    private static void reject(Runnable action) {
        try { action.run(); } catch (IllegalArgumentException expected) { return; }
        throw new AssertionError("Unsafe link or name accepted");
    }
    public static void main(String[] args) throws Exception {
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
        check(DownloadPolicy.progressPercent(38, 120) == 31);
        check(DownloadPolicy.progressPercent(0, 100) == 0);
        check(DownloadPolicy.progressPercent(100, 100) == 100);
        check(DownloadPolicy.progressPercent(110, 100) == 100);
        check(DownloadPolicy.progressPercent(1, -1) == -1);
        check(DownloadPolicy.progressPercent(-1, 100) == -1);
        check(DownloadPolicy.progressPercent(Long.MAX_VALUE - 1, Long.MAX_VALUE) == 99);
        check(DownloadPolicy.localName("Мои файлы.txt").equals("Мои файлы.txt"));
        for(String bad:new String[]{"","..",".","a/b","a\\b","a:b","a?b","foo."})
            reject(()->DownloadPolicy.localName(bad));
        java.io.File root = java.nio.file.Files.createTempDirectory("h1-apk-root").toFile();
        try {
            check(DownloadPolicy.within(root, "").equals(root.getCanonicalFile()));
            check(DownloadPolicy.within(root, "sub/file.apk").equals(new java.io.File(root.getCanonicalFile(), "sub/file.apk")));
            for (String bad : new String[]{"../outside.apk","sub/../../outside.apk","/outside.apk","a//b","a/./b","a\\b","a/"}) {
                try { DownloadPolicy.within(root,bad); throw new AssertionError("Unsafe path accepted: "+bad); }
                catch (IllegalArgumentException expected) { }
            }
            try { DownloadPolicy.sharedWithin(root,"Android/data/test"); throw new AssertionError("Private folder accepted"); }
            catch (IllegalArgumentException expected) { }
            java.io.File a = new java.io.File(root,"a.txt"), b = new java.io.File(root,"b.txt"),
                c = new java.io.File(root,"c.txt");
            try {
                java.nio.file.Files.write(a.toPath(), new byte[]{1,2,3,4});
                check(DownloadPolicy.copyFile(a,b,false));
                check(a.exists() && java.util.Arrays.equals(java.nio.file.Files.readAllBytes(b.toPath()),new byte[]{1,2,3,4}));
                try { DownloadPolicy.copyFile(a,b,true); throw new AssertionError("Overwrite accepted"); }
                catch (java.io.IOException expected) { }
                check(a.exists());
                check(DownloadPolicy.copyFile(a,c,true));
                check(!a.exists() && c.length()==4);
            } finally { a.delete(); b.delete(); c.delete(); }
        } finally { root.delete(); }
        System.out.println("PASS launcher download link, filename, progress and local path policy");
    }
}
