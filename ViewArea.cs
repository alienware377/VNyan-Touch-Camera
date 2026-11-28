using System.Collections.Generic;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace TouchCamera
{
    /// <summary>Tells the open 3D view apart from windows, panels and buttons drawn over it.</summary>
    internal static class ViewArea
    {
        static readonly List<RaycastResult> hits = new List<RaycastResult>();
        static PointerEventData ped;

        /// <summary>What is in the way at this screen point, or null for the bare 3D view.</summary>
        public static string Blocker(Vector2 p)
        {
            if (p.x < 0f || p.y < 0f || p.x >= Screen.width || p.y >= Screen.height) return "outside";
            EventSystem es = EventSystem.current;
            if (es != null)
            {
                if (ped == null) ped = new PointerEventData(es);
                ped.position = p;
                hits.Clear();
                es.RaycastAll(ped, hits);
                foreach (RaycastResult h in hits)
                {
                    if (h.gameObject == null || h.module is PhysicsRaycaster) continue;   // 3D objects are part of the view
                    Canvas c = h.gameObject.GetComponentInParent<Canvas>();
                    if (c != null && c.rootCanvas.renderMode == RenderMode.WorldSpace) continue;
                    return h.gameObject.name;
                }
            }
            // Some windows have parts that do not react to clicks (backgrounds, labels, gaps).
            // Anything visible there still counts as the window.
            foreach (Canvas c in Object.FindObjectsOfType<Canvas>())
            {
                if (!c.isActiveAndEnabled || c.rootCanvas.renderMode == RenderMode.WorldSpace) continue;
                IList<Graphic> list = GraphicRegistry.GetGraphicsForCanvas(c);
                for (int i = 0; i < list.Count; i++)
                    if (Covers(list[i], p)) return list[i].name;
            }
            return null;
        }

        static bool Covers(Graphic g, Vector2 p)
        {
            if (g == null || !g.isActiveAndEnabled || g.canvasRenderer.cull || g.color.a < 0.05f) return false;
            if (g.canvasRenderer.GetAlpha() < 0.05f || g.canvasRenderer.GetInheritedAlpha() < 0.05f) return false;
            Canvas root = g.canvas != null ? g.canvas.rootCanvas : null;
            if (root == null) return false;
            Camera cam = root.renderMode == RenderMode.ScreenSpaceOverlay ? null : root.worldCamera;
            if (!RectTransformUtility.RectangleContainsScreenPoint(g.rectTransform, p, cam)) return false;
            Rect r = RectTransformUtility.PixelAdjustRect(g.rectTransform, root);
            Vector3 s = g.rectTransform.lossyScale;
            Vector3 rs = root.transform.lossyScale;
            float w = r.width * Mathf.Abs(s.x), h = r.height * Mathf.Abs(s.y);
            Rect full = ((RectTransform)root.transform).rect;
            // full-screen overlays that ignore clicks (fades, picture frames) are not windows
            if (w >= full.width * Mathf.Abs(rs.x) * 0.9f && h >= full.height * Mathf.Abs(rs.y) * 0.9f) return false;
            for (Transform t = g.transform.parent; t != null; t = t.parent)
            {
                if (t.GetComponent<RectMask2D>() == null && t.GetComponent<Mask>() == null) continue;
                if (!RectTransformUtility.RectangleContainsScreenPoint((RectTransform)t, p, cam)) return false;
            }
            return true;
        }
    }
}
