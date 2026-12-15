package com.gathin.tvhome;

import android.app.Activity;
import android.graphics.Bitmap;
import android.graphics.BitmapFactory;
import android.widget.ImageView;
import java.io.IOException;
import java.io.InputStream;
import java.util.concurrent.ArrayBlockingQueue;
import java.util.concurrent.ThreadPoolExecutor;
import java.util.concurrent.TimeUnit;

/** Local imagery for the shelf. Only the newest pending selection is decoded. */
final class ShelfBackdrop {
    private static final ThreadPoolExecutor DECODER = new ThreadPoolExecutor(1, 1, 5,
        TimeUnit.SECONDS, new ArrayBlockingQueue<>(1), new ThreadPoolExecutor.DiscardOldestPolicy());
    static { DECODER.allowCoreThreadTimeOut(true); }

    private ShelfBackdrop() {}

    static void show(Activity activity, ImageView view, String packageName, boolean motion) {
        String file = scene(packageName);
        if (file.equals(view.getTag())) return;
        view.setTag(file);
        DECODER.execute(() -> {
            BitmapFactory.Options options = new BitmapFactory.Options();
            options.inSampleSize = 2;
            options.inPreferredConfig = Bitmap.Config.RGB_565;
            try (InputStream stream = activity.getAssets().open("h1r0-gallery/" + file)) {
                Bitmap photo = BitmapFactory.decodeStream(stream, null, options);
                if (photo != null) {
                    view.post(() -> {
                        if (activity.isDestroyed() || !file.equals(view.getTag())) {
                            photo.recycle();
                            return;
                        }
                        view.animate().cancel();
                        view.setImageBitmap(photo);
                        view.setAlpha(motion ? 0.79f : 1f);
                        if (motion) view.animate().alpha(1f).setDuration(180).start();
                    });
                }
            } catch (IOException ignored) {
                // The selected app's existing color composition remains available.
            }
        });
    }

    private static String scene(String packageName) {
        if ("ru.kinopoisk.tv".equals(packageName)) return "04-orbital-sunset.jpg";
        if ("com.happproxy".equals(packageName) || "su.happ.proxyutility".equals(packageName))
            return "08-aurora-australis.jpg";
        if ("com.tcl.browser".equals(packageName)) return "02-scandinavia-at-night.jpg";
        return "01-northern-europe-sunrise.jpg";
    }
}
