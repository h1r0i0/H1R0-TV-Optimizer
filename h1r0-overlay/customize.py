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
values={"fill_dock":"false","columns":"4","dock_glass":"true","dock_even_padding":"true","cinematic_home":"true","cinematic_white_focus":"true","cinematic_art":"50","background_color":"#090C14","icon_only_buttons":"true","show_greeting":"false","show_inputs_pill":"false","live_tv_package":"","app_glow":"true","ambient_glow":"true","glow_style":"horizon","focus_overshoot":"false","glow_snap":"true","reduced_motion":"true","advanced_effects":"false","key_filter":"false","app_library":"true","library_button":"true","library_ok_opens":"true","tile_menu":"true","launcher_settings_button":"true","home_idle_clock_minutes":"3","back_opens_clock":"true","glass_style":"rim","cinematic_scrim":"90","rows_below_dock":"1","clock_glow":"true","always_show_names":"true"}
for k,v in values.items():
    pattern=r'(<(bool|integer|string) name="'+re.escape(k)+r'"[^>]*>)[^<]*(</\2>)'
    s,n=re.subn(pattern,lambda m:m.group(1)+v+m.group(3),s,count=1)
    if n!=1:
        if k=="background_color": continue # JSON-only on this upstream; default black
        raise RuntimeError("Missing resource "+k)
s,n=re.subn(r'(<string-array name="dock_apps">).*?(</string-array>)',r'\1\n        <item>com.google.android.youtube.tv</item>\n        <item>ru.kinopoisk.tv</item>\n        <item>com.happproxy</item>\n        <item>com.opera.gx</item>\n    \2',s,count=1,flags=re.S)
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
