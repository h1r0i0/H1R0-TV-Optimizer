package org.h1r0.tv.launcher;

final class FolderPolicy {
    static final int MAX_FOLDERS = 24;
    static String valid(String value) {
        if (value == null) return "";
        String name = value.trim();
        if (name.isEmpty() || name.length() > 32 || name.equals("Создать папку…") ||
                !name.matches("[\\p{L}\\p{N}][\\p{L}\\p{N} _.-]*")) return "";
        return name;
    }
    static String key(String name) { return "folder:" + name; }
}
