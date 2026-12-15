package com.gathin.tvhome;

import android.app.Activity;
import android.content.Intent;
import android.content.SharedPreferences;
import android.os.Bundle;

/** H1R0 V2 remote-first settings, no exported internal screens. */
public final class LauncherSettingsActivity extends Activity {
    static final String EXTRA_REORDER="com.gathin.tvhome.extra.REORDER_FROM_SETTINGS";
    private SharedPreferences choices;
    private H1Appearance appearance;
    @Override protected void attachBaseContext(android.content.Context base){
        super.attachBaseContext(LauncherLocale.wrap(base));
    }
    @Override protected void onCreate(Bundle state){
        super.onCreate(state);
        choices=getSharedPreferences(Config.SETTINGS_NAME,MODE_PRIVATE);
        appearance=new H1Appearance(this,choices,this::changed);
        appearance.start(getIntent().getBooleanExtra("h1_wifi",false));
    }
    private void changed(){
        setResult(RESULT_OK);
        choices.edit().putLong(Config.SETTINGS_REVISION_KEY,choices.getLong(Config.SETTINGS_REVISION_KEY,0)+1).apply();
    }
    @Override protected void onActivityResult(int requestCode,int resultCode,Intent data){
        super.onActivityResult(requestCode,resultCode,data);
        if(requestCode==H1Appearance.IMPORT&&resultCode==RESULT_OK&&data!=null)appearance.imported(data.getData());
    }
    @Override public void onRequestPermissionsResult(int requestCode,String[] permissions,int[] grants){
        super.onRequestPermissionsResult(requestCode,permissions,grants);
        if(requestCode==H1Appearance.WIFI_PERMISSION)appearance.wifiPermissionResult();
    }
    @Override public void onBackPressed(){if(!appearance.back())finish();}
    @Override protected void onDestroy(){
        if(appearance!=null)appearance.close();
        super.onDestroy();
    }
}
