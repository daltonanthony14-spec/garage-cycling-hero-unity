package com.garagecyclinghero.ble;

/** Implemented in C# with AndroidJavaProxy (Scripts/Sensors/BleBackend.cs). Bytes travel as lowercase hex strings. */
public interface BleListener {
    void onFound(String kind, String addr, String name);
    void onScanDone(String kind, boolean found);
    void onConnected(String kind, String addr, String name, String servicesCsv);
    void onDisconnected(String kind, String addr, int status);
    void onNotify(String addr, String chr, String hex);
    void onRead(String addr, String chr, String hex, int status);
    void onWrite(String addr, String chr, int status);
    void onLog(String msg);
}
