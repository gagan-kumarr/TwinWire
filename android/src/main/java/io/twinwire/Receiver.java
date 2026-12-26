package io.twinwire;

import android.app.*;
import android.content.*;
import android.os.*;
import android.media.*;
import java.io.*;
import java.net.*;
import java.nio.charset.StandardCharsets;

public class Receiver extends Service {
    static volatile String state="Stopped";
    private volatile Thread worker;
    private Socket current;
    public IBinder onBind(Intent i){return null;}
    public int onStartCommand(Intent intent,int flags,int id){
        String code=intent.getStringExtra("code");
        NotificationManager nm=getSystemService(NotificationManager.class);
        nm.createNotificationChannel(new NotificationChannel("usb","USB audio",NotificationManager.IMPORTANCE_LOW));
        PendingIntent open=PendingIntent.getActivity(this,0,new Intent(this,Main.class),PendingIntent.FLAG_IMMUTABLE);
        startForeground(1,new Notification.Builder(this,"usb").setContentTitle("TwinWire")
            .setContentText("USB receiver active · Tap to manage").setContentIntent(open)
            .setSmallIcon(android.R.drawable.ic_media_play).build());
        cancel();
        if(code==null || !code.matches("[0-9]{6}")){stopSelf();return START_NOT_STICKY;}
        boolean automatic=intent.getBooleanExtra("bluetooth",false);
        boolean sync=intent.getBooleanExtra("sync",false);
        worker=new Thread(()->listen(code,automatic,sync),"USB audio");
        worker.start(); return START_NOT_STICKY;
    }
    private synchronized void cancel(){
        if(worker!=null)worker.interrupt();
        worker=null;
        if(current!=null)try{current.close();}catch(IOException ignored){}
        state="Stopped";
    }
    public void onDestroy(){cancel();super.onDestroy();}
    private synchronized void report(String message){
        if(Thread.currentThread()==worker)state=message;
    }
    private void listen(String code,boolean automatic,boolean sync){
        report("Connecting…");
        while(Thread.currentThread()==worker){
            try(Socket socket=new Socket()){
                synchronized(this){
                    if(Thread.currentThread()!=worker)return;
                    current=socket;
                }
                socket.connect(new InetSocketAddress("127.0.0.1",38761),2000);
                socket.setSoTimeout(4000);
                socket.setTcpNoDelay(true);
                socket.getOutputStream().write(code.getBytes(StandardCharsets.US_ASCII));
                DataInputStream input=new DataInputStream(socket.getInputStream());
                if(input.read()!=1)report("Check the Windows code and retry");
                else play(input,automatic?socket.getOutputStream():null,sync);
            }catch(IOException e){report("Waiting for USB · Check cable and Windows app");}
            catch(RuntimeException e){report("Playback error · "+e.getMessage());}
            try{Thread.sleep(1500);}catch(InterruptedException e){return;}
        }
    }
    private String bluetoothName(AudioDeviceInfo device){
        if(device==null)return "";
        switch(device.getType()){
            case AudioDeviceInfo.TYPE_BLUETOOTH_A2DP:
            case AudioDeviceInfo.TYPE_BLUETOOTH_SCO:
            case AudioDeviceInfo.TYPE_BLE_HEADSET:
            case AudioDeviceInfo.TYPE_BLE_SPEAKER:
            case AudioDeviceInfo.TYPE_BLE_BROADCAST:
            case AudioDeviceInfo.TYPE_HEARING_AID:
                String name=device.getProductName().toString().replaceFirst("^dontapplycevolume","").trim();
                return name.isEmpty()?"Bluetooth audio":name;
            default:return "";
        }
    }
    private void play(DataInputStream input,OutputStream feedback,boolean sync)throws IOException{
        int stereo=AudioFormat.CHANNEL_OUT_STEREO, pcm=AudioFormat.ENCODING_PCM_16BIT;
        AudioTrack track=new AudioTrack.Builder()
            .setAudioAttributes(new AudioAttributes.Builder().setUsage(AudioAttributes.USAGE_MEDIA).build())
            .setAudioFormat(new AudioFormat.Builder().setSampleRate(48000).setChannelMask(stereo).setEncoding(pcm).build())
            .setBufferSizeInBytes(Math.max(7680,AudioTrack.getMinBufferSize(48000,stereo,pcm))).build();
        try{
            byte[] block=new byte[1920];
            track.play();
            long frames=0;
            AudioTimestamp stamp=new AudioTimestamp();
            String previous=null;
            boolean enabled=feedback==null;
            while(worker==Thread.currentThread()){
                input.readFully(block);
                if(frames++%10==0){
                    AudioDeviceInfo route=track.getRoutedDevice();
                    if(feedback!=null){
                        String name=bluetoothName(route);
                        enabled=!name.isEmpty();
                        if(!name.equals(previous)){
                            previous=name;
                            String line=android.util.Base64.encodeToString(name.getBytes(StandardCharsets.UTF_8),android.util.Base64.NO_WRAP)+"\n";
                            feedback.write(line.getBytes(StandardCharsets.US_ASCII));
                            report(enabled?"Receiving · "+name:"Select Bluetooth media output");
                        }
                    }else report("Receiving · "+(route==null?"Media output":route.getProductName()));
                }
                if(!enabled)java.util.Arrays.fill(block,(byte)0);
                for(int pos=0;pos<block.length;){
                    int n=track.write(block,pos,block.length-pos);
                    if(n<=0)throw new IOException();
                    pos+=n;
                }
                if(sync && feedback!=null && enabled && frames%25==0){
                    long written=frames*480L;
                    long played=Integer.toUnsignedLong(track.getPlaybackHeadPosition());
                    if(track.getTimestamp(stamp)){
                        long age=System.nanoTime()-stamp.nanoTime;
                        if(age>=-500000000L && age<500000000L)
                            played=stamp.framePosition+age*48/1000000L;
                    }
                    long queued=(written-played)&0xffffffffL;
                    if(queued<=48000)
                        feedback.write(("@"+frames+","+queued+"\n").getBytes(StandardCharsets.US_ASCII));
                }
            }
        }finally{track.release();}
    }
}
