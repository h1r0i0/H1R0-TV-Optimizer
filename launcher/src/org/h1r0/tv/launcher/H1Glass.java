package org.h1r0.tv.launcher;

import android.graphics.Color;
import android.graphics.Canvas;
import android.graphics.Paint;
import android.content.Context;
import android.view.View;
import android.graphics.drawable.GradientDrawable;
import android.graphics.drawable.StateListDrawable;

public final class H1Glass {
    private H1Glass() {}

    public static GradientDrawable stage() {
        return new GradientDrawable(GradientDrawable.Orientation.TL_BR,
            new int[]{0xff241a39, 0xff151225, 0xff0d0b15});
    }

    public static GradientDrawable surface(int base, int edge, float radius, int stroke, boolean lite) {
        GradientDrawable result = lite ? new GradientDrawable() : new GradientDrawable(
            GradientDrawable.Orientation.TOP_BOTTOM, new int[] { highlight(base), base });
        if (lite) result.setColor(base);
        result.setCornerRadius(radius);
        if (edge != 0) result.setStroke(stroke, edge);
        return result;
    }

    public static StateListDrawable card(int base, float radius, int stroke, boolean lite) {
        StateListDrawable result = new StateListDrawable();
        result.addState(new int[]{-android.R.attr.state_enabled},
            surface(0x402a2436, 0, radius, stroke, true));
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

    public static View toggle(Context context, boolean checked) {
        return new View(context) {
            private final Paint paint = new Paint(Paint.ANTI_ALIAS_FLAG);
            @Override protected void onDraw(Canvas canvas) {
                float height = getHeight(), width = getWidth();
                float radius = height / 2f, inset = height * 0.13f;
                paint.setColor(checked ? 0xff986ae1 : 0xff575267);
                canvas.drawRoundRect(0, 0, width, height, radius, radius, paint);
                paint.setColor(0xfffaf4ff);
                canvas.drawCircle(checked ? width - radius : radius, radius, radius - inset, paint);
            }
        };
    }
}
