package org.h1r0.tv.launcher;
public final class FolderPolicyTest {
    private static void check(boolean value) {
        if (!value) throw new AssertionError("Folder policy");
    }
    public static void main(String[] args) {
        check(FolderPolicy.valid("  Кино  ").equals("Кино"));
        check(FolderPolicy.valid("Apps 2").equals("Apps 2"));
        check(FolderPolicy.valid("").isEmpty());
        check(FolderPolicy.valid(null).isEmpty());
        check(FolderPolicy.valid("foo/bar").isEmpty());
        check(FolderPolicy.valid("foo\nbar").isEmpty());
        check(FolderPolicy.valid("Создать папку…").isEmpty());
        check(FolderPolicy.valid("abcdefghijklmnopqrstuvwxyz0123456789").isEmpty());
        check(!FolderPolicy.key("Кино").contains("/"));
        System.out.println("PASS launcher folder name policy");
    }
}
