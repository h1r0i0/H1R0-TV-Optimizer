package org.h1r0.tv.launcher;

// Pure Java so the memory budget can be tested without an Android runtime.
final class WallpaperLimits {
    private static final long MAX_SOURCE_PIXELS = 100_000_000L;
    private static final int MAX_SOURCE_EDGE = 32768;

    static int edge(boolean lowRam, int memoryClassMiB) {
        return lowRam || memoryClassMiB <= 128 ? 640 : 960;
    }

    // Two rows: at most ten live app cards regardless of total inventory.
    static int pageSize(int columns) { return Math.max(2, Math.min(5, columns)) * 2; }
    static int pageCount(int count, int size) { return Math.max(1, (int) (((long) Math.max(0, count) + size - 1) / size)); }
    static int clampPage(int page, int count) { return Math.max(0, Math.min(page, Math.max(0, count - 1))); }

    // Zero denotes invalid/unreasonably large input. Android uses powers of two.
    static int sample(int width, int height, int edge) {
        if (width <= 0 || height <= 0 || edge <= 0 ||
            width > MAX_SOURCE_EDGE || height > MAX_SOURCE_EDGE ||
            (long) width * height > MAX_SOURCE_PIXELS) return 0;
        long max = Math.max(width, height);
        int sample = 1;
        while ((max + sample - 1) / sample > edge) sample *= 2;
        return sample;
    }

    static boolean acceptDecoded(int width, int height, int allocationBytes, int edge) {
        return width > 0 && height > 0 && width <= edge && height <= edge &&
            allocationBytes > 0 && allocationBytes <= (long) edge * edge * 4;
    }

    private WallpaperLimits() { }
}
