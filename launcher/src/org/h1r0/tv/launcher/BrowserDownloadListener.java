package org.h1r0.tv.launcher;

import android.app.Notification;
import android.app.NotificationChannel;
import android.app.NotificationManager;
import android.app.PendingIntent;
import android.content.Context;
import android.content.Intent;
import android.os.Bundle;
import android.service.notification.NotificationListenerService;
import android.service.notification.StatusBarNotification;
import java.util.HashMap;
import java.util.Map;

/** Optional, system-bound observer. Never reads titles, notification text or URLs.
 * Mirrors only ongoing progress from allowlisted browser packages, not arbitrary notifications.
 * Android TV controls notification visibility and may not support listener access. */
public final class BrowserDownloadListener extends NotificationListenerService {
    private static final String CHANNEL="h1_browser_downloads";
    private static final String TAG="h1_browser_progress";
    private final Map<String,Integer> ids=new HashMap<>();
    private int next=1;
    private static boolean allowed(String pkg){
        return "com.tcl.browser".equals(pkg)||"com.opera.gx".equals(pkg)||"com.opera.browser".equals(pkg)
            ||"com.android.chrome".equals(pkg)||"org.mozilla.firefox".equals(pkg)||"com.android.browser".equals(pkg);
    }
    private boolean enabled(){
        return getSharedPreferences("h1_files",MODE_PRIVATE).getBoolean("browser_downloads",false);
    }
    private NotificationManager manager(){return (NotificationManager)getSystemService(NOTIFICATION_SERVICE);}
    static void clear(Context ctx){
        NotificationManager m=(NotificationManager)ctx.getSystemService(NOTIFICATION_SERVICE);
        if(m==null)return;
        for(StatusBarNotification n:m.getActiveNotifications())if(TAG.equals(n.getTag()))m.cancel(TAG,n.getId());
    }
    @Override public void onListenerConnected(){
        clear(this);ids.clear();
        if(!enabled())return;
        StatusBarNotification[] active=getActiveNotifications();
        if(active!=null)for(StatusBarNotification n:active)onNotificationPosted(n);
    }
    @Override public void onNotificationPosted(StatusBarNotification sbn){
        if(!enabled()){clear(this);ids.clear();return;}
        if(sbn==null||!allowed(sbn.getPackageName()))return;
        Notification n=sbn.getNotification();
        Bundle e=n==null?null:n.extras;
        if(e==null||!sbn.isOngoing()||!Notification.CATEGORY_PROGRESS.equals(n.category)){remove(sbn.getKey());return;}
        int max=e.getInt(Notification.EXTRA_PROGRESS_MAX,0),value=e.getInt(Notification.EXTRA_PROGRESS,0);
        boolean unknown=e.getBoolean(Notification.EXTRA_PROGRESS_INDETERMINATE,false);
        if(max<=0&&!unknown){remove(sbn.getKey());return;}
        if(max>0&&value>=max&&!unknown){remove(sbn.getKey());return;}
        NotificationManager m=manager();if(m==null||!m.areNotificationsEnabled())return;
        Integer id=ids.get(sbn.getKey());boolean first=id==null;
        if(first){if(ids.size()>=20)return;id=next++;ids.put(sbn.getKey(),id);}
        NotificationChannel channel=new NotificationChannel(CHANNEL,"Загрузки браузера",NotificationManager.IMPORTANCE_HIGH);
        channel.setSound(null,null);channel.enableVibration(false);m.createNotificationChannel(channel);
        int percent=max>0?Math.max(0,Math.min(100,(int)(100L*value/max))):0;
        Intent files=new Intent(this,FilesActivity.class).addFlags(Intent.FLAG_ACTIVITY_NEW_TASK);
        PendingIntent open=PendingIntent.getActivity(this,0,files,PendingIntent.FLAG_IMMUTABLE|PendingIntent.FLAG_UPDATE_CURRENT);
        Notification card=new Notification.Builder(this,CHANNEL)
            .setSmallIcon(android.R.drawable.stat_sys_download)
            .setContentTitle(first?"Началась загрузка":"Загрузка браузера")
            .setContentText(unknown?"Размер или прогресс неизвестен":percent+"%")
            .setProgress(100,percent,unknown).setOngoing(true).setOnlyAlertOnce(true)
            .setVisibility(Notification.VISIBILITY_PRIVATE).setContentIntent(open)
            .setCategory(Notification.CATEGORY_PROGRESS).build();
        try{m.notify(TAG,id,card);}catch(SecurityException ignored){}
    }
    private void remove(String key){
        Integer id=ids.remove(key);
        if(id!=null&&manager()!=null)manager().cancel(TAG,id);
    }
    @Override public void onNotificationRemoved(StatusBarNotification sbn){if(sbn!=null)remove(sbn.getKey());}
    @Override public void onListenerDisconnected(){clear(this);ids.clear();}
}
