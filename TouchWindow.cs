using System;
using System.Collections.Generic;
using System.Globalization;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace TouchCamera
{
    /// <summary>Drag a window by its background.</summary>
    public class WindowDrag : MonoBehaviour, IDragHandler, IPointerDownHandler
    {
        public void OnDrag(PointerEventData e)
        {
            Canvas c = GetComponentInParent<Canvas>();
            float s = c != null ? c.rootCanvas.scaleFactor : 1f;
            ((RectTransform)transform).anchoredPosition += e.delta / Mathf.Max(0.01f, s);
        }
        public void OnPointerDown(PointerEventData e) { transform.SetAsLastSibling(); }
    }

    public partial class TouchCameraPlugin
    {
        const float W = 400f, H = 560f, PAD = 12f;
        static readonly Color BG = new Color(0.13f, 0.13f, 0.15f, 1f);
        static readonly Color ROW = new Color(0.22f, 0.22f, 0.26f, 1f);
        static readonly Color INK = new Color(0.05f, 0.05f, 0.07f, 1f);
        static readonly Color GREEN = new Color(0.25f, 0.75f, 0.4f, 1f);
        static readonly Color CHIP = new Color(0.22f, 0.30f, 0.55f, 0.95f);

        GameObject window;
        RectTransform content;
        Font font;
        Text status;
        float rowY;
        bool loading;
        Sprite round;
        readonly List<Action> refresh = new List<Action>();

        GameObject tip;
        string tipFor;
        float tipLeft;

        readonly List<string> undo = new List<string>();
        readonly List<string> redo = new List<string>();
        GameObject warnButton;
        float nextWarn;
        string lastKey = "";
        float lastEdit, saveAt;

        void BuildWindow()
        {
            font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
            round = Circle();
            GameObject seed = new GameObject("TouchCameraWindow", typeof(RectTransform), typeof(CanvasRenderer), typeof(Image));
            window = (GameObject)VNyanInterface.VNyanInterface.VNyanUI.instantiateUIPrefab(seed);
            Destroy(seed);
            if (window == null) return;
            window.name = "TouchCameraWindow";
            RectTransform rt = (RectTransform)window.transform;
            rt.anchorMin = rt.anchorMax = rt.pivot = new Vector2(0.5f, 0.5f);
            rt.sizeDelta = new Vector2(W, H);
            rt.anchoredPosition = Vector2.zero;
            rt.localScale = Vector3.one;
            window.GetComponent<Image>().color = BG;
            window.AddComponent<WindowDrag>();

            Label(rt, "Title", "Touch Camera", PAD, 10f, W - 90f, 22f, 15, FontStyle.Bold);
            status = Label(rt, "Label_Status", "", PAD, 34f, W - 2f * PAD, 18f, 11, FontStyle.Italic);
            PluginChrome.EnsureCloseX(rt, delegate { window.SetActive(false); }, font);
            PluginChrome.CheckForUpdate(this, rt, REPO, VERSION, "[TouchCamera] ", font, 0f);

            RectTransform view = Box(rt, "Viewport", PAD, 56f, W - 2f * PAD, H - 56f - 46f, new Color(0f, 0f, 0f, 0.01f));
            view.gameObject.AddComponent<RectMask2D>();
            content = Box(view, "Content", 0f, 0f, W - 2f * PAD, 100f, Color.clear);
            content.GetComponent<Image>().raycastTarget = false;
            ScrollRect sr = view.gameObject.AddComponent<ScrollRect>();
            sr.content = content; sr.viewport = view; sr.horizontal = false;
            sr.movementType = ScrollRect.MovementType.Clamped; sr.scrollSensitivity = 24f;

            Rows();
            content.sizeDelta = new Vector2(W - 2f * PAD, rowY + 6f);

            float bw = (W - 2f * PAD - 12f) / 3f, by = H - 38f;
            Btn(rt, "Button_Undo", "Undo", PAD, by, bw, 26f, Undo);
            Btn(rt, "Button_Redo", "Redo", PAD + bw + 6f, by, bw, 26f, Redo);
            Btn(rt, "Button_Defaults", "Defaults", PAD + 2f * (bw + 6f), by, bw, 26f, delegate
            {
                Touched("defaults");
                cfg = new Config();
                PushToUi();
            });
            PushToUi();
            window.SetActive(false);
        }

        void Rows()
        {
            Toggle("On", "Turns touch steering on or off.", () => cfg.enabled, v => cfg.enabled = v);

            Head("Gestures");
            Choice("Gesture style", "How the fingers steer.\n\nPinch zoom, 2-finger pan: 1 finger turns, pinching zooms, dragging 2 fingers pans.\n\n2-finger zoom, 3-finger pan: 1 finger turns, dragging 2 fingers up or down (or pinching) zooms, dragging 3 fingers pans. Windows has its own 3-finger swipes: if they get in the way, turn them off in Settings, Bluetooth & devices, Touch.",
                new[] { "Pinch zoom, 2-finger pan", "2-finger zoom, 3-finger pan" }, () => cfg.style, v => cfg.style = v);
            Button touch = Btn(content, "Button_WindowsTouch", "Windows 3-finger swipes are on: open Windows settings", 0f, rowY, W - 2f * PAD - 24f, 26f,
                delegate { Application.OpenURL("ms-settings:devices-touch"); });
            Help(content, "WindowsTouch", "Windows keeps 3-finger drags for itself, so 3-finger panning cannot work until you turn off 'Three- and four-finger touch gestures' on that page. It changes this for every program.", W - 2f * PAD - 18f, rowY + 6f);
            warnButton = touch.gameObject;
            rowY += 29f;
            Toggle("One movement at a time", "With 2 fingers, picks zoom or pan from your first movement and stays with it until you lift. Off: both happen together.",
                () => cfg.oneAtATime, v => cfg.oneAtATime = v);
            Toggle("Twist 2 fingers to tilt", "Turning 2 fingers like a dial tilts the camera sideways.", () => cfg.twist, v => cfg.twist = v);
            Toggle("Double tap resets the view", "Two quick taps on the 3D view glide back to VNyan's default camera.", () => cfg.doubleTap, v => cfg.doubleTap = v);
            Toggle("Alt / Ctrl / Shift pick one", "While touching: Alt only turns, Ctrl only pans, Shift only zooms, with any number of fingers.",
                () => cfg.keyLocks, v => cfg.keyLocks = v);
            Toggle("Only while a key is held", "Touch steers only while Alt, Ctrl or Shift is held, so stray touches do nothing.", () => cfg.needKey, v => cfg.needKey = v);

            Head("Speed");
            Slide("Rotate speed", "How far the view turns per swipe.", 0.1f, 4f, () => cfg.rotateSpeed, v => cfg.rotateSpeed = v);
            Slide("Pan speed", "1 keeps the avatar right under your fingers.", 0.1f, 4f, () => cfg.panSpeed, v => cfg.panSpeed = v);
            Slide("Zoom speed", "1 follows your fingers exactly.", 0.1f, 4f, () => cfg.zoomSpeed, v => cfg.zoomSpeed = v);
            Slide("Tilt speed", "Speed of the twist gesture.", 0.1f, 4f, () => cfg.rollSpeed, v => cfg.rollSpeed = v);
            Slide("Glide", "How long the view keeps drifting after a flick. 0 stops at once.", 0f, 1f, () => cfg.glide, v => cfg.glide = v);

            Head("Feel");
            Toggle("Turn around view centre", "Turns around whatever is in the middle of the view. Off: always turns around the avatar, like the mouse does.",
                () => cfg.orbitView, v => cfg.orbitView = v);
            Toggle("Zoom towards fingers", "Keeps the spot between your fingers in place while zooming. Off: zooms to the middle.",
                () => cfg.zoomToFingers, v => cfg.zoomToFingers = v);
            Toggle("Flip left / right", "Turns the other way for sideways swipes.", () => cfg.invertX, v => cfg.invertX = v);
            Toggle("Flip up / down", "Turns the other way for up and down swipes.", () => cfg.invertY, v => cfg.invertY = v);
            Toggle("Flip zoom", "Swaps zooming in and out.", () => cfg.invertZoom, v => cfg.invertZoom = v);
            Toggle("Pause for paint tools", "While a paint brush or part picker of another plugin is on, 1 finger is left to it. 2 or 3 fingers still steer.",
                () => cfg.pauseForTools, v => cfg.pauseForTools = v);
            Slide("Start distance (mm)", "How far a finger moves before the view follows.", 0f, 10f, () => cfg.startMm, v => cfg.startMm = v);
            Slide("Decide distance (mm)", "How far 2 fingers move before zoom or pan is picked. Higher guesses better, lower reacts sooner.",
                0.5f, 15f, () => cfg.decideMm, v => cfg.decideMm = v);
        }

        void ToggleWindow()
        {
            if (window == null) return;
            window.SetActive(!window.activeSelf);
            if (window.activeSelf) { PushToUi(); window.transform.SetAsLastSibling(); }
        }

        void WindowTick()
        {
            if (saveAt > 0f && Time.unscaledTime > saveAt) { saveAt = 0f; cfg.Save(); }
            if (window == null || !window.activeSelf) { if (tip != null) CloseTip(); return; }
            string s = !Input.touchSupported ? "no touchscreen found" : doing != "" ? doing
                : onUi.Count > 0 ? "finger on " + lastBlocker + ": view left alone" : cfg.enabled ? "ready" : "off";
            if (status.text != s) status.text = s;
            if (Time.unscaledTime > nextWarn)
            {
                nextWarn = Time.unscaledTime + 1f;
                bool on = WindowsGestures.On;
                warnButton.GetComponent<Button>().interactable = on;
                warnButton.GetComponentInChildren<Text>().text = on
                    ? "Windows 3-finger swipes are on: open Windows settings" : "Windows 3-finger swipes are off: 3-finger pan is ready";
            }
            if (tip != null)
            {
                bool over = RectTransformUtility.RectangleContainsScreenPoint((RectTransform)tip.transform, Input.mousePosition, TipCam());
                if (over) tipLeft = 5f; else tipLeft -= Time.unscaledDeltaTime;
                if (tipLeft <= 0f) CloseTip();
            }
            bool ctrl = Input.GetKey(KeyCode.LeftControl) || Input.GetKey(KeyCode.RightControl);
            if (ctrl && Input.GetKeyDown(KeyCode.Z) && RectTransformUtility.RectangleContainsScreenPoint((RectTransform)window.transform, Input.mousePosition, TipCam()))
            {
                if (Input.GetKey(KeyCode.LeftShift) || Input.GetKey(KeyCode.RightShift)) Redo(); else Undo();
            }
        }

        Camera TipCam()
        {
            Canvas c = window.GetComponentInParent<Canvas>();
            return c == null || c.rootCanvas.renderMode == RenderMode.ScreenSpaceOverlay ? null : c.rootCanvas.worldCamera;
        }

        // ------------------------------------------------------------------ undo

        void Touched(string key)
        {
            if (key != lastKey || Time.unscaledTime - lastEdit > 1f)
            {
                undo.Add(cfg.ToJson());
                if (undo.Count > 100) undo.RemoveAt(0);
                redo.Clear();
            }
            lastKey = key;
            lastEdit = Time.unscaledTime;
            saveAt = Time.unscaledTime + 0.5f;
        }

        void Undo() { Step(undo, redo); }
        void Redo() { Step(redo, undo); }

        void Step(List<string> from, List<string> to)
        {
            if (from.Count == 0) return;
            to.Add(cfg.ToJson());
            cfg = Config.FromJson(from[from.Count - 1]);
            from.RemoveAt(from.Count - 1);
            lastKey = "";
            saveAt = Time.unscaledTime + 0.5f;
            PushToUi();
        }

        void PushToUi()
        {
            loading = true;
            try { foreach (Action a in refresh) a(); }
            finally { loading = false; }
        }

        // ------------------------------------------------------------------ rows

        void Head(string s)
        {
            rowY += 6f;
            Label(content, "Hdr_" + s, s, 0f, rowY, 300f, 20f, 13, FontStyle.Bold);
            rowY += 24f;
        }

        void Toggle(string name, string help, Func<bool> get, Action<bool> set)
        {
            RectTransform row = Box(content, "Toggle_" + name, 0f, rowY, W - 2f * PAD - 24f, 26f, new Color(0f, 0f, 0f, 0.01f));
            RectTransform box = Box(row, "Box", 2f, 4f, 18f, 18f, Color.white);
            RectTransform tick = Box(box, "Tick", 3f, 3f, 12f, 12f, GREEN);
            Label(row, "Text", name, 28f, 0f, 280f, 26f, 12, FontStyle.Normal);
            Button b = row.gameObject.AddComponent<Button>();
            b.transition = Selectable.Transition.None;
            b.onClick.AddListener(delegate { Touched(name); set(!get()); PushToUi(); });
            refresh.Add(delegate { tick.gameObject.SetActive(get()); });
            Help(content, name, help, W - 2f * PAD - 18f, rowY + 6f);
            rowY += 29f;
        }

        void Choice(string name, string help, string[] names, Func<int> get, Action<int> set)
        {
            Label(content, "Lbl_" + name, name, 0f, rowY, 110f, 26f, 12, FontStyle.Normal);
            for (int i = 0; i < names.Length; i++)
            {
                int v = i;
                Button b = Btn(content, "Choice_" + name + "_" + i, names[i], 112f, rowY, W - 2f * PAD - 112f - 24f, 26f,
                    delegate { Touched(name); set(v); PushToUi(); });
                Image img = b.GetComponent<Image>();
                Text t = b.GetComponentInChildren<Text>();
                refresh.Add(delegate
                {
                    img.color = get() == v ? GREEN : ROW;
                    t.color = get() == v ? INK : Color.white;
                });
                if (i == 0) Help(content, name, help, W - 2f * PAD - 18f, rowY + 6f);
                rowY += 29f;
            }
        }

        void Slide(string name, string help, float min, float max, Func<float> get, Action<float> set)
        {
            Text lab = Label(content, "Lbl_" + name, name, 0f, rowY, 104f, 30f, 12, FontStyle.Normal);
            lab.horizontalOverflow = HorizontalWrapMode.Wrap;
            Help(content, name, help, 108f, rowY + 8f);
            float sw = W - 2f * PAD - 130f - 64f;

            RectTransform rt = Box(content, "Slider_" + name, 128f, rowY + 3f, sw, 24f, new Color(0f, 0f, 0f, 0.01f));
            RectTransform track = Stretch(rt, "Track", ROW, new Vector2(0f, 9f), new Vector2(0f, -9f));
            track.GetComponent<Image>().raycastTarget = false;
            RectTransform fillArea = Stretch(rt, "FillArea", Color.clear, new Vector2(8f, 9f), new Vector2(-8f, -9f));
            RectTransform fill = Stretch(fillArea, "Fill", GREEN, Vector2.zero, Vector2.zero);
            RectTransform handleArea = Stretch(rt, "HandleArea", Color.clear, new Vector2(8f, 0f), new Vector2(-8f, 0f));
            RectTransform handle = Stretch(handleArea, "Handle", Color.white, Vector2.zero, Vector2.zero);
            handle.sizeDelta = new Vector2(18f, -6f);
            handle.GetComponent<Image>().sprite = round;
            fillArea.GetComponent<Image>().raycastTarget = false;
            handleArea.GetComponent<Image>().raycastTarget = false;
            Slider s = rt.gameObject.AddComponent<Slider>();
            s.fillRect = fill; s.handleRect = handle; s.targetGraphic = handle.GetComponent<Image>();
            s.minValue = min; s.maxValue = max;

            RectTransform fr = Box(content, "Value_" + name, 128f + sw + 8f, rowY + 4f, 54f, 22f, Color.white);
            Text ft = Label(fr, "Text", "", 4f, 0f, 46f, 22f, 12, FontStyle.Normal);
            ft.color = INK; ft.alignment = TextAnchor.MiddleRight; ft.supportRichText = false;
            InputField f = fr.gameObject.AddComponent<InputField>();
            f.textComponent = ft;
            f.contentType = InputField.ContentType.DecimalNumber;

            s.onValueChanged.AddListener(v =>
            {
                if (loading) return;
                Touched(name);
                set(v);
                if (!f.isFocused) f.text = Num(v);
            });
            f.onEndEdit.AddListener(txt =>
            {
                float v;
                bool enter = Input.GetKey(KeyCode.Return) || Input.GetKey(KeyCode.KeypadEnter);
                if (enter && float.TryParse(txt.Replace(',', '.'), NumberStyles.Float, CultureInfo.InvariantCulture, out v))
                {
                    Touched(name);
                    set(Mathf.Clamp(v, min, max));
                }
                loading = true;
                s.value = get();
                loading = false;
                f.text = Num(get());
            });
            refresh.Add(delegate { s.value = get(); if (!f.isFocused) f.text = Num(get()); });
            rowY += 33f;
        }

        static string Num(float v) { return v.ToString("0.##", CultureInfo.InvariantCulture); }

        // ------------------------------------------------------------------ help bubbles

        void Help(RectTransform parent, string key, string text, float x, float y)
        {
            Button b = Btn(parent, "Help_" + key, "?", x, y, 13f, 13f, null);
            b.GetComponent<Image>().color = CHIP;
            Text t = b.GetComponentInChildren<Text>();
            t.fontSize = 10; t.fontStyle = FontStyle.Bold;
            RectTransform at = (RectTransform)b.transform;
            b.onClick.AddListener(delegate
            {
                bool same = tip != null && tipFor == key;
                CloseTip();
                if (!same) OpenTip(key, text, at);
            });
        }

        void OpenTip(string key, string text, RectTransform at)
        {
            RectTransform win = (RectTransform)window.transform;
            RectTransform rt = Box(win, "Tip", 0f, 0f, 280f, 60f, new Color(0.06f, 0.06f, 0.09f, 1f));
            Text t = Label(rt, "Text", text, 10f, 8f, 240f, 20f, 11, FontStyle.Normal);
            t.horizontalOverflow = HorizontalWrapMode.Wrap;
            t.alignment = TextAnchor.UpperLeft;
            float h = t.preferredHeight + 18f;
            t.rectTransform.sizeDelta = new Vector2(240f, h - 14f);
            rt.sizeDelta = new Vector2(280f, h);
            Btn(rt, "Close", "x", 258f, 4f, 18f, 18f, CloseTip);
            Vector3 local = win.InverseTransformPoint(at.position);
            float top = win.rect.yMax - local.y;
            float y = top - h - 6f;
            if (y < 4f) y = Mathf.Min(top + 20f, H - h - 4f);
            float x = Mathf.Clamp(local.x - win.rect.xMin - 140f, 4f, W - 284f);
            rt.anchoredPosition = new Vector2(x, -y);
            rt.SetAsLastSibling();
            tip = rt.gameObject;
            tipFor = key;
            tipLeft = 5f;
        }

        void CloseTip()
        {
            if (tip != null) Destroy(tip);
            tip = null;
        }

        // ------------------------------------------------------------------ building blocks

        RectTransform Box(Transform parent, string name, float x, float y, float w, float h, Color col)
        {
            GameObject go = new GameObject(name, typeof(RectTransform), typeof(CanvasRenderer), typeof(Image));
            RectTransform rt = (RectTransform)go.transform;
            rt.SetParent(parent, false);
            rt.anchorMin = rt.anchorMax = rt.pivot = new Vector2(0f, 1f);
            rt.anchoredPosition = new Vector2(x, -y);
            rt.sizeDelta = new Vector2(w, h);
            go.GetComponent<Image>().color = col;
            return rt;
        }

        RectTransform Stretch(Transform parent, string name, Color col, Vector2 min, Vector2 max)
        {
            RectTransform rt = Box(parent, name, 0f, 0f, 0f, 0f, col);
            rt.anchorMin = Vector2.zero; rt.anchorMax = Vector2.one; rt.pivot = new Vector2(0.5f, 0.5f);
            rt.offsetMin = min; rt.offsetMax = max;
            return rt;
        }

        Text Label(Transform parent, string name, string s, float x, float y, float w, float h, int size, FontStyle style)
        {
            GameObject go = new GameObject(name, typeof(RectTransform), typeof(CanvasRenderer), typeof(Text));
            RectTransform rt = (RectTransform)go.transform;
            rt.SetParent(parent, false);
            rt.anchorMin = rt.anchorMax = rt.pivot = new Vector2(0f, 1f);
            rt.anchoredPosition = new Vector2(x, -y);
            rt.sizeDelta = new Vector2(w, h);
            Text t = go.GetComponent<Text>();
            t.font = font; t.text = s; t.fontSize = size; t.fontStyle = style; t.color = Color.white;
            t.alignment = TextAnchor.MiddleLeft;
            t.horizontalOverflow = HorizontalWrapMode.Overflow;
            t.verticalOverflow = VerticalWrapMode.Overflow;
            t.raycastTarget = false;
            return t;
        }

        Button Btn(Transform parent, string name, string s, float x, float y, float w, float h, Action click)
        {
            RectTransform rt = Box(parent, name, x, y, w, h, ROW);
            Button b = rt.gameObject.AddComponent<Button>();
            b.targetGraphic = rt.GetComponent<Image>();
            Text t = Label(rt, "Text", s, 0f, 0f, w, h, 12, FontStyle.Normal);
            t.alignment = TextAnchor.MiddleCenter;
            if (click != null)
                b.onClick.AddListener(delegate
                {
                    try { click(); }
                    catch (Exception e) { Debug.LogError("[TouchCamera] " + name + ": " + e); }
                });
            return b;
        }

        static Sprite Circle()
        {
            const int n = 48;
            Texture2D t = new Texture2D(n, n, TextureFormat.RGBA32, false);
            for (int y = 0; y < n; y++)
                for (int x = 0; x < n; x++)
                {
                    float r = new Vector2(x - (n - 1) * 0.5f, y - (n - 1) * 0.5f).magnitude;
                    t.SetPixel(x, y, new Color(1f, 1f, 1f, Mathf.Clamp01(n * 0.5f - 0.5f - r)));
                }
            t.Apply();
            return Sprite.Create(t, new Rect(0, 0, n, n), new Vector2(0.5f, 0.5f));
        }
    }
}
