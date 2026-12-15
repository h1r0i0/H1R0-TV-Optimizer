package com.gathin.tvhome;

import android.graphics.Color;
import android.graphics.drawable.GradientDrawable;
import android.graphics.drawable.StateListDrawable;

final class H1Glass {
    private H1Glass() {}

    static GradientDrawable surface(int base, int edge, float radius, int stroke, boolean lite) {
        GradientDrawable result = lite ? new GradientDrawable() : new GradientDrawable(
            GradientDrawable.Orientation.TOP_BOTTOM, new int[] { highlight(base), base });
        if (lite) result.setColor(base);
        result.setCornerRadius(radius);
        if (edge != 0) result.setStroke(stroke, edge);
        return result;
    }

    static StateListDrawable card(int base, float radius, int stroke, boolean lite) {
        StateListDrawable result = new StateListDrawable();
        result.addState(new int[]{android.R.attr.state_pressed},
            surface(0xff54406a, 0xfff0deff, radius, stroke, lite));
        result.addState(new int[]{android.R.attr.state_focused},
            surface(0xe744355e, 0xffe6d6ff, radius, stroke, lite));
        result.addState(new int[0], surface(base, 0x45cfc3ec, radius, Math.max(1, stroke / 2), lite));
        return result;
    }

    private static int highlight(int value) {
        return Color.argb(Color.alpha(value), Math.min(255, Color.red(value) + 22),
            Math.min(255, Color.green(value) + 19), Math.min(255, Color.blue(value) + 29));
    }
}
