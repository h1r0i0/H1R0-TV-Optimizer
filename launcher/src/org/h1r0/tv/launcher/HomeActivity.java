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
    private String openFolder;
    private List<String> draftOrder;
    private List<String> draftGroups;
    private String movingKey;
    private int visibleColumns = 2;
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
        // Abandon an unconfirmed arrangement on exit.
        clearMove();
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
        List<AppEntry> apps = displayApps();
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
        if (draftOrder == null && preferences.getBoolean("wallpaperEnabled", false) && !suppressWallpaper && art.isFile()) {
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
        Button settings = action("Настройки", () -> tvSettings(0, -1));
        toolbar.addView(settings, weighted());
        toolbar.addView(action("Загрузки", () -> launch(new Intent(this, DownloadsActivity.class))), weighted());
        toolbar.addView(action("Центр управления", this::controlCenter), weighted());
        if (openFolder != null) toolbar.addView(action("Закрыть папку", this::closeFolder), weighted());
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
        View initial = null;
        LinearLayout row = null;
        int widthDp = getResources().getConfiguration().screenWidthDp;
        int columns = Math.max(2, Math.min(5, (widthDp - 84) / 140));
        visibleColumns = columns;
        int tileHeight = Math.max(74, Math.min(150, (widthDp - 84 - columns * 16) / columns * 9 / 16));
        boolean artwork = draftOrder == null && artworkEnabled();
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
                if (i == first && page == 0 && !showHidden && openFolder == null) {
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
                if (entry.folder) { enterFolder(entry.label); return; }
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
        if (apps.isEmpty()) rows.addView(text(openFolder != null ? "В папке нет видимых приложений" : showHidden ? "Список скрытых приложений пуст" :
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

        TextView hint = text(draftOrder != null ? "Перемещение · стрелки — позиция · OK — сохранить · Назад — отменить" : openFolder != null ? "Папка: " + openFolder + " · Назад — главный экран" : showHidden ? "OK — показать приложение" :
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
        controlAction(body, dialog, "Настройки H1R0", () -> tvSettings(1, -1));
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
                    openFolder = null;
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
        tile.setContentDescription(entry.folder ? "Папка " + entry.label + ", приложений: " + entry.count :
            entry.label + (entry.starred ? ", избранное" : "") + (entry.tv ? "" : ", мобильное приложение"));
        tile.setImportantForAccessibility(View.IMPORTANT_FOR_ACCESSIBILITY_YES);
        tile.setOnClickListener(v -> { if (draftOrder == null) execute.run(); });
        tile.setOnLongClickListener(v -> { if (draftOrder == null) { if (entry.folder) editFolder(entry.label); else edit(entry.info); } return true; });
        Bitmap banner = artwork && !entry.folder && entry.tv ? tileArtwork(entry, true) : null;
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
            Bitmap icon = artwork && !entry.folder ? tileArtwork(entry, false) : null;
            ImageView image = null;
            if (icon != null) {
                image = new ImageView(this);
                image.setImageBitmap(icon);
                previewView = image;
                image.setScaleType(ImageView.ScaleType.FIT_CENTER);
                int edge = Math.min(50, height / 2);
                inner.addView(image, new LinearLayout.LayoutParams(dp(edge), dp(edge)));
            }
            if (entry.folder) {
                LinearLayout marks = new LinearLayout(this);
                marks.setGravity(Gravity.CENTER);
                for (int i = 0; i < Math.min(entry.count, 4); i++) {
                    View mark = new View(this);
                    GradientDrawable shape = new GradientDrawable();
                    shape.setCornerRadius(dp(5)); shape.setColor(light ? 0xff9a90b2 : 0xffa19ab7);
                    mark.setBackground(shape);
                    LinearLayout.LayoutParams p = new LinearLayout.LayoutParams(dp(18), dp(18));
                    p.setMargins(dp(3), dp(3), dp(3), dp(3)); marks.addView(mark, p);
                }
                inner.addView(marks);
            }
            TextView label = text((entry.starred && !entry.folder ? "★ " : "") + entry.label, icon == null ? 18 : 14);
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
            paintTile(tile, focused, !suppressArtwork && preferences.getBoolean("focusAnimation", artwork));
            if (focused && shelfTitle != null && shelfDetail != null) {
                selectedApp = entry.key;
                shelfTitle.setText(entry.label);
                if (shelfArtwork != null) {
                    Drawable art = selectedPreview == null ? null : selectedPreview.getDrawable();
                    boolean show = art instanceof android.graphics.drawable.BitmapDrawable && !suppressArtwork;
                    shelfArtwork.setImageBitmap(show ? ((android.graphics.drawable.BitmapDrawable) art).getBitmap() : null);
                    shelfArtwork.setVisibility(show ? View.VISIBLE : View.GONE);
                }
                shelfDetail.setText(entry.folder ? "Папка · приложений: " + entry.count + " · OK — открыть" :
                    (entry.starred ? "Избранное · " : "") +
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
        outline.setStroke(dp(focused ? 3 : 1), focused ? (draftOrder != null ? (light ? 0xff62518f : 0xffb98dff) : (light ? 0xff5d5478 : 0xffece8f5)) : (light ? 0x33716d80 : 0x33ffffff));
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
        final boolean folder;
        final int count;
        AppEntry(ResolveInfo info, String key, String label, boolean starred, long recent, boolean tv) {
            this.info = info; this.key = key; this.label = label; this.starred = starred; this.recent = recent; this.tv = tv;
            this.folder = false; this.count = 0;
        }
        AppEntry(String name, boolean starred, int count) {
            this.info = null; this.key = FolderPolicy.key(name); this.label = name; this.starred = starred;
            this.recent = 0; this.tv = false; this.folder = true; this.count = count;
        }
    }

    private String folderOf(String key) {
        return FolderPolicy.valid(preferences.getString("folder:" + key, ""));
    }

    private List<AppEntry> displayApps() {
        List<AppEntry> all = apps();
        if (showHidden) return all;
        if (openFolder != null) {
            List<AppEntry> members = new ArrayList<>();
            for (AppEntry entry : all) if (openFolder.equals(folderOf(entry.key))) members.add(entry);
            if (!members.isEmpty()) return members;
            openFolder = null; selectedApp = null; page = 0;
        }
        java.util.Map<String, Integer> counts = new java.util.LinkedHashMap<>();
        java.util.Set<String> favorites = new java.util.HashSet<>();
        for (AppEntry entry : all) {
            String name = folderOf(entry.key);
            if (name.isEmpty()) continue;
            counts.put(name, counts.getOrDefault(name, 0) + 1);
            if (entry.starred) favorites.add(name);
        }
        List<AppEntry> result = new ArrayList<>();
        java.util.Set<String> emitted = new java.util.HashSet<>();
        for (AppEntry entry : all) {
            String name = folderOf(entry.key);
            if (name.isEmpty()) result.add(entry);
            else if (emitted.add(name)) result.add(new AppEntry(name, favorites.contains(name), counts.get(name)));
        }
        return result;
    }

    private void enterFolder(String name) {
        openFolder = name; selectedApp = null; page = 0; render();
    }

    private void closeFolder() {
        if (openFolder == null) return;
        selectedApp = FolderPolicy.key(openFolder);
        openFolder = null; page = 0; render();
    }

    @Override public void onBackPressed() {
        if (draftOrder != null) finishMove(false);
        else if (openFolder != null) closeFolder();
        else if (showHidden) {
            showHidden = false; selectedApp = null; page = 0; render();
        } else super.onBackPressed();
    }

    private java.util.Set<String> folderNames() {
        java.util.Set<String> names = new java.util.TreeSet<>();
        for (java.util.Map.Entry<String, ?> item : preferences.getAll().entrySet()) {
            if (item.getKey().startsWith("folder:") && item.getValue() instanceof String) {
                String name = FolderPolicy.valid((String) item.getValue());
                if (!name.isEmpty()) names.add(name);
            }
        }
        return names;
    }

    private void assignFolder(String key, String name) {
        preferences.edit().putString("folder:" + key, name).apply();
        if (openFolder == null || !openFolder.equals(name)) {
            openFolder = null;
            selectedApp = name.isEmpty() ? key : FolderPolicy.key(name);
        } else selectedApp = key;
        page = 0; render();
    }

    private void chooseFolder(String key) {
        List<String> names = new ArrayList<>(folderNames());
        if (names.size() < FolderPolicy.MAX_FOLDERS) names.add("Создать папку…");
        if (names.isEmpty()) { createFolder(key); return; }
        new AlertDialog.Builder(this, light ? android.R.style.Theme_Material_Light_Dialog_Alert : android.R.style.Theme_Material_Dialog_Alert)
            .setTitle("Переместить в папку").setItems(names.toArray(new String[0]), (dialog, index) -> {
                if (names.get(index).equals("Создать папку…")) createFolder(key);
                else assignFolder(key, names.get(index));
            }).show();
    }

    private void createFolder(String key) {
        android.widget.EditText field = new android.widget.EditText(this);
        field.setSingleLine(true); field.setHint("Название папки");
        field.setFilters(new android.text.InputFilter[] { new android.text.InputFilter.LengthFilter(32) });
        AlertDialog dialog = new AlertDialog.Builder(this, light ? android.R.style.Theme_Material_Light_Dialog_Alert : android.R.style.Theme_Material_Dialog_Alert)
            .setTitle("Новая папка").setView(field).setNegativeButton("Отмена", null)
            .setPositiveButton("Создать", null).create();
        dialog.show();
        dialog.getButton(AlertDialog.BUTTON_POSITIVE).setOnClickListener(v -> {
            String name = FolderPolicy.valid(field.getText().toString());
            if (name.isEmpty() || (folderNames().size() >= FolderPolicy.MAX_FOLDERS && !folderNames().contains(name))) {
                field.setError("Введите допустимое название; максимум 24 папки."); return;
            }
            dialog.dismiss(); assignFolder(key, name);
        });
    }

    private void editFolder(String name) {
        new AlertDialog.Builder(this, light ? android.R.style.Theme_Material_Light_Dialog_Alert : android.R.style.Theme_Material_Dialog_Alert)
            .setTitle(name).setMessage("Расформировать папку? Приложения останутся установлены и появятся на главном экране.")
            .setNegativeButton("Отмена", null).setPositiveButton("Расформировать", (dialog, index) -> {
                SharedPreferences.Editor change = preferences.edit();
                for (java.util.Map.Entry<String, ?> item : preferences.getAll().entrySet())
                    if (item.getKey().startsWith("folder:") && name.equals(item.getValue())) change.remove(item.getKey());
                change.apply(); openFolder = null; selectedApp = null; page = 0; render();
            }).show();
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
        if ((draftOrder != null || preferences.getBoolean("manualOrder", false)) && !showHidden) {
            java.util.Map<String, Integer> ranks = AppOrder.ranks(draftOrder != null ? AppOrder.encode(draftOrder) : preferences.getString("appOrder", ""));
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
            : new String[] {starred ? "Убрать из избранного" : "В избранное", "Скрыть", "Переместить стрелками", "В папку…", "Убрать из папки"};
        new AlertDialog.Builder(this, light ? android.R.style.Theme_Material_Light_Dialog_Alert : android.R.style.Theme_Material_Dialog_Alert)
            .setTitle(app.loadLabel(getPackageManager())).setItems(items, (dialog, index) -> {
                if (index == 0) preferences.edit().putBoolean("star:" + key, !starred).apply();
                else if (index == 1) preferences.edit().putBoolean("hide:" + key, !showHidden).apply();
                else if (index == 2) { beginMove(key); return; }
                else if (index == 3) { chooseFolder(key); return; }
                else if (index == 4) { assignFolder(key, ""); return; }
                render();
            }).show();
    }

    private void beginMove(String key) {
        List<AppEntry> current = apps();
        draftOrder = new ArrayList<>();
        draftGroups = new ArrayList<>();
        for (AppEntry entry : current) {
            draftOrder.add(entry.key);
            draftGroups.add((entry.starred ? "favorite:" : "other:") + folderOf(entry.key));
        }
        if (!draftOrder.contains(key)) { clearMove(); return; }
        movingKey = key;
        selectedApp = key;
        render();
    }

    private void clearMove() {
        draftOrder = null; draftGroups = null; movingKey = null;
    }

    private void finishMove(boolean save) {
        String key = movingKey;
        if (save && draftOrder != null)
            preferences.edit().putString("appOrder", AppOrder.encode(draftOrder)).putBoolean("manualOrder", true).apply();
        clearMove();
        selectedApp = key;
        render();
    }

    @Override public boolean dispatchKeyEvent(android.view.KeyEvent event) {
        if (draftOrder == null) return super.dispatchKeyEvent(event);
        int delta = 0;
        switch (event.getKeyCode()) {
            case android.view.KeyEvent.KEYCODE_DPAD_LEFT: delta = -1; break;
            case android.view.KeyEvent.KEYCODE_DPAD_RIGHT: delta = 1; break;
            case android.view.KeyEvent.KEYCODE_DPAD_UP: delta = -visibleColumns; break;
            case android.view.KeyEvent.KEYCODE_DPAD_DOWN: delta = visibleColumns; break;
            case android.view.KeyEvent.KEYCODE_DPAD_CENTER:
            case android.view.KeyEvent.KEYCODE_ENTER:
                if (event.getAction() == android.view.KeyEvent.ACTION_UP) finishMove(true);
                return true;
            case android.view.KeyEvent.KEYCODE_BACK:
                if (event.getAction() == android.view.KeyEvent.ACTION_UP) finishMove(false);
                return true;
            default: return super.dispatchKeyEvent(event);
        }
        if (event.getAction() == android.view.KeyEvent.ACTION_DOWN &&
                AppOrder.moveWithin(draftOrder, draftGroups, movingKey, delta)) {
            selectedApp = movingKey;
            render();
        }
        return true;
    }

    private void sort() {
        new AlertDialog.Builder(this, light ? android.R.style.Theme_Material_Light_Dialog_Alert : android.R.style.Theme_Material_Dialog_Alert).setTitle("Сортировка").setItems(
            new String[] { "По названию", "Последние запуски", "Мой порядок" }, (dialog, index) -> {
                preferences.edit().putBoolean("manualOrder", index == 2).putBoolean("recents", index == 1).apply();
                render();
            }).show();
    }

    private void appearance() { tvSettings(0, -1); }

    // Only the active settings category is inflated. A normal Android Dialog
    // provides modal focus and BACK handling without a new process or WebView.
    private void tvSettings(int initialCategory, int initialRow) {
        new TvSettings(initialCategory, initialRow).show();
    }

    private final class TvSettings {
        final Dialog dialog = new Dialog(HomeActivity.this);
        final LinearLayout categories = new LinearLayout(HomeActivity.this);
        final LinearLayout details = new LinearLayout(HomeActivity.this);
        final ScrollView detailScroll = new ScrollView(HomeActivity.this);
        final List<Button> categoryButtons = new ArrayList<>();
        final List<Button> detailButtons = new ArrayList<>();
        final String[] titles = {"Оформление", "Главный экран", "Экономия памяти", "Приложения", "Система"};
        int category;
        final int initialRow;

        TvSettings(int category, int initialRow) {
            this.category = Math.max(0, Math.min(titles.length - 1, category));
            this.initialRow = initialRow;
        }

        void show() {
            dialog.requestWindowFeature(Window.FEATURE_NO_TITLE);
            LinearLayout root = new LinearLayout(HomeActivity.this);
            root.setOrientation(LinearLayout.VERTICAL);
            root.setPadding(dp(36), dp(24), dp(36), dp(20));
            root.setBackground(new GradientDrawable(GradientDrawable.Orientation.TL_BR,
                light ? new int[] {0xfff0edf5, 0xffd9dce6, 0xffc7c9d6} :
                    new int[] {0xff272438, 0xff191b25, 0xff101016}));
            TextView brand = text("H1R0", 18);
            root.addView(brand);
            TextView title = text("Настройки", 32);
            title.setTypeface(Typeface.create("sans-serif-medium", Typeface.NORMAL));
            root.addView(title);
            LinearLayout columns = new LinearLayout(HomeActivity.this);
            root.addView(columns, new LinearLayout.LayoutParams(-1, 0, 1));
            ScrollView categoryScroll = new ScrollView(HomeActivity.this);
            categoryScroll.setFillViewport(true);
            categoryScroll.setVerticalScrollBarEnabled(false);
            categories.setOrientation(LinearLayout.VERTICAL);
            categories.setPadding(dp(10), dp(10), dp(10), dp(10));
            categories.setBackground(settingsSurface());
            categoryScroll.addView(categories);
            LinearLayout.LayoutParams left = new LinearLayout.LayoutParams(0, -1, 32);
            left.topMargin = dp(12);
            left.rightMargin = dp(12);
            columns.addView(categoryScroll, left);
            detailScroll.setFillViewport(true);
            details.setOrientation(LinearLayout.VERTICAL);
            details.setPadding(dp(14), dp(12), dp(14), dp(12));
            details.setBackground(settingsSurface());
            detailScroll.addView(details);
            LinearLayout.LayoutParams right = new LinearLayout.LayoutParams(0, -1, 68);
            right.topMargin = dp(12);
            columns.addView(detailScroll, right);
            for (int i = 0; i < titles.length; i++) {
                final int index = i;
                Button b = settingsButton(titles[i], () -> select(index));
                categories.addView(b, settingsRow());
                categoryButtons.add(b);
            }
            TextView hint = text("← → — разделы и параметры    ·    OK — выбрать    ·    Назад — главный экран", 14);
            hint.setTextColor(light ? 0xff555362 : 0xffc7c5d0);
            hint.setPadding(0, dp(12), 0, 0);
            root.addView(hint);
            dialog.setContentView(root);
            select(category);
            dialog.show();
            Window window = dialog.getWindow();
            if (window != null) {
                window.setBackgroundDrawable(new ColorDrawable(Color.TRANSPARENT));
                window.setLayout(-1, -1);
            }
            if (initialRow >= 0 && initialRow < detailButtons.size())
                detailButtons.get(initialRow).requestFocus();
            else categoryButtons.get(category).requestFocus();
        }

        void select(int value) {
            category = value;
            details.removeAllViews();
            detailButtons.clear();
            TextView heading = text(titles[value], 24);
            heading.setTypeface(Typeface.create("sans-serif-medium", Typeface.NORMAL));
            heading.setPadding(dp(8), 0, 0, dp(8));
            details.addView(heading);
            boolean artwork = artworkEnabled();
            File wallpaper = new File(getFilesDir(), "wallpaper.jpg");
            boolean background = preferences.getBoolean("wallpaperEnabled", false) && !suppressWallpaper && wallpaper.isFile();
            switch (value) {
                case 0:
                    change("Тема   ·   " + (light ? "Светлая" : "Тёмная"),
                        () -> preferences.edit().putBoolean("light", !light).apply());
                    change("Цвет тёмного фона   ·   " + (preferences.getBoolean("blue", false) ? "Синий" : "Фиолетовый"),
                        () -> preferences.edit().putBoolean("blue", !preferences.getBoolean("blue", false)).putBoolean("light", false).apply());
                    leave("Выбрать обои", HomeActivity.this::chooseWallpaper);
                    change("Обои   ·   " + (background ? "Включены" : "Выключены"), () -> {
                        if (suppressWallpaper || !wallpaper.isFile()) message("Сначала выберите обои. При нехватке памяти они отключаются.");
                        else preferences.edit().putBoolean("wallpaperEnabled", !background).apply();
                    });
                    change("Удалить сохранённые обои", () -> {
                        if (wallpaper.isFile() && !wallpaper.delete()) message("Не удалось удалить обои.");
                        preferences.edit().putBoolean("wallpaperEnabled", false).apply();
                    });
                    break;
                case 1:
                    change("Сортировка   ·   " + (preferences.getBoolean("manualOrder", false) ? "Мой порядок" :
                        preferences.getBoolean("recents", false) ? "Последние запуски" : "По названию"), () -> {
                        boolean manual = preferences.getBoolean("manualOrder", false);
                        boolean recent = preferences.getBoolean("recents", false);
                        preferences.edit().putBoolean("manualOrder", !manual && recent)
                            .putBoolean("recents", !manual && !recent).apply();
                    });
                    change("Скрытые приложения   ·   " + (showHidden ? "Показаны" : "Скрыты"), () -> {
                        showHidden = !showHidden; openFolder = null; selectedApp = null; page = 0;
                    });
                    change("Анимация фокуса   ·   " + (preferences.getBoolean("focusAnimation", artwork) ? "Включена" : "Выключена"),
                        () -> preferences.edit().putBoolean("focusAnimation", !preferences.getBoolean("focusAnimation", artwork)).apply());
                    note("Удерживайте OK на плитке, чтобы изменить избранное, скрыть или переместить приложение.");
                    break;
                case 2:
                    change("Экономный режим   ·   " + (!artwork && !background ? "Активен" : "Выключен"), () ->
                        preferences.edit().putBoolean("artworkEnabled", false).putBoolean("wallpaperEnabled", false)
                            .putBoolean("focusAnimation", false).apply());
                    change("Иконки и баннеры   ·   " + (artwork ? "Включены" : "Выключены"), () -> {
                        ActivityManager manager = (ActivityManager) getSystemService(ACTIVITY_SERVICE);
                        if (!artwork && (suppressArtwork || manager == null || manager.isLowRamDevice() || manager.getMemoryClass() < 128))
                            message("Иконки недоступны: недостаточный бюджет памяти.");
                        else preferences.edit().putBoolean("artworkEnabled", !artwork).apply();
                    });
                    note("При нехватке памяти изображения отключаются. Это не изменяет настройки Android или установленные приложения.");
                    break;
                case 3:
                    leave("Приложения и загрузки", () -> launch(new Intent(HomeActivity.this, DownloadsActivity.class)));
                    leave("Настройки приложений Android", () -> launch(new Intent(Settings.ACTION_APPLICATION_SETTINGS)));
                    note("Google Play и установка локальных APK доступны через раздел загрузок.");
                    break;
                default:
                    leave("Сеть Wi-Fi", () -> launch(new Intent(Settings.ACTION_WIFI_SETTINGS)));
                    leave("Системные настройки Android", () -> launch(new Intent(Settings.ACTION_SETTINGS)));
                    note("Системные разрешения, подключение и обновления остаются под управлением Android.");
            }
            leave("Вернуться на главный экран", () -> {});
            for (int i = 0; i < categoryButtons.size(); i++) {
                Button b = categoryButtons.get(i);
                b.setSelected(i == category);
                paint(b, b.hasFocus());
                b.setNextFocusUpId(categoryButtons.get(Math.max(0, i - 1)).getId());
                b.setNextFocusDownId(categoryButtons.get(Math.min(categoryButtons.size() - 1, i + 1)).getId());
                b.setNextFocusRightId(detailButtons.get(0).getId());
            }
            for (int i = 0; i < detailButtons.size(); i++) {
                Button b = detailButtons.get(i);
                b.setNextFocusLeftId(categoryButtons.get(category).getId());
                b.setNextFocusUpId(detailButtons.get(Math.max(0, i - 1)).getId());
                b.setNextFocusDownId(detailButtons.get(Math.min(detailButtons.size() - 1, i + 1)).getId());
            }
            detailScroll.scrollTo(0, 0);
        }

        void note(String value) {
            TextView t = text(value, 15);
            t.setPadding(dp(8), dp(10), dp(8), dp(6));
            details.addView(t);
        }

        void change(String label, Runnable execute) {
            int row = detailButtons.size();
            add(label, () -> {
                dialog.dismiss();
                execute.run();
                render();
                tvSettings(category, row);
            });
        }

        void leave(String label, Runnable execute) {
            add(label, () -> { dialog.dismiss(); execute.run(); });
        }

        void add(String label, Runnable execute) {
            Button b = settingsButton(label, execute);
            detailButtons.add(b);
            details.addView(b, settingsRow());
        }
    }

    private GradientDrawable settingsSurface() {
        GradientDrawable surface = new GradientDrawable();
        surface.setCornerRadius(dp(22));
        surface.setColor(light ? 0x68ffffff : 0x20ffffff);
        surface.setStroke(dp(1), light ? 0x33716d80 : 0x30ffffff);
        return surface;
    }

    private Button settingsButton(String label, Runnable execute) {
        Button b = action(label, execute);
        b.setGravity(Gravity.CENTER_VERTICAL | Gravity.LEFT);
        b.setTextSize(17);
        b.setMinHeight(dp(48));
        b.setPadding(dp(14), dp(8), dp(14), dp(8));
        return b;
    }

    private LinearLayout.LayoutParams settingsRow() {
        LinearLayout.LayoutParams p = new LinearLayout.LayoutParams(-1, -2);
        p.bottomMargin = dp(8);
        return p;
    }

    private void chooseWallpaper() {
        try {
            startActivityForResult(new Intent(Intent.ACTION_OPEN_DOCUMENT)
                .addCategory(Intent.CATEGORY_OPENABLE).setType("image/*"), WALLPAPER);
        } catch (android.content.ActivityNotFoundException | SecurityException ex) {
            message("Выбор файлов недоступен на этом ТВ.");
        }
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
        surface.setColor(light ? (focused ? 0xffc9c4da : button.isSelected() ? 0xffe1dceb : 0x68ffffff) :
            (focused ? 0xff555162 : button.isSelected() ? 0xff40384e : 0x28ffffff));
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
