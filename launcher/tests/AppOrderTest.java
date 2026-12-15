package org.h1r0.tv.launcher;
import java.util.ArrayList;
import java.util.Arrays;
import java.util.List;

public final class AppOrderTest {
    private static void check(boolean value) {
        if (!value) throw new AssertionError("App order");
    }
    public static void main(String[] args) {
        List<String> keys = new ArrayList<>(Arrays.asList("a/A","b/B","c/C","d/D"));
        List<Boolean> groups = Arrays.asList(true,true,false,false);
        check(!AppOrder.move(keys, groups, "a/A", -1));
        check(!AppOrder.move(keys, groups, "b/B", 1));
        check(!AppOrder.move(keys, groups, "c/C", -1));
        check(!AppOrder.move(keys, groups, "missing", 1));
        check(AppOrder.move(keys, groups, "d/D", -1));
        check(AppOrder.ranks(AppOrder.encode(keys)).get("d/D") == 2);
        check(AppOrder.ranks("a/A\na/A\nb/B\n").get("b/B") == 1);
        check(AppOrder.move(keys, groups, "a/A", 1));
        check(keys.get(0).equals("b/B"));
        check(!AppOrder.move(keys, groups, "a/A", 2));
        List<String> grouped = new ArrayList<>(Arrays.asList("a/A", "b/B", "c/C", "d/D", "e/E"));
        List<String> slots = Arrays.asList("root", "folder", "root", "folder", "root");
        check(AppOrder.moveWithin(grouped, slots, "a/A", 5));
        check(grouped.equals(Arrays.asList("c/C", "b/B", "e/E", "d/D", "a/A")));
        check(!AppOrder.moveWithin(grouped, slots, "a/A", 1));
        check(AppOrder.moveWithin(grouped, slots, "a/A", -1));
        check(grouped.get(2).equals("a/A"));
        check(!AppOrder.moveWithin(grouped, slots, "missing", -1));
        System.out.println("PASS launcher manual app order and favorite boundaries");
    }
}
