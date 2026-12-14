package org.h1r0.tv.launcher;

public final class WallpaperLimitsTest {
    private static void check(boolean value) {
        if (!value) throw new AssertionError("Wallpaper memory budget");
    }

    public static void main(String[] args) {
        check(WallpaperLimits.edge(true, 512) == 640);
        check(WallpaperLimits.edge(false, 128) == 640);
        check(WallpaperLimits.edge(false, 256) == 960);
        check(WallpaperLimits.pageSize(2) == 4);
        check(WallpaperLimits.pageSize(5) == 10);
        check(WallpaperLimits.pageSize(100) == 10);
        check(WallpaperLimits.pageCount(0, 10) == 1);
        check(WallpaperLimits.pageCount(101, 10) == 11);
        check(WallpaperLimits.clampPage(12, 11) == 10);
        check(WallpaperLimits.clampPage(-1, 11) == 0);
        check(WallpaperLimits.sample(3840, 2160, 640) == 8);
        check(WallpaperLimits.acceptDecoded(640, 360, 640 * 360 * 4, 640));
        check(!WallpaperLimits.acceptDecoded(641, 360, 641 * 360 * 4, 640));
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
