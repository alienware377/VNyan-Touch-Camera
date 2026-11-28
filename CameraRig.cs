using System;
using System.Collections.Generic;
using System.Reflection;
using UnityEngine;

namespace TouchCamera
{
    /// <summary>
    /// Reads and writes VNyan's orbit camera. Everything goes through reflection, so the plugin
    /// keeps loading when VNyan's internal names change between versions.
    /// </summary>
    internal class CameraRig
    {
        const BindingFlags ANY = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;

        Type type;
        Component orbit;
        Camera cam;
        FieldInfo fTarget, fDist, fX, fY, fZ, fMin, fMax, fLookAt, fLookDist;
        FieldInfo[] speeds;
        FieldInfo fYaw, fPitch;
        MethodInfo mGetPos, mCancel, mReset;
        float nextLook;

        // what VNyan had before its own mouse control was held back
        bool held;
        float[] heldSpeeds;
        float realMin, realMax;
        bool widened;

        public float yaw, pitch, roll, x, y, dist;
        public string problem = "looking for the camera";

        public bool Find()
        {
            if (orbit != null && orbit) return fYaw != null;
            orbit = null; held = false; widened = false;
            if (Time.unscaledTime < nextLook) return false;
            nextLook = Time.unscaledTime + 2f;
            if (type == null)
            {
                foreach (Assembly a in AppDomain.CurrentDomain.GetAssemblies())
                    if (a.GetName().Name == "Assembly-CSharp") { type = a.GetType("OrbitCamera"); break; }
                if (type == null) { problem = "this VNyan version's camera is not supported yet"; return false; }
                fTarget = type.GetField("target", ANY);
                fDist = type.GetField("distance", ANY);
                fX = type.GetField("xPos", ANY);
                fY = type.GetField("yPos", ANY);
                fZ = type.GetField("z", ANY);
                fMin = type.GetField("distanceMin", ANY);
                fMax = type.GetField("distanceMax", ANY);
                fLookAt = type.GetField("lookAtCamera", ANY);
                fLookDist = type.GetField("lookAtDistance", ANY);
                var sp = new List<FieldInfo>();
                foreach (string n in new[] { "xSpeed", "ySpeed", "xMoveSpeed", "yMoveSpeed", "yZoomSpeed" })
                {
                    FieldInfo f = type.GetField(n, ANY);
                    if (f != null && f.FieldType == typeof(float)) sp.Add(f);
                }
                speeds = sp.ToArray();
                mGetPos = type.GetMethod("GetCameraPosition", ANY, null, Type.EmptyTypes, null);
                mCancel = type.GetMethod("SetCameraPositionTarget", ANY, null,
                    new[] { typeof(Vector3), typeof(Quaternion), typeof(float) }, null);
                mReset = type.GetMethod("ResetCamera", ANY, null, new[] { typeof(float) }, null);
            }
            if (fTarget == null || fDist == null || fX == null || fY == null || fZ == null || fMin == null
                || fMax == null || mGetPos == null)
            { problem = "this VNyan version's camera is not supported yet"; return false; }

            orbit = (Component)UnityEngine.Object.FindObjectOfType(type);
            if (orbit == null) { problem = "VNyan's own camera is off (a custom camera is in use)"; return false; }
            cam = orbit.GetComponent<Camera>();
            if (fYaw == null) ProbeAngles();
            if (fYaw == null) { problem = "could not read the camera angle in this VNyan version"; return false; }
            problem = null;
            realMin = (float)fMin.GetValue(orbit);
            realMax = (float)fMax.GetValue(orbit);
            return true;
        }

        // The two angles are private with scrambled names: change each private number for a
        // moment and see which one the public camera position reports back.
        void ProbeAngles()
        {
            object cp = mGetPos.Invoke(orbit, null);
            FieldInfo rot = cp.GetType().GetField("Rot", ANY);
            if (rot == null) return;
            Vector2 before = (Vector2)rot.GetValue(cp);
            foreach (FieldInfo f in type.GetFields(BindingFlags.Instance | BindingFlags.NonPublic))
            {
                if (f.FieldType != typeof(float)) continue;
                float was = (float)f.GetValue(orbit);
                f.SetValue(orbit, was + 1f);
                Vector2 now = (Vector2)rot.GetValue(mGetPos.Invoke(orbit, null));
                f.SetValue(orbit, was);
                if (Mathf.Abs(now.x - before.x) > 0.5f) fYaw = f;
                if (Mathf.Abs(now.y - before.y) > 0.5f) fPitch = f;
            }
            if (fPitch == null) fYaw = null;
        }

        public bool Live { get { return orbit != null && orbit && ((Behaviour)orbit).isActiveAndEnabled; } }
        public bool LookAt { get { return fLookAt != null && (bool)fLookAt.GetValue(orbit); } }
        public Vector3 Target { get { return ((Transform)fTarget.GetValue(orbit)).position; } }
        public float MinDist { get { return Mathf.Max(0.01f, realMin); } }
        public float MaxDist { get { return Mathf.Max(MinDist, realMax); } }
        public Quaternion Rotation { get { return Quaternion.Euler(pitch, yaw, roll); } }

        public void Read()
        {
            yaw = (float)fYaw.GetValue(orbit);
            pitch = (float)fPitch.GetValue(orbit);
            roll = (float)fZ.GetValue(orbit);
            x = (float)fX.GetValue(orbit);
            y = (float)fY.GetValue(orbit);
            dist = (float)fDist.GetValue(orbit);
        }

        public void Write()
        {
            fYaw.SetValue(orbit, yaw);
            fPitch.SetValue(orbit, pitch);
            fZ.SetValue(orbit, roll);
            fX.SetValue(orbit, x);
            fY.SetValue(orbit, y);
            fDist.SetValue(orbit, dist);
            if (fLookDist != null && LookAt && (float)fLookDist.GetValue(orbit) != -1f)
                fLookDist.SetValue(orbit, Mathf.Max(MinDist, dist));
            if (held) { fMin.SetValue(orbit, dist); fMax.SetValue(orbit, dist); }
        }

        /// <summary>World size of one screen pixel at the given depth.</summary>
        public float UnitsPerPixel(float depth)
        {
            float h = Mathf.Max(1, Screen.height);
            if (cam == null) return depth / h;
            if (cam.orthographic) return 2f * cam.orthographicSize / h;
            return 2f * depth * Mathf.Tan(cam.fieldOfView * 0.5f * Mathf.Deg2Rad) / h;
        }

        /// <summary>Stops a camera move that is still gliding to a saved position.</summary>
        public void CancelTransition()
        {
            if (mCancel != null)
                mCancel.Invoke(orbit, new object[] { orbit.transform.position, orbit.transform.rotation, 0f });
        }

        public void ResetView(float seconds)
        {
            if (mReset != null && Live) mReset.Invoke(orbit, new object[] { seconds });
        }

        /// <summary>Holds back VNyan's own Alt/Ctrl mouse control while fingers steer.</summary>
        public void Hold()
        {
            if (held || !Live) return;
            heldSpeeds = new float[speeds.Length];
            for (int i = 0; i < speeds.Length; i++)
            {
                heldSpeeds[i] = (float)speeds[i].GetValue(orbit);
                speeds[i].SetValue(orbit, 0f);
            }
            if (!widened)
            {
                realMin = (float)fMin.GetValue(orbit);
                realMax = (float)fMax.GetValue(orbit);
            }
            held = true;
            float d = (float)fDist.GetValue(orbit);
            fMin.SetValue(orbit, d);
            fMax.SetValue(orbit, d);
        }

        public void Release()
        {
            if (!held) return;
            held = false;
            if (orbit == null || !orbit) return;
            for (int i = 0; i < speeds.Length; i++) speeds[i].SetValue(orbit, heldSpeeds[i]);
            // Turning around a point can leave the orbit distance outside VNyan's range. Keep the
            // range wide enough that the next Alt press does not make the view jump.
            float d = (float)fDist.GetValue(orbit);
            widened = d < realMin || d > realMax;
            fMin.SetValue(orbit, Mathf.Min(realMin, d));
            fMax.SetValue(orbit, Mathf.Max(realMax, d));
        }

        /// <summary>Puts VNyan's own zoom range back once the distance is inside it again.</summary>
        public void Tidy()
        {
            if (!widened || held || orbit == null || !orbit) return;
            float d = (float)fDist.GetValue(orbit);
            if (d < realMin || d > realMax) return;
            fMin.SetValue(orbit, realMin);
            fMax.SetValue(orbit, realMax);
            widened = false;
        }

        public void RestoreAll()
        {
            Release();
            if (!widened || orbit == null || !orbit) return;
            fMin.SetValue(orbit, realMin);
            fMax.SetValue(orbit, realMax);
            widened = false;
        }
    }
}
