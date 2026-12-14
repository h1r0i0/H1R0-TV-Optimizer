package org.h1r0.tv.launcher;

import android.app.Activity;
import android.app.ActivityManager;
import android.app.AlertDialog;
import android.content.ComponentName;
import android.content.Intent;
import android.content.SharedPreferences;
import android.content.pm.ResolveInfo;
import android.graphics.Bitmap;
import android.graphics.BitmapFactory;
import android.graphics.Color;
import android.graphics.Typeface;
import android.graphics.drawable.Drawable;
import android.graphics.drawable.GradientDrawable;
import android.os.Bundle;
import android.provider.Settings;
import android.text.TextUtils;
import android.view.Gravity;
import android.view.View;
import android.widget.Button;
import android.widget.FrameLayout;
import android.widget.ImageView;
import android.widget.LinearLayout;
import android.widget.ScrollView;
import android.widget.TextClock;
import android.widget.TextView;
import android.widget.Toast;

import java.io.File;
import java.io.FileOutputStream;
import java.io.InputStream;
import java.text.Collator;
import java.util.ArrayList;
import java.util.Comparator;
import java.util.List;

public final class HomeActivity extends Activity {
    private static final int WALLPAPER = 7;
    private SharedPreferences preferences;
    private boolean showHidden;
    private String selectedApp;
    private int accent;
    private int panel;

    @Override public void onCreate(Bundle state) {
        super.onCreate(state);
        preferences = getSharedPreferences("launcher", MODE_PRIVATE);
    }

    @Override public void onResume() {
        super.onResume();
        render();
    }

    private void render() {
        boolean blue = preferences.getBoolean("blue", false);
        accent = Color.parseColor(blue ? "#8BD9FF" : "#B98DFF");
        panel = Color.parseColor(blue ? "#182639" : "#261E35");
        FrameLayout root = new FrameLayout(this);
        root.setBackgroundColor(Color.parseColor("#101016"));
        File art = new File(getFilesDir(), "wallpaper.jpg");
        if (art.isFile()) {
            Bitmap wallpaper = readWallpaper(art);
            if (wallpaper != null) {
                ImageView image = new ImageView(this);
                image.setImageBitmap(wallpaper);
                image.setScaleType(ImageView.ScaleType.CENTER_CROP);
                image.setAlpha(.32f);
                root.addView(image, new FrameLayout.LayoutParams(-1, -1));
            }
        }

        LinearLayout content = new LinearLayout(this);
        content.setOrientation(LinearLayout.VERTICAL);
        content.setPadding(dp(36), dp(20), dp(36), dp(20));
        root.addView(content, new FrameLayout.LayoutParams(-1, -1));
        LinearLayout title = new LinearLayout(this);
        title.setGravity(Gravity.CENTER_VERTICAL);
        TextView heading = text("H1R0 Launcher", 30);
        heading.setTypeface(Typeface.DEFAULT, Typeface.BOLD);
        heading.setImportantForAccessibility(View.IMPORTANT_FOR_ACCESSIBILITY_YES);
        if (android.os.Build.VERSION.SDK_INT >= 28) heading.setAccessibilityHeading(true);
        title.addView(heading, new LinearLayout.LayoutParams(0, -2, 1));
        TextClock clock = new TextClock(this);
        clock.setFormat24Hour("HH:mm");
        clock.setFormat12Hour("h:mm a");
        clock.setTextSize(25);
        clock.setTextColor(accent);
        title.addView(clock);
        content.addView(title);

        LinearLayout toolbar = new LinearLayout(this);
        Button settings = action("Настройки", () -> launch(new Intent(Settings.ACTION_SETTINGS)));
        toolbar.addView(settings, weighted());
        toolbar.addView(action("Оформление", this::appearance), weighted());
        toolbar.addView(action("Сортировка", this::sort), weighted());
        toolbar.addView(action(showHidden ? "Все приложения" : "Скрытые", () -> {
            showHidden = !showHidden;
            selectedApp = null;
            render();
        }), weighted());
        // Keep D-pad horizontal movement inside the visible toolbar instead of
        // relying on geometric focus search between unrelated app rows.
        for (int i = 0; i < toolbar.getChildCount(); i++) {
            View item = toolbar.getChildAt(i);
            item.setNextFocusLeftId(toolbar.getChildAt(Math.max(0, i - 1)).getId());
            item.setNextFocusRightId(toolbar.getChildAt(Math.min(toolbar.getChildCount() - 1, i + 1)).getId());
        }
        content.addView(toolbar);

        ScrollView scroll = new ScrollView(this);
        scroll.setFillViewport(true);
        content.addView(scroll, new LinearLayout.LayoutParams(-1, 0, 1));
        LinearLayout rows = new LinearLayout(this);
        rows.setOrientation(LinearLayout.VERTICAL);
        scroll.addView(rows);
        List<ResolveInfo> apps = apps();
        View initial = null;
        LinearLayout row = null;
        int columns = Math.max(2, Math.min(5, getResources().getConfiguration().screenWidthDp / 180));
        for (int i = 0; i < apps.size(); i++) {
            if (i % columns == 0) {
                row = new LinearLayout(this);
                rows.addView(row);
            }
            ResolveInfo app = apps.get(i);
            String key = key(app);
            Button card = action((preferences.getBoolean("star:" + key, false) ? "★ " : "") +
                app.loadLabel(getPackageManager()), () -> {
                    if (showHidden) edit(app);
                    else {
                        preferences.edit().putLong("recent:" + key, System.currentTimeMillis()).apply();
                        launch(new Intent(Intent.ACTION_MAIN).addCategory(Intent.CATEGORY_LEANBACK_LAUNCHER)
                            .setComponent(new ComponentName(app.activityInfo.packageName, app.activityInfo.name)));
                    }
                });
            card.setMinHeight(dp(82));
            card.setSingleLine(true);
            card.setEllipsize(TextUtils.TruncateAt.END);
            Drawable icon = app.loadIcon(getPackageManager());
            icon.setBounds(0, 0, dp(36), dp(36));
            card.setCompoundDrawables(null, icon, null, null);
            card.setOnLongClickListener(v -> { edit(app); return true; });
            card.setOnFocusChangeListener((v, focused) -> {
                paint(card, focused);
                if (focused) selectedApp = key;
            });
            row.addView(card, weighted());
            if (initial == null || key.equals(selectedApp)) initial = card;
        }
        if (apps.isEmpty()) rows.addView(text(showHidden ? "Список скрытых приложений пуст" :
            "Установленные ТВ-приложения появятся здесь", 18));
        if (row != null) {
            for (int i = row.getChildCount(); i < columns; i++)
                row.addView(new View(this), weighted());
        }

        TextView hint = text(showHidden ? "OK — показать приложение" :
            "Удерживайте OK, чтобы добавить в избранное или скрыть приложение", 15);
        hint.setTextColor(Color.parseColor("#C4B8D3"));
        content.addView(hint);
        setContentView(root);
        View firstFocus = initial == null ? settings : initial;
        if (!firstFocus.requestFocus()) {
            root.post(() -> { if (!root.hasFocus()) firstFocus.requestFocus(); });
        }
    }

    private List<ResolveInfo> apps() {
        Intent query = new Intent(Intent.ACTION_MAIN).addCategory(Intent.CATEGORY_LEANBACK_LAUNCHER);
        List<ResolveInfo> list = new ArrayList<>();
        for (ResolveInfo app : getPackageManager().queryIntentActivities(query, 0)) {
            if (!app.activityInfo.packageName.equals(getPackageName()) &&
                preferences.getBoolean("hide:" + key(app), false) == showHidden) list.add(app);
        }
        Collator collation = Collator.getInstance();
        Comparator<ResolveInfo> order = Comparator.comparing((ResolveInfo item) ->
            item.loadLabel(getPackageManager()).toString(), collation);
        if (preferences.getBoolean("recents", false))
            order = Comparator.comparingLong((ResolveInfo item) ->
                preferences.getLong("recent:" + key(item), 0)).reversed().thenComparing(order);
        list.sort(Comparator.comparing((ResolveInfo item) ->
            !preferences.getBoolean("star:" + key(item), false)).thenComparing(order));
        return list;
    }

    private void edit(ResolveInfo app) {
        String key = key(app);
        boolean starred = preferences.getBoolean("star:" + key, false);
        new AlertDialog.Builder(this).setTitle(app.loadLabel(getPackageManager())).setItems(new String[] {
            starred ? "Убрать из избранного" : "В избранное", showHidden ? "Показать" : "Скрыть"
        }, (dialog, index) -> {
            if (index == 0) preferences.edit().putBoolean("star:" + key, !starred).apply();
            else preferences.edit().putBoolean("hide:" + key, !showHidden).apply();
            render();
        }).show();
    }

    private void sort() {
        new AlertDialog.Builder(this).setTitle("Сортировка").setItems(
            new String[] { "По названию", "Последние запуски" }, (dialog, index) -> {
                preferences.edit().putBoolean("recents", index == 1).apply();
                render();
            }).show();
    }

    private void appearance() {
        new AlertDialog.Builder(this).setTitle("Оформление").setItems(
            new String[] { "Фиолетовая тема", "Синяя тема", "Выбрать обои", "Убрать обои" }, (dialog, index) -> {
                if (index < 2) preferences.edit().putBoolean("blue", index == 1).apply();
                else if (index == 2) {
                    try {
                        startActivityForResult(new Intent(Intent.ACTION_OPEN_DOCUMENT)
                            .addCategory(Intent.CATEGORY_OPENABLE).setType("image/*"), WALLPAPER);
                    } catch (android.content.ActivityNotFoundException ex) { message("Выбор файлов недоступен на этом ТВ."); }
                } else {
                    File file = new File(getFilesDir(), "wallpaper.jpg");
                    if (file.isFile() && !file.delete()) message("Не удалось удалить обои.");
                }
                render();
            }).show();
    }

    private int wallpaperEdge() {
        ActivityManager manager = (ActivityManager) getSystemService(ACTIVITY_SERVICE);
        return WallpaperLimits.edge(manager == null || manager.isLowRamDevice(),
            manager == null ? 0 : manager.getMemoryClass());
    }

    private BitmapFactory.Options wallpaperOptions(BitmapFactory.Options bounds) throws java.io.IOException {
        int sample = WallpaperLimits.sample(bounds.outWidth, bounds.outHeight, wallpaperEdge());
        if (sample == 0) throw new java.io.IOException("Unsupported wallpaper dimensions");
        BitmapFactory.Options options = new BitmapFactory.Options();
        options.inSampleSize = sample;
        options.inPreferredConfig = Bitmap.Config.RGB_565;
        options.inScaled = false;
        return options;
    }

    private Bitmap checkedWallpaper(Bitmap bitmap) throws java.io.IOException {
        if (bitmap == null) throw new java.io.IOException("Wallpaper decode failed");
        if (!WallpaperLimits.acceptDecoded(bitmap.getWidth(), bitmap.getHeight(),
                bitmap.getAllocationByteCount(), wallpaperEdge())) {
            bitmap.recycle();
            throw new java.io.IOException("Wallpaper decode exceeds budget");
        }
        return bitmap;
    }

    private Bitmap readWallpaper(File file) {
        try {
            BitmapFactory.Options bounds = new BitmapFactory.Options();
            bounds.inJustDecodeBounds = true;
            BitmapFactory.decodeFile(file.getPath(), bounds);
            return checkedWallpaper(BitmapFactory.decodeFile(file.getPath(), wallpaperOptions(bounds)));
        } catch (java.io.IOException | RuntimeException | OutOfMemoryError ex) {
            // A damaged or oversized local image must not break the HOME screen.
            return null;
        }
    }

    @Override protected void onActivityResult(int requestCode, int resultCode, Intent data) {
        super.onActivityResult(requestCode, resultCode, data);
        if (requestCode != WALLPAPER || resultCode != RESULT_OK || data == null || data.getData() == null) return;
        File temporary = new File(getFilesDir(), "wallpaper.tmp");
        try {
            BitmapFactory.Options options = new BitmapFactory.Options();
            options.inJustDecodeBounds = true;
            try (InputStream input = getContentResolver().openInputStream(data.getData())) {
                BitmapFactory.decodeStream(input, null, options);
            }
            BitmapFactory.Options decode = wallpaperOptions(options);
            Bitmap bitmap;
            try (InputStream input = getContentResolver().openInputStream(data.getData())) {
                if (input == null) throw new java.io.IOException();
                bitmap = checkedWallpaper(BitmapFactory.decodeStream(input, null, decode));
            }
            try (FileOutputStream stream = new FileOutputStream(temporary)) {
                if (!bitmap.compress(Bitmap.CompressFormat.JPEG, 85, stream)) throw new java.io.IOException();
            } finally { bitmap.recycle(); }
            if (!temporary.renameTo(new File(getFilesDir(), "wallpaper.jpg"))) throw new java.io.IOException();
        } catch (java.io.IOException | RuntimeException | OutOfMemoryError ex) {
            message("Не удалось открыть изображение в пределах памяти устройства.");
        } finally {
            if (temporary.isFile()) temporary.delete();
        }
    }

    private Button action(CharSequence label, Runnable execute) {
        Button button = new Button(this);
        button.setId(View.generateViewId());
        button.setFocusable(true);
        button.setImportantForAccessibility(View.IMPORTANT_FOR_ACCESSIBILITY_YES);
        button.setText(label);
        button.setAllCaps(false);
        button.setTextColor(Color.WHITE);
        button.setPadding(dp(8), dp(8), dp(8), dp(8));
        button.setOnClickListener(v -> execute.run());
        button.setOnFocusChangeListener((v, focused) -> paint(button, focused));
        paint(button, false);
        return button;
    }

    private void paint(Button button, boolean focused) {
        GradientDrawable surface = new GradientDrawable();
        surface.setCornerRadius(dp(10));
        surface.setColor(focused ? Color.parseColor("#503774") : panel);
        if (focused) surface.setStroke(dp(3), accent);
        button.setBackground(surface);
    }

    private void launch(Intent intent) {
        try { startActivity(intent); }
        catch (android.content.ActivityNotFoundException | SecurityException ex) { message("Действие недоступно на этом ТВ."); }
    }

    private void message(String text) { Toast.makeText(this, text, Toast.LENGTH_SHORT).show(); }
    private String key(ResolveInfo item) { return item.activityInfo.packageName + "/" + item.activityInfo.name; }
    private int dp(int size) { return Math.round(size * getResources().getDisplayMetrics().density); }
    private TextView text(String value, int size) {
        TextView view = new TextView(this);
        view.setText(value);
        view.setTextSize(size);
        view.setTextColor(Color.parseColor("#F1EBFF"));
        return view;
    }
    private LinearLayout.LayoutParams weighted() {
        LinearLayout.LayoutParams result = new LinearLayout.LayoutParams(0, -2, 1);
        result.setMargins(dp(4), dp(4), dp(4), dp(4));
        return result;
    }
}
