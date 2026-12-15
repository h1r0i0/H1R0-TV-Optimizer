package com.gathin.tvhome;

import android.app.Activity;
import android.app.AlertDialog;
import android.content.Context;
import android.content.Intent;
import android.content.SharedPreferences;
import android.graphics.Bitmap;
import android.graphics.BitmapFactory;
import android.net.Uri;
import android.view.View;
import android.view.ViewGroup;
import android.widget.ArrayAdapter;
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
    private void options(String title,String[] names,java.util.function.IntConsumer action){
        new AlertDialog.Builder(host).setTitle(title).setItems(names,(d,i)->action.accept(i))
            .setNegativeButton(android.R.string.cancel,null).show();
    }
    private void number(String title,String key,int[] values,String[] labels,int current){
        int selected=-1;for(int i=0;i<values.length;i++)if(values[i]==current)selected=i;
        new AlertDialog.Builder(host).setTitle(title).setSingleChoiceItems(labels,selected,(d,i)->{
            save(key,values[i]);d.dismiss();
        }).setNegativeButton(android.R.string.cancel,null).show();
    }
    private void bool(String title,String key,boolean current){
        new AlertDialog.Builder(host).setTitle(title).setSingleChoiceItems(
          new String[]{t("Выкл.","Off"),t("Вкл.","On")},current?1:0,(d,i)->{save(key,i==1);d.dismiss();})
          .setNegativeButton(android.R.string.cancel,null).show();
    }
    void screensaver(){
        Config c=Config.load(host);
        options(t("Заставка","Screensaver"),new String[]{
          t("Запуск после бездействия","Idle timeout"),
          t("Стиль заставки","Screensaver style"),
          t("Галерея заставок","Screensaver gallery"),
          t("Добавить своё фото","Import your photo"),
          t("Интервал смены фотографий","Photo interval"),
          t("Порядок фотографий","Photo order"),
          t("Затемнение","Photo dimming"),
          t("Показывать часы","Show clock"),
          t("Предпросмотр заставки","Preview screensaver"),
          t("Системная заставка Android","Android screensaver settings")},i->{
          switch(i){
            case 0:number(t("Запуск через","Start after"),IDLE,new int[]{0,1,3,5,10,15,30},
                new String[]{t("Выкл.","Off"),"1 min","3 min","5 min","10 min","15 min","30 min"},c.homeIdleClockMinutes);break;
            case 1:options(t("Стиль","Style"),new String[]{t("Галерея","Gallery"),t("Часы и свечение","Clock and glow"),t("Чёрный фон","Black"),t("Как на главном экране","Home wallpaper")},j->save(MODE,new String[]{"gallery","glow","black","home"}[j]));break;
            case 2:gallery();break;
            case 3:importPhoto();break;
            case 4:number(t("Смена фото","Photo interval"),INTERVAL,new int[]{1,3,5,10,15},new String[]{"1 min","3 min","5 min","10 min","15 min"},prefs.getInt(INTERVAL,3));break;
            case 5:options(t("Порядок","Order"),new String[]{t("Случайный","Shuffle"),t("По очереди","Sequential")},j->save(ORDER,j==0?"shuffle":"sequential"));break;
            case 6:number(t("Затемнение","Dimming"),DIM,new int[]{0,15,30,50,70},new String[]{"0%","15%","30%","50%","70%"},prefs.getInt(DIM,15));break;
            case 7:bool(t("Часы","Clock"),CLOCK,prefs.getBoolean(CLOCK,true));break;
            case 8:host.startActivity(new Intent(host,ClockActivity.class));break;
            case 9:try{host.startActivity(new Intent(android.provider.Settings.ACTION_DREAM_SETTINGS));}catch(Exception e){toast(t("Недоступно на этой приставке","Not available on this device"));}break;
          }
        });
    }
    void previews(){
        Config c=Config.load(host);
        options(t("Приложения и предпросмотр","Apps and previews"),new String[]{
          t("Верхняя панель Top Shelf","Top Shelf"),
          t("Яркость изображения","Artwork intensity"),
          t("Затемнение верхней панели","Shelf shading"),
          t("Одинаковые карточки с иконками","Uniform icon tiles"),
          t("Подписи приложений","App names")},i->{
          switch(i){
            case 0:bool(t("Top Shelf","Top Shelf"),PREVIEW,c.cinematicHome);break;
            case 1:number(t("Яркость изображения","Artwork intensity"),ART,new int[]{0,25,50,65,80,100},new String[]{"0%","25%","50%","65%","80%","100%"},c.cinematicArt);break;
            case 2:number(t("Затемнение","Shading"),SCRIM,new int[]{0,25,50,75,100},new String[]{"0%","25%","50%","75%","100%"},c.cinematicScrim);break;
            case 3:bool(t("Одинаковые карточки","Uniform tiles"),UNIFORM,c.uniformTiles);break;
            case 4:bool(t("Подписи","App names"),NAMES,c.alwaysShowNames);break;
          }
        });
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
    private void gallery(){
        List<File> files=pictures(host);
        List<String> names=new ArrayList<>();names.add(t("Все фотографии • слайд-шоу","All photos • slideshow"));
        for(File f:files)names.add(f.getName());
        ArrayAdapter<String> adapter=new ArrayAdapter<String>(host,android.R.layout.simple_list_item_1,names){
            @Override public View getView(int pos,View recycled,ViewGroup parent){
                LinearLayout row=new LinearLayout(host);row.setGravity(android.view.Gravity.CENTER_VERTICAL);
                row.setPadding(dp(12),dp(8),dp(12),dp(8));
                if(pos>0){
                    ImageView img=new ImageView(host);img.setScaleType(ImageView.ScaleType.CENTER_CROP);
                    img.setImageBitmap(thumb(files.get(pos-1),320));
                    row.addView(img,new LinearLayout.LayoutParams(dp(144),dp(81)));
                }
                TextView text=new TextView(host);text.setText(names.get(pos));text.setTextSize(17);text.setTextColor(0xFFFFFFFF);
                text.setPadding(dp(14),0,0,0);row.addView(text,new LinearLayout.LayoutParams(0,-2,1));
                return row;
            }
        };
        new AlertDialog.Builder(host).setTitle(t("Галерея заставок","Screensaver gallery"))
            .setAdapter(adapter,(d,i)->{if(i==0){save(MODE,"gallery");save(PICK,"all");}else photo(files.get(i-1));})
            .setPositiveButton(t("Импорт","Import"),(d,i)->importPhoto())
            .setNegativeButton(android.R.string.cancel,null).show();
    }
    private void photo(File f){
        ImageView img=new ImageView(host);img.setAdjustViewBounds(true);img.setMaxHeight(dp(280));
        img.setScaleType(ImageView.ScaleType.FIT_CENTER);img.setImageBitmap(thumb(f,960));
        AlertDialog.Builder b=new AlertDialog.Builder(host).setTitle(f.getName()).setView(img)
          .setPositiveButton(t("Установить","Use"),(d,i)->{save(MODE,"gallery");save(PICK,f.getName());})
          .setNegativeButton(android.R.string.cancel,null);
        if(f.getName().startsWith("custom-"))b.setNeutralButton(t("Удалить","Delete"),(d,i)->
            new AlertDialog.Builder(host).setMessage(t("Удалить импортированную копию?","Delete imported copy?"))
            .setPositiveButton(t("Удалить","Delete"),(x,j)->{if(f.delete()){if(f.getName().equals(prefs.getString(PICK,"all")))save(PICK,"all");gallery();}else toast(t("Не удалось удалить","Could not delete"));})
            .setNegativeButton(android.R.string.cancel,null).show());
        b.show();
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
                if(result==null)gallery();
            });
        },"h1-photo-import").start();
    }
    private void toast(String text){Toast.makeText(host,text,Toast.LENGTH_LONG).show();}
}
