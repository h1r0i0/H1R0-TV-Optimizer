package org.h1r0.tv.launcher;

import android.app.Activity;
import android.app.ActivityManager;
import android.app.AlertDialog;
import android.app.Dialog;
import android.graphics.drawable.ColorDrawable;
import android.view.Window;
import android.view.WindowManager;
import android.content.ComponentName;
import android.content.Intent;
import android.content.SharedPreferences;
import android.content.pm.ResolveInfo;
import android.graphics.Bitmap;
import android.graphics.BitmapFactory;
import android.graphics.Color;
import android.graphics.Canvas;
import android.graphics.drawable.Drawable;
import android.graphics.Typeface;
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
    private int page;
    private FrameLayout renderedRoot;
    private ImageView wallpaperImage;
    private boolean suppressWallpaper;
    private boolean suppressArtwork;
    private TextView shelfTitle;
    private TextView shelfDetail;
    private ImageView shelfArtwork;
    private boolean light;
    private final List<ArtworkView> visibleArtwork = new ArrayList<>();

    private static final class ArtworkView {
        final ImageView image;
        final TextView label;
        ArtworkView(ImageView image, TextView label) { this.image = image; this.label = label; }
    }

    @Override public void onCreate(Bundle state) {
        super.onCreate(state);
        preferences = getSharedPreferences("launcher", MODE_PRIVATE);
    }

    @Override public void onResume() {
        super.onResume();
        render();
    }

    @Override public void onStop() {
        super.onStop();
        // Keep only small preferences and focus state while another app runs.
        releaseContent();
    }

    @Override public void onTrimMemory(int level) {
        super.onTrimMemory(level);
        if (level == android.content.ComponentCallbacks2.TRIM_MEMORY_RUNNING_LOW ||
                level == android.content.ComponentCallbacks2.TRIM_MEMORY_RUNNING_CRITICAL) {
            suppressWallpaper = true;
            suppressArtwork = true;
            dropWallpaper();
            dropArtwork();
        }
    }

    @Override public void onLowMemory() {
        super.onLowMemory();
        suppressWallpaper = true;
        suppressArtwork = true;
        dropWallpaper();
        dropArtwork();
    }

    private void dropArtwork() {
        if (shelfArtwork != null) {
            shelfArtwork.setImageDrawable(null);
            shelfArtwork.setVisibility(View.GONE);
        }
        for (ArtworkView view : visibleArtwork) {
            view.image.setImageDrawable(null);
            view.image.setVisibility(View.GONE);
            view.label.setVisibility(View.VISIBLE);
            view.label.setTextSize(18);
        }
        visibleArtwork.clear();
    }

    private void dropWallpaper() {
        if (wallpaperImage != null) {
            wallpaperImage.setImageDrawable(null);
            if (renderedRoot != null) renderedRoot.removeView(wallpaperImage);
            wallpaperImage = null;
        }
    }

    private void releaseContent() {
        dropWallpaper();
        dropArtwork();
        shelfTitle = null;
        shelfDetail = null;
        shelfArtwork = null;
        if (renderedRoot != null) {
            renderedRoot.removeAllViews();
            renderedRoot = null;
        }
    }

    private void render() {
        releaseContent();
        boolean blue = preferences.getBoolean("blue", false);
        light = preferences.getBoolean("light", false);
        accent = Color.parseColor(blue ? "#8BD9FF" : "#B98DFF");
        panel = Color.parseColor(blue ? "#182639" : "#261E35");
        FrameLayout root = new FrameLayout(this);
        renderedRoot = root;
        root.setBackground(new GradientDrawable(GradientDrawable.Orientation.TL_BR,
            light ? new int[] {0xfff0edf5, 0xffd9dce6, 0xffc7c9d6} :
            blue ? new int[] {0xff22364a, 0xff19242f, 0xff101016} :
                new int[] {0xff272438, 0xff191b25, 0xff101016}));
        File art = new File(getFilesDir(), "wallpaper.jpg");
        // Lite mode is the default even for users who previously imported art.
        // Wallpapers are a separate opt-in; memory pressure overrides it.
        if (preferences.getBoolean("wallpaperEnabled", false) && !suppressWallpaper && art.isFile()) {
            Bitmap wallpaper = readWallpaper(art);
            if (wallpaper != null) {
                ImageView image = new ImageView(this);
                wallpaperImage = image;
                image.setImageBitmap(wallpaper);
                image.setScaleType(ImageView.ScaleType.CENTER_CROP);
                image.setAlpha(light ? .15f : .32f);
                root.addView(image, new FrameLayout.LayoutParams(-1, -1));
            }
        }

        LinearLayout content = new LinearLayout(this);
        content.setOrientation(LinearLayout.VERTICAL);
        content.setPadding(dp(42), dp(24), dp(42), dp(18));
        content.setClipChildren(false);
        content.setClipToPadding(false);
        root.addView(content, new FrameLayout.LayoutParams(-1, -1));
        LinearLayout title = new LinearLayout(this);
        title.setGravity(Gravity.CENTER_VERTICAL);
        TextView heading = text("H1R0 Launcher", 20);
        heading.setTypeface(Typeface.DEFAULT, Typeface.BOLD);
        heading.setImportantForAccessibility(View.IMPORTANT_FOR_ACCESSIBILITY_YES);
        if (android.os.Build.VERSION.SDK_INT >= 28) heading.setAccessibilityHeading(true);
        title.addView(heading, new LinearLayout.LayoutParams(0, -2, 1));
        TextClock clock = new TextClock(this);
        clock.setFormat24Hour("HH:mm");
        clock.setFormat12Hour("h:mm a");
        clock.setTextSize(20);
        clock.setTextColor(light ? 0xff34313f : 0xffe6e3ec);
        title.addView(clock);
        content.addView(title);

        LinearLayout toolbar = new LinearLayout(this);
        Button settings = action("Настройки", () -> launch(new Intent(Settings.ACTION_SETTINGS)));
        toolbar.addView(settings, weighted());
        toolbar.addView(action("Загрузки", () -> launch(new Intent(this, DownloadsActivity.class))), weighted());
        toolbar.addView(action("Центр управления", this::controlCenter), weighted());
        // Keep D-pad horizontal movement inside the visible toolbar instead of
        // relying on geometric focus search between unrelated app rows.
        for (int i = 0; i < toolbar.getChildCount(); i++) {
            View item = toolbar.getChildAt(i);
            item.setNextFocusLeftId(toolbar.getChildAt(Math.max(0, i - 1)).getId());
            item.setNextFocusRightId(toolbar.getChildAt(Math.min(toolbar.getChildCount() - 1, i + 1)).getId());
        }
        content.addView(toolbar);
        // A lightweight top shelf follows the selected app; no adverts, video or network calls.
        LinearLayout shelf = new LinearLayout(this);
        shelf.setOrientation(LinearLayout.HORIZONTAL);
        shelf.setGravity(Gravity.CENTER_VERTICAL);
        shelf.setPadding(dp(16), dp(8), dp(16), dp(8));
        LinearLayout description = new LinearLayout(this);
        description.setOrientation(LinearLayout.VERTICAL);
        description.setGravity(Gravity.CENTER_VERTICAL);
        shelf.addView(description, new LinearLayout.LayoutParams(0, -1, 1));
        shelfArtwork = new ImageView(this);
        shelfArtwork.setScaleType(ImageView.ScaleType.FIT_CENTER);
        shelfArtwork.setImportantForAccessibility(View.IMPORTANT_FOR_ACCESSIBILITY_NO);
        shelfArtwork.setVisibility(View.GONE);
        int heightDp = getResources().getConfiguration().screenHeightDp;
        int shelfHeight = Math.max(66, Math.min(156, heightDp / 4));
        LinearLayout.LayoutParams previewParams = new LinearLayout.LayoutParams(dp(shelfHeight * 16 / 9), -1);
        previewParams.leftMargin = dp(20);
        shelf.addView(shelfArtwork, previewParams);
        shelfTitle = text("Ваши приложения", 32);
        shelfTitle.setTypeface(Typeface.create("sans-serif-medium", Typeface.NORMAL));
        shelfTitle.setSingleLine(true);
        shelfTitle.setEllipsize(TextUtils.TruncateAt.END);
        shelfDetail = text("Выберите приложение пультом", 16);
        shelfDetail.setTextColor(light ? 0xff555362 : 0xffc7c5d0);
        description.addView(shelfTitle);
        description.addView(shelfDetail);
        content.addView(shelf, new LinearLayout.LayoutParams(-1, dp(shelfHeight)));
        ScrollView scroll = new ScrollView(this);
        scroll.setFillViewport(true);
        scroll.setClipToPadding(false);
        scroll.setClipChildren(false);
        scroll.setVerticalScrollBarEnabled(false);
        content.addView(scroll, new LinearLayout.LayoutParams(-1, 0, 1));
        LinearLayout rows = new LinearLayout(this);
        rows.setOrientation(LinearLayout.VERTICAL);
        rows.setClipChildren(false);
        rows.setClipToPadding(false);
        rows.setPadding(dp(6), dp(8), dp(6), dp(8));
        scroll.addView(rows);
        List<AppEntry> apps = apps();
        View initial = null;
        LinearLayout row = null;
        int widthDp = getResources().getConfiguration().screenWidthDp;
        int columns = Math.max(2, Math.min(5, (widthDp - 84) / 140));
        int tileHeight = Math.max(74, Math.min(150, (widthDp - 84 - columns * 16) / columns * 9 / 16));
        boolean artwork = artworkEnabled();
        int size = WallpaperLimits.pageSize(columns);
        int pages = WallpaperLimits.pageCount(apps.size(), size);
        page = WallpaperLimits.clampPage(page, pages);
        if (selectedApp != null) {
            for (int i = 0; i < apps.size(); i++) {
                if (selectedApp.equals(apps.get(i).key)) { page = i / size; break; }
            }
        }
        final int first = page * size;
        final int end = Math.min(apps.size(), first + size);
        for (int i = first; i < end; i++) {
            if ((i - first) % columns == 0) {
                row = new LinearLayout(this);
                row.setClipChildren(false);
                row.setClipToPadding(false);
                if (i == first && page == 0 && !showHidden) {
                    // The first row is a dock-like shelf, not an extra app list.
                    GradientDrawable dock = new GradientDrawable();
                    dock.setCornerRadius(dp(22));
                    dock.setColor(light ? 0x28ffffff : 0x24ffffff);
                    dock.setStroke(dp(1), light ? 0x50ffffff : 0x30ffffff);
                    row.setBackground(dock);
                }
                rows.addView(row);
            }
            AppEntry entry = apps.get(i);
            ResolveInfo app = entry.info;
            String key = entry.key;
            FrameLayout card = appTile(entry, tileHeight, artwork, () -> {
                if (showHidden) edit(app);
                else {
                    preferences.edit().putLong("recent:" + key, System.currentTimeMillis()).apply();
                    launch(new Intent(Intent.ACTION_MAIN).addCategory(entry.tv ? Intent.CATEGORY_LEANBACK_LAUNCHER : Intent.CATEGORY_LAUNCHER)
                        .setComponent(new ComponentName(app.activityInfo.packageName, app.activityInfo.name)));
                }
            });
            LinearLayout.LayoutParams tileParams = new LinearLayout.LayoutParams(0, dp(tileHeight), 1);
            tileParams.setMargins(dp(8), dp(8), dp(8), dp(8));
            row.addView(card, tileParams);
            if (initial == null || key.equals(selectedApp)) initial = card;
        }
        if (apps.isEmpty()) rows.addView(text(showHidden ? "Список скрытых приложений пуст" :
            "Установленные ТВ-приложения появятся здесь", 18));
        if (row != null) {
            for (int i = row.getChildCount(); i < columns; i++) {
                LinearLayout.LayoutParams placeholder = new LinearLayout.LayoutParams(0, dp(tileHeight), 1);
                placeholder.setMargins(dp(8), dp(8), dp(8), dp(8));
                row.addView(new View(this), placeholder);
            }
        }

        if (pages > 1) {
            LinearLayout navigation = new LinearLayout(this);
            Button previous = action("← Назад", () -> changePage(-1, pages));
            previous.setEnabled(page > 0);
            navigation.addView(previous, weighted());
            TextView counter = text("Страница " + (page + 1) + " / " + pages, 16);
            counter.setGravity(Gravity.CENTER);
            navigation.addView(counter, weighted());
            Button next = action("Далее →", () -> changePage(1, pages));
            next.setEnabled(page + 1 < pages);
            navigation.addView(next, weighted());
            content.addView(navigation);
        }

        TextView hint = text(showHidden ? "OK — показать приложение" :
            "Удерживайте OK для меню приложения", 13);
        hint.setTextColor(light ? 0xff555362 : 0xffc4b8d3);
        content.addView(hint);
        setContentView(root);
        View firstFocus = initial == null ? settings : initial;
        if (!firstFocus.requestFocus()) {
            root.post(() -> { if (!root.hasFocus()) firstFocus.requestFocus(); });
        }
    }

    private void controlCenter() {
        Dialog dialog = new Dialog(this);
        dialog.requestWindowFeature(Window.FEATURE_NO_TITLE);
        ScrollView scroll = new ScrollView(this);
        LinearLayout body = new LinearLayout(this);
        body.setOrientation(LinearLayout.VERTICAL);
        body.setPadding(dp(18), dp(14), dp(18), dp(14));
        GradientDrawable panel = new GradientDrawable();
        panel.setColor(light ? 0xffeeedf4 : 0xff242231);
        panel.setCornerRadius(dp(24));
        panel.setStroke(dp(1), 0x40ffffff);
        body.setBackground(panel);
        scroll.addView(body);
        TextView heading = text("Центр управления", 24);
        heading.setTypeface(Typeface.DEFAULT, Typeface.BOLD);
        body.addView(heading);
        boolean wallpaper = preferences.getBoolean("wallpaperEnabled", false) && !suppressWallpaper &&
            new File(getFilesDir(), "wallpaper.jpg").isFile();
        boolean artwork = artworkEnabled();
        controlAction(body, dialog, "Тема · " + (light ? "Светлая" : "Тёмная"), () -> {
            preferences.edit().putBoolean("light", !light).apply();
            render();
        });
        controlAction(body, dialog, "Оформление", this::appearance);
        controlAction(body, dialog, "Экономный режим · " + (!artwork && !wallpaper ? "Включён" : "Выключен"), () -> {
            preferences.edit().putBoolean("artworkEnabled", false).putBoolean("wallpaperEnabled", false).apply();
            render();
        });
        controlAction(body, dialog, "Иконки · " + (artwork ? "Включены" : "Выключены"), () -> {
            ActivityManager manager = (ActivityManager) getSystemService(ACTIVITY_SERVICE);
            if (!artwork && (suppressArtwork || manager == null || manager.isLowRamDevice() || manager.getMemoryClass() < 128)) {
                message("Иконки недоступны: недостаточный бюджет памяти.");
                return;
            }
            preferences.edit().putBoolean("artworkEnabled", !artwork).apply();
            render();
        });
        controlAction(body, dialog, "Загрузки", () -> launch(new Intent(this, DownloadsActivity.class)));
        controlAction(body, dialog, "Сеть и системные настройки", () -> launch(new Intent(Settings.ACTION_SETTINGS)));
        controlAction(body, dialog, "Настройки приложений", this::launcherMenu);
        controlAction(body, dialog, "Закрыть", () -> {});
        dialog.setContentView(scroll);
        dialog.show();
        Window window = dialog.getWindow();
        if (window != null) {
            window.setBackgroundDrawable(new ColorDrawable(Color.TRANSPARENT));
            window.addFlags(WindowManager.LayoutParams.FLAG_DIM_BEHIND);
            window.setDimAmount(.60f);
            window.setGravity(Gravity.TOP | Gravity.RIGHT);
            int screenWidth = getResources().getConfiguration().screenWidthDp;
            int width = Math.min(Math.max(240, screenWidth - 32), Math.max(300, Math.min(480, screenWidth * 42 / 100)));
            int height = Math.max(180, getResources().getConfiguration().screenHeightDp - 48);
            window.setLayout(dp(width), dp(height));
            WindowManager.LayoutParams params = window.getAttributes();
            params.x = dp(16);
            params.y = dp(16);
            window.setAttributes(params);
        }
        body.getChildAt(1).requestFocus();
    }

    private void controlAction(LinearLayout body, Dialog dialog, String label, Runnable execute) {
        Button button = action(label, () -> { dialog.dismiss(); execute.run(); });
        button.setGravity(Gravity.CENTER_VERTICAL | Gravity.LEFT);
        button.setTextSize(17);
        button.setMinHeight(dp(48));
        button.setPadding(dp(16), dp(8), dp(12), dp(8));
        LinearLayout.LayoutParams params = new LinearLayout.LayoutParams(-1, -2);
        params.topMargin = dp(8);
        body.addView(button, params);
    }

    private void launcherMenu() {
        new AlertDialog.Builder(this, light ? android.R.style.Theme_Material_Light_Dialog_Alert : android.R.style.Theme_Material_Dialog_Alert).setTitle("H1R0").setItems(
            new String[] {"Оформление", "Сортировка", showHidden ? "Все приложения" : "Скрытые приложения"},
            (dialog, index) -> {
                if (index == 0) appearance();
                else if (index == 1) sort();
                else {
                    showHidden = !showHidden;
                    selectedApp = null;
                    page = 0;
                    render();
                }
            }).show();
    }

    private boolean artworkEnabled() {
        ActivityManager manager = (ActivityManager) getSystemService(ACTIVITY_SERVICE);
        boolean capable = manager != null && !manager.isLowRamDevice() && manager.getMemoryClass() >= 128;
        return capable && !suppressArtwork && preferences.getBoolean("artworkEnabled", false);
    }

    // Only visible tiles hold small, local app artwork; do not retain a cross-page cache.
    // The original drawable may temporarily require more memory, hence the opt-out and pressure fallback.
    private Bitmap tileArtwork(AppEntry entry, boolean banner) {
        try {
            Drawable source = banner ? entry.info.activityInfo.loadBanner(getPackageManager()) :
                entry.info.loadIcon(getPackageManager());
            if (source == null) return null;
            int width = banner ? 256 : 80;
            int height = banner ? 144 : 80;
            Bitmap bitmap = Bitmap.createBitmap(width, height, Bitmap.Config.ARGB_8888);
            int sw = source.getIntrinsicWidth(), sh = source.getIntrinsicHeight();
            if (sw <= 0 || sh <= 0) { sw = width; sh = height; }
            float ratio = Math.min((float) width / sw, (float) height / sh);
            int w = Math.max(1, Math.round(sw * ratio)), h = Math.max(1, Math.round(sh * ratio));
            source.setBounds((width-w)/2, (height-h)/2, (width+w)/2, (height+h)/2);
            source.draw(new Canvas(bitmap));
            return bitmap;
        } catch (RuntimeException | OutOfMemoryError ex) {
            return null;
        }
    }

    private FrameLayout appTile(AppEntry entry, int height, boolean artwork, Runnable execute) {
        FrameLayout tile = new FrameLayout(this);
        tile.setId(View.generateViewId());
        tile.setFocusable(true);
        tile.setClickable(true);
        tile.setClipToOutline(true);
        tile.setContentDescription(entry.label + (entry.starred ? ", избранное" : "") + (entry.tv ? "" : ", мобильное приложение"));
        tile.setImportantForAccessibility(View.IMPORTANT_FOR_ACCESSIBILITY_YES);
        tile.setOnClickListener(v -> execute.run());
        tile.setOnLongClickListener(v -> { edit(entry.info); return true; });
        Bitmap banner = artwork && entry.tv ? tileArtwork(entry, true) : null;
        ImageView previewView = null;
        if (banner != null) {
            ImageView image = new ImageView(this);
            image.setImageBitmap(banner);
            previewView = image;
            image.setScaleType(ImageView.ScaleType.FIT_CENTER);
            image.setImportantForAccessibility(View.IMPORTANT_FOR_ACCESSIBILITY_NO);
            tile.addView(image, new FrameLayout.LayoutParams(-1, -1));
            TextView fallback = text((entry.starred ? "★ " : "") + entry.label, 18);
            fallback.setGravity(Gravity.CENTER);
            fallback.setMaxLines(2);
            fallback.setEllipsize(TextUtils.TruncateAt.END);
            fallback.setImportantForAccessibility(View.IMPORTANT_FOR_ACCESSIBILITY_NO);
            fallback.setVisibility(View.GONE);
            tile.addView(fallback, new FrameLayout.LayoutParams(-1, -1));
            visibleArtwork.add(new ArtworkView(image, fallback));
        } else {
            LinearLayout inner = new LinearLayout(this);
            inner.setOrientation(LinearLayout.VERTICAL);
            inner.setGravity(Gravity.CENTER);
            inner.setPadding(dp(8), dp(4), dp(8), dp(4));
            inner.setImportantForAccessibility(View.IMPORTANT_FOR_ACCESSIBILITY_NO_HIDE_DESCENDANTS);
            Bitmap icon = artwork ? tileArtwork(entry, false) : null;
            ImageView image = null;
            if (icon != null) {
                image = new ImageView(this);
                image.setImageBitmap(icon);
                previewView = image;
                image.setScaleType(ImageView.ScaleType.FIT_CENTER);
                int edge = Math.min(50, height / 2);
                inner.addView(image, new LinearLayout.LayoutParams(dp(edge), dp(edge)));
            }
            TextView label = text((entry.starred ? "★ " : "") + entry.label, icon == null ? 18 : 14);
            label.setGravity(Gravity.CENTER);
            label.setMaxLines(2);
            label.setEllipsize(TextUtils.TruncateAt.END);
            label.setTypeface(Typeface.create("sans-serif-medium", Typeface.NORMAL));
            inner.addView(label, new LinearLayout.LayoutParams(-1, -2));
            if (image != null) visibleArtwork.add(new ArtworkView(image, label));
            tile.addView(inner, new FrameLayout.LayoutParams(-1, -1));
        }
        final ImageView selectedPreview = previewView;
        tile.setOnFocusChangeListener((v, focused) -> {
            paintTile(tile, focused, artwork && !suppressArtwork);
            if (focused && shelfTitle != null && shelfDetail != null) {
                selectedApp = entry.key;
                shelfTitle.setText(entry.label);
                if (shelfArtwork != null) {
                    Drawable art = selectedPreview == null ? null : selectedPreview.getDrawable();
                    boolean show = art instanceof android.graphics.drawable.BitmapDrawable && !suppressArtwork;
                    shelfArtwork.setImageBitmap(show ? ((android.graphics.drawable.BitmapDrawable) art).getBitmap() : null);
                    shelfArtwork.setVisibility(show ? View.VISIBLE : View.GONE);
                }
                shelfDetail.setText((entry.starred ? "Избранное · " : "") +
                    (entry.tv ? "Приложение для ТВ" : "Мобильное приложение") + " · OK — открыть");
            }
        });
        paintTile(tile, false, false);
        return tile;
    }

    private void paintTile(FrameLayout tile, boolean focused, boolean animate) {
        GradientDrawable surface = new GradientDrawable(GradientDrawable.Orientation.TL_BR,
            light ? (focused ? new int[] {0xfffdfcff, 0xffd9d7e4} : new int[] {0xffe7e5ef, 0xffd1d1dc}) :
                (focused ? new int[] {0xff575364, 0xff37303f} : new int[] {0xff373644, 0xff252630}));
        surface.setCornerRadius(dp(16));
        tile.setBackground(surface);
        // Foreground stroke remains visible above opaque app banners.
        GradientDrawable outline = new GradientDrawable();
        outline.setColor(Color.TRANSPARENT);
        outline.setCornerRadius(dp(16));
        outline.setStroke(dp(focused ? 3 : 1), focused ? (light ? 0xff5d5478 : 0xffece8f5) : (light ? 0x33716d80 : 0x33ffffff));
        tile.setForeground(outline);
        tile.setTranslationZ(focused ? dp(8) : 0);
        tile.animate().cancel();
        float scale = focused ? 1.06f : 1f;
        if (animate) tile.animate().scaleX(scale).scaleY(scale).setDuration(150).start();
        else { tile.setScaleX(scale); tile.setScaleY(scale); }
    }

    private void changePage(int delta, int pages) {
        int next = WallpaperLimits.clampPage(page + delta, pages);
        if (next == page) return;
        page = next;
        selectedApp = null;
        render();
    }

    private static final class AppEntry {
        final ResolveInfo info;
        final String key;
        final String label;
        final boolean starred;
        final long recent;
        final boolean tv;
        AppEntry(ResolveInfo info, String key, String label, boolean starred, long recent, boolean tv) {
            this.info = info; this.key = key; this.label = label; this.starred = starred; this.recent = recent; this.tv = tv;
        }
    }

    private List<AppEntry> apps() {
        Intent query = new Intent(Intent.ACTION_MAIN).addCategory(Intent.CATEGORY_LEANBACK_LAUNCHER);
        List<AppEntry> list = new ArrayList<>();
        java.util.Set<String> tvPackages = new java.util.HashSet<>();
        for (ResolveInfo app : getPackageManager().queryIntentActivities(query, 0)) {
            tvPackages.add(app.activityInfo.packageName);
            addEntry(list, app, true);
        }
        // Some sideloaded apps expose only a phone launcher activity.
        // Prefer TV entry points when present, without requiring QUERY_ALL_PACKAGES.
        Intent mobile = new Intent(Intent.ACTION_MAIN).addCategory(Intent.CATEGORY_LAUNCHER);
        for (ResolveInfo app : getPackageManager().queryIntentActivities(mobile, 0)) {
            if (!tvPackages.contains(app.activityInfo.packageName)) addEntry(list, app, false);
        }
        Collator collation = Collator.getInstance();
        Comparator<AppEntry> order = Comparator.comparing((AppEntry item) -> item.label, collation);
        if (preferences.getBoolean("recents", false))
            order = Comparator.comparingLong((AppEntry item) -> item.recent).reversed().thenComparing(order);
        if (preferences.getBoolean("manualOrder", false) && !showHidden) {
            java.util.Map<String, Integer> ranks = AppOrder.ranks(preferences.getString("appOrder", ""));
            order = Comparator.comparingInt((AppEntry item) -> ranks.getOrDefault(item.key, Integer.MAX_VALUE)).thenComparing(order);
        }
        list.sort(Comparator.comparing((AppEntry item) -> !item.starred).thenComparing(order));
        return list;
    }

    private void addEntry(List<AppEntry> list, ResolveInfo app, boolean tv) {
        String key = key(app);
        if (!app.activityInfo.packageName.equals(getPackageName()) &&
            preferences.getBoolean("hide:" + key, false) == showHidden) {
            list.add(new AppEntry(app, key, app.loadLabel(getPackageManager()).toString(),
                preferences.getBoolean("star:" + key, false), preferences.getLong("recent:" + key, 0), tv));
        }
    }

    private void edit(ResolveInfo app) {
        String key = key(app);
        boolean starred = preferences.getBoolean("star:" + key, false);
        String[] items = showHidden
            ? new String[] {starred ? "Убрать из избранного" : "В избранное", "Показать"}
            : new String[] {starred ? "Убрать из избранного" : "В избранное", "Скрыть", "Переместить раньше", "Переместить позже"};
        new AlertDialog.Builder(this, light ? android.R.style.Theme_Material_Light_Dialog_Alert : android.R.style.Theme_Material_Dialog_Alert)
            .setTitle(app.loadLabel(getPackageManager())).setItems(items, (dialog, index) -> {
                if (index == 0) preferences.edit().putBoolean("star:" + key, !starred).apply();
                else if (index == 1) preferences.edit().putBoolean("hide:" + key, !showHidden).apply();
                else { moveApp(key, index == 2 ? -1 : 1); return; }
                render();
            }).show();
    }

    private void moveApp(String key, int delta) {
        List<AppEntry> current = apps();
        List<String> keys = new ArrayList<>();
        List<Boolean> favorites = new ArrayList<>();
        for (AppEntry entry : current) {
            keys.add(entry.key);
            favorites.add(entry.starred);
        }
        if (!AppOrder.move(keys, favorites, key, delta)) {
            message("Приложение уже на краю своей группы. Избранные идут первыми.");
            return;
        }
        preferences.edit().putString("appOrder", AppOrder.encode(keys)).putBoolean("manualOrder", true).apply();
        selectedApp = key;
        render();
    }

    private void sort() {
        new AlertDialog.Builder(this, light ? android.R.style.Theme_Material_Light_Dialog_Alert : android.R.style.Theme_Material_Dialog_Alert).setTitle("Сортировка").setItems(
            new String[] { "По названию", "Последние запуски", "Мой порядок" }, (dialog, index) -> {
                preferences.edit().putBoolean("manualOrder", index == 2).putBoolean("recents", index == 1).apply();
                render();
            }).show();
    }

    private void appearance() {
        new AlertDialog.Builder(this, light ? android.R.style.Theme_Material_Light_Dialog_Alert : android.R.style.Theme_Material_Dialog_Alert).setTitle("Оформление").setItems(
            new String[] { "Фиолетовая тема", "Синяя тема", "Выбрать обои", "Убрать обои",
                "Экономный режим (без обоев и иконок)", "Включить обои (расход ОЗУ выше)", "Включить иконки приложений", "Светлая тема" }, (dialog, index) -> {
                if (index < 2) preferences.edit().putBoolean("blue", index == 1).putBoolean("light", false).apply();
                else if (index == 7) preferences.edit().putBoolean("light", true).apply();
                else if (index == 2) {
                    try {
                        startActivityForResult(new Intent(Intent.ACTION_OPEN_DOCUMENT)
                            .addCategory(Intent.CATEGORY_OPENABLE).setType("image/*"), WALLPAPER);
                    } catch (android.content.ActivityNotFoundException ex) { message("Выбор файлов недоступен на этом ТВ."); }
                } else if (index == 3) {
                    File file = new File(getFilesDir(), "wallpaper.jpg");
                    if (file.isFile() && !file.delete()) message("Не удалось удалить обои.");
                    preferences.edit().putBoolean("wallpaperEnabled", false).apply();
                } else if (index == 4) {
                    preferences.edit().putBoolean("wallpaperEnabled", false).putBoolean("artworkEnabled", false).apply();
                } else if (index == 6) {
                    ActivityManager manager = (ActivityManager) getSystemService(ACTIVITY_SERVICE);
                    if (suppressArtwork || manager == null || manager.isLowRamDevice() || manager.getMemoryClass() < 128)
                        message("Иконки недоступны: недостаточный бюджет памяти.");
                    else preferences.edit().putBoolean("artworkEnabled", true).apply();
                } else if (!suppressWallpaper) {
                    preferences.edit().putBoolean("wallpaperEnabled", true).apply();
                } else {
                    message("Обои временно отключены из-за нехватки памяти.");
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
            preferences.edit().putBoolean("wallpaperEnabled", true).apply();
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
        button.setTextColor(light ? 0xff25232e : Color.WHITE);
        button.setPadding(dp(8), dp(8), dp(8), dp(8));
        button.setOnClickListener(v -> execute.run());
        button.setOnFocusChangeListener((v, focused) -> paint(button, focused));
        paint(button, false);
        return button;
    }

    private void paint(Button button, boolean focused) {
        GradientDrawable surface = new GradientDrawable();
        surface.setCornerRadius(dp(18));
        surface.setColor(light ? (focused ? 0xffc9c4da : 0x68ffffff) : (focused ? 0xff555162 : 0x28ffffff));
        surface.setStroke(dp(1), focused ? (light ? 0xff635a7b : 0xffe8e4f2) : (light ? 0x33716d80 : 0x30ffffff));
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
        view.setTextColor(light ? 0xff25232e : 0xfff1ebff);
        return view;
    }
    private LinearLayout.LayoutParams weighted() {
        LinearLayout.LayoutParams result = new LinearLayout.LayoutParams(0, -2, 1);
        result.setMargins(dp(4), dp(4), dp(4), dp(4));
        return result;
    }
}
