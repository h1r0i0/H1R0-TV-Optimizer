package com.h1r0.tvai;
import android.app.*;
import android.content.*;
import android.os.*;
import java.net.*;
import java.io.*;
import java.nio.charset.StandardCharsets;
import java.security.SecureRandom;
import java.security.MessageDigest;
import java.util.*;
import java.util.concurrent.*;
public final class RemoteService extends Service {
 static volatile String info="Локальный пульт выключен";
 private volatile boolean active;
 private volatile ServerSocket server;
 private final Handler main=new Handler(Looper.getMainLooper());
 private final SecureRandom rng=new SecureRandom();
 private volatile String code,token; private String host; private int tries;
 private final Runnable expiry=()->stopSelf();
 @Override public IBinder onBind(Intent i){return null;}
 @Override public int onStartCommand(Intent i,int flags,int id){
  if(i!=null&&"stop".equals(i.getAction())){stopSelf();return START_NOT_STICKY;}
  if(active)return START_NOT_STICKY;
  NotificationManager nm=getSystemService(NotificationManager.class);
  nm.createNotificationChannel(new NotificationChannel("remote","H1R0 локальный пульт",NotificationManager.IMPORTANCE_LOW));
  PendingIntent stop=PendingIntent.getService(this,1,new Intent(this,RemoteService.class).setAction("stop"),PendingIntent.FLAG_IMMUTABLE|PendingIntent.FLAG_UPDATE_CURRENT);
  startForeground(41,new Notification.Builder(this,"remote").setSmallIcon(android.R.drawable.ic_menu_manage).setContentTitle("H1R0: локальный пульт включён").setContentText("Автоматически отключится через 10 минут").addAction(new Notification.Action.Builder(android.R.drawable.ic_menu_close_clear_cancel,"Отключить",stop).build()).build());
  code=String.format(Locale.ROOT,"%08d",rng.nextInt(100000000));byte[] key=new byte[24];rng.nextBytes(key);token=android.util.Base64.encodeToString(key,android.util.Base64.NO_WRAP|android.util.Base64.URL_SAFE|android.util.Base64.NO_PADDING);
  tries=0;active=true;main.postDelayed(expiry,600000);
  new Thread(this::serve,"h1-lan").start();return START_NOT_STICKY;
 }
 private Inet4Address local()throws Exception{
  android.net.ConnectivityManager cm=(android.net.ConnectivityManager)getSystemService(CONNECTIVITY_SERVICE);
  android.net.Network net=cm.getActiveNetwork();android.net.NetworkCapabilities cap=cm.getNetworkCapabilities(net);
  if(cap==null||!cap.hasTransport(android.net.NetworkCapabilities.TRANSPORT_WIFI)||cap.hasTransport(android.net.NetworkCapabilities.TRANSPORT_VPN))throw new IOException("Wi-Fi required");
  android.net.LinkProperties lp=cm.getLinkProperties(net);
  for(android.net.LinkAddress a:lp.getLinkAddresses())if(a.getAddress() instanceof Inet4Address&&a.getAddress().isSiteLocalAddress())return (Inet4Address)a.getAddress();
  throw new IOException("Private Wi-Fi IPv4 required");
 }
 private void serve(){
  try(ServerSocket listener=new ServerSocket()){
   Inet4Address addr=local();host=addr.getHostAddress()+":8765";server=listener;listener.bind(new InetSocketAddress(addr,8765),4);
   if(!active)return;
   info="На iPhone в Safari: http://"+host+"\nКод: "+code+"   (10 минут, только доверенная Wi-Fi)";
   while(active){try(Socket s=listener.accept()){s.setSoTimeout(2500);if(s.getInetAddress().isSiteLocalAddress())handle(s);}catch(IOException|RuntimeException ignored){if(!active)break;}}
  }catch(Exception e){if(active)info="Не удалось запустить локальный пульт: "+e.getClass().getSimpleName();}
  finally{main.post(()->stopSelf());}
 }
 private static String line(InputStream in,int max)throws IOException{
  ByteArrayOutputStream b=new ByteArrayOutputStream();int x;while((x=in.read())!=-1&&x!=10){if(b.size()>=max)throw new IOException("line");if(x!=13)b.write(x);}if(x==-1)throw new EOFException();return b.toString("UTF-8");
 }
 private static boolean eq(String a,String b){return a!=null&&b!=null&&MessageDigest.isEqual(a.getBytes(StandardCharsets.UTF_8),b.getBytes(StandardCharsets.UTF_8));}
 private void handle(Socket s)throws IOException{
  InputStream in=s.getInputStream();String[] req=line(in,1024).split(" ");if(req.length!=3)return;
  Map<String,String> headers=new HashMap<>();boolean ended=false;for(int n=0;n<32;n++){String l=line(in,2048);if(l.isEmpty()){ended=true;break;}int p=l.indexOf(':');if(p<=0)return;String k=l.substring(0,p).toLowerCase(Locale.ROOT);if(headers.put(k,l.substring(p+1).trim())!=null)return;}
  if(!active||!ended||!host.equals(headers.get("host"))||headers.containsKey("transfer-encoding")){send(s,403,"text/plain","Denied");return;}
  if("GET".equals(req[0])&&"/".equals(req[1])){send(s,200,"text/html",page());return;}
  if(!"POST".equals(req[0])||!headers.getOrDefault("content-type","").startsWith("application/json")||!("http://"+host).equals(headers.get("origin"))){send(s,403,"text/plain","Denied");return;}
  int n;try{n=Integer.parseInt(headers.getOrDefault("content-length","-1"));}catch(NumberFormatException e){return;}if(n<0||n>1024)return;
  byte[] buf=new byte[n];new DataInputStream(in).readFully(buf);
  try{
   org.json.JSONObject j=new org.json.JSONObject(new String(buf,StandardCharsets.UTF_8));
   if("/pair".equals(req[1])){
    if(code==null||++tries>5||!eq(code,j.optString("code"))){send(s,403,"text/plain","Неверный код / сессия закрыта");if(tries>=5)main.post(()->stopSelf());return;}
    code=null;info="iPhone подключён. Сессия ограничена 10 минутами.";send(s,200,"text/plain",token);return;
   }
   String secret=token;
   if(!active||secret==null||!"/command".equals(req[1])||code!=null||!eq("Bearer "+secret,headers.get("authorization"))){send(s,403,"text/plain","Denied");return;}
   Command c=Command.parse(j.optString("command",null));
   FutureTask<String> task=new FutureTask<>(()->active?Device.run(this,c):"Сессия закрыта");main.post(task);
   try{send(s,200,"text/plain",task.get(2,TimeUnit.SECONDS));}catch(Exception e){task.cancel(false);send(s,503,"text/plain","Нет подтверждения выполнения");}
  }catch(org.json.JSONException|IllegalArgumentException e){send(s,400,"text/plain","Недопустимая команда");}
 }
 private void send(Socket s,int status,String type,String body)throws IOException{
  byte[] bytes=body.getBytes(StandardCharsets.UTF_8);
  OutputStream o=s.getOutputStream();o.write(("HTTP/1.1 "+status+" "+(status==200?"OK":"Error")+"\r\nContent-Type: "+type+"; charset=utf-8\r\nContent-Length: "+bytes.length+"\r\nCache-Control: no-store\r\nX-Content-Type-Options: nosniff\r\nContent-Security-Policy: default-src 'none'; script-src 'unsafe-inline'; style-src 'unsafe-inline'; connect-src 'self'; frame-ancestors 'none'; form-action 'none'\r\nConnection: close\r\n\r\n").getBytes(StandardCharsets.US_ASCII));o.write(bytes);o.flush();
 }
 private String page()throws IOException{try(InputStream in=getAssets().open("remote.html")){ByteArrayOutputStream o=new ByteArrayOutputStream();byte[] b=new byte[4096];int n;while((n=in.read(b))!=-1)o.write(b,0,n);return o.toString("UTF-8");}}
 @Override public void onDestroy(){active=false;main.removeCallbacks(expiry);try{if(server!=null)server.close();}catch(IOException ignored){}code=null;token=null;info="Локальный пульт выключен";stopForeground(true);super.onDestroy();}
}