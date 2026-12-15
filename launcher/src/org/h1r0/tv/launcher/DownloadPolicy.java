package org.h1r0.tv.launcher;

import java.net.URI;
import java.util.Locale;

final class DownloadPolicy {
    static final int MAX_DOWNLOADS = 20;
    static final String APK = "application/vnd.android.package-archive";

    static URI https(String raw) {
        if (raw == null || raw.length() > 4096) throw new IllegalArgumentException("Invalid link");
        URI uri = URI.create(raw.trim());
        if (!"https".equalsIgnoreCase(uri.getScheme()) || uri.getHost() == null ||
                uri.getRawUserInfo() != null || uri.getRawFragment() != null ||
                (uri.getPort() != -1 && uri.getPort() != 443))
            throw new IllegalArgumentException("HTTPS link required");
        return uri;
    }

    static String filename(String requested, URI url) {
        String name = requested == null ? "" : requested.trim();
        if (name.isEmpty()) {
            String path = url.getPath();
            name = path == null ? "" : path.substring(path.lastIndexOf('/') + 1);
            if (name.isEmpty()) name = "download.bin";
            name = name.replaceAll("[^\\p{L}\\p{N}._ -]", "_");
        }
        if (name.length() > 100 || !name.matches("[\\p{L}\\p{N}][\\p{L}\\p{N}._ -]*") ||
                name.endsWith(".") || name.endsWith(" ") || name.contains(".."))
            throw new IllegalArgumentException("Invalid filename");
        return name;
    }

    // Unknown totals must not be presented as zero progress or completion.
    static int progressPercent(long downloaded, long total) {
        if (total <= 0 || downloaded < 0) return -1;
        if (downloaded >= total) return 100;
        return Math.min(99, (int) (downloaded * 100.0 / total));
    }

    // Canonical containment; reject traversal, symlinks, and sibling-prefix tricks.
    static java.io.File within(java.io.File root, String relative) throws java.io.IOException {
        if (root == null || relative == null || relative.startsWith("/") || relative.indexOf('\\') >= 0)
            throw new IllegalArgumentException("Invalid path");
        if (!relative.isEmpty()) for (String part : relative.split("/", -1))
            if (part.isEmpty() || ".".equals(part) || "..".equals(part)) throw new IllegalArgumentException("Invalid path");
        java.io.File base = root.getCanonicalFile();
        java.io.File candidate = new java.io.File(base, relative).getAbsoluteFile();
        java.io.File canonical = candidate.getCanonicalFile();
        if (!candidate.equals(canonical) || !(canonical.equals(base) ||
                canonical.getPath().startsWith(base.getPath() + java.io.File.separator)))
            throw new IllegalArgumentException("Outside download folder");
        return canonical;
    }

    static String localName(String raw) {
        String name=raw==null?"":raw.trim();
        if(name.isEmpty()||name.length()>200||".".equals(name)||"..".equals(name)||name.endsWith(".")||
            name.indexOf('/')>=0||name.indexOf('\\')>=0||name.matches(".*[\\p{Cntrl}<>:\"|?*].*"))
            throw new IllegalArgumentException("Invalid filename");
        return name;
    }

    static java.io.File sharedWithin(java.io.File root, String relative) throws java.io.IOException {
        if (relative != null && !relative.isEmpty() && "Android".equalsIgnoreCase(relative.split("/", -1)[0]))
            throw new IllegalArgumentException("Protected Android directory");
        return within(root, relative);
    }

    /** Copy one regular file without replacement. A move deletes the source only
     * after the destination has been fully written, synced, and published. */
    static boolean copyFile(java.io.File source, java.io.File target, boolean move) throws java.io.IOException {
        source = source.getCanonicalFile();
        target = target.getCanonicalFile();
        if (source.equals(target) || !source.isFile() || !source.canRead() || target.exists()
                || target.getParentFile() == null || !target.getParentFile().isDirectory())
            throw new java.io.IOException("Invalid source or destination");
        long length = source.length(), modified = source.lastModified();
        long free = target.getParentFile().getUsableSpace();
        if (free > 0 && free < length) throw new java.io.IOException("Not enough space");
        java.nio.file.Path temp = java.nio.file.Files.createTempFile(target.getParentFile().toPath(), ".h1-copy-", ".part");
        try {
            long copied = 0;
            try (java.io.FileInputStream in = new java.io.FileInputStream(source);
                 java.io.FileOutputStream out = new java.io.FileOutputStream(temp.toFile())) {
                byte[] buffer = new byte[64 * 1024];
                int n;
                while ((n = in.read(buffer)) != -1) {
                    out.write(buffer, 0, n);
                    copied += n;
                    if (copied > length) throw new java.io.IOException("Source changed");
                }
                out.getFD().sync();
            }
            if (copied != length || source.length() != length || source.lastModified() != modified)
                throw new java.io.IOException("Source changed");
            java.nio.file.Files.move(temp, target.toPath()); // no REPLACE_EXISTING
            if (!move) return true;
            return source.equals(source.getCanonicalFile()) && source.isFile()
                && source.length() == length && source.lastModified() == modified && source.delete();
        } finally {
            java.nio.file.Files.deleteIfExists(temp);
        }
    }

    static boolean isApk(String name, String mime) {
        return APK.equalsIgnoreCase(mime) ||
            (name != null && name.toLowerCase(Locale.ROOT).endsWith(".apk"));
    }
}
