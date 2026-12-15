package com.h1r0.tvai;
import android.content.*;
import android.media.AudioManager;
import android.app.ActivityManager;
final class Device {
 static String run(Context ctx,Command c){
  try{
   AudioManager a=(AudioManager)ctx.getSystemService(Context.AUDIO_SERVICE);
   switch(c.verb){
    case "status":
     ActivityManager.MemoryInfo m=new ActivityManager.MemoryInfo();
     ((ActivityManager)ctx.getSystemService(Context.ACTIVITY_SERVICE)).getMemoryInfo(m);
     return "Доступно ОЗУ: "+m.availMem/1048576+" MiB; громкость "+Math.round(100f*a.getStreamVolume(3)/Math.max(1,a.getStreamMaxVolume(3)))+"%";
    case "volume": a.setStreamVolume(AudioManager.STREAM_MUSIC,Math.round(a.getStreamMaxVolume(AudioManager.STREAM_MUSIC)*Integer.parseInt(c.arg)/100f),0);return "Громкость: "+Math.round(100f*a.getStreamVolume(3)/Math.max(1,a.getStreamMaxVolume(3)))+"%";
    case "home": ctx.startActivity(new Intent(Intent.ACTION_MAIN).addCategory(Intent.CATEGORY_HOME).addFlags(Intent.FLAG_ACTIVITY_NEW_TASK));return "Запрошен HOME";
    case "open":
     String pkg=Command.pkg(c.arg);
     Intent i=ctx.getPackageManager().getLeanbackLaunchIntentForPackage(pkg);
     if(i==null)i=ctx.getPackageManager().getLaunchIntentForPackage(pkg);
     if(i==null)return "Приложение не установлено или не имеет точки запуска";
     ctx.startActivity(i.addFlags(Intent.FLAG_ACTIVITY_NEW_TASK));return "Запрошен запуск "+c.arg;
    default:return "Недоступно";
   }
  }catch(RuntimeException e){return "Android отклонил действие: "+e.getClass().getSimpleName();}
 }
}