package org.h1r0.tv.launcher;

public final class WallpaperLimitsTest {
    private static void check(boolean value) {
        if (!value) throw new AssertionError("Wallpaper memory budget");
    }

    public static void main(String[] args) {
        check(WallpaperLimits.edge(true, 512) == 1280);
        check(WallpaperLimits.edge(false, 128) == 1280);
        check(WallpaperLimits.edge(false, 256) == 1920);
        check(WallpaperLimits.sample(3840, 2160, 1280) == 4);
        check(WallpaperLimits.sample(3841, 2160, 1920) == 4);
        check(WallpaperLimits.sample(1920, 1080, 1920) == 1);
        check(WallpaperLimits.sample(0, 1080, 1280) == 0);
        check(WallpaperLimits.sample(32768, 32768, 1280) == 0);
        check(WallpaperLimits.sample(Integer.MAX_VALUE, 1, 1280) == 0);
        check(WallpaperLimits.acceptDecoded(1280, 720, 1280 * 720 * 4, 1280));
        check(!WallpaperLimits.acceptDecoded(1281, 720, 1281 * 720 * 4, 1280));
        check(!WallpaperLimits.acceptDecoded(1280, 720, 10_000_000, 1280));
        System.out.println("PASS launcher wallpaper memory limits");
    }
}
