from pathlib import Path
import os, re, shutil
from xml.dom import minidom
import library_grid
root=Path("launcher/app/src/main")
j=root/"java/com/gathin/tvhome"
def replace(path,old,new):
    s=path.read_text(encoding="utf-8")
    if s.count(old)!=1: raise RuntimeError(f"{path}: anchor count {s.count(old)}: {old[:80]}")
    path.write_text(s.replace(old,new,1),encoding="utf-8")
shutil.copyfile(Path("h1r0-overlay/H1Appearance.java"),j/"H1Appearance.java")
shutil.copyfile(Path("h1r0-overlay/ShelfBackdrop.java"),j/"ShelfBackdrop.java")
p=j/"Config.java"
replace(p,'        animations = choices.getBoolean("animations", animations);','''        idleClockMinutes = Math.max(0, Math.min(1440, choices.getInt(H1Appearance.IDLE, idleClockMinutes)));
        cinematic = choices.getBoolean(H1Appearance.PREVIEW, cinematic);
        cinematicArt = Math.max(0, Math.min(100, choices.getInt(H1Appearance.ART, cinematicArt)));
        cinematicScrim = Math.max(0, Math.min(100, choices.getInt(H1Appearance.SCRIM, cinematicScrim)));
        uniformTiles = choices.getBoolean(H1Appearance.UNIFORM, uniformTiles);
        alwaysShowNames = choices.getBoolean(H1Appearance.NAMES, alwaysShowNames);
        animations = choices.getBoolean("animations", animations);''')
shutil.copyfile(Path("h1r0-overlay/LauncherSettingsActivity.java"),j/"LauncherSettingsActivity.java")
p=j/"MainActivity.java"
s=p.read_text(encoding="utf-8")
assert s.count("R.drawable.ic_home_settings_pill")>=1
p.write_text(s.replace("R.drawable.ic_home_settings_pill","R.drawable.ic_settings"),encoding="utf-8")
p=j/"ClockScene.java"
replace(p,"        if (!cfg.clockWallpaper) return;",'''        android.content.SharedPreferences user = H1Appearance.prefs(ctx);
        String mode = user.getString(H1Appearance.MODE, "gallery");
        if (!user.getBoolean(H1Appearance.CLOCK, true)) content.setVisibility(View.INVISIBLE);
        if ("gallery".equals(mode)) {
            rotation = H1Appearance.pictures(ctx);
            String selection = user.getString(H1Appearance.PICK, "all");
            File selected = WallpaperRotation.find(rotation, selection);
            if (selected != null) rotation = java.util.Collections.singletonList(selected);
            if (!rotation.isEmpty()) {
                wallpaperFile = rotation.get(0);
                rotationMs = Math.max(1, Math.min(15, user.getInt(H1Appearance.INTERVAL, 3))) * 60_000L;
                order = user.getString(H1Appearance.ORDER, "shuffle");
                moods = java.util.Collections.emptyMap();
                trueColor = false;
                wallpaperShade = (Math.max(0, Math.min(90, user.getInt(H1Appearance.DIM, 15))) * 255 / 100) << 24;
                wallpaperRes = ctx.getResources();
                return;
            }
            return;
        }
        if ("black".equals(mode) || "glow".equals(mode)) {
            glowOff = "black".equals(mode);
            ambient.setBackground(glowOff ? null : glow);
            return;
        }
        if (!cfg.clockWallpaper && !"home".equals(mode)) return;''')
p=root/"res/values/config.xml"
s=p.read_text(encoding="utf-8")
values={"fill_dock":"false","columns":"4","dock_glass":"true","dock_even_padding":"true","cinematic_home":"true","cinematic_white_focus":"true","cinematic_art":"17","background_color":"#090C14","icon_only_buttons":"true","show_greeting":"false","show_inputs_pill":"false","live_tv_package":"","app_glow":"false","ambient_glow":"false","glow_style":"horizon","focus_overshoot":"false","glow_snap":"true","reduced_motion":"true","advanced_effects":"false","key_filter":"false","app_library":"true","library_button":"true","library_ok_opens":"true","tile_menu":"true","launcher_settings_button":"true","home_idle_clock_minutes":"3","back_opens_clock":"true","glass_style":"rim","cinematic_scrim":"80","rows_below_dock":"0","clock_glow":"true","always_show_names":"false"}
for k,v in values.items():
    pattern=r'(<(bool|integer|string) name="'+re.escape(k)+r'"[^>]*>)[^<]*(</\2>)'
    s,n=re.subn(pattern,lambda m:m.group(1)+v+m.group(3),s,count=1)
    if n!=1:
        if k=="background_color": continue # JSON-only on this upstream; default black
        raise RuntimeError("Missing resource "+k)
s,n=re.subn(r'(<string-array name="dock_apps">).*?(</string-array>)',r'\1\n        <item>com.google.android.youtube.tv</item>\n        <item>ru.kinopoisk.tv</item>\n        <item>com.happproxy</item>\n        <item>com.opera.gx</item>\n        <item>com.tcl.browser</item>\n    \2',s,count=1,flags=re.S)
assert n==1
p.write_text(s,encoding="utf-8")
# Preserve original license and source photo credits.
assets=root/"assets/h1r0-gallery"
assets.mkdir(parents=True,exist_ok=True)
for f in Path("themes/aerial/wallpapers").glob("*.jpg"):shutil.copyfile(f,assets/f.name)
assert len(list(assets.glob("*.jpg")))==10

# Verify internal settings no longer use platform alert dialogs.
assert "AlertDialog" not in (j/"LauncherSettingsActivity.java").read_text(encoding="utf-8")
assert "AlertDialog.Builder" not in (j/"H1Appearance.java").read_text(encoding="utf-8")

# V2 compact shelf: keep original navigation and actual installed app artwork.
p=root/"res/layout/activity_main.xml"
s=p.read_text(encoding="utf-8")
def one(s,old,new):
    if s.count(old)!=1: raise RuntimeError("anchor mismatch: "+old[:90])
    return s.replace(old,new,1)
s=one(s,'    <ImageView\n        android:id="@+id/heroArt"', '''    <ImageView
        android:id="@+id/h1ShelfPhoto"
        android:layout_width="match_parent"
        android:layout_height="match_parent"
        android:scaleType="centerCrop"
        android:importantForAccessibility="no" />

    <ImageView
        android:id="@+id/heroArt"''')
s=one(s,'android:textSize="52sp"','android:textSize="32sp"')
s=one(s,'android:textSize="48sp"','android:textSize="36sp"')
s=one(s,'android:layout_marginTop="12dp"\n            android:singleLine="true"\n            android:textColor="#B3FFFFFF"\n            android:textSize="15sp"','android:layout_marginTop="5dp"\n            android:singleLine="true"\n            android:textColor="#B3FFFFFF"\n            android:textSize="12sp"')
s=one(s,'android:layout_height="6dp"\n            android:layout_marginStart="4dp"\n            android:layout_marginTop="16dp"','android:layout_height="4dp"\n            android:layout_marginStart="4dp"\n            android:layout_marginTop="8dp"')
s=one(s,'''        android:id="@+id/hero"
        android:layout_width="wrap_content"
        android:layout_height="wrap_content"
        android:layout_marginStart="68dp"
        android:orientation="vertical"
        android:alpha="0">''','''        android:id="@+id/hero"
        android:layout_width="match_parent"
        android:layout_height="wrap_content"
        android:layout_marginStart="68dp"
        android:layout_marginEnd="68dp"
        android:gravity="center_vertical"
        android:orientation="horizontal"
        android:alpha="0">
        <LinearLayout android:layout_width="0dp" android:layout_weight="1"
            android:layout_height="wrap_content" android:orientation="vertical">''')
s=one(s,'''            android:id="@+id/heroName"
            android:layout_width="wrap_content"''','''            android:id="@+id/heroName"
            android:ellipsize="end"
            android:layout_width="match_parent"''')
s=one(s,'''            android:id="@+id/heroDots"''','''            android:id="@+id/heroDots"''')
needle='''            android:visibility="gone" />
    </LinearLayout>

    <LinearLayout
        android:layout_width="match_parent"
        android:layout_height="match_parent"
        android:orientation="vertical"'''
s=one(s,needle,'''            android:visibility="gone" />
        </LinearLayout>
    </LinearLayout>

    <LinearLayout
        android:layout_width="match_parent"
        android:layout_height="match_parent"
        android:orientation="vertical"''')
s=one(s,'android:paddingTop="26dp"','android:paddingTop="20dp"')
p.write_text(s,encoding="utf-8")
p=j/"MainActivity.java"
replace(p,'        clockRefresh = new ClockRefresh(clockBlock);',
    '''        clockRefresh = new ClockRefresh(clockBlock);
        if (cinematic && cfg.topMenu && !cfg.showGreeting && !cfg.dateBelowClock
                && !cfg.shamsiDate && !cfg.lunarDate && !getResources().getBoolean(R.bool.rtl_menu_bar)) {
            View time = findViewById(R.id.clock);
            ((android.widget.LinearLayout) time.getParent()).setGravity(android.view.Gravity.END | android.view.Gravity.CENTER_VERTICAL);
            ((TextView) time).setTextSize(TypedValue.COMPLEX_UNIT_SP, 24f);
            findViewById(R.id.clockDivider).setVisibility(View.GONE);
            ((View) findViewById(R.id.date).getParent()).setVisibility(View.GONE);
        }''')
replace(p,'        if (cinematic && heroArtAlpha > 0f) showHeroArt(position);',
    '''        if (cinematic) {
            ShelfBackdrop.show(this, findViewById(R.id.h1ShelfPhoto),
                    adapter.packageAt(position), animations && !reducedMotion);
            if (heroArtAlpha > 0f) showHeroArt(position);
        }''')
replace(p,'heroName.setTextSize(TypedValue.COMPLEX_UNIT_SP, 68f);','heroName.setTextSize(TypedValue.COMPLEX_UNIT_SP, 46f);')
# Reserve the first screen for the shelf and the dock. The existing grid still scrolls on Down.
replace(p,'float y = dockTopInRoot - 14 * density - 26 * density - hero.getHeight();',
    'float y = Math.max(0f, Math.min(92 * density, dockTopInRoot - hero.getHeight() - 24 * density));')
replace(p,'            int gridRows = itemH * rowsBelowDock;',
    '''            int gridRows = itemH * rowsBelowDock;
            if (rowsBelowDock == 0) gridRows -= (int) (24 * density);''')
# One composition uses the local app artwork already resolved by the launcher.
replace(p,'new int[]{0xD1060406, 0x59060406, 0x00060406}',
    'new int[]{0xE0100B24, 0x68191232, 0x101C123A}')
replace(p,'new int[]{0x00060406, 0x00060406, 0xDB060406, 0xFF060406}',
    'new int[]{0x200D081F, 0x380D081F, 0xE5100A23, 0xFF100A23}')
replace(p,'alpha(0f).setDuration(140).withEndAction(() -> {\n            heroArt',
    'alpha(0f).setDuration(90).withEndAction(() -> {\n            heroArt')
replace(p,'heroArt.animate().alpha(heroArtAlpha).setDuration(420).start();',
    'heroArt.animate().alpha(heroArtAlpha).setDuration(190).start();')
# Allow the new compact artwork to fit, with room for the lower row labels.
p=j/"AppAdapter.java"
replace(p,'static final float TITLE_ROOM_DP = 104;','static final float TITLE_ROOM_DP = 110;')
# The default theme still leaves apps below the dock rather than scrolling them offscreen.
p=j/"DockDecoration.java"
replace(p,'            rect.inset(-even, -even);',
    '            rect.inset(-even, -Math.min(even, 13 * density));')
replace(p,'0x24FFFFFF, 0x0DFFFFFF,',
    'new int[]{0x62E6DEFF, 0x2BAC90DA, 0x26130D24}, new float[]{0f, .22f, 1f},')

# Own Wi-Fi screen on Android 9; the OS remains responsible for authentication.
p=root/"AndroidManifest.xml"
if (root/"java/org/h1r0/tv/launcher/DownloadsActivity.java").exists():
    replace(p,'    <uses-permission android:name="android.permission.ACCESS_WIFI_STATE" />',
        '''    <uses-permission android:name="android.permission.INTERNET" />
    <uses-permission android:name="android.permission.REQUEST_INSTALL_PACKAGES" />
    <uses-permission android:name="android.permission.POST_NOTIFICATIONS" />
    <uses-permission android:name="android.permission.READ_EXTERNAL_STORAGE" android:maxSdkVersion="28" />
    <uses-permission android:name="android.permission.WRITE_EXTERNAL_STORAGE" android:maxSdkVersion="28" />
    <uses-permission android:name="android.permission.ACCESS_WIFI_STATE" />''')
    replace(p,'    </application>',
        '''        <provider android:name="org.h1r0.tv.launcher.DownloadsActivity$LocalApkProvider" android:authorities="${applicationId}.localapk" android:exported="false" android:grantUriPermissions="true" />
        <provider android:name="org.h1r0.tv.launcher.FilesActivity$LocalFileProvider" android:authorities="${applicationId}.files" android:exported="false" android:grantUriPermissions="true" />
        <activity android:name="org.h1r0.tv.launcher.FilesActivity" android:exported="false" />
        <activity-alias android:name="org.h1r0.tv.launcher.FilesShortcut" android:targetActivity="org.h1r0.tv.launcher.FilesActivity" android:exported="true" android:label="Файлы" android:icon="@drawable/h1_files_icon" android:banner="@drawable/h1_files_icon">
            <intent-filter><action android:name="android.intent.action.MAIN"/><category android:name="android.intent.category.LEANBACK_LAUNCHER"/></intent-filter>
        </activity-alias>
        <service android:name="org.h1r0.tv.launcher.BrowserDownloadListener" android:label="H1R0 — загрузки браузера" android:permission="android.permission.BIND_NOTIFICATION_LISTENER_SERVICE" android:exported="true">
            <intent-filter><action android:name="android.service.notification.NotificationListenerService"/></intent-filter>
        </service>
        <activity android:name="org.h1r0.tv.launcher.DownloadsActivity" android:exported="false" />
    </application>''')
replace(p,'android:label="@string/dream_name"', 'android:label="H1R0 TV — Галерея"')
replace(p,'    <uses-permission android:name="android.permission.ACCESS_WIFI_STATE" />','''    <uses-permission android:name="android.permission.ACCESS_WIFI_STATE" />
    <uses-permission android:name="android.permission.CHANGE_WIFI_STATE" />
    <uses-permission android:name="android.permission.ACCESS_COARSE_LOCATION" />''')
p=j/"MainActivity.java"
replace(p,'''        btnWifi.setOnLongClickListener(v -> {
            open(systemIntent(Settings.ACTION_WIFI_SETTINGS));
            return true;
        });''','''        btnWifi.setOnLongClickListener(v -> {
            openH1Wifi();
            return true;
        });''')
replace(p,'''        Intent i = vpnPill ? null : vpnAppIntent();
        open(i != null ? i : systemIntent(Settings.ACTION_WIFI_SETTINGS));''','''        openH1Wifi();''')
replace(p,'    private void openNetworkPill() {','''    private void openH1Wifi() {
        startActivityForResult(new Intent(this, LauncherSettingsActivity.class).putExtra("h1_wifi",true), LAUNCHER_SETTINGS_REQUEST);
    }

    private void openNetworkPill() {''')

# Hide known alternate HOME builds without disabling installed recovery packages.
p=j/"AppAdapter.java"
replace(p,'if (pkg.equals(ctx.getPackageName()) || !ri.activityInfo.exported','if ((pkg.equals(ctx.getPackageName()) ? !"org.h1r0.tv.launcher.FilesShortcut".equals(ri.activityInfo.name) : H1Appearance.alternateHome(pkg)) || !ri.activityInfo.exported')
p=j/"AppLibraryDialog.java"
replace(p,'if (!pkg.equals(self) && !LibraryApps.excludedFromCatalog(excludedApps, pkg)','if ((pkg.equals(self) ? "org.h1r0.tv.launcher.FilesShortcut".equals(info.activityInfo.name) : !H1Appearance.alternateHome(pkg)) && !LibraryApps.excludedFromCatalog(excludedApps, pkg)')
library_grid.apply(p, replace)
p=j/"MainActivity.java"
replace(p,'        if (handleSettingsKey(event)) return true;', '''        if (!reordering && openPopup == null && cardPrompt == null &&
                event.getKeyCode() == KeyEvent.KEYCODE_ALL_APPS) {
            if (event.getAction() == KeyEvent.ACTION_UP && !event.isCanceled()) onLibraryRequested();
            return true;
        }
        if (handleSettingsKey(event)) return true;''')

icons={
 "home":"M3,11 L12,3 L21,11 M5,10 L5,21 L10,21 L10,15 L14,15 L14,21 L19,21 L19,10",
 "photo":"M3,5 L21,5 L21,19 L3,19 Z M4,17 L10,11 L14,15 L17,12 L20,15 M16,9 L16.1,9",
 "apps":"M3,3 L10,3 L10,10 L3,10 Z M14,3 L21,3 L21,10 L14,10 Z M3,14 L10,14 L10,21 L3,21 Z M14,14 L21,14 L21,21 L14,21 Z",
 "wifi":"M2,9 Q12,0 22,9 M5,13 Q12,7 19,13 M8,17 Q12,13 16,17 M12,21 L12.1,21",
 "sliders":"M5,3 L5,9 M5,13 L5,21 M12,3 L12,15 M12,19 L12,21 M19,3 L19,5 M19,9 L19,21 M2,9 L8,9 L8,13 L2,13 Z M9,15 L15,15 L15,19 L9,19 Z M16,5 L22,5 L22,9 L16,9 Z"
}
for name, data in icons.items():
    (root/"res/drawable"/("h1_ic_"+name+".xml")).write_text(
        '<vector xmlns:android="http://schemas.android.com/apk/res/android" android:width="24dp" android:height="24dp" android:viewportWidth="24" android:viewportHeight="24"><path android:pathData="'+data+'" android:strokeColor="#FFFFFFFF" android:strokeWidth="1.7" android:strokeLineCap="round" android:strokeLineJoin="round" android:fillColor="#00000000"/></vector>',encoding="utf-8")

if os.environ.get("H1R0_PREVIEW_ONLY") == "1":
    manifest = root / "AndroidManifest.xml"
    xml = minidom.parse(str(manifest))
    ns = "http://schemas.android.com/apk/res/android"
    removed = 0
    app_categories = {
        "android.intent.category.HOME",
        "android.intent.category.LAUNCHER",
        "android.intent.category.LEANBACK_LAUNCHER",
    }
    for intent in list(xml.getElementsByTagName("intent-filter")):
        if intent.parentNode.tagName not in ("activity", "activity-alias"):
            continue
        categories = list(intent.getElementsByTagName("category"))
        names = {item.getAttributeNS(ns, "name") for item in categories}
        if not names.intersection(app_categories):
            continue
        remain = [item for item in categories
                  if item.getAttributeNS(ns, "name") not in app_categories | {"android.intent.category.DEFAULT"}]
        if remain:
            for item in categories:
                if item not in remain:
                    intent.removeChild(item)
        else:
            intent.parentNode.removeChild(intent)
        removed += 1
    if not removed:
        raise RuntimeError("Preview isolation could not find an application entry point.")
    manifest.write_text(xml.toxml(), encoding="utf-8")
