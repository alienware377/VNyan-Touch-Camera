using System;
using System.Runtime.InteropServices;
using System.Text.RegularExpressions;
using UnityEngine;

namespace TouchCamera
{
    /// <summary>Whether Windows 11 keeps three- and four-finger touch drags for itself.</summary>
    internal static class WindowsGestures
    {
        [DllImport("advapi32.dll", CharSet = CharSet.Unicode)]
        static extern int RegGetValueW(UIntPtr key, string sub, string name, uint flags, IntPtr type, out uint data, ref uint size);

        static bool Windows11
        {
            get
            {
                Match m = Regex.Match(SystemInfo.operatingSystem, @"\(10\.0\.(\d+)\)");
                return !m.Success || int.Parse(m.Groups[1].Value) >= 22000;
            }
        }

        public static bool On
        {
            get
            {
                try
                {
                    if (!Windows11) return false;      // Windows 10 has no such touch gestures
                    uint v, size = 4;
                    // HKEY_CURRENT_USER, dword only. The value is missing until the setting is first changed, and on is the default.
                    int r = RegGetValueW(new UIntPtr(0x80000001u), "Control Panel\\Desktop", "TouchGestureSetting", 0x10, IntPtr.Zero, out v, ref size);
                    return r != 0 || v != 0;
                }
                catch { return false; }
            }
        }
    }
}
