package org.h1r0.tv.launcher;

import java.util.Collections;
import java.util.HashMap;
import java.util.List;
import java.util.Map;

final class AppOrder {
    private static final int MAX_CHARS = 262144;

    static Map<String, Integer> ranks(String stored) {
        Map<String, Integer> result = new HashMap<>();
        if (stored == null || stored.length() > MAX_CHARS) return result;
        for (String key : stored.split("\n")) {
            if (!key.isEmpty() && !result.containsKey(key)) result.put(key, result.size());
        }
        return result;
    }

    static String encode(List<String> keys) {
        StringBuilder result = new StringBuilder();
        for (String key : keys) {
            if (key == null || key.isEmpty() || key.indexOf('\n') >= 0 ||
                    result.length() + key.length() + 1 > MAX_CHARS) break;
            result.append(key).append('\n');
        }
        return result.toString();
    }

    static boolean move(List<String> keys, List<Boolean> favorites, String selected, int delta) {
        if (keys.size() != favorites.size() || (delta != -1 && delta != 1)) return false;
        int from = keys.indexOf(selected);
        int to = from + delta;
        if (from < 0 || to < 0 || to >= keys.size() ||
                !favorites.get(from).equals(favorites.get(to))) return false;
        Collections.swap(keys, from, to);
        return true;
    }
}
