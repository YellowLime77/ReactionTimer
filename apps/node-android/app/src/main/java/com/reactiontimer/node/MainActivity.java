package com.reactiontimer.node;

import android.os.Bundle;
import android.os.SystemClock;
import android.view.MotionEvent;
import android.view.View;
import android.view.Window;
import android.view.WindowManager;
import androidx.appcompat.app.AppCompatActivity;
import android.graphics.Color;
import java.util.concurrent.atomic.AtomicLong;
import org.json.JSONObject;
import java.io.BufferedReader;
import java.io.InputStreamReader;
import java.io.PrintWriter;
import java.net.DatagramPacket;
import java.net.DatagramSocket;
import java.net.Socket;

public class MainActivity extends AppCompatActivity {

    private String nodeId = "Phone_Left"; 
    private android.widget.TextView root;
    
    private AtomicLong timeOffset = new AtomicLong(0);
    private Socket tcpSocket;
    private PrintWriter tcpWriter;
    private boolean isRunning = true;
    private String currentState = "SEARCHING";

    @Override
    protected void onCreate(Bundle savedInstanceState) {
        super.onCreate(savedInstanceState);
        requestWindowFeature(Window.FEATURE_NO_TITLE);
        getWindow().setFlags(WindowManager.LayoutParams.FLAG_FULLSCREEN, WindowManager.LayoutParams.FLAG_FULLSCREEN);
        getWindow().addFlags(WindowManager.LayoutParams.FLAG_KEEP_SCREEN_ON);
        
        root = new android.widget.TextView(this);
        root.setTextSize(30);
        root.setGravity(android.view.Gravity.CENTER);
        root.setTextColor(Color.WHITE);
        root.setBackgroundColor(Color.GRAY);
        root.setText("Node ID: " + nodeId + "\n\n" + "Searching (UDP 8888)...\n\n(Long press to change ID)");
        setContentView(root);
        
        root.setOnLongClickListener(v -> {
            if (nodeId.equals("Phone_Left")) {
                nodeId = "Phone_Right";
            } else {
                nodeId = "Phone_Left";
            }
            String displayState = currentState.equals("SEARCHING") ? "Searching (UDP 8888)..." 
                                  : (currentState.equals("CONNECTED") ? "Connected to laptop" : "IDLE");
            runOnUiThread(() -> root.setText("Node ID: " + nodeId + "\n\n" + displayState + "\n\n(Long press to change ID)"));
            
            if (currentState.equals("CONNECTED") || currentState.equals("IDLE")) {
                try {
                    JSONObject idMsg = new JSONObject();
                    idMsg.put("type", "IDENTIFY");
                    JSONObject idPayload = new JSONObject();
                    idPayload.put("nodeId", nodeId);
                    idMsg.put("payload", idPayload);
                    sendTcp(idMsg.toString());
                } catch(Exception ignored){}
            }
            return true; // consumed
        });

        root.setOnTouchListener((v, event) -> {
            if (event.getAction() == MotionEvent.ACTION_DOWN) {
                if (currentState.equals("CONNECTED") || currentState.equals("IDLE")) {
                    long tapTime = System.currentTimeMillis();
                    sendTap(tapTime);
                    
                    // Flash green, then return to blue
                    runOnUiThread(() -> {
                        root.setBackgroundColor(Color.GREEN);
                        root.setText("TAPPED!");
                        root.postDelayed(() -> {
                            if (currentState.equals("CONNECTED") || currentState.equals("IDLE")) {
                                root.setBackgroundColor(Color.BLUE);
                                root.setText("Node ID: " + nodeId + "\n\nReady");
                            }
                        }, 300);
                    });
                }
            }
            return false; // let it fall through for LongClick
        });

        new Thread(this::discoverLoop).start();
    }
    
    private void appendLog(String msg) {
        android.util.Log.d("ReactionNode", msg);
        runOnUiThread(() -> {
            if (!currentState.equals("GO") && !currentState.equals("ANTICIPATION")) {
                root.setText(currentState + "\n" + msg);
            }
        });
    }

    private void discoverLoop() {
        while (isRunning) {
            try {
                DatagramSocket udpSocket = new DatagramSocket(8888);
                udpSocket.setReuseAddress(true);
                udpSocket.setSoTimeout(2000);
                udpSocket.setBroadcast(true);
                byte[] buffer = new byte[1024];
                DatagramPacket packet = new DatagramPacket(buffer, buffer.length);
                
                while (isRunning && currentState.equals("SEARCHING")) {
                    try {
                        udpSocket.receive(packet);
                        String msg = new String(packet.getData(), 0, packet.getLength());
                        appendLog("Recv UDP: " + msg);
                        JSONObject json = new JSONObject(msg.trim());
                        if ("DISCOVER".equals(json.optString("type"))) {
                            JSONObject payload = json.optJSONObject("payload");
                            int tcpPort = payload != null ? payload.optInt("tcpPort", 9999) : 9999;
                            String ip = packet.getAddress().getHostAddress();
                            udpSocket.close();
                            appendLog("Connecting to: " + ip + ":" + tcpPort);
                            connectTcp(ip, tcpPort);
                            return;
                        }
                    } catch (java.net.SocketTimeoutException ste) {
                        // ignore timeout, just loop again
                    } catch (Exception e) {
                        appendLog("UDP parse err: " + e.getMessage());
                    }
                }
                udpSocket.close();
            } catch (Exception e) {
                appendLog("UDP bind err: " + e.getMessage());
                try { Thread.sleep(2000); } catch(Exception ignored) {}
            }
        }
    }
    
    private void connectTcp(String ip, int port) {
        try {
            tcpSocket = new Socket(ip, port);
            tcpSocket.setTcpNoDelay(true);
            tcpWriter = new PrintWriter(tcpSocket.getOutputStream(), true);
            BufferedReader tcpReader = new BufferedReader(new InputStreamReader(tcpSocket.getInputStream()));
            
            currentState = "CONNECTED";
            runOnUiThread(() -> {
                root.setBackgroundColor(Color.BLUE);
                root.setText("Node: " + nodeId + "\n\nConnected to laptop\nReady");
            });
            
            JSONObject idMsg = new JSONObject();
            idMsg.put("type", "IDENTIFY");
            JSONObject idPayload = new JSONObject();
            idPayload.put("nodeId", nodeId);
            idMsg.put("payload", idPayload);
            sendTcp(idMsg.toString());
            
            new Thread(this::syncLoop).start();
            
            while (isRunning) {
                String line = tcpReader.readLine();
                if (line == null) break;
                JSONObject json = new JSONObject(line);
                String type = json.optString("type");
                
                if ("SYNC_ACK".equals(type)) {
                    JSONObject payload = json.getJSONObject("payload");
                    long t0 = payload.getLong("t0");
                    long t1 = payload.getLong("t1");
                    long t2 = payload.getLong("t2");
                    long t3 = System.currentTimeMillis();
                    long offset = ((t1 - t0) + (t2 - t3)) / 2;
                    timeOffset.set(offset);
                } else if ("STATE_CHANGE".equals(type)) {
                    currentState = json.getJSONObject("payload").getString("state");
                    runOnUiThread(() -> {
                        if (currentState.equals("IDLE")) {
                            root.setBackgroundColor(Color.BLUE);
                            root.setText("IDLE");
                        } else if (currentState.equals("ANTICIPATION")) {
                            root.setBackgroundColor(Color.YELLOW);
                            root.setText("Ready...");
                        } else if (currentState.equals("GO")) {
                            root.setBackgroundColor(Color.GREEN); 
                            root.setText("GO!");
                        }
                    });
                } else if ("SYNC_TEST_FLASH".equals(type)) {
                    long targetTime = json.getJSONObject("payload").getLong("targetTime");
                    long nowSynced = System.currentTimeMillis() + timeOffset.get();
                    long delayMs = targetTime - nowSynced;
                    
                    if (delayMs > 0) {
                        runOnUiThread(() -> root.setText("Sync flash in " + delayMs + "ms"));
                        root.postDelayed(() -> {
                            runOnUiThread(() -> {
                                root.setBackgroundColor(Color.rgb(255, 255, 0)); // Yellow flash
                                root.setText("SYNC FLASH!");
                            });

                            root.postDelayed(() -> {
                                runOnUiThread(() -> {
                                    root.setBackgroundColor(Color.BLUE);
                                    root.setText("Node ID: " + nodeId + "\n\nReady");
                                });
                            }, 300);
                        }, delayMs);
                    } else {
                        appendLog("Sync flash delayed, missed by " + Math.abs(delayMs) + "ms");
                    }
                }
            }
        } catch (Exception e) {
            e.printStackTrace();
            appendLog("TCP error: " + e.getMessage());
        } finally {
            currentState = "SEARCHING";
            runOnUiThread(() -> {
                root.setBackgroundColor(Color.GRAY);
                root.setText("Searching...");
            });
            new Thread(this::discoverLoop).start();
        }
    }
    
    private void syncLoop() {
        while (isRunning && !currentState.equals("SEARCHING")) {
            try {
                JSONObject msg = new JSONObject();
                msg.put("type", "SYNC_REQ");
                JSONObject payload = new JSONObject();
                payload.put("t0", System.currentTimeMillis());
                msg.put("payload", payload);
                sendTcp(msg.toString());
                Thread.sleep(5000);
            } catch (Exception e) {
                break;
            }
        }
    }
    
    private void sendTcp(String msg) {
        if (tcpWriter != null) {
            new Thread(() -> {
                tcpWriter.print(msg + "\n");
                tcpWriter.flush();
            }).start();
        }
    }
    
    private void sendTap(long time) {
        try {
            long syncedTime = time + timeOffset.get();
            JSONObject msg = new JSONObject();
            msg.put("type", "TAP");
            JSONObject payload = new JSONObject();
            payload.put("nodeId", nodeId);
            payload.put("timestamp", syncedTime);
            msg.put("payload", payload);
            sendTcp(msg.toString());
        } catch (Exception e) {}
    }
    
    @Override
    protected void onDestroy() {
        super.onDestroy();
        isRunning = false;
        if (tcpSocket != null) {
            try { tcpSocket.close(); } catch (Exception e) {}
        }
    }
}
