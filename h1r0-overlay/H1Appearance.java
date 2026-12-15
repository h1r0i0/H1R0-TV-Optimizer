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
    private TextView hint, status;
    private ImageView sample;
    private String screenTitle="";
    private final java.util.IdentityHashMap<Runnable,String> focusByPage=new java.util.IdentityHashMap<>();
    private String focusedLabel="";
    private boolean galleryPage;
    private View first;
    
    private final android.util.LruCache<String,Bitmap> thumbnails=new android.util.LruCache<String,Bitmap>(1536*1024){
        @Override protected int sizeOf(String k,Bitmap b){return b.getAllocationByteCount();}
    };
    void start(){parents.clear();focusByPage.clear();page=this::root;root();}
    boolean back(){
        if(parents.isEmpty())return false;
        page=parents.pop();page.run();return true;
    }
    private void enter(Runnable next){if(page!=null){focusByPage.put(page,focusedLabel);parents.push(page);}page=next;next.run();}
    private void redraw(){if(page!=null)page.run();}
    private android.graphics.drawable.GradientDrawable shape(int color,int edge,int radius){
        android.graphics.drawable.GradientDrawable d=new android.graphics.drawable.GradientDrawable();
        d.setColor(color);d.setCornerRadius(dp(radius));if(edge!=0)d.setStroke(dp(2),edge);return d;
    }
    private android.graphics.drawable.StateListDrawable tile(boolean selected){
        android.graphics.drawable.StateListDrawable d=new android.graphics.drawable.StateListDrawable();
        d.addState(new int[]{android.R.attr.state_focused},shape(0xFF414B60,0xFFF3F5FF,12));
        d.addState(new int[]{android.R.attr.state_pressed},shape(0xFF515C73,0xFFFFFFFF,12));
        d.addState(new int[]{},shape(selected?0xFF303A50:0xFF1C2331,selected?0xFF7785A0:0,12));
        return d;
    }
    private TextView label(String value,int sp,int color){
        TextView v=new TextView(host);v.setText(value);v.setTextColor(color);v.setTextSize(sp);
        v.setFontFeatureSettings("kern");return v;
    }
    private void begin(String title,String subtitle,boolean wide){
        first=null; focusedLabel=""; screenTitle=title; galleryPage=false;
        shell=new LinearLayout(host);shell.setOrientation(LinearLayout.VERTICAL);
        shell.setBackground(new android.graphics.drawable.GradientDrawable(
          android.graphics.drawable.GradientDrawable.Orientation.TL_BR,new int[]{0xFF171E30,0xFF090C14}));
        shell.setPadding(dp(42),dp(25),dp(42),dp(20));
        TextView brand=label("H1R0  /  TV",12,0xFF9CAAC4);brand.setLetterSpacing(0.18f);
        shell.addView(brand);
        TextView heading=label(title,30,0xFFFFFFFF);shell.addView(heading);
        TextView sub=label(subtitle,14,0xFFB2BED2);shell.addView(sub);
        LinearLayout body=new LinearLayout(host);
        LinearLayout.LayoutParams bodyParams=new LinearLayout.LayoutParams(-1,0,1);bodyParams.topMargin=dp(18);
        shell.addView(body,bodyParams);
        android.widget.ScrollView scroll=new android.widget.ScrollView(host);
        scroll.setFillViewport(false);scroll.setVerticalScrollBarEnabled(false);
        left=new LinearLayout(host);left.setOrientation(LinearLayout.VERTICAL);
        scroll.addView(left,new android.widget.ScrollView.LayoutParams(-1,-2));
        body.addView(scroll,new LinearLayout.LayoutParams(0,-1,wide?1f:1.55f));
        detail=new LinearLayout(host);detail.setOrientation(LinearLayout.VERTICAL);
        detail.setPadding(dp(22),dp(18),dp(22),dp(18));detail.setBackground(shape(0x99222B3D,0x334B5972,18));
        LinearLayout.LayoutParams side=new LinearLayout.LayoutParams(0,-1,1f);side.leftMargin=dp(22);
        if(!wide)body.addView(detail,side);
        TextView sideTitle=label(t("ПОДРОБНОСТИ","DETAILS"),12,0xFF9CAAC4);sideTitle.setLetterSpacing(0.12f);detail.addView(sideTitle);
        hint=label("",19,0xFFE7ECF5);hint.setPadding(0,dp(16),0,0);detail.addView(hint);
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
        item.setPadding(dp(16),dp(5),dp(14),dp(5));item.setBackground(tile(false));
        item.setFocusable(true);item.setClickable(true);item.setTag(name);item.setContentDescription(name+" "+value);
        TextView title=label(name,17,0xFFF4F6FC);title.setMaxLines(2);
        item.addView(title,new LinearLayout.LayoutParams(0,-2,1));
        if(!value.isEmpty()){TextView val=label(value,14,0xFFBDC9E0);val.setMaxLines(2);
            val.setGravity(android.view.Gravity.END);item.addView(val,new LinearLayout.LayoutParams(dp(108),-2));}
        LinearLayout.LayoutParams lp=new LinearLayout.LayoutParams(-1,dp(49));lp.bottomMargin=dp(7);
        left.addView(item,lp);if(first==null)first=item;
        item.setOnFocusChangeListener((v,on)->{if(on){focusedLabel=name;hint.setText(name+"\n\n"+desc);showSample(name);}});
        item.setOnClickListener(v->action.run());
    }
    private void showSample(String name){
        if(sample==null)return;
        sample.setImageDrawable(null);
        sample.setVisibility(View.GONE);
        String combined=screenTitle+" "+name;
        if(combined.contains(t("Застав","Screensaver")) || combined.contains(t("Галере","gallery"))){
            List<File> images=pictures(host);
            File f=WallpaperRotation.find(images,prefs.getString(PICK,"all"));
            if(f==null&&!images.isEmpty())f=images.get(0);
            if(f!=null){sample.setImageBitmap(cached(f));sample.setVisibility(View.VISIBLE);}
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
        row(t("Главный экран","Home screen"),"›",t("Размер плиток, док, часы, порядок приложений и обои.","Tiles, dock, clock, order and wallpaper."),()->enter(this::home));
        row(t("Заставка и галерея","Screensaver & gallery"),"›",t("Фотографии, время бездействия, часы и полноэкранный просмотр.","Photos, idle timer, clock and full-screen preview."),()->enter(this::screensaver));
        row(t("Приложения и предпросмотр","Apps & previews"),"›",t("Top Shelf, яркость, затемнение и стиль карточек.","Top Shelf, artwork, shading and tiles."),()->enter(this::previews));
        row(t("Дополнительно","Advanced"),"›",t("Анимации, восстановление оформления и системные настройки.","Animations, appearance reset and system settings."),()->enter(this::advanced));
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
            if(pkg.equals(host.getPackageName())||!seen.add(pkg))continue;
            row(a.loadLabel(pm).toString(),"","",()->{OpenOnStart.skipThisBoot(host);save(OpenOnStart.KEY,pkg);back();});
        }focus();
    }
    private void advanced(){
        Config c=Config.load(host);
        begin(t("Дополнительно","Advanced"),t("Производительность и система","Performance and system"),false);
        row(t("Анимации","Animations"),on(c.animations),t("Выключи для слабых устройств.","Turn off for slower devices."),()->bool(t("Анимации","Animations"),"animations",c.animations));
        row(t("Расширенные эффекты","Advanced effects"),on(c.advancedEffects),t("Могут увеличить нагрузку на GPU.","May increase GPU load."),()->bool(t("Расширенные эффекты","Advanced effects"),"advanced_effects",c.advancedEffects));
        row(t("Сброс оформления","Reset appearance"),"›",t("Вернуть параметры темы. Импортированные фото сохраняются.","Restore theme settings. Imported photos stay."),()->enter(()->{
            begin(t("Сброс оформления","Reset appearance"),t("Фотографии не удаляются","Photos are not deleted"),false);
            row(t("Вернуть настройки темы","Restore theme defaults"),"","",()->{
                SharedPreferences.Editor e=prefs.edit();
                for(String k:KEYS)e.remove(k);
                for(String k:new String[]{"columns",Config.ROWS_BELOW_DOCK_KEY,"animations","advanced_effects",Config.WALLPAPER_CHOICE_KEY,Config.DOCK_OPACITY_KEY,Config.CLOCK_FORMAT_KEY,OpenOnStart.KEY})e.remove(k);
                e.apply();changed.run();back();
            });row(t("Отмена","Cancel"),"","",()->back());focus();
        }));
        row(t("Главный лаунчер Android","Android default launcher"),"›",t("Открывает системный выбор главного экрана.","Opens Android's Home selection."),()->open(new Intent(host,HomeSettingsActivity.class)));
        row(t("Настройки приставки","Device settings"),"›",t("Открывает системные настройки Android.","Opens Android system settings."),()->open(SystemSettings.intent(host,android.provider.Settings.ACTION_SETTINGS)));
        focus();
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
    private Bitmap cached(File f){
        String key=f.getAbsolutePath()+":"+f.lastModified();Bitmap b=thumbnails.get(key);
        if(b==null){b=thumb(f,400);if(b!=null)thumbnails.put(key,b);}return b;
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
                ((ImageView)card.getChildAt(0)).setImageBitmap(cached(f));
                ((TextView)card.getChildAt(1)).setText((active&&chosen.equals(f.getName())?"✓  ":"")+photoName(f));
                card.setContentDescription(photoName(f));return card;
            }
        });
        grid.setOnItemClickListener((p,v,i,id)->enter(()->photo(files.get(i))));
        all.requestFocus();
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
        ImageView img=new ImageView(host);img.setScaleType(ImageView.ScaleType.FIT_CENTER);img.setImageBitmap(thumb(f,1280));
        content.addView(img,new LinearLayout.LayoutParams(-1,0,1));
        LinearLayout buttons=new LinearLayout(host);LinearLayout.LayoutParams bp=new LinearLayout.LayoutParams(-1,dp(47));bp.topMargin=dp(10);content.addView(buttons,bp);
        TextView use=action(t("Установить","Use"),()->{save(MODE,"gallery");save(PICK,f.getName());back();});
        buttons.addView(use,new LinearLayout.LayoutParams(0,-1,1));
        TextView preview=action(t("На весь экран","Full screen"),()->{
            // Preview the photo without writing any setting; Back restores this page.
            enter(()->{
                android.widget.FrameLayout fullscreen=new android.widget.FrameLayout(host);fullscreen.setBackgroundColor(0xFF000000);
                ImageView full=new ImageView(host);full.setScaleType(ImageView.ScaleType.FIT_CENTER);full.setImageBitmap(thumb(f,1920));
                fullscreen.addView(full,new android.widget.FrameLayout.LayoutParams(-1,-1));
                full.setFocusable(true);full.setOnClickListener(v->back());host.setContentView(fullscreen);full.requestFocus();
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
