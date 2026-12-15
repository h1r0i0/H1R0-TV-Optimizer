package com.gathin.tvhome;

import android.app.Activity;
import android.graphics.Bitmap;
import android.graphics.BitmapFactory;
import android.widget.ImageView;
import java.io.IOException;
import java.io.InputStream;

/** One local photo per home screen. Decoding stops with the activity's lifecycle. */
final class ShelfBackdrop {
    private ShelfBackdrop() {}

    static void load(Activity activity, ImageView view) {
        new Thread(() -> {
            BitmapFactory.Options options = new BitmapFactory.Options();
            options.inSampleSize = 2;
            options.inPreferredConfig = Bitmap.Config.RGB_565;
            try (InputStream stream = activity.getAssets()
                    .open("h1r0-gallery/01-northern-europe-sunrise.jpg")) {
                Bitmap photo = BitmapFactory.decodeStream(stream, null, options);
                if (photo != null) {
                    view.post(() -> {
                        if (!activity.isDestroyed()) view.setImageBitmap(photo);
                    });
                }
            } catch (IOException ignored) {
                // The selected app's existing color composition remains available.
            }
        }, "h1r0-shelf-photo").start();
    }
}
