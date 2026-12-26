package io.twinwire;

import android.app.*;
import android.os.*;
import android.content.*;
import android.graphics.*;
import android.widget.*;
import android.text.*;

public class Main extends Activity {
    private final Handler ui = new Handler(Looper.getMainLooper());
    private TextView status;
    private final Runnable refresh = new Runnable() {
        public void run() {
            status.setText(Receiver.state);
            ui.postDelayed(this, 500);
        }
    };
    int dp(int n) {return Math.round(n*getResources().getDisplayMetrics().density);}
    LinearLayout column;
    TextView label(String s,int size) {
        TextView v=new TextView(this);
        v.setText(s); v.setTextSize(size); v.setTextColor(Color.rgb(22,48,69));
        v.setPadding(0,dp(10),0,dp(10)); column.addView(v); return v;
    }
    protected void onCreate(Bundle saved) {
        super.onCreate(saved);
        ScrollView scroll=new ScrollView(this);
        column=new LinearLayout(this); column.setOrientation(LinearLayout.VERTICAL);
        column.setPadding(dp(24),dp(30),dp(24),dp(20));
        scroll.addView(column); setContentView(scroll);
        label("TwinWire",34).setTypeface(Typeface.DEFAULT_BOLD);
        label("USB AUDIO   /   ANDROID RECEIVER",13);
        label("Select your Bluetooth media output, plug in USB and launch TwinWire on Windows. Use the code below only for manual setup.",17);
        EditText code=new EditText(this); code.setHint("Session code");
        code.setInputType(InputType.TYPE_CLASS_NUMBER);
        code.setFilters(new InputFilter[]{new InputFilter.LengthFilter(6)});
        column.addView(code);
        Intent service=new Intent(this,Receiver.class);
        Button play=new Button(this); play.setText("Listen over USB");
        play.setBackgroundTintList(android.content.res.ColorStateList.valueOf(Color.rgb(0,105,100)));
        play.setTextColor(Color.WHITE);
        play.setOnClickListener(v->{
            if(code.length()!=6){code.setError("Enter all six digits");return;}
            startForegroundService(service.putExtra("code",code.getText().toString()));
        });
        column.addView(play);
        Button stop=new Button(this); stop.setText("Stop listening");
        stop.setOnClickListener(v->stopService(service)); column.addView(stop);
        status=label("",18);
        label("Automatic mode waits for Bluetooth audio. Manual mode follows the phone’s media output.",14);
    }
    protected void onResume(){super.onResume();refresh.run();}
    protected void onPause(){ui.removeCallbacks(refresh);super.onPause();}
}
