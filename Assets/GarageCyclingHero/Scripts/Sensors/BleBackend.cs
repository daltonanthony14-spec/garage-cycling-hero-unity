// C# side of the Android Bluetooth LE bridge (Plugins/Android/BleBridge.java).
// Java callbacks arrive on Android threads; they are queued and handled on Unity's main thread.
using System;
using System.Collections.Concurrent;
using UnityEngine;

namespace GCH.Sensors
{
    public interface IBleEvents
    {
        void OnFound(string kind, string addr, string name);
        void OnScanDone(string kind, bool found);
        void OnConnected(string kind, string addr, string name, string services);
        void OnDisconnected(string kind, string addr, int status);
        void OnNotify(string addr, string chr, byte[] data);
        void OnRead(string addr, string chr, byte[] data, int status);
        void OnWrite(string addr, string chr, int status);
        void OnLog(string msg);
    }

    public sealed class BleBackend
    {
        readonly ConcurrentQueue<Action<IBleEvents>> queue = new ConcurrentQueue<Action<IBleEvents>>();
#if UNITY_ANDROID && !UNITY_EDITOR
        AndroidJavaObject bridge;
#endif
        public bool Available { get; private set; }

        public void Init()
        {
#if UNITY_ANDROID && !UNITY_EDITOR
            try
            {
                using (var up = new AndroidJavaClass("com.unity3d.player.UnityPlayer"))
                {
                    var act = up.GetStatic<AndroidJavaObject>("currentActivity");
                    bridge = new AndroidJavaObject("com.garagecyclinghero.ble.BleBridge", act, new Listener(queue));
                    Available = true;
                }
            }
            catch (Exception e) { Debug.LogWarning("BLE bridge failed to start: " + e.Message); Available = false; }
#endif
        }

        public bool Enabled
        {
            get
            {
#if UNITY_ANDROID && !UNITY_EDITOR
                return bridge != null && bridge.Call<bool>("isEnabled");
#else
                return false;
#endif
            }
        }

        public void Pump(IBleEvents target) { while (queue.TryDequeue(out var a)) { try { a(target); } catch (Exception e) { Debug.LogException(e); } } }

        /// <summary>Look for <paramref name="count"/> more devices of a kind ("trainer", "hr", "click"). All kinds share one scan; 0 stops that kind.</summary>
        public void ScanFor(string kind, int count, int timeoutMs) => Call("scanFor", kind, count, timeoutMs);
        public void StopScan() => Call("stopScan");
        public void Ignore(string addr) => Call("ignore", addr);
        public void Connect(string kind, string addr) => Call("connect", kind, addr);
        public void Disconnect(string addr) => Call("disconnect", addr);
        public void Subscribe(string addr, string svc, string chr, bool indicate) => Call("subscribe", addr, svc, chr, indicate);
        public void Write(string addr, string svc, string chr, byte[] data, bool withResponse) => Call("write", addr, svc, chr, Hex(data), withResponse);
        public void Read(string addr, string svc, string chr) => Call("read", addr, svc, chr);

        void Call(string method, params object[] args)
        {
#if UNITY_ANDROID && !UNITY_EDITOR
            if (bridge != null) bridge.Call(method, args);
#endif
        }

        public static string Hex(byte[] b) { var sb = new System.Text.StringBuilder(b.Length * 2); foreach (var x in b) sb.Append(x.ToString("x2")); return sb.ToString(); }
        public static byte[] FromHex(string s)
        {
            if (string.IsNullOrEmpty(s)) return Array.Empty<byte>();
            var b = new byte[s.Length / 2]; for (int i = 0; i < b.Length; i++) b[i] = Convert.ToByte(s.Substring(2 * i, 2), 16); return b;
        }

#if UNITY_ANDROID && !UNITY_EDITOR
        sealed class Listener : AndroidJavaProxy
        {
            readonly ConcurrentQueue<Action<IBleEvents>> q;
            public Listener(ConcurrentQueue<Action<IBleEvents>> q) : base("com.garagecyclinghero.ble.BleListener") { this.q = q; }
            public void onFound(string kind, string addr, string name) => q.Enqueue(t => t.OnFound(kind, addr, name));
            public void onScanDone(string kind, bool found) => q.Enqueue(t => t.OnScanDone(kind, found));
            public void onConnected(string kind, string addr, string name, string svcs) => q.Enqueue(t => t.OnConnected(kind, addr, name, svcs));
            public void onDisconnected(string kind, string addr, int status) => q.Enqueue(t => t.OnDisconnected(kind, addr, status));
            public void onNotify(string addr, string chr, string hex) { var d = FromHex(hex); q.Enqueue(t => t.OnNotify(addr, chr, d)); }
            public void onRead(string addr, string chr, string hex, int status) { var d = FromHex(hex); q.Enqueue(t => t.OnRead(addr, chr, d, status)); }
            public void onWrite(string addr, string chr, int status) => q.Enqueue(t => t.OnWrite(addr, chr, status));
            public void onLog(string msg) => q.Enqueue(t => t.OnLog(msg));
        }
#endif
    }
}
