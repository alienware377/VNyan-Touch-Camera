using System;
using System.IO;
using Newtonsoft.Json;
using UnityEngine;

namespace TouchCamera
{
    public class Config
    {
        public bool enabled = true;
        public int style = 0;              // 0: pinch zoom, 2-finger pan   1: 2-finger drag zoom, 3-finger pan
        public bool twist = false;
        public bool oneAtATime = false;
        public bool keyLocks = true;
        public bool needKey = false;
        public bool orbitView = false;
        public bool zoomToFingers = false;
        public bool pauseForTools = true;
        public bool doubleTap = false;
        public bool invertX = false;
        public bool invertY = false;
        public bool invertZoom = false;
        public float rotateSpeed = 1f;
        public float panSpeed = 1f;
        public float zoomSpeed = 1f;
        public float rollSpeed = 1f;
        public float decideMm = 4f;
        public float startMm = 1.5f;
        public float glide = 0.3f;

        static string PathName { get { return Path.Combine(Application.persistentDataPath, "TouchCamera.json"); } }

        public static Config Load()
        {
            try
            {
                if (File.Exists(PathName))
                {
                    Config c = JsonConvert.DeserializeObject<Config>(File.ReadAllText(PathName));
                    if (c != null) return c;
                }
            }
            catch (Exception e) { Debug.Log("[TouchCamera] settings not read: " + e.Message); }
            return new Config();
        }

        public void Save()
        {
            try { File.WriteAllText(PathName, ToJson()); }
            catch (Exception e) { Debug.Log("[TouchCamera] settings not saved: " + e.Message); }
        }

        public string ToJson() { return JsonConvert.SerializeObject(this); }
        public static Config FromJson(string s) { return JsonConvert.DeserializeObject<Config>(s); }
    }

    internal static class Act
    {
        public const int Off = 0, Rotate = 1, Pan = 2, Zoom = 3, Roll = 4, Free = 5;
        public static readonly string[] Doing = { "", "rotating", "panning", "zooming", "tilting", "panning and zooming" };
    }
}
