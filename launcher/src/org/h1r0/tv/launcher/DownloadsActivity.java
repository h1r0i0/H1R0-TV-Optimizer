package org.h1r0.tv.launcher;

import android.app.Activity;
import android.app.AlertDialog;
import android.app.DownloadManager;
import android.content.Intent;
import android.database.Cursor;
import android.graphics.Color;
import android.graphics.Typeface;
import android.graphics.drawable.GradientDrawable;
import android.net.Uri;
import android.os.Build;
import android.os.Bundle;
import android.os.Environment;
import android.provider.OpenableColumns;
import android.provider.Settings;
import android.text.InputType;
import android.view.View;
import android.widget.Button;
import android.widget.EditText;
import android.widget.LinearLayout;
import android.widget.ScrollView;
import android.widget.TextView;
import android.widget.Toast;
import android.widget.ProgressBar;
import android.content.res.ColorStateList;

import java.io.File;
import java.net.URI;
import java.util.UUID;

/** User-initiated downloads. Android owns the transfer and package installation. */
public final class DownloadsActivity extends Activity {
    private static final int PICK_APK = 8;
    private static final int READ_APK_STORAGE = 9;
    private static final int ACCENT = 0xffb98dff;
    private DownloadManager manager;
    private LinearLayout history;
    private EditText link;
    private EditText filename;
    private TextView status;
    private boolean light;

    @Override public void onCreate(Bundle state) {
        super.onCreate(state);
        light = getSharedPreferences("launcher", MODE_PRIVATE).getBoolean("light", false);
        manager = (DownloadManager) getSystemService(DOWNLOAD_SERVICE);
        LinearLayout body = new LinearLayout(this);
        body.setOrientation(LinearLayout.VERTICAL);
        body.setPadding(dp(40), dp(24), dp(40), dp(24));
        body.setBackground(light ? new GradientDrawable(GradientDrawable.Orientation.TL_BR,
            new int[]{0xfff0edf5, 0xffd9dce6, 0xffc7c9d6}) : H1Glass.stage());
        body.addView(text("Загрузки", 30, true));
        LinearLayout columns = new LinearLayout(this);
        boolean wide = getResources().getConfiguration().screenWidthDp >= 720;
        if (!wide) columns.setOrientation(LinearLayout.VERTICAL);
        body.addView(columns, new LinearLayout.LayoutParams(-1, 0, 1));
        LinearLayout form = pane(columns, wide, false);
        LinearLayout activity = wide ? pane(columns, true, true) : form;
        form.addView(text("Новая загрузка", 21, true));
        LinearLayout actions = new LinearLayout(this);
        actions.addView(button("Google Play", this::store), weighted());
        actions.addView(button("Выбрать APK", this::pickApk), weighted());
        form.addView(actions);
        link = input("HTTPS-ссылка на сайт или файл", InputType.TYPE_CLASS_TEXT | InputType.TYPE_TEXT_VARIATION_URI);
        filename = input("Имя файла (необязательно), например app.apk", InputType.TYPE_CLASS_TEXT | InputType.TYPE_TEXT_FLAG_NO_SUGGESTIONS);
        form.addView(link);
        form.addView(filename);
        LinearLayout links = new LinearLayout(this);
        links.addView(button("Открыть сайт", this::browse), weighted());
        links.addView(button("Скачать файл", this::enqueue), weighted());
        form.addView(links);
        form.addView(text("Для ссылки без расширения укажите имя файла. Установка поддерживает обычные APK.", 14, false));
        form.addView(button("Файловый менеджер", () -> startActivity(new Intent(this, FilesActivity.class))));
        activity.addView(text("История загрузок", 21, true));
        activity.addView(button("Обновить список", this::refresh));
        status = text("", 15, false);
        activity.addView(status);
        history = new LinearLayout(this);
        history.setOrientation(LinearLayout.VERTICAL);
        activity.addView(history);
        setContentView(body);
        actions.getChildAt(0).requestFocus();
    }

    private LinearLayout pane(LinearLayout columns, boolean wide, boolean second) {
        ScrollView scroll = new ScrollView(this);
        scroll.setFillViewport(true);
        scroll.setVerticalScrollBarEnabled(false);
        LinearLayout content = new LinearLayout(this);
        content.setOrientation(LinearLayout.VERTICAL);
        content.setPadding(dp(16), dp(10), dp(16), dp(14));
        if (!light) content.setBackground(H1Glass.surface(0x9628203a, 0x457f71a7, dp(20), dp(1), false));
        scroll.addView(content, new ScrollView.LayoutParams(-1, -2));
        LinearLayout.LayoutParams placement = wide
            ? new LinearLayout.LayoutParams(0, -1, 1)
            : new LinearLayout.LayoutParams(-1, -1);
        if (second) placement.setMarginStart(dp(14));
        columns.addView(scroll, placement);
        return content;
    }

    @Override protected void onResume() {
        super.onResume();
        if (history != null) refresh();
    }

    private void store() {
        Intent intent = getPackageManager().getLeanbackLaunchIntentForPackage("com.android.vending");
        if (intent == null) intent = getPackageManager().getLaunchIntentForPackage("com.android.vending");
        if (intent == null) {
            notice("Google Play недоступен на этом устройстве. Используйте проверенный APK.");
            return;
        }
        open(intent);
    }

    private URI address() { return DownloadPolicy.https(link.getText().toString()); }

    private void browse() {
        try {
            open(new Intent(Intent.ACTION_VIEW, Uri.parse(address().toASCIIString()))
                .addCategory(Intent.CATEGORY_BROWSABLE));
        } catch (IllegalArgumentException ex) { notice("Введите корректную HTTPS-ссылку."); }
    }

    private void enqueue() {
        if (manager == null) { notice("Системный менеджер загрузок недоступен."); return; }
        try {
            URI url = address();
            String name = DownloadPolicy.filename(filename.getText().toString(), url);
            new AlertDialog.Builder(this, light ? android.R.style.Theme_Material_Light_Dialog_Alert : android.R.style.Theme_Material_Dialog_Alert).setTitle("Скачать файл?")
                .setMessage(name + "\nИсточник: " + url.getHost() +
                    "\nФайл может быть большим. Проверяйте источник и свободное место. Установка автоматически не начнётся.")
                .setNegativeButton("Отмена", null)
                .setPositiveButton("Скачать", (d, w) -> startDownload(url, name)).show();
        } catch (IllegalArgumentException ex) { notice("Нужна корректная HTTPS-ссылка и безопасное имя файла."); }
    }

    private void startDownload(URI url, String name) {
        try (Cursor cursor = manager.query(new DownloadManager.Query())) {
            if (cursor == null || cursor.getCount() >= DownloadPolicy.MAX_DOWNLOADS) {
                notice("Удалите ненужные загрузки (лимит списка: 20)."); return;
            }
            File storage = getExternalFilesDir(Environment.DIRECTORY_DOWNLOADS);
            if (storage == null || storage.getUsableSpace() < 128L * 1024 * 1024) {
                notice("Недостаточно свободного места для новой загрузки."); return;
            }
            String target = "H1R0-" + UUID.randomUUID().toString() + "-" + name;
            DownloadManager.Request request = new DownloadManager.Request(Uri.parse(url.toASCIIString()))
                .setTitle(name).setDescription("H1R0 · загрузка по выбору пользователя")
                .setAllowedOverRoaming(false)
                .setNotificationVisibility(DownloadManager.Request.VISIBILITY_VISIBLE_NOTIFY_COMPLETED);
            if (DownloadPolicy.isApk(name, null)) request.setMimeType(DownloadPolicy.APK);
            if (Build.VERSION.SDK_INT >= 29)
                request.setDestinationInExternalPublicDir(Environment.DIRECTORY_DOWNLOADS, target);
            else
                request.setDestinationInExternalFilesDir(this, Environment.DIRECTORY_DOWNLOADS, target);
            manager.enqueue(request);
            link.setText(""); filename.setText("");
            refresh();
            notice("Загрузка запущена. Можно вернуться на главный экран.");
        } catch (RuntimeException ex) { notice("Android не смог начать загрузку. Проверьте сеть и накопитель."); }
    }

    private void refresh() {
        history.removeAllViews();
        if (manager == null) { status.setText("Системный менеджер загрузок недоступен."); return; }
        try (Cursor cursor = manager.query(new DownloadManager.Query())) {
            if (cursor == null) { status.setText("Не удалось прочитать загрузки."); return; }
            status.setText(cursor.getCount() == 0 ? "Загрузок пока нет." :
                "Файлов: " + cursor.getCount() + " · Обновляйте список для проверки прогресса.");
            int shown = 0;
            while (shown++ < DownloadPolicy.MAX_DOWNLOADS && cursor.moveToNext()) {
                final long id = cursor.getLong(cursor.getColumnIndexOrThrow(DownloadManager.COLUMN_ID));
                final String name = cursor.getString(cursor.getColumnIndexOrThrow(DownloadManager.COLUMN_TITLE));
                final int state = cursor.getInt(cursor.getColumnIndexOrThrow(DownloadManager.COLUMN_STATUS));
                final long done = cursor.getLong(cursor.getColumnIndexOrThrow(DownloadManager.COLUMN_BYTES_DOWNLOADED_SO_FAR));
                final long total = cursor.getLong(cursor.getColumnIndexOrThrow(DownloadManager.COLUMN_TOTAL_SIZE_BYTES));
                LinearLayout card = new LinearLayout(this);
                card.setOrientation(LinearLayout.VERTICAL);
                card.setPadding(dp(16), dp(10), dp(16), dp(10));
                GradientDrawable background = new GradientDrawable();
                background.setColor(light ? 0x68ffffff : 0x1affffff);
                background.setCornerRadius(dp(18));
                background.setStroke(dp(1), light ? 0x33716d80 : 0x22ffffff);
                card.setBackground(background);
                card.addView(text(name == null ? "Файл" : name, 19, true));
                String detail;
                switch (state) {
                    case DownloadManager.STATUS_SUCCESSFUL: detail = "Готово"; break;
                    case DownloadManager.STATUS_FAILED: detail = "Не удалось скачать"; break;
                    case DownloadManager.STATUS_RUNNING: detail = "Скачивается"; break;
                    case DownloadManager.STATUS_PAUSED: detail = "Приостановлено"; break;
                    default: detail = "Ожидает загрузки";
                }
                int percent = DownloadPolicy.progressPercent(done, total);
                card.addView(text(detail + " · " + Math.max(0, done / 1048576) + " МиБ" +
                    (total > 0 ? " / " + total / 1048576 + " МиБ" : "") +
                    (percent >= 0 ? " · " + percent + "%" : ""), 15, false));
                if (percent >= 0 && state != DownloadManager.STATUS_FAILED) {
                    ProgressBar progress = new ProgressBar(this, null, android.R.attr.progressBarStyleHorizontal);
                    progress.setIndeterminate(false);
                    progress.setMax(100);
                    progress.setProgress(percent);
                    progress.setProgressTintList(ColorStateList.valueOf(light ? 0xff62518f : ACCENT));
                    progress.setProgressBackgroundTintList(ColorStateList.valueOf(light ? 0xffd4cfdf : 0xff4b4659));
                    progress.setImportantForAccessibility(View.IMPORTANT_FOR_ACCESSIBILITY_NO);
                    card.addView(progress, new LinearLayout.LayoutParams(-1, dp(8)));
                }
                LinearLayout row = new LinearLayout(this);
                if (state == DownloadManager.STATUS_SUCCESSFUL) {
                    final String mime = manager.getMimeTypeForDownloadedFile(id);
                    final boolean apk = DownloadPolicy.isApk(name, mime);
                    row.addView(button(apk ? "Установить APK" : "Открыть файл", () -> openDownloaded(id, apk)), weighted());
                }
                row.addView(button(state == DownloadManager.STATUS_RUNNING || state == DownloadManager.STATUS_PENDING ||
                    state == DownloadManager.STATUS_PAUSED ? "Отменить" : "Удалить", () -> remove(id)), weighted());
                card.addView(row);
                LinearLayout.LayoutParams cardParams = new LinearLayout.LayoutParams(-1, -2);
                cardParams.bottomMargin = dp(12);
                history.addView(card, cardParams);
            }
        } catch (RuntimeException ex) { status.setText("Не удалось прочитать системный список загрузок."); }
    }

    private void remove(long id) {
        new AlertDialog.Builder(this, light ? android.R.style.Theme_Material_Light_Dialog_Alert : android.R.style.Theme_Material_Dialog_Alert).setTitle("Удалить загрузку и файл?")
            .setNegativeButton("Нет", null).setPositiveButton("Удалить", (d, w) -> {
                try { manager.remove(id); refresh(); }
                catch (RuntimeException ex) { notice("Не удалось удалить загрузку."); }
            }).show();
    }

    private void openDownloaded(long id, boolean apk) {
        try {
            Uri uri = manager.getUriForDownloadedFile(id);
            if (uri == null || !"content".equals(uri.getScheme())) {
                notice("Файл ещё не готов или удалён."); return;
            }
            String mime = manager.getMimeTypeForDownloadedFile(id);
            if (apk || DownloadPolicy.isApk(null, mime)) install(uri);
            else open(Intent.createChooser(new Intent(Intent.ACTION_VIEW)
                .setDataAndType(uri, mime == null ? "application/octet-stream" : mime)
                .addFlags(Intent.FLAG_GRANT_READ_URI_PERMISSION), "Открыть файл"));
        } catch (RuntimeException ex) { notice("Файл недоступен."); }
    }

    private boolean installationAllowed() {
        if (getPackageManager().canRequestPackageInstalls()) return true;
        new AlertDialog.Builder(this, light ? android.R.style.Theme_Material_Light_Dialog_Alert : android.R.style.Theme_Material_Dialog_Alert).setTitle("Разрешение Android")
            .setMessage("Для установки APK Android требует разрешить установку из H1R0. Это необязательно для Google Play. После разрешения выберите APK повторно.")
            .setNegativeButton("Отмена", null)
            .setPositiveButton("Открыть настройки", (d, w) -> open(new Intent(
                Settings.ACTION_MANAGE_UNKNOWN_APP_SOURCES, Uri.parse("package:" + getPackageName())))).show();
        return false;
    }

    private void pickApk() {
        if (!installationAllowed()) return;
        Intent picker = new Intent(Intent.ACTION_OPEN_DOCUMENT)
            .addCategory(Intent.CATEGORY_OPENABLE).setType("*/*")
            .addFlags(Intent.FLAG_GRANT_READ_URI_PERMISSION);
        if (Build.VERSION.SDK_INT <= 28) {
            // On TV firmware without DocumentsUI, the local list is available without a third-party picker.
            if (checkSelfPermission(android.Manifest.permission.READ_EXTERNAL_STORAGE)
                    != android.content.pm.PackageManager.PERMISSION_GRANTED) {
                new AlertDialog.Builder(this).setTitle("Выбор APK")
                    .setMessage("Для общей папки Download нужно разрешение чтения. Без него доступны загрузки H1R0.")
                    .setNegativeButton("Только H1R0", (d,w) -> showApkRoots())
                    .setPositiveButton("Разрешить чтение", (d,w) -> requestPermissions(
                        new String[]{android.Manifest.permission.READ_EXTERNAL_STORAGE}, READ_APK_STORAGE))
                    .show();
            } else showApkRoots();
            return;
        }
        try { startActivityForResult(picker, PICK_APK); }
        catch (android.content.ActivityNotFoundException | SecurityException ex) { showApkRoots(); }
    }

    @Override public void onRequestPermissionsResult(int code, String[] permissions, int[] results) {
        super.onRequestPermissionsResult(code, permissions, results);
        if (code == READ_APK_STORAGE && !isFinishing()) showApkRoots();
    }

    private static java.util.LinkedHashMap<String,File> apkRoots(android.content.Context ctx) {
        java.util.LinkedHashMap<String,File> roots = new java.util.LinkedHashMap<>();
        File[] app = ctx.getExternalFilesDirs(Environment.DIRECTORY_DOWNLOADS);
        if (app != null) for (int i = 0; i < app.length; i++) {
            if (app[i] != null) roots.put("app-" + i, app[i]);
        }
        if (Build.VERSION.SDK_INT <= 28 && ctx.checkSelfPermission(android.Manifest.permission.READ_EXTERNAL_STORAGE)
                == android.content.pm.PackageManager.PERMISSION_GRANTED) {
            roots.put("public", Environment.getExternalStoragePublicDirectory(Environment.DIRECTORY_DOWNLOADS));
        }
        return roots;
    }

    private void showApkRoots() {
        java.util.LinkedHashMap<String,File> roots = apkRoots(this);
        java.util.ArrayList<String> keys = new java.util.ArrayList<>();
        java.util.ArrayList<String> labels = new java.util.ArrayList<>();
        for (String key : roots.keySet()) {
            keys.add(key);
            labels.add("public".equals(key) ? "Общая папка Download" :
                "app-0".equals(key) ? "Загрузки H1R0" : "Загрузки H1R0 на внешнем накопителе " + key.substring(4));
        }
        if (keys.isEmpty()) { notice("Доступных папок нет."); return; }
        new AlertDialog.Builder(this).setTitle("Установить локальный APK")
            .setItems(labels.toArray(new String[0]), (d,w) -> showApkFolder(keys.get(w), ""))
            .setNegativeButton("Отмена", null).show();
    }

    private void showApkFolder(String key, String relative) {
        File root = apkRoots(this).get(key);
        if (root == null) { notice("Накопитель недоступен."); return; }
        try {
            File dir = DownloadPolicy.within(root, relative);
            File[] files = dir.listFiles();
            if (files == null) { notice("Папка недоступна или накопитель отключён."); return; }
            java.util.Arrays.sort(files, (a,b) -> {
                if (a.isDirectory() != b.isDirectory()) return a.isDirectory() ? -1 : 1;
                return a.getName().compareToIgnoreCase(b.getName());
            });
            java.util.ArrayList<File> items = new java.util.ArrayList<>();
            java.util.ArrayList<String> names = new java.util.ArrayList<>();
            int omitted = 0;
            for (File file : files) {
                String child = relative.isEmpty() ? file.getName() : relative + "/" + file.getName();
                try { DownloadPolicy.within(root, child); } catch (java.io.IOException | IllegalArgumentException e) { continue; }
                if (!file.canRead() || (!file.isDirectory() &&
                        !(file.isFile() && DownloadPolicy.isApk(file.getName(), null)))) continue;
                if (items.size() >= 200) { omitted++; continue; }
                items.add(file);
                names.add(file.isDirectory() ? "▸ " + file.getName() : file.getName() + "  ·  " + (file.length()/1048576) + " МиБ");
            }
            AlertDialog.Builder dialog = new AlertDialog.Builder(this)
                .setTitle(relative.isEmpty() ? "APK в папке Download" : relative)
                .setNegativeButton("Отмена", null)
                .setNeutralButton("Назад", (d,w) -> {
                    int slash = relative.lastIndexOf('/');
                    if (relative.isEmpty()) showApkRoots();
                    else showApkFolder(key, slash < 0 ? "" : relative.substring(0, slash));
                });
            if (items.isEmpty()) dialog.setMessage("Нет доступных APK или вложенных папок.");
            else dialog.setItems(names.toArray(new String[0]), (d,w) -> {
                File file = items.get(w);
                String child = relative.isEmpty() ? file.getName() : relative + "/" + file.getName();
                if (file.isDirectory()) showApkFolder(key, child);
                else confirmLocalApk(key, child, file.getName());
            });
            if (omitted > 0) dialog.setTitle("Первые 200 элементов · ещё " + omitted);
            dialog.show();
        } catch (java.io.IOException | RuntimeException e) { notice("Не удалось открыть папку."); }
    }

    private void confirmLocalApk(String key, String relative, String name) {
        new AlertDialog.Builder(this).setTitle("Установить " + name + "?")
            .setMessage("Продолжайте только для доверенного APK. Android проверит подпись и запросит подтверждение.")
            .setNegativeButton("Отмена", (d,w) -> {
                int slash = relative.lastIndexOf('/');
                showApkFolder(key, slash < 0 ? "" : relative.substring(0, slash));
            })
            .setPositiveButton("Продолжить", (d,w) -> {
                try {
                    Uri uri = new Uri.Builder().scheme("content")
                        .authority(getPackageName() + ".localapk").appendPath(key).appendPath(relative).build();
                    // Validate the same scope before launching the system installer.
                    LocalApkProvider.file(this, uri);
                    install(uri);
                } catch (java.io.IOException | RuntimeException ex) { notice("APK недоступен."); }
            }).show();
    }

    /** Only selected regular APK files in approved download folders can be read.
     * Not exported; Android grants the installer access to the individual URI. */
    public static final class LocalApkProvider extends android.content.ContentProvider {
        @Override public boolean onCreate() { return true; }
        static File file(android.content.Context context, Uri uri) throws java.io.IOException {
            java.util.List<String> parts = uri.getPathSegments();
            if (!"content".equals(uri.getScheme()) || !(context.getPackageName()+".localapk").equals(uri.getAuthority())
                    || parts.size() != 2 || uri.getQuery() != null || uri.getFragment() != null)
                throw new java.io.FileNotFoundException("Invalid APK URI");
            File root = apkRoots(context).get(parts.get(0));
            if (root == null) throw new java.io.FileNotFoundException("Storage unavailable");
            File f = DownloadPolicy.within(root, parts.get(1));
            if (!f.isFile() || !f.canRead() || !DownloadPolicy.isApk(f.getName(), null) || f.length() <= 0)
                throw new java.io.FileNotFoundException("Not a readable APK");
            return f;
        }
        @Override public String getType(Uri uri) {
            try { file(getContext(), uri); return DownloadPolicy.APK; }
            catch (java.io.IOException | IllegalArgumentException e) { return null; }
        }
        @Override public android.os.ParcelFileDescriptor openFile(Uri uri, String mode) throws java.io.FileNotFoundException {
            if (!"r".equals(mode)) throw new java.io.FileNotFoundException("Read only");
            try { return android.os.ParcelFileDescriptor.open(file(getContext(), uri), android.os.ParcelFileDescriptor.MODE_READ_ONLY); }
            catch (java.io.IOException | IllegalArgumentException ex) { throw new java.io.FileNotFoundException("APK unavailable"); }
        }
        @Override public Cursor query(Uri uri, String[] projection, String selection, String[] args, String order) {
            try {
                File f = file(getContext(), uri);
                String[] columns = projection == null ? new String[]{OpenableColumns.DISPLAY_NAME, OpenableColumns.SIZE} : projection;
                android.database.MatrixCursor cursor = new android.database.MatrixCursor(columns);
                Object[] values = new Object[columns.length];
                for (int i=0;i<columns.length;i++) {
                    if (OpenableColumns.DISPLAY_NAME.equals(columns[i])) values[i]=f.getName();
                    if (OpenableColumns.SIZE.equals(columns[i])) values[i]=f.length();
                }
                cursor.addRow(values); return cursor;
            } catch (java.io.IOException | IllegalArgumentException e) { return null; }
        }
        @Override public Uri insert(Uri uri, android.content.ContentValues values) { throw new UnsupportedOperationException(); }
        @Override public int update(Uri uri, android.content.ContentValues values, String s, String[] a) { throw new UnsupportedOperationException(); }
        @Override public int delete(Uri uri, String s, String[] a) { throw new UnsupportedOperationException(); }
    }

    @Override protected void onActivityResult(int requestCode, int resultCode, Intent data) {
        super.onActivityResult(requestCode, resultCode, data);
        if (requestCode != PICK_APK || resultCode != RESULT_OK || data == null || data.getData() == null) return;
        Uri uri = data.getData();
        if (!"content".equals(uri.getScheme())) { notice("Выберите локальный APK через системный выбор файлов."); return; }
        try (Cursor cursor = getContentResolver().query(uri, new String[]{OpenableColumns.DISPLAY_NAME}, null, null, null)) {
            String name = cursor != null && cursor.moveToFirst() ? cursor.getString(0) : null;
            if (!DownloadPolicy.isApk(name, getContentResolver().getType(uri))) {
                notice("Выберите обычный APK. APKS/XAPK пока не поддерживаются."); return;
            }
            install(uri);
        } catch (RuntimeException ex) { notice("Не удалось прочитать APK."); }
    }

    private void install(Uri uri) {
        if (!installationAllowed()) return;
        // Never install silently. Android handles signatures, compatibility, user confirmation and restrictions.
        open(new Intent(Intent.ACTION_INSTALL_PACKAGE, uri)
            .addFlags(Intent.FLAG_GRANT_READ_URI_PERMISSION));
    }

    private void open(Intent intent) {
        try { startActivity(intent); }
        catch (RuntimeException ex) { notice("Действие недоступно на этом ТВ. Проверьте установленные приложения."); }
    }

    private EditText input(String hint, int type) {
        EditText edit = new EditText(this);
        edit.setSingleLine(true); edit.setHint(hint); edit.setInputType(type);
        edit.setTextColor(light ? 0xff25232e : Color.WHITE); edit.setHintTextColor(light ? 0xff555362 : 0xffc4b8d3);
        edit.setBackground(surface(false)); edit.setPadding(dp(12), dp(10), dp(12), dp(10));
        edit.setOnFocusChangeListener((v, focused) -> edit.setBackground(surface(focused)));
        return edit;
    }
    private Button button(String label, Runnable action) {
        Button b = new Button(this);
        b.setId(View.generateViewId()); b.setText(label); b.setAllCaps(false);
        b.setFocusable(true); b.setTextColor(light ? 0xff25232e : Color.WHITE); b.setBackground(surface(false));
        b.setOnFocusChangeListener((v, focused) -> b.setBackground(surface(focused)));
        b.setOnClickListener(v -> action.run());
        return b;
    }
    private GradientDrawable surface(boolean focused) {
        if (!light) {
            return H1Glass.surface(focused ? 0xff514272 : 0xbb28203a,
                focused ? 0xffe6d9ff : 0x45b3a5db, dp(14),dp(focused ? 2 : 1),false);
        }
        GradientDrawable d = new GradientDrawable(); d.setCornerRadius(dp(12));
        d.setColor(focused ? 0xffc9c4da : 0x68ffffff);
        d.setStroke(dp(focused ? 3 : 1), focused ? 0xff635a7b : 0x33716d80);
        return d;
    }
    private TextView text(String value, int size, boolean bold) {
        TextView t = new TextView(this); t.setText(value); t.setTextSize(size);
        t.setTextColor(light ? 0xff25232e : 0xfff1ebff); t.setPadding(0, dp(5), 0, dp(5));
        if (bold) t.setTypeface(Typeface.DEFAULT, Typeface.BOLD);
        return t;
    }
    private LinearLayout.LayoutParams weighted() {
        LinearLayout.LayoutParams p = new LinearLayout.LayoutParams(0, -2, 1);
        p.setMargins(dp(4), dp(4), dp(4), dp(4)); return p;
    }
    private int dp(int value) { return Math.round(value * getResources().getDisplayMetrics().density); }
    private void notice(String value) { Toast.makeText(this, value, Toast.LENGTH_LONG).show(); }
}
