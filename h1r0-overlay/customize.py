from pathlib import Path
import re, shutil
root=Path("launcher/app/src/main")
j=root/"java/com/gathin/tvhome"
def replace(path,old,new):
    s=path.read_text(encoding="utf-8")
    if s.count(old)!=1: raise RuntimeError(f"{path}: anchor count {s.count(old)}: {old[:80]}")
    path.write_text(s.replace(old,new,1),encoding="utf-8")
shutil.copyfile(Path("h1r0-overlay/H1Appearance.java"),j/"H1Appearance.java")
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
values={"fill_dock":"false","columns":"4","dock_glass":"true","dock_even_padding":"true","cinematic_home":"true","cinematic_white_focus":"true","cinematic_art":"30","background_color":"#090C14","icon_only_buttons":"true","show_greeting":"false","show_inputs_pill":"false","live_tv_package":"","app_glow":"false","ambient_glow":"false","glow_style":"horizon","focus_overshoot":"false","glow_snap":"true","reduced_motion":"true","advanced_effects":"false","key_filter":"false","app_library":"true","library_button":"true","library_ok_opens":"true","tile_menu":"true","launcher_settings_button":"true","home_idle_clock_minutes":"3","back_opens_clock":"true","glass_style":"rim","cinematic_scrim":"100","rows_below_dock":"1","clock_glow":"true","always_show_names":"true"}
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
        <ImageView
            android:id="@+id/h1ShelfBanner"
            android:layout_width="124dp"
            android:layout_height="70dp"
            android:layout_marginStart="12dp"
            android:scaleType="fitCenter"
            android:visibility="gone"
            android:importantForAccessibility="no" />
    </LinearLayout>

    <LinearLayout
        android:layout_width="match_parent"
        android:layout_height="match_parent"
        android:orientation="vertical"''')
s=one(s,'android:paddingTop="26dp"','android:paddingTop="20dp"')
p.write_text(s,encoding="utf-8")
p=j/"MainActivity.java"
replace(p,'heroName.setTextSize(TypedValue.COMPLEX_UNIT_SP, 68f);','heroName.setTextSize(TypedValue.COMPLEX_UNIT_SP, 38f);')
replace(p,'''        if (!cinematic) return;
        updateHeroMeta(position);''','''        if (!cinematic) return;
        android.widget.ImageView banner = findViewById(R.id.h1ShelfBanner);
        Drawable original = adapter.artworkAt(position);
        if (original != null && original.getConstantState() != null) {
            banner.setImageDrawable(original.getConstantState().newDrawable().mutate());
            banner.setVisibility(View.VISIBLE);
        } else {
            banner.setImageDrawable(null);
            banner.setVisibility(View.GONE);
        }
        updateHeroMeta(position);''')
# Allow the new compact artwork to fit, with room for the lower row labels.
p=j/"AppAdapter.java"
replace(p,'static final float TITLE_ROOM_DP = 104;','static final float TITLE_ROOM_DP = 110;')
# The default theme still leaves apps below the dock rather than scrolling them offscreen.

# Own Wi-Fi screen on Android 9; the OS remains responsible for authentication.
p=root/"AndroidManifest.xml"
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
