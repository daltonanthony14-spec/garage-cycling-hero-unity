// Adds the Bluetooth LE permissions to the Android build (Nearby devices on Android 12+, location on older versions).
using System.IO;
using UnityEditor.Android;

namespace GCH.EditorTools
{
    public sealed class AndroidBluetoothManifest : IPostGenerateGradleAndroidProject
    {
        public int callbackOrder => 10;

        public void OnPostGenerateGradleAndroidProject(string path)
        {
            string manifest = Path.Combine(path, "src", "main", "AndroidManifest.xml");
            if (!File.Exists(manifest)) return;
            string xml = File.ReadAllText(manifest);
            if (xml.Contains("BLUETOOTH_CONNECT")) return;
            const string perms =
                "  <uses-permission android:name=\"android.permission.BLUETOOTH\" android:maxSdkVersion=\"30\" />\n" +
                "  <uses-permission android:name=\"android.permission.BLUETOOTH_ADMIN\" android:maxSdkVersion=\"30\" />\n" +
                "  <uses-permission android:name=\"android.permission.ACCESS_FINE_LOCATION\" android:maxSdkVersion=\"30\" />\n" +
                "  <uses-permission android:name=\"android.permission.BLUETOOTH_SCAN\" android:usesPermissionFlags=\"neverForLocation\" />\n" +
                "  <uses-permission android:name=\"android.permission.BLUETOOTH_CONNECT\" />\n" +
                "  <uses-feature android:name=\"android.hardware.bluetooth_le\" android:required=\"true\" />\n";
            int at = xml.IndexOf("<application");
            if (at < 0) at = xml.LastIndexOf("</manifest>");
            xml = xml.Insert(at, perms);
            File.WriteAllText(manifest, xml);
        }
    }
}
