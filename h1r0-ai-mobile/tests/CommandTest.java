package com.h1r0.tvai;
public class CommandTest {
 static int n;
 static void good(String in,String v,String a){Command c=Command.parse(in);if(!v.equals(c.verb)||!a.equals(c.arg))throw new AssertionError(in);n++;}
 static void bad(String in){try{Command.parse(in);throw new AssertionError("accepted "+in);}catch(IllegalArgumentException ok){n++;}}
 public static void main(String[] args){
  good("open youtube","open","youtube");good("открой кинопоиск","open","kinopoisk");good("volume 0","volume","0");good("volume 100","volume","100");good("громкость 35","volume","35");good("home","home","");good("status","status","");good("open chatgpt","open","chatgpt");
  for(String s:new String[]{"volume 101","volume -1","open settings","open youtube; reboot","shell id","http://example.org","open netflix\nopen happ","",null})bad(s);
  if(!"com.happproxy".equals(Command.pkg("happ")))throw new AssertionError();n++;
  System.out.println(n+" command tests passed");
 }
}