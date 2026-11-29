// Garage Cycling Hero: a thin Bluetooth LE bridge for Unity on Android.
// It only scans, connects, subscribes, reads and writes, and hands raw bytes (as hex) to C#.
// All protocol logic (FTMS trainer, heart rate, Zwift Click) lives in C# (Scripts/Sensors/Protocols.cs).
package com.garagecyclinghero.ble;

import android.app.Activity;
import android.bluetooth.BluetoothAdapter;
import android.bluetooth.BluetoothDevice;
import android.bluetooth.BluetoothGatt;
import android.bluetooth.BluetoothGattCallback;
import android.bluetooth.BluetoothGattCharacteristic;
import android.bluetooth.BluetoothGattDescriptor;
import android.bluetooth.BluetoothGattService;
import android.bluetooth.BluetoothManager;
import android.bluetooth.BluetoothProfile;
import android.bluetooth.le.BluetoothLeScanner;
import android.bluetooth.le.ScanCallback;
import android.bluetooth.le.ScanFilter;
import android.bluetooth.le.ScanRecord;
import android.bluetooth.le.ScanResult;
import android.bluetooth.le.ScanSettings;
import android.content.Context;
import android.os.Build;
import android.os.Handler;
import android.os.Looper;
import android.os.ParcelUuid;
import android.os.SystemClock;

import java.util.ArrayDeque;
import java.util.ArrayList;
import java.util.HashMap;
import java.util.List;
import java.util.Map;
import java.util.UUID;

@SuppressWarnings({"MissingPermission", "deprecation"})
public class BleBridge {
    static final UUID CCCD = UUID.fromString("00002902-0000-1000-8000-00805f9b34fb");

    final Activity activity;
    final BleListener listener;
    final Handler main = new Handler(Looper.getMainLooper());
    final BluetoothAdapter adapter;
    final Map<String, Conn> conns = new HashMap<>();
    ScanCallback scanCb;
    final java.util.Set<String> ignored = new java.util.HashSet<>();
    static final ParcelUuid FTMS_UUID = ParcelUuid.fromString("00001826-0000-1000-8000-00805f9b34fb");

    /** Never pick this address again in a scan (e.g. a treadmill that also speaks FTMS). */
    public void ignore(final String addr) { main.post(() -> ignored.add(addr)); }

    class Conn {
        String kind, addr, name;
        BluetoothGatt gatt;
        final ArrayDeque<Runnable> ops = new ArrayDeque<>();
        boolean busy, userClosed;
    }

    public BleBridge(Activity activity, BleListener listener) {
        this.activity = activity;
        this.listener = listener;
        BluetoothManager bm = (BluetoothManager) activity.getSystemService(Context.BLUETOOTH_SERVICE);
        adapter = bm != null ? bm.getAdapter() : null;
    }

    public boolean isEnabled() { return adapter != null && adapter.isEnabled(); }

    void log(String m) { try { listener.onLog(m); } catch (Throwable ignored) {} }

    // ---------------- scanning ----------------
    // One shared scan looks for every kind of device still wanted (trainer, heart rate, Clicks) at the same time.
    // C# asks with scanFor(kind, howMany, timeout); each result is sorted into a kind by what it advertises.
    static final ParcelUuid CPS_UUID = ParcelUuid.fromString("00001818-0000-1000-8000-00805f9b34fb");
    static final ParcelUuid HRS_UUID = ParcelUuid.fromString("0000180d-0000-1000-8000-00805f9b34fb");
    static final ParcelUuid ZWIFT_UUID = ParcelUuid.fromString("0000fc82-0000-1000-8000-00805f9b34fb");
    static final int ZWIFT_CO = 0x094a;
    final Map<String, Integer> want = new HashMap<>();
    final Map<String, Long> wantUntil = new HashMap<>();

    /** Look for 'count' more devices of 'kind' ("trainer", "hr", "click") for up to timeoutMs. count 0 stops looking for that kind. */
    public void scanFor(final String kind, final int count, final int timeoutMs) {
        main.post(() -> {
            if (count <= 0) { want.remove(kind); wantUntil.remove(kind); if (want.isEmpty()) stopScanInternal(); return; }
            if (adapter == null || !adapter.isEnabled()) { log("Bluetooth is off"); listener.onScanDone(kind, false); return; }
            want.put(kind, count); wantUntil.put(kind, SystemClock.uptimeMillis() + timeoutMs);
            log("Searching for " + kind + (count > 1 ? " x" + count : ""));
            if (scanCb == null) startScanInternal();
        });
    }

    /** Stop looking for everything. */
    public void stopScan() { main.post(() -> { want.clear(); wantUntil.clear(); stopScanInternal(); }); }

    void startScanInternal() {
        BluetoothLeScanner sc = adapter.getBluetoothLeScanner();
        if (sc == null) { log("Scan failed: no BLE scanner"); failAll(); return; }
        List<ScanFilter> filters = new ArrayList<>();
        filters.add(new ScanFilter.Builder().setServiceUuid(FTMS_UUID).build());
        filters.add(new ScanFilter.Builder().setServiceUuid(CPS_UUID).build());
        filters.add(new ScanFilter.Builder().setServiceUuid(HRS_UUID).build());
        filters.add(new ScanFilter.Builder().setServiceUuid(ZWIFT_UUID).build());
        filters.add(new ScanFilter.Builder().setManufacturerData(ZWIFT_CO, new byte[0]).build());
        ScanSettings set = new ScanSettings.Builder().setScanMode(ScanSettings.SCAN_MODE_LOW_LATENCY).build();
        scanCb = new ScanCallback() {
            @Override public void onScanResult(int type, ScanResult r) { onResult(r); }
            @Override public void onScanFailed(int code) { log("Scan failed " + code); scanCb = null; failAll(); }
        };
        try { sc.startScan(filters, set, scanCb); }
        catch (Throwable t) { log("Scan failed " + t); scanCb = null; failAll(); return; }
        main.removeCallbacks(tick); main.postDelayed(tick, 1000);
    }

    // once a second: give up on kinds whose time ran out
    final Runnable tick = new Runnable() {
        @Override public void run() {
            if (scanCb == null) return;
            long now = SystemClock.uptimeMillis();
            for (String k : new ArrayList<>(want.keySet())) {
                Long until = wantUntil.get(k);
                if (until != null && now > until) { want.remove(k); wantUntil.remove(k); listener.onScanDone(k, false); }
            }
            if (want.isEmpty()) stopScanInternal(); else main.postDelayed(this, 1000);
        }
    };

    void failAll() {
        for (String k : new ArrayList<>(want.keySet())) listener.onScanDone(k, false);
        want.clear(); wantUntil.clear();
    }

    static boolean has(ScanRecord rec, ParcelUuid u) {
        List<ParcelUuid> l = rec.getServiceUuids();
        return (l != null && l.contains(u)) || rec.getServiceData(u) != null;
    }

    void onResult(ScanResult r) {
        BluetoothDevice d = r.getDevice();
        String addr = d.getAddress();
        if (conns.containsKey(addr) || ignored.contains(addr)) return;
        ScanRecord rec = r.getScanRecord(); if (rec == null) return;
        String nm = rec.getDeviceName() != null ? rec.getDeviceName() : d.getName();
        String kind = null;
        if (has(rec, FTMS_UUID)) {
            // FTMS adverts carry a machine-type field; skip treadmills, rowers etc. (bit 5 = indoor bike)
            byte[] sd = rec.getServiceData(FTMS_UUID);
            if (sd != null && sd.length >= 3 && (((sd[1] & 0xff) | ((sd[2] & 0xff) << 8)) & 0x20) == 0) {
                if (ignored.add(addr)) log("Skipped " + (nm == null ? addr : nm) + " (not a bike trainer)");
                return;
            }
            kind = "trainer";
        }
        else if (has(rec, CPS_UUID)) kind = "trainer";
        else if (rec.getManufacturerSpecificData(ZWIFT_CO) != null || has(rec, ZWIFT_UUID)) kind = "click";
        else if (has(rec, HRS_UUID)) kind = "hr";
        if (kind == null) return;
        Integer n = want.get(kind);
        if (n == null || n <= 0) return;
        if (n == 1) { want.remove(kind); wantUntil.remove(kind); } else want.put(kind, n - 1);
        byte[] mfr = rec.getManufacturerSpecificData(ZWIFT_CO);
        log("Found " + kind + " " + (nm == null ? addr : nm) + (mfr != null ? " (id " + toHex(mfr) + ")" : "") + " signal " + r.getRssi());
        listener.onFound(kind, addr, nm == null ? "" : nm);
        connect(kind, addr);
        if (!want.containsKey(kind)) listener.onScanDone(kind, true);
        if (want.isEmpty()) stopScanInternal();
    }

    void stopScanInternal() {
        main.removeCallbacks(tick);
        if (scanCb != null && adapter != null && adapter.getBluetoothLeScanner() != null) {
            try { adapter.getBluetoothLeScanner().stopScan(scanCb); } catch (Throwable ignored) {}
        }
        scanCb = null;
    }

    public void connect(final String kind, final String addr) {
        main.post(() -> {
            Conn c = conns.get(addr);
            if (c == null) { c = new Conn(); c.kind = kind; c.addr = addr; conns.put(addr, c); }
            c.userClosed = false; c.ops.clear(); c.busy = false;
            BluetoothDevice dev = adapter.getRemoteDevice(addr);
            c.name = dev.getName();
            if (c.gatt != null) { try { c.gatt.close(); } catch (Throwable ignored) {} }
            final Conn cc = c;
            c.gatt = Build.VERSION.SDK_INT >= 23
                ? dev.connectGatt(activity, false, new Cb(cc), BluetoothDevice.TRANSPORT_LE)
                : dev.connectGatt(activity, false, new Cb(cc));
        });
    }

    public void disconnect(final String addr) {
        main.post(() -> {
            Conn c = conns.remove(addr); if (c == null || c.gatt == null) return;
            c.userClosed = true;
            try { c.gatt.disconnect(); c.gatt.close(); } catch (Throwable ignored) {}
        });
    }

    BluetoothGattCharacteristic chr(Conn c, String svc, String ch) {
        if (c == null || c.gatt == null) return null;
        BluetoothGattService s = c.gatt.getService(UUID.fromString(svc));
        return s == null ? null : s.getCharacteristic(UUID.fromString(ch));
    }

    void enqueue(final String addr, Runnable op) {
        main.post(() -> { Conn c = conns.get(addr); if (c == null) return; c.ops.add(op); pump(c); });
    }

    void pump(Conn c) {
        if (c.busy || c.ops.isEmpty()) return;
        c.busy = true;
        Runnable op = c.ops.poll();
        try { op.run(); } catch (Throwable t) { log("op failed " + t); done(c); }
    }

    void done(Conn c) { c.busy = false; main.post(() -> pump(c)); }

    public void subscribe(final String addr, final String svc, final String ch, final boolean indicate) {
        enqueue(addr, () -> {
            Conn c = conns.get(addr); BluetoothGattCharacteristic k = chr(c, svc, ch);
            if (k == null) { log("no characteristic " + ch); done(c); return; }
            c.gatt.setCharacteristicNotification(k, true);
            BluetoothGattDescriptor d = k.getDescriptor(CCCD);
            if (d == null) { done(c); return; }
            int p = k.getProperties();
            boolean ind = indicate || ((p & BluetoothGattCharacteristic.PROPERTY_NOTIFY) == 0 && (p & BluetoothGattCharacteristic.PROPERTY_INDICATE) != 0);
            if ((p & BluetoothGattCharacteristic.PROPERTY_INDICATE) == 0) ind = false;
            d.setValue(ind ? BluetoothGattDescriptor.ENABLE_INDICATION_VALUE : BluetoothGattDescriptor.ENABLE_NOTIFICATION_VALUE);
            if (!c.gatt.writeDescriptor(d)) { log("descriptor write refused " + ch); done(c); }
        });
    }

    public void write(final String addr, final String svc, final String ch, final String hex, final boolean withResponse) {
        enqueue(addr, () -> {
            Conn c = conns.get(addr); BluetoothGattCharacteristic k = chr(c, svc, ch);
            if (k == null) { log("no characteristic " + ch); done(c); return; }
            k.setWriteType(withResponse ? BluetoothGattCharacteristic.WRITE_TYPE_DEFAULT : BluetoothGattCharacteristic.WRITE_TYPE_NO_RESPONSE);
            k.setValue(fromHex(hex));
            if (!c.gatt.writeCharacteristic(k)) { listener.onWrite(addr, ch, -1); done(c); }
            else if (!withResponse) done(c);
        });
    }

    public void read(final String addr, final String svc, final String ch) {
        enqueue(addr, () -> {
            Conn c = conns.get(addr); BluetoothGattCharacteristic k = chr(c, svc, ch);
            if (k == null) { listener.onRead(addr, ch, "", -1); done(c); return; }
            if (!c.gatt.readCharacteristic(k)) { listener.onRead(addr, ch, "", -1); done(c); }
        });
    }

    class Cb extends BluetoothGattCallback {
        final Conn c;
        Cb(Conn c) { this.c = c; }

        @Override public void onConnectionStateChange(BluetoothGatt g, int status, int state) {
            if (state == BluetoothProfile.STATE_CONNECTED) {
                main.post(() -> { if (Build.VERSION.SDK_INT >= 21) g.requestConnectionPriority(BluetoothGatt.CONNECTION_PRIORITY_HIGH); g.discoverServices(); });
            } else if (state == BluetoothProfile.STATE_DISCONNECTED) {
                main.post(() -> { c.ops.clear(); c.busy = false; if (!c.userClosed) listener.onDisconnected(c.kind, c.addr, status); });
            }
        }

        @Override public void onServicesDiscovered(BluetoothGatt g, int status) {
            StringBuilder sb = new StringBuilder();
            for (BluetoothGattService s : g.getServices()) { if (sb.length() > 0) sb.append(','); sb.append(s.getUuid().toString()); }
            final String svcs = sb.toString();
            main.post(() -> listener.onConnected(c.kind, c.addr, c.name == null ? "" : c.name, svcs));
        }

        @Override public void onDescriptorWrite(BluetoothGatt g, BluetoothGattDescriptor d, int status) { main.post(() -> done(c)); }

        @Override public void onCharacteristicWrite(BluetoothGatt g, BluetoothGattCharacteristic k, int status) {
            final String u = k.getUuid().toString();
            main.post(() -> { listener.onWrite(c.addr, u, status); if (k.getWriteType() != BluetoothGattCharacteristic.WRITE_TYPE_NO_RESPONSE) done(c); });
        }

        // Android 13+ passes the value; older versions only call the deprecated overloads
        @Override public void onCharacteristicRead(BluetoothGatt g, BluetoothGattCharacteristic k, byte[] value, int status) { read(k, value, status); }
        @Override public void onCharacteristicRead(BluetoothGatt g, BluetoothGattCharacteristic k, int status) { read(k, k.getValue(), status); }
        void read(BluetoothGattCharacteristic k, byte[] value, int status) {
            final String u = k.getUuid().toString(), hx = toHex(value);
            main.post(() -> { listener.onRead(c.addr, u, hx, status); done(c); });
        }

        @Override public void onCharacteristicChanged(BluetoothGatt g, BluetoothGattCharacteristic k, byte[] value) { changed(k, value); }
        @Override public void onCharacteristicChanged(BluetoothGatt g, BluetoothGattCharacteristic k) { changed(k, k.getValue()); }
        void changed(BluetoothGattCharacteristic k, byte[] value) {
            final String u = k.getUuid().toString(), hx = toHex(value);
            listener.onNotify(c.addr, u, hx);
        }
    }

    static String toHex(byte[] b) {
        if (b == null) return "";
        StringBuilder sb = new StringBuilder(b.length * 2);
        for (byte x : b) sb.append(String.format("%02x", x & 0xff));
        return sb.toString();
    }

    static byte[] fromHex(String s) {
        int n = s.length() / 2; byte[] b = new byte[n];
        for (int i = 0; i < n; i++) b[i] = (byte) Integer.parseInt(s.substring(2 * i, 2 * i + 2), 16);
        return b;
    }
}
