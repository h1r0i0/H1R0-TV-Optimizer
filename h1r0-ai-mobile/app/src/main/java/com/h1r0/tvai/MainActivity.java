package com.h1r0.tvai;
import android.app.Activity;
import android.content.Intent;
import android.os.Bundle;
import android.speech.RecognizerIntent;
import android.widget.*;
import android.graphics.Color;
import java.util.ArrayList;
public final class MainActivity extends Activity {
 private TextView status; private EditText input;
 private final android.os.Handler h=new android.os.Handler();
 private final Runnable refresh=new Runnable(){public void run(){status.setText(RemoteService.info);h.postDelayed(this,1000);}};
 @Override public void onCreate(Bundle b){super.onCreate(b);
  LinearLayout l=new LinearLayout(this);l.setOrientation(1);l.setPadding(44,28,44,24);l.setBackgroundColor(0xff11121b);
  TextView title=new TextView(this);title.setText("H1R0 AI  /  REMOTE");title.setTextSize(32);title.setTextColor(Color.WHITE);l.addView(title);
  status=new TextView(this);status.setTextSize(18);status.setTextColor(0xffddd4ff);l.addView(status);
  Button start=new Button(this);start.setText("Включить локальный пульт на 10 минут");start.setOnClickListener(v->startForegroundService(new Intent(this,RemoteService.class)));l.addView(start);
  Button stop=new Button(this);stop.setText("Отключить локальный пульт");stop.setOnClickListener(v->stopService(new Intent(this,RemoteService.class)));l.addView(stop);
  input=new EditText(this);input.setSingleLine(true);input.setHint("Например: открой ютуб");l.addView(input);
  Button speech=new Button(this);speech.setText("Распознать голос (Android)");speech.setOnClickListener(v->{try{startActivityForResult(new Intent(RecognizerIntent.ACTION_RECOGNIZE_SPEECH).putExtra(RecognizerIntent.EXTRA_LANGUAGE_MODEL,RecognizerIntent.LANGUAGE_MODEL_FREE_FORM).putExtra(RecognizerIntent.EXTRA_LANGUAGE,"ru-RU"),91);}catch(RuntimeException e){Toast.makeText(this,"Распознавание недоступно",Toast.LENGTH_LONG).show();}});l.addView(speech);
  Button run=new Button(this);run.setText("Подтвердить команду");run.setOnClickListener(v->{try{Toast.makeText(this,Device.run(this,Command.parse(input.getText().toString())),Toast.LENGTH_LONG).show();}catch(IllegalArgumentException e){Toast.makeText(this,"Команда не поддерживается",Toast.LENGTH_LONG).show();}});l.addView(run);
  TextView note=new TextView(this);note.setText("Локальная версия: ChatGPT не подключён. Не открывай порт на роутере.");note.setTextColor(0xffb0b0c0);l.addView(note);
  ScrollView sc=new ScrollView(this);sc.addView(l);setContentView(sc);start.requestFocus();
 }
 @Override protected void onResume(){super.onResume();h.post(refresh);}
 @Override protected void onPause(){h.removeCallbacks(refresh);super.onPause();}
 @Override protected void onActivityResult(int r,int result,Intent data){super.onActivityResult(r,result,data);if(r==91&&result==RESULT_OK&&data!=null){ArrayList<String> a=data.getStringArrayListExtra(RecognizerIntent.EXTRA_RESULTS);if(a!=null&&!a.isEmpty())input.setText(a.get(0));}}
}