using System;
using System.Collections.Generic;
using System.Reflection;
using UnityEngine;

namespace TouchCamera
{
    /// <summary>Touchscreen gestures for VNyan's camera: rotate, pan, zoom and tilt.</summary>
    [DefaultExecutionOrder(-500)]
    public partial class TouchCameraPlugin : MonoBehaviour, VNyanInterface.IButtonClickedHandler
    {
        public const string VERSION = "1.0.0";
        public const string REPO = "alienware377/VNyan-Touch-Camera";

        struct Finger { public int id; public Vector2 pos; }

        readonly CameraRig rig = new CameraRig();
        Config cfg = new Config();

        readonly List<Finger> fingers = new List<Finger>();
        readonly HashSet<int> onUi = new HashSet<int>();      // started on a window or button
        readonly HashSet<int> owned = new HashSet<int>();     // started on the 3D view
        readonly List<int> seen = new List<int>();

        // the current stretch of a gesture: same number of fingers, same key held
        int segCount, segKey, mode;
        Vector2 startC, lastC;
        float startD, lastD, startA, lastA;
        bool decided, spent, cancelled, toolBusy, inMulti, usePinch;

        // turning keeps this point where it is on screen
        Vector3 pivot;
        bool pivotSet;
        float focus = 1f;       // depth of what is being looked at
        float wYaw, wPitch, wRoll, wX, wY, wDist;
        bool wValid;

        // glide after letting go
        int glideMode;
        Vector2 glideVel, velPix;
        float velZoom, lastMoveTime, liftTime, holdUntil;

        // double tap
        float tapTime = -9f, downTime;
        Vector2 tapPos, downPos;
        bool tapOk;

        string doing = "";
        float nextErr;

        void Awake()
        {
            cfg = Config.Load();
            VNyanInterface.VNyanInterface.VNyanUI.registerPluginButton("Touch Camera", this);
            try { BuildWindow(); }
            catch (Exception e) { Debug.LogError("[TouchCamera] window: " + e); }
            Debug.Log("[TouchCamera] v" + VERSION + " ready, touch supported: " + Input.touchSupported);
        }

        public void pluginButtonClicked() { ToggleWindow(); }

        void OnDisable() { rig.RestoreAll(); glideMode = 0; ResetGesture(); owned.Clear(); onUi.Clear(); }
        void OnApplicationQuit() { rig.RestoreAll(); }

        // Fingers lifted while another program is in front are never reported.
        void OnApplicationFocus(bool f)
        {
            if (!f) { owned.Clear(); onUi.Clear(); ResetGesture(); }
        }

        void Update()
        {
            try { Tick(); }
            catch (Exception e)
            {
                if (Time.unscaledTime > nextErr) { nextErr = Time.unscaledTime + 10f; Debug.LogError("[TouchCamera] " + e); }
            }
            WindowTick();
        }

        void Tick()
        {
            doing = "";
            if (!cfg.enabled) { rig.RestoreAll(); owned.Clear(); ResetGesture(); glideMode = 0; return; }
            Collect();
            if (!rig.Find()) { ResetGesture(); doing = rig.problem; return; }
            if (!rig.Live) { rig.RestoreAll(); ResetGesture(); doing = "a custom camera is in use"; return; }

            if (fingers.Count > 0)
            {
                glideMode = 0;
                rig.Hold();
                holdUntil = Time.unscaledTime + 0.5f;
                rig.Read();
                CheckOutsideChange();
                Gesture();
            }
            else
            {
                if (segCount > 0) Lifted();
                if (glideMode != 0) { holdUntil = Time.unscaledTime + 0.1f; Glide(); }
                else if (Time.unscaledTime > holdUntil) { rig.Release(); rig.Tidy(); }
            }
        }

        // ------------------------------------------------------------------ fingers

        void Collect()
        {
            fingers.Clear();
            seen.Clear();
            int n = Input.touchCount;
            for (int i = 0; i < n; i++)
            {
                Touch t = Input.GetTouch(i);
                if (t.phase == TouchPhase.Began)
                {
                    onUi.Remove(t.fingerId);
                    owned.Remove(t.fingerId);
                    string hit = ViewArea.Blocker(t.position);
                    if (hit != null) { onUi.Add(t.fingerId); lastBlocker = hit; }
                    else
                    {
                        owned.Add(t.fingerId);
                        tapOk = n == 1;
                        if (n == 1) { downTime = Time.unscaledTime; downPos = t.position; }
                    }
                }
                if (t.phase == TouchPhase.Ended || t.phase == TouchPhase.Canceled)
                {
                    if (t.phase == TouchPhase.Ended && owned.Contains(t.fingerId) && n == 1) Tap(t);
                    owned.Remove(t.fingerId);
                    onUi.Remove(t.fingerId);
                    continue;
                }
                seen.Add(t.fingerId);
                if (owned.Contains(t.fingerId)) fingers.Add(new Finger { id = t.fingerId, pos = t.position });
            }
            owned.RemoveWhere(id => !seen.Contains(id));
            onUi.RemoveWhere(id => !seen.Contains(id));
            // One finger on a window means the hand is busy there: leave the view alone.
            if (onUi.Count > 0 && fingers.Count > 0) { owned.Clear(); fingers.Clear(); }
            fingers.Sort((a, b) => a.id.CompareTo(b.id));
        }
        string lastBlocker = "";

        static float PxPerMm { get { return (Screen.dpi > 10f ? Screen.dpi : 160f) / 25.4f; } }

        void Tap(Touch t)
        {
            if (!cfg.doubleTap || !tapOk) return;
            float slop = 5f * PxPerMm;
            if (Time.unscaledTime - downTime > 0.3f || (t.position - downPos).magnitude > slop) { tapTime = -9f; return; }
            if (Time.unscaledTime - tapTime < 0.4f && (t.position - tapPos).magnitude < slop * 2f)
            {
                tapTime = -9f;
                if (!rig.Find() || (cfg.pauseForTools && ToolActive())) return;
                rig.ResetView(0.4f);
                wValid = false;
                glideMode = 0;
                return;
            }
            tapTime = Time.unscaledTime;
            tapPos = t.position;
        }

        // ------------------------------------------------------------------ gesture

        int TwoDrag { get { return cfg.style == 1 ? Act.Zoom : Act.Pan; } }
        int ThreeDrag { get { return cfg.style == 1 ? Act.Pan : Act.Off; } }

        static int HeldKey()
        {
            if (Input.GetKey(KeyCode.LeftAlt) || Input.GetKey(KeyCode.RightAlt) || Input.GetKey(KeyCode.AltGr)) return Act.Rotate;
            if (Input.GetKey(KeyCode.LeftControl) || Input.GetKey(KeyCode.RightControl)) return Act.Pan;
            if (Input.GetKey(KeyCode.LeftShift) || Input.GetKey(KeyCode.RightShift)) return Act.Zoom;
            return 0;
        }

        void Measure(out Vector2 c, out float d, out float a)
        {
            c = Vector2.zero;
            for (int i = 0; i < fingers.Count; i++) c += fingers[i].pos;
            c /= fingers.Count;
            d = 0f; a = 0f;
            if (fingers.Count < 2) return;
            Vector2 v = fingers[1].pos - fingers[0].pos;
            d = Mathf.Max(1f, v.magnitude);
            a = Mathf.Atan2(v.y, v.x) * Mathf.Rad2Deg;
        }

        void Gesture()
        {
            Vector2 c; float d, a;
            Measure(out c, out d, out a);
            int key = HeldKey();

            if (fingers.Count != segCount || key != segKey)
            {
                if (segCount == 0) { spent = false; inMulti = false; cancelled = false; toolBusy = cfg.pauseForTools && ToolActive(); }
                // Lifting fingers one by one must not slip into another movement.
                if (inMulti && fingers.Count < segCount) spent = true;
                if (fingers.Count > segCount) spent = false;
                if (fingers.Count > 1) inMulti = true;
                segCount = fingers.Count;
                segKey = key;
                startC = lastC = c; startD = lastD = d; startA = lastA = a;
                decided = false; mode = 0; pivotSet = false;
                velPix = Vector2.zero; velZoom = 0f;
                return;
            }
            if (GUIUtility.hotControl != 0) spent = true;      // an old-style window took the touch
            if (spent) return;
            if (cfg.needKey && key == 0) { doing = "hold Alt, Ctrl or Shift to steer"; return; }
            if (toolBusy && fingers.Count == 1) { doing = "waiting: a paint or pick tool is on"; return; }

            if (!decided)
            {
                Decide(c, d, a, key);
                if (!decided) return;
                startC = lastC = c; lastD = d; lastA = a;
                if (!cancelled) { cancelled = true; rig.CancelTransition(); }
                return;
            }

            Vector2 dc = c - lastC;
            float ratio = (d > 0f && lastD > 0f) ? lastD / d : 1f;
            float da = Mathf.DeltaAngle(lastA, a);
            lastC = c; lastD = d; lastA = a;

            float dt = Mathf.Max(0.0005f, Time.unscaledDeltaTime);
            float blend = 1f - Mathf.Exp(-dt / 0.04f);
            velPix = Vector2.Lerp(velPix, dc / dt, blend);
            float zlog = 0f;
            bool locked = rig.LookAt;      // VNyan is aiming the camera itself, only zoom is ours

            if (mode == Act.Free)
            {
                if (!locked && TwoDrag == Act.Pan) Pan(dc);
                zlog = Pinch(ratio, c);
                if (TwoDrag == Act.Zoom) zlog += DragZoom(dc.y, c);
                if (!locked && cfg.twist) Roll(da, c);
            }
            else if (mode == Act.Zoom) zlog = usePinch ? Pinch(ratio, c) : DragZoom(dc.y, startC);
            else if (!locked)
            {
                if (mode == Act.Roll) Roll(da, c); else Apply(mode, dc);
            }

            velZoom = Mathf.Lerp(velZoom, zlog / dt, blend);
            if (dc.sqrMagnitude > 0.25f || Mathf.Abs(zlog) > 1e-5f) lastMoveTime = Time.unscaledTime;
            doing = locked && mode != Act.Zoom ? "VNyan's look-at is steering the camera" : Act.Doing[mode];
            Commit();
        }

        // Works out which single movement the fingers are making.
        void Decide(Vector2 c, float d, float a, int key)
        {
            float mm = PxPerMm;
            float move = (c - startC).magnitude / mm;
            float pinch = Mathf.Abs(d - startD) * 0.5f / mm;
            float turn = Mathf.Abs(Mathf.DeltaAngle(startA, a)) * Mathf.Deg2Rad * d * 0.5f / mm;
            usePinch = false;

            if (cfg.keyLocks && key != 0)
            {
                if (Mathf.Max(move, pinch) < cfg.startMm) return;
                mode = key;
                usePinch = key == Act.Zoom && fingers.Count >= 2 && pinch >= move * 0.8f;
                decided = true;
                return;
            }
            if (fingers.Count != 2)
            {
                if (move < cfg.startMm) return;
                mode = fingers.Count == 1 ? Act.Rotate : ThreeDrag;
                decided = mode != Act.Off;
                return;
            }
            float wMove = move * 0.8f;          // a still thumb with a moving finger is a pinch
            float wTurn = cfg.twist ? turn : 0f;
            float most = Mathf.Max(wMove, Mathf.Max(pinch, wTurn));
            if (most < (cfg.oneAtATime ? cfg.decideMm : cfg.startMm)) return;
            decided = true;
            if (!cfg.oneAtATime) { mode = Act.Free; return; }
            if (pinch >= wMove && pinch >= wTurn) { mode = Act.Zoom; usePinch = true; }
            else if (wTurn > wMove) mode = Act.Roll;
            else mode = TwoDrag;
        }

        void Apply(int act, Vector2 px)
        {
            if (act == Act.Rotate) Rotate(px);
            else if (act == Act.Pan) Pan(px);
        }

        void CheckOutsideChange()
        {
            bool same = wValid && Mathf.Abs(Mathf.DeltaAngle(rig.yaw, wYaw)) < 0.01f
                && Mathf.Abs(Mathf.DeltaAngle(rig.pitch, wPitch)) < 0.01f && Mathf.Abs(Mathf.DeltaAngle(rig.roll, wRoll)) < 0.01f
                && Mathf.Abs(rig.x - wX) < 1e-4f && Mathf.Abs(rig.y - wY) < 1e-4f && Mathf.Abs(rig.dist - wDist) < 1e-4f;
            if (same) return;
            focus = Mathf.Clamp(Mathf.Abs(rig.dist), rig.MinDist, rig.MaxDist);
            pivotSet = false;
            Remember();
        }

        void Remember()
        {
            wYaw = rig.yaw; wPitch = rig.pitch; wRoll = rig.roll; wX = rig.x; wY = rig.y; wDist = rig.dist;
            wValid = true;
        }

        void Commit() { rig.Write(); Remember(); }

        // ------------------------------------------------------------------ movements

        void Rotate(Vector2 px)
        {
            float k = 180f / Mathf.Max(1, Screen.height) * cfg.rotateSpeed;
            float r = rig.roll * Mathf.Deg2Rad;
            float dx = px.x * Mathf.Cos(r) - px.y * Mathf.Sin(r);
            float dy = px.x * Mathf.Sin(r) + px.y * Mathf.Cos(r);
            if (cfg.invertX) dx = -dx;
            if (cfg.invertY) dy = -dy;

            Quaternion r0 = rig.Rotation;
            if (cfg.orbitView && !pivotSet)
            {
                pivot = rig.Target + r0 * new Vector3(rig.x, rig.y, focus - rig.dist);
                pivotSet = true;
            }
            rig.yaw = Wrap(rig.yaw + dx * k);
            rig.pitch = Wrap(rig.pitch - dy * k);
            if (cfg.orbitView) Keep(pivot, r0);
        }

        // Shifts the camera so the point stays where it was on screen, at the same depth.
        void Keep(Vector3 p, Quaternion before)
        {
            Vector3 q0 = Quaternion.Inverse(before) * (p - rig.Target);
            Vector3 q1 = Quaternion.Inverse(rig.Rotation) * (p - rig.Target);
            rig.x += q1.x - q0.x;
            rig.y += q1.y - q0.y;
            rig.dist += q0.z - q1.z;
        }

        static float Wrap(float a)
        {
            if (a > 360f) a -= 360f;
            if (a < -360f) a += 360f;
            return a;
        }

        void Pan(Vector2 px)
        {
            float k = rig.UnitsPerPixel(focus) * cfg.panSpeed;
            rig.x -= px.x * k;
            rig.y -= px.y * k;
            pivotSet = false;
        }

        float Pinch(float ratio, Vector2 at)
        {
            float l = Mathf.Log(Mathf.Clamp(ratio, 0.2f, 5f)) * cfg.zoomSpeed;
            if (cfg.invertZoom) l = -l;
            Zoom(l, at);
            return l;
        }

        float DragZoom(float dy, Vector2 at)
        {
            float l = -dy / Mathf.Max(1, Screen.height) * 3f * cfg.zoomSpeed;
            if (cfg.invertZoom) l = -l;
            Zoom(l, at);
            return l;
        }

        void Zoom(float log, Vector2 at)
        {
            float f1 = Mathf.Clamp(focus * Mathf.Exp(log), rig.MinDist, rig.MaxDist);
            float dk = rig.UnitsPerPixel(focus) - rig.UnitsPerPixel(f1);
            if (cfg.zoomToFingers && !rig.LookAt)
            {
                rig.x += (at.x - Screen.width * 0.5f) * dk;
                rig.y += (at.y - Screen.height * 0.5f) * dk;
            }
            pivotSet = false;
            rig.dist += f1 - focus;
            focus = f1;
        }

        void Roll(float deg, Vector2 at)
        {
            float k = rig.UnitsPerPixel(focus);
            Quaternion r0 = rig.Rotation;
            Vector3 p = rig.Target + r0 * new Vector3(rig.x + (at.x - Screen.width * 0.5f) * k,
                rig.y + (at.y - Screen.height * 0.5f) * k, focus - rig.dist);
            rig.roll = Wrap(rig.roll - deg * cfg.rollSpeed);
            Keep(p, r0);
            pivotSet = false;
        }

        // ------------------------------------------------------------------ letting go

        void Lifted()
        {
            glideMode = 0;
            bool fresh = Time.unscaledTime - lastMoveTime < 0.06f;
            if (cfg.glide > 0.01f && decided && !spent && fresh && !rig.LookAt && (mode == Act.Rotate || mode == Act.Pan))
            {
                glideMode = mode;
                glideVel = velPix;
            }
            liftTime = Time.unscaledTime;
            ResetGesture();
        }

        void Glide()
        {
            bool mouse = Input.GetMouseButton(0) || Input.GetMouseButton(1) || Input.GetMouseButton(2) || Input.mouseScrollDelta.y != 0f;
            if (mouse && Time.unscaledTime > liftTime + 0.15f) { glideMode = 0; return; }
            rig.Read();
            if (Mathf.Abs(Mathf.DeltaAngle(rig.yaw, wYaw)) > 0.02f || Mathf.Abs(rig.x - wX) > 1e-3f || Mathf.Abs(rig.dist - wDist) > 1e-3f)
            { glideMode = 0; return; }
            float dt = Time.unscaledDeltaTime;
            glideVel *= Mathf.Exp(-dt / (0.03f + cfg.glide * 0.5f));
            if (glideVel.magnitude < 12f) { glideMode = 0; return; }
            Apply(glideMode, glideVel * dt);
            Commit();
        }

        void ResetGesture()
        {
            segCount = 0; segKey = 0; decided = false; spent = false; mode = 0; cancelled = false; inMulti = false;
            if (glideMode != Act.Rotate) pivotSet = false;
        }

        // ------------------------------------------------------------------ other plugins' tools

        class Tool { public Type type; public FieldInfo[] flags; public FieldInfo window; public UnityEngine.Object inst; }
        List<Tool> tools;
        static readonly string[] FLAGS = { "paintMode", "ripplePick", "colEdPick", "pickMode" };

        // A paint brush or part picker in another plugin needs the single finger for itself.
        bool ToolActive()
        {
            if (tools == null) FindTools();
            foreach (Tool t in tools)
            {
                if (t.inst == null || !t.inst) t.inst = FindObjectOfType(t.type);
                if (t.inst == null) continue;
                foreach (FieldInfo f in t.flags)
                {
                    if (!(bool)f.GetValue(t.inst)) continue;
                    // the collider picker has a window of its own
                    if (f.Name == "colEdPick" || t.window == null) return true;
                    GameObject w = t.window.GetValue(t.inst) as GameObject;
                    if (w != null && w.activeInHierarchy) return true;
                }
            }
            return false;
        }

        void FindTools()
        {
            const BindingFlags ANY = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;
            tools = new List<Tool>();
            foreach (Assembly a in AppDomain.CurrentDomain.GetAssemblies())
            {
                string n = a.GetName().Name;
                if (n.StartsWith("Unity") || n.StartsWith("System") || n.StartsWith("Assembly-CSharp") || n.StartsWith("Mono")
                    || n == "mscorlib" || n == "netstandard" || n == "TouchCamera") continue;
                Type[] all;
                try { all = a.GetTypes(); } catch { continue; }
                foreach (Type t in all)
                {
                    try
                    {
                        if (t.IsAbstract || t.IsGenericTypeDefinition || !typeof(MonoBehaviour).IsAssignableFrom(t)) continue;
                        var fl = new List<FieldInfo>();
                        foreach (string s in FLAGS)
                        {
                            FieldInfo f = t.GetField(s, ANY);
                            if (f != null && f.FieldType == typeof(bool)) fl.Add(f);
                        }
                        if (fl.Count == 0) continue;
                        FieldInfo w = t.GetField("window", ANY);
                        if (w != null && w.FieldType != typeof(GameObject)) w = null;
                        tools.Add(new Tool { type = t, flags = fl.ToArray(), window = w });
                    }
                    catch { }
                }
            }
        }
    }
}
