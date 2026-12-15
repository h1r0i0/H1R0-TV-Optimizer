package org.h1r0.tv.launcher;

import android.Manifest;
import android.app.Activity;
import android.app.AlertDialog;
import android.content.pm.PackageManager;
import android.graphics.Color;
import android.graphics.drawable.GradientDrawable;
import android.graphics.drawable.StateListDrawable;
import android.os.Build;
import android.os.Bundle;
import android.os.Environment;
import android.view.Gravity;
import android.view.View;
import android.view.ViewGroup;
import android.widget.ArrayAdapter;
import android.widget.Button;
import android.widget.LinearLayout;
import android.widget.ListView;
import android.widget.TextView;
import android.widget.Toast;

import java.io.File;
import java.io.IOException;
import java.util.ArrayList;
import java.util.Arrays;
import java.util.LinkedHashMap;

/** On-TV file browser. Shared storage access is limited to Android 9 and earlier.
 * No root, background service, unrestricted storage permission or private package browsing. */
public final class FilesActivity extends Activity {
    private static final int READ=61, WRITE=62, PAGE=150;
    private static final class Root {
        final File dir; final String label; final boolean shared;
        Root(File dir,String label,boolean shared){this.dir=dir;this.label=label;this.shared=shared;}
    }
    private static final class Item {
        final String name,relative; final boolean directory;
        Item(String name,String relative,boolean directory){this.name=name;this.relative=relative;this.directory=directory;}
    }
    private final ArrayList<Item> items=new ArrayList<>();
    private String rootKey,relative="",selected,pendingRoot,pendingFile;
    private boolean moving,busy;
    private int page, renderGeneration;
    private TextView title,details;
    private ListView list;
    private Button copy,move,paste,cancel,up,rootsButton,readButton,next,previous;
    private boolean readAllowed(){return Build.VERSION.SDK_INT<=28 &&
        checkSelfPermission(Manifest.permission.READ_EXTERNAL_STORAGE)==PackageManager.PERMISSION_GRANTED;}
    private boolean writeAllowed(){return Build.VERSION.SDK_INT<=28 &&
        checkSelfPermission(Manifest.permission.WRITE_EXTERNAL_STORAGE)==PackageManager.PERMISSION_GRANTED;}

    @Override public void onCreate(Bundle state) {
        super.onCreate(state);
        LinearLayout outer=new LinearLayout(this);
        outer.setOrientation(LinearLayout.VERTICAL);
        outer.setPadding(dp(24),dp(16),dp(24),dp(16));
        outer.setBackground(new GradientDrawable(GradientDrawable.Orientation.TL_BR,
            new int[]{0xff1d192e,0xff10121b,0xff101016}));
        title=label("Файлы",26);
        outer.addView(title);
        LinearLayout bar=new LinearLayout(this);
        rootsButton=button("Накопители",this::showRoots);
        up=button("На уровень выше",this::goUp);
        readButton=button("Общие файлы и USB",()->{
            if(Build.VERSION.SDK_INT<=28 && !readAllowed()) requestPermissions(new String[]{Manifest.permission.READ_EXTERNAL_STORAGE},READ);
            else showRoots();
        });
        bar.addView(rootsButton,weight());bar.addView(up,weight());bar.addView(readButton,weight());
        outer.addView(bar);
        outer.addView(button("Уведомления о загрузках браузера",this::downloadNotifications),new LinearLayout.LayoutParams(-1,dp(44)));
        LinearLayout panes=new LinearLayout(this);
        list=new ListView(this);
        list.setDivider(null);
        list.setChoiceMode(ListView.CHOICE_MODE_SINGLE);
        list.setSelector(surface(0xff514272,0xffd8c5ff));
        panes.addView(list,new LinearLayout.LayoutParams(0,-1,2));
        LinearLayout controls=new LinearLayout(this);
        controls.setOrientation(LinearLayout.VERTICAL);controls.setPadding(dp(16),0,0,0);
        details=label("",17);controls.addView(details);
        copy=button("Копировать",()->beginTransfer(false));controls.addView(copy);
        move=button("Переместить",()->beginTransfer(true));controls.addView(move);
        paste=button("Вставить сюда",this::confirmTransfer);controls.addView(paste);
        cancel=button("Отменить перенос",()->{pendingFile=null;pendingRoot=null;selected=null;updateControls();});controls.addView(cancel);
        previous=button("Предыдущая страница",()->{if(page>0){page--;showFolder();}});controls.addView(previous);
        next=button("Следующая страница",()->{page++;showFolder();});controls.addView(next);
        panes.addView(controls,new LinearLayout.LayoutParams(0,-1,1));
        outer.addView(panes,new LinearLayout.LayoutParams(-1,0,1));
        setContentView(outer);
        list.setOnItemClickListener((parent,view,position,id)->{
            if(busy||position<0||position>=items.size())return;
            Item item=items.get(position);
            if(rootKey==null){rootKey=item.relative;relative="";page=0;showFolder();}
            else if(item.directory){relative=item.relative;page=0;showFolder();}
            else {selected=item.relative;updateControls();if(pendingFile==null)copy.requestFocus();}
        });
        showRoots();
    }

    private LinkedHashMap<String,Root> roots(){
        LinkedHashMap<String,Root> result=new LinkedHashMap<>();
        File[] app=getExternalFilesDirs(null);
        if(app!=null)for(int i=0;i<app.length;i++){
            File path=app[i]; if(path==null)continue;
            try{
                File canonical=path.getCanonicalFile();
                if(canonical.isDirectory())result.put(canonical.getPath(),
                    new Root(canonical,i==0?"Файлы H1R0":"Файлы H1R0 на внешнем накопителе "+i,false));
                if(!readAllowed()||!Environment.isExternalStorageRemovable(path))continue;
                File pkg=canonical.getParentFile(),data=pkg==null?null:pkg.getParentFile(),android=data==null?null:data.getParentFile();
                if(pkg==null||data==null||android==null||!"files".equals(canonical.getName())||
                    !getPackageName().equals(pkg.getName())||!"data".equals(data.getName())||!"Android".equals(android.getName()))continue;
                File volume=android.getParentFile();
                if(volume!=null&&volume.isDirectory()&&volume.canRead())
                    result.put(volume.getPath(),new Root(volume,"USB / внешний накопитель "+i,true));
            }catch(IOException|RuntimeException ignored){}
        }
        if(readAllowed())try{
            File primary=Environment.getExternalStorageDirectory().getCanonicalFile();
            if(primary.isDirectory()&&primary.canRead())result.put(primary.getPath(),new Root(primary,"Внутренний общий накопитель",true));
        }catch(IOException|RuntimeException ignored){}
        return result;
    }

    private File checked(String key,String path)throws IOException{
        Root root=roots().get(key);
        if(root==null)throw new IOException("Storage unavailable");
        return root.shared?DownloadPolicy.sharedWithin(root.dir,path):DownloadPolicy.within(root.dir,path);
    }
    private void showRoots(){
        if(busy)return;
        renderGeneration++;
        rootKey=null;relative="";selected=null;page=0;
        items.clear();
        for(java.util.Map.Entry<String,Root> entry:roots().entrySet())
            items.add(new Item("▸ "+entry.getValue().label,entry.getKey(),true));
        title.setText("Файлы · накопители");
        render();
        previous.setEnabled(false);next.setEnabled(false);updateControls();
    }
    private void goUp(){
        if(busy||rootKey==null)return;
        if(relative.isEmpty()){showRoots();return;}
        int slash=relative.lastIndexOf('/');
        relative=slash<0?"":relative.substring(0,slash);page=0;showFolder();
    }
    private void showFolder(){
        if(busy||rootKey==null)return;
        selected=null;items.clear();render();
        final String key=rootKey,path=relative;
        final int requestedPage=page,generation=++renderGeneration;
        final Root root=roots().get(key);
        if(root==null){toast("Накопитель отключён");showRoots();return;}
        title.setText(root.label+(path.isEmpty()?"":" / "+path));
        details.setText("Чтение папки…");previous.setEnabled(false);next.setEnabled(false);updateControls();
        new Thread(()->{
            ArrayList<Item> visible=new ArrayList<>();int total=0;boolean failed=false;
            try{
                File[] children=checked(key,path).listFiles();
                if(children==null)throw new IOException("Folder unreadable");
                Arrays.sort(children,(a,b)->{
                    if(a.isDirectory()!=b.isDirectory())return a.isDirectory()?-1:1;
                    return a.getName().compareToIgnoreCase(b.getName());
                });
                for(File file:children){
                    String child=path.isEmpty()?file.getName():path+"/"+file.getName();
                    try{checked(key,child);}catch(IOException|IllegalArgumentException e){continue;}
                    if(!file.canRead()||(!file.isDirectory()&&!file.isFile()))continue;
                    if(total>=requestedPage*PAGE&&visible.size()<PAGE)
                        visible.add(new Item((file.isDirectory()?"▸ ":"")+file.getName()+
                            (file.isDirectory()?"":"  ·  "+size(file.length())),child,file.isDirectory()));
                    total++;
                }
            }catch(IOException|RuntimeException e){failed=true;}
            final int count=total;final boolean error=failed;
            runOnUiThread(()->{
                if(isFinishing()||isDestroyed()||generation!=renderGeneration)return;
                items.clear();items.addAll(visible);render();
                previous.setEnabled(requestedPage>0);
                next.setEnabled((requestedPage+1)*PAGE<count);
                updateControls();
                if(error)details.setText("Нет доступа к папке или накопитель отключён.");
                else if(count==0)details.setText("Папка пуста."+pendingHint());
            });
        },"h1-files-list").start();
    }
    private String pendingHint(){return pendingFile==null?"":" Выберите папку для вставки.";}
    private void render(){
        ArrayList<String> names=new ArrayList<>();
        for(Item item:items)names.add(item.name);
        list.setAdapter(new ArrayAdapter<String>(this,android.R.layout.simple_list_item_1,names){
            @Override public View getView(int position,View convertView,ViewGroup parent){
                TextView text=(TextView)super.getView(position,convertView,parent);
                text.setTextColor(Color.WHITE);text.setTextSize(17);text.setMinHeight(dp(44));text.setSingleLine(true);
                text.setEllipsize(android.text.TextUtils.TruncateAt.END);return text;
            }
        });
        if(!items.isEmpty())list.requestFocus();
    }
    private void downloadNotifications(){
        boolean enabled=getSharedPreferences("h1_files",MODE_PRIVATE).getBoolean("browser_downloads",false);
        new AlertDialog.Builder(this).setTitle("Загрузки браузера")
            .setMessage("По желанию H1R0 может показывать системные уведомления с прогрессом поддерживаемых браузеров. Android выдаёт широкий доступ к уведомлениям; H1R0 использует только признаки прогресса и пакет браузера, не сохраняет текст, ссылки или историю. На некоторых ТВ доступ отсутствует. По умолчанию выключено.")
            .setNegativeButton("Отмена",null)
            .setNeutralButton("Выключить",(d,w)->{
                getSharedPreferences("h1_files",MODE_PRIVATE).edit().putBoolean("browser_downloads",false).apply();
                BrowserDownloadListener.clear(this);
                openNotificationSettings();
            })
            .setPositiveButton(enabled?"Настройки доступа":"Включить",(d,w)->{
                getSharedPreferences("h1_files",MODE_PRIVATE).edit().putBoolean("browser_downloads",true).apply();
                if(Build.VERSION.SDK_INT>=33&&checkSelfPermission("android.permission.POST_NOTIFICATIONS")!=PackageManager.PERMISSION_GRANTED)
                    requestPermissions(new String[]{"android.permission.POST_NOTIFICATIONS"},63);
                else openNotificationSettings();
            }).show();
    }
    private void openNotificationSettings(){
        try{startActivity(new android.content.Intent(android.provider.Settings.ACTION_NOTIFICATION_LISTENER_SETTINGS));}
        catch(RuntimeException e){toast("Системный доступ к уведомлениям недоступен на этом ТВ.");}
    }
    private void updateControls(){
        boolean transfer=pendingFile!=null;
        copy.setEnabled(!busy&&!transfer&&selected!=null);
        move.setEnabled(!busy&&!transfer&&selected!=null);
        paste.setEnabled(!busy&&transfer&&rootKey!=null);
        cancel.setEnabled(!busy&&transfer);
        up.setEnabled(!busy&&rootKey!=null);
        rootsButton.setEnabled(!busy);readButton.setEnabled(!busy&&Build.VERSION.SDK_INT<=28);
        list.setEnabled(!busy);
        details.setText(busy?"Операция с файлом…":transfer?(moving?"Перемещение: ":"Копирование: ")+new File(pendingFile).getName()+
            "\nВыберите папку и нажмите «Вставить сюда».":
            selected!=null?selected:"OK — открыть папку или выбрать файл.\nСистемные папки защищены.");
    }
    private void beginTransfer(boolean moveFile){
        if(busy||selected==null||rootKey==null)return;
        pendingRoot=rootKey;pendingFile=selected;moving=moveFile;selected=null;updateControls();
        rootsButton.requestFocus();
    }
    private void confirmTransfer(){
        if(busy||pendingFile==null||rootKey==null)return;
        Root src=roots().get(pendingRoot),dst=roots().get(rootKey);
        if(src==null||dst==null){toast("Накопитель недоступен");return;}
        if((dst.shared||(moving&&src.shared))&&!writeAllowed()){
            if(Build.VERSION.SDK_INT<=28)requestPermissions(new String[]{Manifest.permission.WRITE_EXTERNAL_STORAGE},WRITE);
            return;
        }
        AlertDialog dialog=new AlertDialog.Builder(this).setTitle(moving?"Переместить файл?":"Копировать файл?")
            .setMessage(new File(pendingFile).getName()+"\n→ "+dst.label+" / "+relative+"\nСуществующие файлы не заменяются.")
            .setNegativeButton("Отмена",null).setPositiveButton("Продолжить",(d,w)->transfer()).create();
        dialog.setOnShowListener(d->dialog.getButton(AlertDialog.BUTTON_NEGATIVE).requestFocus());
        dialog.show();
    }
    private void transfer(){
        final String fromRoot=pendingRoot,fromPath=pendingFile,toRoot=rootKey,toFolder=relative;
        final boolean doMove=moving;
        busy=true;renderGeneration++;previous.setEnabled(false);next.setEnabled(false);updateControls();
        new Thread(()->{
            String message;boolean completed=false;
            try{
                File source=checked(fromRoot,fromPath);
                String to=toFolder.isEmpty()?source.getName():toFolder+"/"+source.getName();
                File target=checked(toRoot,to);
                boolean result=DownloadPolicy.copyFile(source,target,doMove);
                completed=true;
                message=result?(doMove?"Файл перемещён":"Файл скопирован"):"Копия сохранена, исходный файл удалить не удалось.";
            }catch(IOException|RuntimeException ex){message="Операция не выполнена: проверьте доступ, свободное место и наличие файла. Исходник не удалён.";}
            final String result=message;final boolean done=completed;
            runOnUiThread(()->{
                if(isFinishing()||isDestroyed())return;
                busy=false;if(done){pendingRoot=null;pendingFile=null;}
                toast(result);showFolder();
            });
        },"h1-files-transfer").start();
    }
    @Override public void onRequestPermissionsResult(int code,String[] permissions,int[] results){
        super.onRequestPermissionsResult(code,permissions,results);
        if(code==READ)showRoots();
        if(code==63)openNotificationSettings();
        if(code==WRITE)toast(writeAllowed()?"Доступ предоставлен. Повторите вставку.":"Запись в общие папки не разрешена.");
    }
    @Override public void onBackPressed(){if(busy){toast("Дождитесь окончания операции с файлом.");return;}
        if(rootKey!=null)goUp();else if(pendingFile!=null){pendingFile=null;pendingRoot=null;updateControls();}
        else super.onBackPressed();}
    private LinearLayout.LayoutParams weight(){LinearLayout.LayoutParams p=new LinearLayout.LayoutParams(0,dp(48),1);p.setMargins(dp(3),dp(4),dp(3),dp(4));return p;}
    private TextView label(String s,int size){TextView v=new TextView(this);v.setText(s);v.setTextSize(size);v.setTextColor(Color.WHITE);v.setPadding(dp(6),dp(8),dp(6),dp(8));return v;}
    private Button button(String text,Runnable action){Button b=new Button(this);b.setText(text);b.setTextSize(15);b.setTextColor(Color.WHITE);b.setAllCaps(false);
        b.setGravity(Gravity.CENTER);StateListDrawable state=new StateListDrawable();
        state.addState(new int[]{-android.R.attr.state_enabled},surface(0xff22212a,0xff30303a));
        state.addState(new int[]{android.R.attr.state_focused},surface(0xff514272,0xffe6d9ff));
        state.addState(new int[]{},surface(0xff29243a,0xff454057));b.setBackground(state);
        b.setFocusable(true);b.setOnClickListener(v->action.run());return b;}
    private GradientDrawable surface(int fill,int border){GradientDrawable d=new GradientDrawable();d.setColor(fill);d.setCornerRadius(dp(12));d.setStroke(dp(2),border);return d;}
    private int dp(int n){return Math.round(n*getResources().getDisplayMetrics().density);}
    private static String size(long n){return n<1048576?(n/1024)+" КиБ":(n/1048576)+" МиБ";}
    private void toast(String message){Toast.makeText(this,message,Toast.LENGTH_LONG).show();}
}
