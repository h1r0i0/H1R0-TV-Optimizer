package com.h1r0.tvai;
import java.util.Locale;
final class Command {
 final String verb, arg;
 private Command(String v,String a){verb=v;arg=a;}
 static Command parse(String raw){
  if(raw==null||raw.length()>120)throw new IllegalArgumentException("Invalid command");
  String s=raw.trim().toLowerCase(Locale.ROOT).replaceAll(" +"," ");
  switch(s){
   case "status": case "статус": return new Command("status","");
   case "home": case "домой": case "главный экран": return new Command("home","");
   case "open youtube": case "открой youtube": case "открой ютуб": return new Command("open","youtube");
   case "open kinopoisk": case "открой кинопоиск": return new Command("open","kinopoisk");
   case "open happ": case "открой happ": case "открой хапп": return new Command("open","happ");
   case "open netflix": case "открой netflix": case "открой нетфликс": return new Command("open","netflix");
   case "open chatgpt": case "открой chatgpt": return new Command("open","chatgpt");
  }
  if(s.matches("(volume|громкость) [0-9]{1,3}")){
   int n=Integer.parseInt(s.substring(s.indexOf(' ')+1));
   if(n<=100)return new Command("volume",Integer.toString(n));
  }
  throw new IllegalArgumentException("Unsupported command");
 }
 static String pkg(String app){
  switch(app){
   case "youtube":return "com.google.android.youtube.tv";
   case "kinopoisk":return "ru.kinopoisk.tv";
   case "happ":return "com.happproxy";
   case "netflix":return "com.netflix.ninja";
   case "chatgpt":return "com.openai.chatgpt";
   default:throw new IllegalArgumentException("Unknown app");
  }
 }
}