package com.gathin.tvhome;

import android.app.Activity;
import android.content.Context;
import android.content.Intent;
import android.content.SharedPreferences;
import android.graphics.Bitmap;
import android.graphics.BitmapFactory;
import android.net.Uri;
import android.view.View;
import android.view.ViewGroup;
import android.widget.ImageView;
import android.widget.LinearLayout;
import android.widget.TextView;
import android.widget.Toast;
import java.io.File;
import java.io.FileOutputStream;
import java.io.InputStream;
import java.util.ArrayList;
import java.util.Arrays;
import java.util.List;
import java.util.Locale;

final class H1Appearance {
    static final String MODE="h1_saver_mode", PICK="h1_saver_pick", INTERVAL="h1_saver_interval",
        DIM="h1_saver_dim", ORDER="h1_saver_order", CLOCK="h1_saver_clock";
    static final String IDLE="h1_idle", PREVIEW="h1_preview", ART="h1_art", SCRIM="h1_scrim",
        UNIFORM="h1_uniform", NAMES="h1_names";
    static final String[] KEYS={MODE,PICK,INTERVAL,DIM,ORDER,CLOCK,IDLE,PREVIEW,ART,SCRIM,UNIFORM,NAMES};
    static final int IMPORT=7601;
    private final Activity host;
    private final SharedPreferences prefs;
    private final Runnable changed;
    H1Appearance(Activity host, SharedPreferences prefs, Runnable changed) {
        this.host=host; this.prefs=prefs; this.changed=changed;
        imageWorker.allowCoreThreadTimeOut(true);
    }
    static SharedPreferences prefs(Context c) {
        return c.getSharedPreferences(Config.SETTINGS_NAME,Context.MODE_PRIVATE);
    }
    private boolean ru(){return "ru".equals(host.getResources().getConfiguration().getLocales().get(0).getLanguage());}
    private String t(String ru,String en){return ru()?ru:en;}
    private void save(String k,int v){prefs.edit().putInt(k,v).apply();changed.run();}
    private void save(String k,boolean v){prefs.edit().putBoolean(k,v).apply();changed.run();}
    private void save(String k,String v){prefs.edit().putString(k,v).apply();changed.run();}

    // One activity, one navigation stack. No platform AlertDialogs or nested windows.
    private final java.util.ArrayDeque<Runnable> parents=new java.util.ArrayDeque<>();
    private Runnable page;
    private LinearLayout shell, left, detail;
    private TextView hint, detailHeading, status;
    private ImageView detailIcon;
    private ImageView sample;
    private String screenTitle="";
    private final java.util.IdentityHashMap<Runnable,String> focusByPage=new java.util.IdentityHashMap<>();
    private String focusedLabel="";
    private boolean galleryPage;
    private View first;
    private int gallerySelection = -1;
    private int imagePage;
    private final java.util.concurrent.ThreadPoolExecutor imageWorker =
        new java.util.concurrent.ThreadPoolExecutor(1,1,10,java.util.concurrent.TimeUnit.SECONDS,
            new java.util.concurrent.ArrayBlockingQueue<>(12),new java.util.concurrent.ThreadPoolExecutor.DiscardOldestPolicy());
    
    private final android.util.LruCache<String,Bitmap> thumbnails=new android.util.LruCache<String,Bitmap>(1536*1024){
        @Override protected int sizeOf(String k,Bitmap b){return b.getAllocationByteCount();}
    };
    void close(){imagePage++;imageWorker.shutdownNow();thumbnails.evictAll();}
    private void nextImagePage(){imagePage++;imageWorker.getQueue().clear();}
    void start(boolean network){parents.clear();focusByPage.clear();page=network?this::wifi:this::root;page.run();}
    boolean back(){
        if(parents.isEmpty())return false;
        page=parents.pop();page.run();return true;
    }
    private void enter(Runnable next){if(page!=null){focusByPage.put(page,focusedLabel);parents.push(page);}page=next;next.run();}
    private void redraw(){if(page!=null){focusByPage.put(page,focusedLabel);page.run();}}
    private android.graphics.drawable.GradientDrawable shape(int color,int edge,int radius){
        return H1Glass.surface(color,edge,dp(radius),dp(2),!prefs.getBoolean("advanced_effects",false));
    }
    private android.graphics.drawable.StateListDrawable tile(boolean selected){
        return H1Glass.card(selected?0xDD392C50:0xBB221B33,dp(14),dp(2),!prefs.getBoolean("advanced_effects",false));
    }
    private TextView label(String value,int sp,int color){
        TextView v=new TextView(host);v.setText(value);v.setTextColor(color);v.setTextSize(sp);
        v.setFontFeatureSettings("kern");return v;
    }
    static boolean alternateHome(String pkg){
        return "com.gathin.tvhome".equals(pkg) || "com.google.android.tvlauncher".equals(pkg)
            || "com.h1r0.tvhome.preview".equals(pkg) || "com.h1r0.tvhome.v2polish".equals(pkg)
            || "com.h1r0.tvhome.v2refined".equals(pkg) || "com.h1r0.tvhome.v2refined2".equals(pkg)
            || "com.h1r0.tvhome.codexpreview".equals(pkg) || "com.h1r0.tvhome.atlaspreview".equals(pkg)
            || "com.h1r0.tvhome.shelfpreview".equals(pkg) || "com.h1r0.tvhome.gallerypreview".equals(pkg)
            || "com.h1r0.tvhome.h1r0home".equals(pkg) || "org.h1r0.tv.launcher".equals(pkg);
    }
    private int categoryIcon(String name){
        if(name.equals(t("Главный экран","Home screen")))return R.drawable.h1_ic_home;
        if(name.equals(t("Заставка и галерея","Screensaver & gallery")))return R.drawable.h1_ic_photo;
        if(name.equals(t("Приложения и предпросмотр","Apps & previews")))return R.drawable.h1_ic_apps;
        if(name.equals(t("Сеть и Wi-Fi","Network & Wi-Fi")))return R.drawable.h1_ic_wifi;
        if(name.equals(t("Память и производительность","Memory & performance")))return R.drawable.h1_ic_sliders;
        return 0;
    }
    private void begin(String title,String subtitle,boolean wide){
        nextImagePage();
        first=null; focusedLabel=""; screenTitle=title; galleryPage=false; wifiPage=false;
        shell=new LinearLayout(host);shell.setOrientation(LinearLayout.VERTICAL);
        shell.setBackground(new android.graphics.drawable.GradientDrawable(
          android.graphics.drawable.GradientDrawable.Orientation.TL_BR,new int[]{0xFF261F3B,0xFF100D1B}));
        shell.setPadding(dp(42),dp(25),dp(42),dp(20));
        TextView brand=label("H1R0  /  TV",12,0xFF9CAAC4);brand.setLetterSpacing(0.18f);
        shell.addView(brand);
        TextView heading=label(title,32,0xFFFFFFFF);heading.setTypeface(android.graphics.Typeface.create("sans-serif-medium",0));shell.addView(heading);
        TextView sub=label(subtitle,14,0xFFB2BED2);shell.addView(sub);
        LinearLayout body=new LinearLayout(host);
        LinearLayout.LayoutParams bodyParams=new LinearLayout.LayoutParams(-1,0,1);bodyParams.topMargin=dp(18);
        shell.addView(body,bodyParams);
        android.widget.ScrollView scroll=new android.widget.ScrollView(host);
        scroll.setFillViewport(false);scroll.setVerticalScrollBarEnabled(false);
        left=new LinearLayout(host);left.setOrientation(LinearLayout.VERTICAL);
        scroll.addView(left,new android.widget.ScrollView.LayoutParams(-1,-2));
        body.addView(scroll,new LinearLayout.LayoutParams(0,-1,wide?1f:1.15f));
        detail=new LinearLayout(host);detail.setOrientation(LinearLayout.VERTICAL);
        detail.setPadding(dp(24),dp(20),dp(24),dp(20));detail.setBackground(shape(0x70504868,0x447F71A7,20));
        LinearLayout.LayoutParams side=new LinearLayout.LayoutParams(0,-1,1f);side.leftMargin=dp(22);
        if(!wide){
            android.widget.ScrollView details=new android.widget.ScrollView(host);
            details.setFillViewport(true);
            details.setVerticalScrollBarEnabled(false);
            details.setFocusable(false);
            details.addView(detail,new android.widget.ScrollView.LayoutParams(-1,-2));
            body.addView(details,side);
        }
        TextView sideTitle=label(t("ПОДРОБНОСТИ","DETAILS"),12,0xFF9CAAC4);sideTitle.setLetterSpacing(0.12f);detail.addView(sideTitle);
        detailIcon=new ImageView(host);detailIcon.setScaleType(ImageView.ScaleType.FIT_CENTER);
        detailIcon.setBackground(shape(0xFF454D5E,0,14));detailIcon.setPadding(dp(11),dp(11),dp(11),dp(11));
        detailIcon.setVisibility(View.GONE);
        LinearLayout.LayoutParams iconParams=new LinearLayout.LayoutParams(dp(54),dp(54));iconParams.topMargin=dp(12);detail.addView(detailIcon,iconParams);
        detailHeading=label("",23,0xFFFFFFFF);detailHeading.setTypeface(android.graphics.Typeface.create("sans-serif-medium",0));
        detailHeading.setPadding(0,dp(14),0,0);detail.addView(detailHeading);
        hint=label("",16,0xFFD1D5DE);hint.setPadding(0,dp(8),0,0);hint.setLineSpacing(dp(2),1f);detail.addView(hint);
        sample=new ImageView(host);sample.setScaleType(ImageView.ScaleType.FIT_CENTER);sample.setVisibility(View.GONE);
        LinearLayout.LayoutParams sampleParams=new LinearLayout.LayoutParams(-1,dp(126));sampleParams.topMargin=dp(18);detail.addView(sample,sampleParams);
        status=label(t("OK — выбрать     Назад — вернуться","OK — select     Back — return"),12,0xFF9CAAC4);
        status.setPadding(0,dp(10),0,0);shell.addView(status);
        host.setContentView(shell);
    }
    private void focus(){
        String previous=focusByPage.get(page);
        if(previous!=null)for(int i=0;i<left.getChildCount();i++){View child=left.getChildAt(i);if(previous.equals(child.getTag())){child.requestFocus();return;}}
        if(first!=null)first.requestFocus();
    }
    private void row(String name,String value,String desc,Runnable action){
        LinearLayout item=new LinearLayout(host);item.setGravity(android.view.Gravity.CENTER_VERTICAL);
        item.setPadding(dp(14),dp(5),dp(14),dp(5));item.setBackground(tile(false));
        item.setFocusable(true);item.setClickable(true);item.setTag(name);item.setContentDescription(name+" "+value);
        final int glyph=categoryIcon(name);
        if(glyph!=0){
            ImageView icon=new ImageView(host);icon.setImageResource(glyph);icon.setColorFilter(0xFFFFFFFF);
            icon.setPadding(dp(6),dp(6),dp(6),dp(6));icon.setBackground(shape(0xFF48556C,0,9));
            LinearLayout.LayoutParams ip=new LinearLayout.LayoutParams(dp(31),dp(31));ip.rightMargin=dp(13);
            item.addView(icon,ip);
        }
        TextView title=label(name,17,0xFFF4F6FC);title.setMaxLines(2);
        item.addView(title,new LinearLayout.LayoutParams(0,-2,1));
        final TextView val=label(value,14,0xFFB9C1D0);val.setMaxLines(2);
        val.setGravity(android.view.Gravity.END);val.setVisibility(value.isEmpty()?View.GONE:View.VISIBLE);
        if (value.equals(on(true)) || value.equals(on(false))) {
            View toggle=H1Glass.toggle(host,value.equals(on(true)));
            toggle.setImportantForAccessibility(View.IMPORTANT_FOR_ACCESSIBILITY_NO);
            item.addView(toggle,new LinearLayout.LayoutParams(dp(39),dp(22)));
        } else item.addView(val,new LinearLayout.LayoutParams(dp(108),-2));
        LinearLayout.LayoutParams lp=new LinearLayout.LayoutParams(-1,dp(43));lp.bottomMargin=dp(6);
        left.addView(item,lp);if(first==null)first=item;
        item.setOnFocusChangeListener((v,on)->{
            title.setTextColor(0xFFF4F6FC);
            val.setTextColor(on?0xFFE7DCFF:0xFFB9C1D0);
            if(on){
                focusedLabel=name;detailHeading.setText(name);hint.setText(desc);
                detailIcon.setVisibility(glyph!=0?View.VISIBLE:View.GONE);
                if(glyph!=0)detailIcon.setImageResource(glyph);
                showSample(name);
            }
        });
        item.setOnClickListener(v->action.run());
    }
    private void showSample(String name){
        if(sample==null)return;
        sample.setTag(null);
        sample.setImageDrawable(null);
        sample.setVisibility(View.GONE);
        String combined=screenTitle+" "+name;
        if(combined.contains(t("Застав","Screensaver")) || combined.contains(t("Галере","gallery"))){
            List<File> images=pictures(host);
            File f=WallpaperRotation.find(images,prefs.getString(PICK,"all"));
            if(f==null&&!images.isEmpty())f=images.get(0);
            if(f!=null){photoInto(sample,f,400);sample.setVisibility(View.VISIBLE);}
        }else if(combined.contains(t("Приложен","Apps"))||combined.contains("Top Shelf")||combined.contains(t("Главный экран","Home screen"))){
            // A small actual installed app banner, not a fake video preview.
            try{
                android.content.pm.PackageManager pm=host.getPackageManager();
                android.graphics.drawable.Drawable art=pm.getApplicationBanner("com.google.android.youtube.tv");
                if(art==null)art=pm.getApplicationIcon("com.google.android.youtube.tv");
                sample.setImageDrawable(art);sample.setVisibility(View.VISIBLE);
            }catch(android.content.pm.PackageManager.NameNotFoundException ignored){}
        }
    }
    private String on(boolean value){return value?t("Вкл.","On"):t("Выкл.","Off");}
    private String minutes(int n){return n==0?on(false):n+t(" мин"," min");}
    private String percent(int n){return n+"%";}
    private void root(){
        begin(t("Настройки","Settings"),t("Настрой свой главный экран","Make Home yours"),false);
        row(t("Сеть и Wi-Fi","Network & Wi-Fi"),"›",t("Состояние сети, доступные сети и подключение.","Connection status, available networks and connection."),()->enter(this::wifi));
        row(t("Bluetooth и устройства","Bluetooth & devices"),"›",t("Открывает штатное меню сопряжения.","Opens Android pairing settings."),
            ()->openSystem(android.provider.Settings.ACTION_BLUETOOTH_SETTINGS));
        row(t("Экран и звук","Display & sound"),"›",t("Штатные параметры изображения и звука.","Android display and sound settings."),()->enter(this::displaySound));
        row(t("Главный экран","Home screen"),"›",t("Размер плиток, док, часы, порядок приложений и обои.","Tiles, dock, clock, order and wallpaper."),()->enter(this::home));
        row(t("Приложения и предпросмотр","Apps & previews"),"›",t("Top Shelf, яркость, затемнение и стиль карточек.","Top Shelf, artwork, shading and tiles."),()->enter(this::previews));
        row(t("Пульт и управление","Remote & controls"),"›",t("Управление стрелками, OK и Назад.","Navigation with arrows, OK and Back."),()->enter(this::remoteHelp));
        row(t("Заставка и галерея","Screensaver & gallery"),"›",t("Фотографии, время бездействия, часы и полноэкранный просмотр.","Photos, idle timer, clock and full-screen preview."),()->enter(this::screensaver));
        row(t("Память и производительность","Memory & performance"),"›",t("Состояние памяти, анимации и эффекты.","Memory status, animations and visual effects."),()->enter(this::advanced));
        row(t("Обновления","Updates"),"›",t("Открывает штатное меню обновлений приставки.","Opens the device's update settings."),
            ()->openSystem("android.settings.SYSTEM_UPDATE_SETTINGS"));
        row(t("Информация об устройстве","Device information"),"›",t("Модель, Android и версия сборки.","Model, Android version and build."),()->enter(this::deviceInfo));
        row(t("Загрузки","Downloads"),"›",t("Открывает загрузки Android или папку загрузок в браузере.","Open Android downloads or the browser's downloads."),this::downloads);
        row(t("Восстановление","Recovery"),"›",t("Сброс оформления и настройки приставки.","Reset appearance and open device settings."),()->enter(this::recovery));
        focus();
    }
    private void openSystem(String action){open(SystemSettings.intent(host, action));}
    private void displaySound(){
        begin(t("Экран и звук","Display & sound"),t("Системные параметры","Android settings"),false);
        row(t("Экран","Display"),"›",t("Разрешение и другие параметры экрана.","Resolution and display settings."),
            ()->openSystem(android.provider.Settings.ACTION_DISPLAY_SETTINGS));
        row(t("Звук","Sound"),"›",t("Параметры вывода звука.","Audio output settings."),
            ()->openSystem(android.provider.Settings.ACTION_SOUND_SETTINGS));
        focus();
    }
    private void remoteHelp(){
        begin(t("Пульт и управление","Remote & controls"),t("Управление на главном экране","Using the Home screen"),false);
        row(t("Удержание OK","Hold OK"),"",t("Меню плитки и действия с приложением.","Tile menu and app actions."),()->{});
        row(t("Назад","Back"),"",t("Возвращает в предыдущий раздел.","Returns to the previous section."),()->{});
        row(t("Настройки Bluetooth","Bluetooth settings"),"›",t("Открывает штатные настройки пульта.","Opens Android remote pairing settings."),
            ()->openSystem(android.provider.Settings.ACTION_BLUETOOTH_SETTINGS));
        focus();
    }
    private void deviceInfo(){
        begin(t("Информация об устройстве","Device information"),t("Данные Android","Android device details"),false);
        row(t("Модель","Model"),"",android.os.Build.MANUFACTURER+" "+android.os.Build.MODEL,()->{});
        row("Android","",android.os.Build.VERSION.RELEASE+" · API "+android.os.Build.VERSION.SDK_INT,()->{});
        row(t("Сборка","Build"),"",android.os.Build.DISPLAY,()->{});
        row(t("Сведения Android","Android device info"),"›","",()->openSystem(android.provider.Settings.ACTION_DEVICE_INFO_SETTINGS));
        focus();
    }
    private void home(){
        Config c=Config.load(host);
        begin(t("Главный экран","Home screen"),t("Внешний вид и расположение","Layout and appearance"),false);
        row(t("Порядок приложений","Reorder apps"),"›",t("Перемести приложения на главном экране.","Move apps on Home."),()->{
            host.setResult(Activity.RESULT_OK,new Intent().putExtra(LauncherSettingsActivity.EXTRA_REORDER,true));host.finish();});
        row(t("Приложений в ряду","Apps per row"),""+c.columns,t("Меняет размер плиток.","Changes tile size."),()->number(t("Приложений в ряду","Apps per row"),"columns",new int[]{4,5,6,7},new String[]{"4","5","6","7"},c.columns));
        row(t("Рядов под доком","Rows under dock"),""+c.rowsBelowDock,t("Количество полностью видимых рядов.","Number of fully visible rows."),()->number(t("Ряды","Rows"),Config.ROWS_BELOW_DOCK_KEY,new int[]{0,1,2,3},new String[]{"0","1","2","3"},c.rowsBelowDock));
        row(t("Непрозрачность дока","Dock opacity"),percent(c.dockOpacity),t("Прозрачность стеклянной панели.","Glass panel opacity."),()->number(t("Док","Dock"),Config.DOCK_OPACITY_KEY,new int[]{100,70,50,30},new String[]{"100%","70%","50%","30%"},c.dockOpacity));
        row(t("Формат часов","Clock format"),c.clockFormat,t("12 или 24 часа.","12 or 24 hour time."),()->pick(t("Формат часов","Clock format"),new String[]{t("Системный","System"),"12","24"},new String[]{"system","12","24"},c.clockFormat,x->save(Config.CLOCK_FORMAT_KEY,x)));
        row(t("Обои главного экрана","Home wallpaper"),"›",t("Отдельно от заставки.","Independent of the screensaver."),()->enter(this::wallpapers));
        if(c.openOnStartChoice)row(t("Приложение при запуске","Open on start"),"›",t("Запуск выбранного приложения после загрузки.","Open an app after boot."),()->enter(this::startup));
        focus();
    }
    private void wallpapers(){
        begin(t("Обои","Wallpaper"),t("Оформление главного экрана","Home appearance"),false);
        row(t("Как в теме","Follow theme"),"",t("Использовать настройки темы.","Use theme defaults."),()->{prefs.edit().remove(Config.WALLPAPER_CHOICE_KEY).apply();changed.run();back();});
        row(t("Без обоев","No wallpaper"),"",t("Оставить чистый фон.","Keep a plain background."),()->{save(Config.WALLPAPER_CHOICE_KEY,"none");back();});
        File dir=Config.dir(host);
        List<File> files=WallpaperRotation.images(dir==null?null:new File(dir,"wallpapers"));
        File single=dir==null?null:new File(dir,Config.WALLPAPER_NAME);
        if(single!=null&&single.isFile())files.add(0,single);
        for(File f:files)row(f.getName(),"",t("Установить на главный экран.","Set as Home wallpaper."),()->{save(Config.WALLPAPER_CHOICE_KEY,f.getName());back();});
        focus();
    }
    private void startup(){
        begin(t("Запуск","Startup"),t("Приложение после загрузки","App after boot"),false);
        row(on(false),"","",()->{prefs.edit().remove(OpenOnStart.KEY).apply();changed.run();back();});
        android.content.pm.PackageManager pm=host.getPackageManager();
        Intent q=new Intent(Intent.ACTION_MAIN).addCategory(Intent.CATEGORY_LEANBACK_LAUNCHER);
        java.util.HashSet<String> seen=new java.util.HashSet<>();
        for(android.content.pm.ResolveInfo a:pm.queryIntentActivities(q,0)){
            String pkg=a.activityInfo.packageName;
            if(pkg.equals(host.getPackageName())||alternateHome(pkg)||!seen.add(pkg))continue;
            row(a.loadLabel(pm).toString(),"","",()->{OpenOnStart.skipThisBoot(host);save(OpenOnStart.KEY,pkg);back();});
        }focus();
    }
    private void advanced(){
        Config c=Config.load(host);
        begin(t("Память и производительность","Memory & performance"),t("Оценка на момент открытия","Snapshot taken when opened"),false);
        android.app.ActivityManager manager=(android.app.ActivityManager)host.getSystemService(Context.ACTIVITY_SERVICE);
        if(manager!=null){
            android.app.ActivityManager.MemoryInfo memory=new android.app.ActivityManager.MemoryInfo();
            manager.getMemoryInfo(memory);
            row(t("Доступная память","Available memory"),memory.availMem/1048576+" MiB",
                t("Общий объём ОЗУ: ","Total RAM: ")+memory.totalMem/1048576+" MiB",()->{});
        }
        row(t("Анимации","Animations"),on(c.animations),t("Выключи для слабых устройств.","Turn off for slower devices."),()->bool(t("Анимации","Animations"),"animations",c.animations));
        row(t("Расширенные эффекты","Advanced effects"),on(c.advancedEffects),t("Могут увеличить нагрузку на GPU.","May increase GPU load."),()->bool(t("Расширенные эффекты","Advanced effects"),"advanced_effects",c.advancedEffects));
        focus();
    }
    private void recovery(){
        begin(t("Восстановление","Recovery"),t("Оформление и главный экран","Appearance and Home launcher"),false);
        row(t("Сброс оформления","Reset appearance"),"›",t("Вернуть параметры темы. Импортированные фото сохраняются.","Restore theme settings. Imported photos stay."),()->enter(()->{
            begin(t("Сброс оформления","Reset appearance"),t("Фотографии не удаляются","Photos are not deleted"),false);
            row(t("Вернуть настройки темы","Restore theme defaults"),"","",()->{
                SharedPreferences.Editor e=prefs.edit();
                for(String k:KEYS)e.remove(k);
                for(String k:new String[]{"columns",Config.ROWS_BELOW_DOCK_KEY,"animations","advanced_effects",Config.WALLPAPER_CHOICE_KEY,Config.DOCK_OPACITY_KEY,Config.CLOCK_FORMAT_KEY,OpenOnStart.KEY})e.remove(k);
                e.apply();changed.run();back();
            });row(t("Отмена","Cancel"),"","",()->back());focus();
        }));
        row(t("Настройки приставки","Device settings"),"›",t("Открывает системные настройки Android.","Opens Android system settings."),()->open(SystemSettings.intent(host,android.provider.Settings.ACTION_SETTINGS)));
        focus();
    }

    private void downloads(){
        Intent h1r0 = new Intent().setClassName(host, "org.h1r0.tv.launcher.DownloadsActivity");
        if(h1r0.resolveActivity(host.getPackageManager())!=null){open(h1r0);return;}
        Intent androidDownloads = new Intent(android.app.DownloadManager.ACTION_VIEW_DOWNLOADS);
        android.content.ComponentName target = androidDownloads.resolveActivity(host.getPackageManager());
        if(target!=null && !target.getClassName().contains("Stub")){open(androidDownloads);return;}
        Intent browser=host.getPackageManager().getLeanbackLaunchIntentForPackage("com.tcl.browser");
        if(browser!=null){open(browser);return;}
        toast(t("Открой загрузки в установленном браузере","Open downloads in your browser"));
    }

    static final int WIFI_PERMISSION=7602;
    private boolean wifiPage;
    private boolean scanPending;
    private String networkMessage="";
    private android.net.wifi.WifiManager wifiManager(){
        return (android.net.wifi.WifiManager)host.getApplicationContext().getSystemService(Context.WIFI_SERVICE);
    }
    private boolean canScan(){
        return host.checkSelfPermission(android.Manifest.permission.ACCESS_FINE_LOCATION)==android.content.pm.PackageManager.PERMISSION_GRANTED;
    }
    private String ssid(String s){
        if(s==null||"<unknown ssid>".equals(s))return "";
        return s.length()>=2&&s.startsWith("\"")&&s.endsWith("\"")?s.substring(1,s.length()-1):s;
    }
    private String quote(String s){return "\""+s.replace("\\","\\\\").replace("\"","\\\"")+"\"";}
    private void wifi(){
        begin(t("Сеть и Wi-Fi","Network & Wi-Fi"),t("Управление подключением","Manage your connection"),false);
        wifiPage=true;
        android.net.wifi.WifiManager w=wifiManager();
        if(w==null){row(t("Wi-Fi недоступен","Wi-Fi unavailable"),"","",()->{});focus();return;}
        android.net.wifi.WifiInfo info=w.getConnectionInfo();
        String current=info==null?"":ssid(info.getSSID());
        boolean enabled=w.isWifiEnabled();
        row(t("Wi-Fi","Wi-Fi"),on(enabled),t("Отключение Wi-Fi может разорвать соединение с ADB и интернетом.","Turning Wi-Fi off may disconnect ADB and internet."),()->{
            if(android.os.Build.VERSION.SDK_INT>=29){open(SystemSettings.intent(host,android.provider.Settings.ACTION_WIFI_SETTINGS));return;}
            enter(()->{
                begin(t("Изменить состояние Wi-Fi?","Change Wi-Fi state?"),t("Соединение может быть прервано","Connection may be interrupted"),false);
                row(t("Отмена","Cancel"),"","",()->back());
                row(enabled?t("Выключить Wi-Fi","Turn Wi-Fi off"):t("Включить Wi-Fi","Turn Wi-Fi on"),"","",()->{
                    try{networkMessage=w.setWifiEnabled(!enabled)?t("Запрос отправлен","Request sent"):t("Изменение недоступно","Change unavailable");}catch(SecurityException e){networkMessage=t("Нет разрешения","Permission denied");}
                    back();scheduleWifiRefresh();
                });focus();
            });
        });
        boolean connected=info!=null&&info.getSupplicantState()==android.net.wifi.SupplicantState.COMPLETED;
        String connection=current.isEmpty()?(connected?t("Подключено","Connected"):t("Не подключено","Disconnected")):current;
        row(t("Текущая сеть","Current network"),connection,t("Имя сети доступно после разрешения геолокации; данные не отправляются в интернет.","Network name requires location permission; no data is sent online."),()->{if(!canScan())requestWifi();});
        if(connected){
            row(t("Сигнал","Signal"),android.net.wifi.WifiManager.calculateSignalLevel(info.getRssi(),5)+"/4",info.getRssi()+" dBm",()->{});
            row(t("Скорость соединения","Link speed"),info.getLinkSpeed()>0?info.getLinkSpeed()+" Mbps":"—",t("Скорость Wi-Fi между приставкой и роутером, не тест интернета. ","Wi-Fi link rate, not an internet speed test. ")+info.getFrequency()+" MHz",()->{});
        }
        if(!canScan())row(t("Доступ к списку сетей","Network list permission"),t("Разрешить","Allow"),t("Android требует разрешение геолокации для отображения имён Wi-Fi. Выдаётся только по твоему запросу.","Android requires location permission to show Wi-Fi names. Only granted at your request."),this::requestWifi);
        row(t("Обновить сети","Refresh networks"),scanPending?"…":"↻",t("Поиск ближайших сетей по запросу. Android 9 требует разрешение геолокации и включённую геолокацию.","Scan on request. Android 9 requires location permission and location enabled."),this::requestWifi);
        if(enabled&&canScan()){
            try{
                java.util.LinkedHashMap<String,android.net.wifi.ScanResult> unique=new java.util.LinkedHashMap<>();
                List<android.net.wifi.ScanResult> scans=new ArrayList<>(w.getScanResults());
                scans.sort((a,b)->Integer.compare(b.level,a.level));
                for(android.net.wifi.ScanResult s:scans){
                    if(s.SSID==null||s.SSID.isEmpty()||unique.containsKey(s.SSID))continue;
                    unique.put(s.SSID,s);
                    if(unique.size()>=30)break;
                }
                for(android.net.wifi.ScanResult s:unique.values()){
                    final String name=s.SSID;
                    String cap=s.capabilities==null?"":s.capabilities;
                    boolean secure=cap.contains("WPA")||cap.contains("WEP")||cap.contains("SAE")||cap.contains("OWE")||cap.contains("EAP");
                    String val=name.equals(current)?"✓":(secure?t("Защищена","Secured"):t("Открытая","Open"));
                    row(name,val,t("Уровень сигнала: ","Signal: ")+android.net.wifi.WifiManager.calculateSignalLevel(s.level,5)+"/4",()->enter(()->networkDetails(name,cap)));
                }
            }catch(SecurityException e){networkMessage=t("Поиск сетей недоступен","Network scan unavailable");}
        }
        row(t("Расширенные параметры Android","Advanced Android settings"),"›",t("Скрытые сети, корпоративная авторизация, прокси, IP и другие системные параметры.","Hidden networks, enterprise auth, proxy, IP and other system options."),()->open(SystemSettings.intent(host,android.provider.Settings.ACTION_WIFI_SETTINGS)));
        if(!networkMessage.isEmpty())status.setText(networkMessage);
        focus();
    }
    private void requestWifi(){
        if(!canScan()){
            host.requestPermissions(new String[]{android.Manifest.permission.ACCESS_COARSE_LOCATION,android.Manifest.permission.ACCESS_FINE_LOCATION},WIFI_PERMISSION);
            return;
        }
        android.net.wifi.WifiManager w=wifiManager();
        if(w==null||!w.isWifiEnabled()){toast(t("Сначала включи Wi-Fi","Enable Wi-Fi first"));return;}
        if(scanPending)return;
        try{
            android.location.LocationManager loc=(android.location.LocationManager)host.getSystemService(Context.LOCATION_SERVICE);
            if(android.os.Build.VERSION.SDK_INT>=28&&loc!=null&&!loc.isLocationEnabled()){
                toast(t("Включи геолокацию в системных настройках для поиска сетей","Enable location in device settings to scan"));return;
            }
            scanPending=w.startScan();
            networkMessage=scanPending?t("Поиск сетей…","Scanning…"):t("Android ограничил поиск; показаны сохранённые результаты","Scan limited; showing cached results");
            if(wifiPage)redraw();
            if(scanPending)new android.os.Handler(android.os.Looper.getMainLooper()).postDelayed(()->{
                scanPending=false;networkMessage=t("Результаты поиска обновлены, если Android завершил сканирование","Results updated if Android completed the scan");
                if(wifiPage&&!host.isFinishing()&&!host.isDestroyed())redraw();
            },3500);
        }catch(SecurityException e){toast(t("Нет разрешения на поиск сетей","Scan permission denied"));}
    }
    void wifiPermissionResult(){if(canScan())requestWifi();else toast(t("Без разрешения список сетей недоступен","Permission required to list networks"));}
    private void scheduleWifiRefresh(){
        new android.os.Handler(android.os.Looper.getMainLooper()).postDelayed(()->{
            if(wifiPage&&!host.isFinishing()&&!host.isDestroyed())redraw();
        },1800);
    }
    private void networkDetails(String name,String cap){
        begin(name,t("Подключение к сети","Connect to network"),false);
        android.net.wifi.WifiManager w=wifiManager();
        int saved=-1;
        try{
            List<android.net.wifi.WifiConfiguration> list=w==null?null:w.getConfiguredNetworks();
            if(list!=null)for(android.net.wifi.WifiConfiguration c:list)if(name.equals(ssid(c.SSID))){saved=c.networkId;break;}
        }catch(SecurityException ignored){}
        final int id=saved;
        boolean psk=cap.contains("PSK")&&!cap.contains("EAP")&&!cap.contains("WEP");
        boolean openNetwork=!cap.contains("WPA")&&!cap.contains("WEP")&&!cap.contains("SAE")&&!cap.contains("OWE")&&!cap.contains("EAP");
        if(android.os.Build.VERSION.SDK_INT<=28&&w!=null&&w.isWifiEnabled()){
            if(id>=0||openNetwork)row(t("Подключиться","Connect"),"›",t("Переключение сети может прервать ADB. Нажми OK для подтверждения.","Switching networks can interrupt ADB. Press OK to confirm."),()->connectWifi(name,id,null,false));
            else if(psk)row(t("Ввести пароль","Enter password"),"›",t("Пароль используется только для подключения через Android.","Password is used only for Android's connection."),()->enter(()->passwordPage(name)));
        }
        row(t("Расширенные настройки Android","Android advanced settings"),"›",t("Другие типы защиты и расширенные параметры.","Other security modes and advanced options."),()->open(SystemSettings.intent(host,android.provider.Settings.ACTION_WIFI_SETTINGS)));
        focus();
    }
    private void passwordPage(String name){
        begin(name,t("Пароль Wi-Fi","Wi-Fi password"),false);
        android.widget.EditText password=new android.widget.EditText(host);
        password.setSingleLine(true);password.setInputType(android.text.InputType.TYPE_CLASS_TEXT|android.text.InputType.TYPE_TEXT_VARIATION_PASSWORD);
        password.setHint(t("Введи пароль","Enter password"));password.setTextColor(0xFFFFFFFF);password.setHintTextColor(0xFFB2BED2);
        password.setBackground(tile(false));password.setPadding(dp(14),dp(8),dp(14),dp(8));
        password.setSaveEnabled(false);password.setImportantForAutofill(View.IMPORTANT_FOR_AUTOFILL_NO);
        left.addView(password,new LinearLayout.LayoutParams(-1,dp(52)));
        row(t("Подключиться","Connect"),"›",t("Подтверждает переключение сети. Пароль не записывается в настройки H1R0.","Confirms the switch. Password is not stored by H1R0."),()->{
            String secret=password.getText().toString();
            if(secret.length()<8||secret.length()>63){toast(t("Пароль WPA2 должен содержать 8–63 символа","WPA2 password must be 8–63 characters"));return;}
            password.setText("");connectWifi(name,-1,secret,true);
        });
        password.requestFocus();
    }
    private void connectWifi(String name,int saved,String password,boolean psk){
        android.net.wifi.WifiManager w=wifiManager();
        if(w==null||android.os.Build.VERSION.SDK_INT>=29)return;
        int id=saved;boolean added=false;
        try{
            if(id<0){
                android.net.wifi.WifiConfiguration cfg=new android.net.wifi.WifiConfiguration();
                cfg.SSID=quote(name);
                if(psk){cfg.allowedKeyManagement.set(android.net.wifi.WifiConfiguration.KeyMgmt.WPA_PSK);cfg.preSharedKey=quote(password);}
                else cfg.allowedKeyManagement.set(android.net.wifi.WifiConfiguration.KeyMgmt.NONE);
                id=w.addNetwork(cfg);added=id>=0;
            }
            boolean requested=id>=0&&w.enableNetwork(id,true);
            if(requested){w.reconnect();networkMessage=t("Подключение запрошено. Проверь текущую сеть.","Connection requested. Check current network.");}
            else{if(added)w.removeNetwork(id);networkMessage=t("Подключение не запущено","Connection could not be started");}
        }catch(SecurityException e){networkMessage=t("Android запретил изменение сети","Android denied network change");}
        // Return to network page; no passwords, automatic Wi-Fi switches, or network logging.
        while(!wifiPage&&!parents.isEmpty())back();
        if(wifiPage){redraw();scheduleWifiRefresh();}else toast(networkMessage);
    }

    private void open(Intent intent){try{host.startActivity(intent);}catch(Exception e){toast(t("Недоступно на этой приставке","Not available on this device"));}}
    private void pick(String title,String[] names,String[] values,String current,java.util.function.Consumer<String> action){
        enter(()->{
            begin(title,t("Выбери значение","Choose a value"),false);
            for(int i=0;i<names.length;i++){final String v=values[i];
                row(names[i],v.equals(current)?"✓":"",t("Нажми OK для применения","Press OK to apply"),()->{action.accept(v);back();});}
            focus();
        });
    }
    private void number(String title,String key,int[] values,String[] labels,int current){
        String[] v=new String[values.length];for(int i=0;i<v.length;i++)v[i]=String.valueOf(values[i]);
        pick(title,labels,v,String.valueOf(current),x->save(key,Integer.parseInt(x)));
    }
    private void bool(String title,String key,boolean current){
        pick(title,new String[]{on(false),on(true)},new String[]{"false","true"},String.valueOf(current),x->{
            boolean value=Boolean.parseBoolean(x);
            if("animations".equals(key)&&!value)prefs.edit().putBoolean("advanced_effects",false).apply();
            save(key,value);
        });
    }
    private String modeName(String mode){
        switch(mode){case "black":return t("Чёрный","Black");case "glow":return t("Часы и свечение","Clock & glow");case "home":return t("Обои","Wallpaper");default:return t("Галерея","Gallery");}
    }
    void screensaver(){
        Config c=Config.load(host);
        String mode=prefs.getString(MODE,"gallery");
        begin(t("Заставка","Screensaver"),t("Оформление в режиме ожидания","Customize idle appearance"),false);
        row(t("Предпросмотр","Preview"),"▶",t("Открывает выбранную заставку на весь экран. Любая клавиша — выход.","Full-screen preview. Any key exits."),()->host.startActivity(new Intent(host,ClockActivity.class)));
        row(t("Запуск после бездействия","Idle timeout"),minutes(c.homeIdleClockMinutes),t("Автоматически запускается только с главного экрана.","Automatically starts from Home only."),()->number(t("Запуск через","Start after"),IDLE,new int[]{0,1,3,5,10,15,30},new String[]{on(false),minutes(1),minutes(3),minutes(5),minutes(10),minutes(15),minutes(30)},c.homeIdleClockMinutes));
        row(t("Стиль заставки","Screensaver style"),modeName(mode),t("Фото, часы со свечением, чёрный фон или обои.","Photos, glowing clock, black or Home wallpaper."),()->pick(t("Стиль","Style"),new String[]{modeName("gallery"),modeName("glow"),modeName("black"),modeName("home")},new String[]{"gallery","glow","black","home"},mode,x->save(MODE,x)));
        row(t("Галерея заставок","Screensaver gallery"),"›",t("Встроенные и свои фотографии. Выбери одну или слайд-шоу.","Built-in and custom photos. Choose one or slideshow."),()->enter(this::gallery));
        row(t("Добавить своё фото","Import your photo"),"+",t("Выбор изображения через файловый менеджер Android.","Choose a picture using Android's file picker."),this::importPhoto);
        row(t("Интервал смены фото","Photo interval"),minutes(prefs.getInt(INTERVAL,3)),t("Время показа каждой фотографии.","Time each photo is displayed."),()->number(t("Интервал","Interval"),INTERVAL,new int[]{1,3,5,10,15},new String[]{minutes(1),minutes(3),minutes(5),minutes(10),minutes(15)},prefs.getInt(INTERVAL,3)));
        String order=prefs.getString(ORDER,"shuffle");
        row(t("Порядок фотографий","Photo order"),"shuffle".equals(order)?t("Случайный","Shuffle"):t("По очереди","Sequential"),t("Порядок в слайд-шоу.","Slideshow order."),()->pick(t("Порядок","Order"),new String[]{t("Случайный","Shuffle"),t("По очереди","Sequential")},new String[]{"shuffle","sequential"},order,x->save(ORDER,x)));
        row(t("Затемнение","Dimming"),percent(prefs.getInt(DIM,15)),t("Снизить яркость фотографии.","Reduce photo brightness."),()->number(t("Затемнение","Dimming"),DIM,new int[]{0,15,30,50,70},new String[]{"0%","15%","30%","50%","70%"},prefs.getInt(DIM,15)));
        row(t("Показывать часы","Show clock"),on(prefs.getBoolean(CLOCK,true)),t("Часы и дата поверх заставки.","Clock and date over the screensaver."),()->bool(t("Часы","Clock"),CLOCK,prefs.getBoolean(CLOCK,true)));
        row(t("Системная заставка","System screensaver"),"›",t("Выбор заставки для всей системы через Android.","Choose the system-wide screensaver in Android."),()->open(new Intent(android.provider.Settings.ACTION_DREAM_SETTINGS)));
        focus();
    }
    void previews(){
        Config c=Config.load(host);
        begin(t("Приложения и предпросмотр","Apps & previews"),t("Оформление Top Shelf и карточек","Top Shelf and tile appearance"),false);
        row(t("Верхняя панель Top Shelf","Top Shelf"),on(c.cinematicHome),t("Показывает оформление выбранного приложения. Не живые видеорекомендации.","Shows the selected app's artwork, not live video recommendations."),()->bool("Top Shelf",PREVIEW,c.cinematicHome));
        row(t("Яркость изображения","Artwork intensity"),percent(c.cinematicArt),t("Насыщенность изображения верхней панели.","Top Shelf artwork intensity."),()->number(t("Яркость","Intensity"),ART,new int[]{0,25,50,65,80,100},new String[]{"0%","25%","50%","65%","80%","100%"},c.cinematicArt));
        row(t("Затемнение панели","Shelf shading"),percent(c.cinematicScrim),t("Читаемость текста на ярком фоне.","Improve title readability."),()->number(t("Затемнение","Shading"),SCRIM,new int[]{0,25,50,75,100},new String[]{"0%","25%","50%","75%","100%"},c.cinematicScrim));
        row(t("Единый стиль карточек","Uniform tiles"),on(c.uniformTiles),t("Иконки на цветных карточках вместо оригинальных баннеров.","Icons on tinted cards instead of app banners."),()->bool(t("Карточки","Tiles"),UNIFORM,c.uniformTiles));
        row(t("Подписи приложений","App names"),on(c.alwaysShowNames),t("Названия под каждой плиткой.","Names beneath all tiles."),()->bool(t("Подписи","Names"),NAMES,c.alwaysShowNames));
        focus();
    }
    static synchronized File directory(Context c){
        File dir=new File(c.getFilesDir(),"h1r0-gallery");
        if(!dir.isDirectory()&&!dir.mkdirs())return dir;
        try{
            String[] assets=c.getAssets().list("h1r0-gallery");
            if(assets!=null)for(String name:assets){
                if(!name.endsWith(".jpg"))continue;
                File dest=new File(dir,name);
                if(dest.isFile()&&dest.length()>0)continue;
                File tmp=new File(dir,name+".tmp");
                try(InputStream in=c.getAssets().open("h1r0-gallery/"+name);FileOutputStream out=new FileOutputStream(tmp)){
                    byte[] buf=new byte[16384];int n;while((n=in.read(buf))!=-1)out.write(buf,0,n);
                }
                if(!tmp.renameTo(dest))tmp.delete();
            }
        }catch(Exception ignored){}
        return dir;
    }
    static List<File> pictures(Context c){return WallpaperRotation.images(directory(c));}
    static Bitmap thumb(File f,int max){
        BitmapFactory.Options o=new BitmapFactory.Options();o.inJustDecodeBounds=true;
        BitmapFactory.decodeFile(f.getPath(),o);
        if(o.outWidth<=0||o.outHeight<=0)return null;
        int n=1;while(Math.max(o.outWidth/n,o.outHeight/n)>max&&n<65536)n*=2;
        o.inSampleSize=n;o.inJustDecodeBounds=false;o.inPreferredConfig=Bitmap.Config.RGB_565;
        try{return BitmapFactory.decodeFile(f.getPath(),o);}catch(RuntimeException|OutOfMemoryError e){return null;}
    }
    private int dp(int n){return Math.round(n*host.getResources().getDisplayMetrics().density);}

    private String photoName(File f){
        String name=f.getName();
        String[] ruNames={"Рассвет над Северной Европой","Ночная Скандинавия","Красное и зелёное сияние","Орбитальный закат","Нил ночью","Сияние и Луна над Москвой","Млечный Путь","Южное сияние","Северо-Восточная Европа","Сияние над Канадой"};
        String[] enNames={"Northern Europe sunrise","Scandinavia at night","Red and green aurora","Orbital sunset","Nile at night","Moscow aurora and Moon","Airglow and Milky Way","Southern aurora","Northeastern Europe","Aurora over Canada"};
        if(name.matches("[0-9]{2}-.*"))try{int n=Integer.parseInt(name.substring(0,2))-1;if(n>=0&&n<10)return ru()?ruNames[n]:enNames[n];}catch(Exception ignored){}
        if(name.startsWith("custom-"))return t("Моё фото","My photo")+" "+name.substring(7,Math.min(13,name.length()));
        return name;
    }
    private void photoInto(ImageView view,File f,int size){
        final Object request=new Object();
        final int generation=imagePage;
        final String key=f.getAbsolutePath()+":"+f.lastModified();
        view.setTag(request);view.setImageDrawable(null);
        Bitmap existing=size==400?thumbnails.get(key):null;
        if(existing!=null){view.setImageBitmap(existing);return;}
        imageWorker.execute(()->{
            Bitmap bitmap=thumb(f,size);
            if(bitmap==null)return;
            host.runOnUiThread(()->{
                if(generation!=imagePage || view.getTag()!=request || !view.isAttachedToWindow()){
                    bitmap.recycle();return;
                }
                if(size==400)thumbnails.put(key,bitmap);
                view.setImageBitmap(bitmap);
            });
        });
    }
    private void gallery(){
        List<File> files=pictures(host);
        begin(t("Галерея заставок","Screensaver gallery"),t("Космос · Собственные фотографии","Space · Your photos"),true);
        galleryPage=true;
        // Replace scrolling list with a bounded, recycled three-column grid.
        LinearLayout body=(LinearLayout)shell.getChildAt(3);
        body.removeAllViews();
        LinearLayout area=new LinearLayout(host);area.setOrientation(LinearLayout.VERTICAL);
        body.addView(area,new LinearLayout.LayoutParams(-1,-1));
        LinearLayout actions=new LinearLayout(host);area.addView(actions,new LinearLayout.LayoutParams(-1,dp(48)));
        String chosen=prefs.getString(PICK,"all");boolean active="gallery".equals(prefs.getString(MODE,"gallery"));
        TextView all=action(t("Все фото · слайд-шоу","All photos · slideshow")+(active&&"all".equals(chosen)?"  ✓":""),()->{save(MODE,"gallery");save(PICK,"all");redraw();});
        TextView add=action(t("+ Добавить фото","+ Import photo"),this::importPhoto);
        actions.addView(all,new LinearLayout.LayoutParams(0,-1,1));LinearLayout.LayoutParams ap=new LinearLayout.LayoutParams(0,-1,1);ap.leftMargin=dp(12);actions.addView(add,ap);
        android.widget.GridView grid=new android.widget.GridView(host);grid.setNumColumns(3);
        grid.setHorizontalSpacing(dp(12));grid.setVerticalSpacing(dp(10));grid.setStretchMode(android.widget.GridView.STRETCH_COLUMN_WIDTH);
        grid.setSelector(shape(0x11FFFFFF,0xFFFFFFFF,10));grid.setDrawSelectorOnTop(true);
        grid.setClipToPadding(false);grid.setPadding(dp(2),dp(10),dp(2),dp(5));
        area.addView(grid,new LinearLayout.LayoutParams(-1,0,1));
        grid.setAdapter(new android.widget.BaseAdapter(){
            public int getCount(){return files.size();} public Object getItem(int i){return files.get(i);} public long getItemId(int i){return i;}
            public View getView(int i,View old,ViewGroup parent){
                LinearLayout card;
                if(old instanceof LinearLayout)card=(LinearLayout)old;
                else{
                    card=new LinearLayout(host);card.setOrientation(LinearLayout.VERTICAL);
                    card.setPadding(dp(6),dp(6),dp(6),dp(6));card.setBackground(shape(0xFF1C2331,0,10));
                    ImageView picture=new ImageView(host);picture.setScaleType(ImageView.ScaleType.CENTER_CROP);
                    card.addView(picture,new LinearLayout.LayoutParams(-1,dp(100)));
                    TextView text=label("",14,0xFFF1F4FA);text.setSingleLine(true);text.setEllipsize(android.text.TextUtils.TruncateAt.END);
                    text.setPadding(dp(5),dp(7),dp(5),dp(3));card.addView(text);
                }
                File f=files.get(i);
                photoInto((ImageView)card.getChildAt(0),f,400);
                ((TextView)card.getChildAt(1)).setText((active&&chosen.equals(f.getName())?"✓  ":"")+photoName(f));
                card.setContentDescription(photoName(f));return card;
            }
        });
        grid.setOnItemClickListener((p,v,i,id)->{gallerySelection=i;enter(()->photo(files.get(i)));});
        if(gallerySelection>=0&&!files.isEmpty()){
            grid.setSelection(Math.min(gallerySelection,files.size()-1));grid.requestFocus();
        }else all.requestFocus();
    }
    private TextView action(String title,Runnable run){
        TextView b=label(title,16,0xFFFFFFFF);b.setGravity(android.view.Gravity.CENTER);
        b.setBackground(tile(false));b.setFocusable(true);b.setClickable(true);b.setOnClickListener(v->run.run());return b;
    }
    private void photo(File f){
        begin(photoName(f),t("Предпросмотр фотографии","Photo preview"),true);
        LinearLayout body=(LinearLayout)shell.getChildAt(3);body.removeAllViews();
        LinearLayout content=new LinearLayout(host);content.setOrientation(LinearLayout.VERTICAL);
        body.addView(content,new LinearLayout.LayoutParams(-1,-1));
        ImageView img=new ImageView(host);img.setScaleType(ImageView.ScaleType.FIT_CENTER);
        content.addView(img,new LinearLayout.LayoutParams(-1,0,1));
        photoInto(img,f,1280);
        LinearLayout buttons=new LinearLayout(host);LinearLayout.LayoutParams bp=new LinearLayout.LayoutParams(-1,dp(47));bp.topMargin=dp(10);content.addView(buttons,bp);
        TextView use=action(t("Установить","Use"),()->{save(MODE,"gallery");save(PICK,f.getName());back();});
        buttons.addView(use,new LinearLayout.LayoutParams(0,-1,1));
        TextView preview=action(t("На весь экран","Full screen"),()->{
            // Preview the photo without writing any setting; Back restores this page.
            enter(()->{
                nextImagePage();
                android.widget.FrameLayout fullscreen=new android.widget.FrameLayout(host);fullscreen.setBackgroundColor(0xFF000000);
                ImageView full=new ImageView(host);full.setScaleType(ImageView.ScaleType.FIT_CENTER);
                fullscreen.addView(full,new android.widget.FrameLayout.LayoutParams(-1,-1));
                full.setFocusable(true);full.setOnClickListener(v->back());host.setContentView(fullscreen);full.requestFocus();
                photoInto(full,f,1920);
            });
        });LinearLayout.LayoutParams p=new LinearLayout.LayoutParams(0,-1,1);p.leftMargin=dp(10);buttons.addView(preview,p);
        if(f.getName().startsWith("custom-")){
            TextView del=action(t("Удалить копию","Delete copy"),()->enter(()->{
                begin(t("Удалить фотографию?","Delete photo?"),t("Оригинал не затрагивается","Original is untouched"),false);
                row(t("Удалить импортированную копию","Delete imported copy"),"","",()->{
                    if(f.delete()){
                        if(f.getName().equals(prefs.getString(PICK,"all")))save(PICK,"all");
                        if(!parents.isEmpty())parents.pop();back();
                    }else toast(t("Не удалось удалить","Could not delete"));
                });row(t("Отмена","Cancel"),"","",()->back());focus();
            }));LinearLayout.LayoutParams d=new LinearLayout.LayoutParams(0,-1,1);d.leftMargin=dp(10);buttons.addView(del,d);
        }
        use.requestFocus();
    }
    private void importPhoto(){
        Intent intent=new Intent(Intent.ACTION_OPEN_DOCUMENT).addCategory(Intent.CATEGORY_OPENABLE).setType("image/*");
        try{host.startActivityForResult(intent,IMPORT);}catch(Exception e){
            Intent fallback=new Intent(Intent.ACTION_GET_CONTENT).setType("image/*");
            try{host.startActivityForResult(fallback,IMPORT);}catch(Exception e2){toast(t("Установи файловый менеджер с выбором изображений","Install a file manager with an image picker"));}
        }
    }
    void imported(Uri uri){
        if(uri==null)return;
        Context c=host.getApplicationContext();
        new Thread(()->{
            File tmp=null;Bitmap bitmap=null;String error=null;File dest=null;
            try{
                File dir=directory(c);
                if(WallpaperRotation.images(dir).size()>=40)throw new java.io.IOException("Gallery limit");
                BitmapFactory.Options o=new BitmapFactory.Options();o.inJustDecodeBounds=true;
                try(InputStream in=c.getContentResolver().openInputStream(uri)){BitmapFactory.decodeStream(in,null,o);}
                if(o.outWidth<=0||o.outHeight<=0||o.outWidth>32000||o.outHeight>32000)throw new java.io.IOException("Invalid image");
                int sample=1;while(Math.max(o.outWidth/sample,o.outHeight/sample)>1920)sample*=2;
                o.inJustDecodeBounds=false;o.inSampleSize=sample;o.inPreferredConfig=Bitmap.Config.RGB_565;
                try(InputStream in=c.getContentResolver().openInputStream(uri)){bitmap=BitmapFactory.decodeStream(in,null,o);}
                if(bitmap==null)throw new java.io.IOException("Decode failed");
                dest=new File(dir,"custom-"+java.util.UUID.randomUUID()+".jpg");
                tmp=new File(dir,dest.getName()+".tmp");
                try(FileOutputStream out=new FileOutputStream(tmp)){if(!bitmap.compress(Bitmap.CompressFormat.JPEG,88,out))throw new java.io.IOException("Write failed");}
                if(!tmp.renameTo(dest))throw new java.io.IOException("Rename failed");
            }catch(Exception|OutOfMemoryError e){error=e.getMessage()==null?"Import failed":e.getMessage();}
            finally{if(bitmap!=null)bitmap.recycle();if(tmp!=null)tmp.delete();}
            final String result=error;
            host.runOnUiThread(()->{if(host.isFinishing()||host.isDestroyed())return;
                toast(result==null?t("Фото добавлено","Photo imported"):t("Импорт не удался: ","Import failed: ")+result);
                if(result==null){if(galleryPage)redraw();else enter(this::gallery);}
            });
        },"h1-photo-import").start();
    }
    private void toast(String text){if(status!=null)status.setText(text);else Toast.makeText(host,text,Toast.LENGTH_LONG).show();}
}
