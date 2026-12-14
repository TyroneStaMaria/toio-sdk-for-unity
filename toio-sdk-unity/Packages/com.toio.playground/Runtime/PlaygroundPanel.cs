using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UI;

namespace toio.Playground
{
    // A single panel with the same hit targets in desktop and world space.
    internal sealed class PlaygroundPanel
    {
        const int Width = 368, Height = 740, Padding = 24;
        public static readonly Color Mint = new Color32(125, 242, 201, 255);
        public static readonly Color Amber = new Color32(255, 194, 103, 255);
        static readonly Color Ink = new Color32(14, 26, 40, 255);
        static readonly Color Slate = new Color32(42, 59, 78, 255);
        static readonly Color Subtle = new Color32(167, 191, 210, 255);

        readonly RectTransform panel;
        readonly Font font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
        readonly List<(Image image, Color color, Action click)> buttons = new();
        readonly bool headset = ToioMRSetup.OnHeadset;
        readonly Text status;
        readonly Text detail;
        bool placed;
        float aspect;
        int y;

        public PlaygroundPanel(Transform parent)
        {
            var canvas = new GameObject("Playground controls", typeof(Canvas)).GetComponent<Canvas>();
            canvas.transform.SetParent(parent, false);
            canvas.renderMode = headset ? RenderMode.WorldSpace : RenderMode.ScreenSpaceOverlay;
            canvas.sortingOrder = 10;
            if (headset)
            {
                var rt = (RectTransform)canvas.transform;
                rt.sizeDelta = new Vector2(Width, Height);
                rt.localScale = Vector3.one * .00053f;
            }
            else
            {
                var scaler = canvas.gameObject.AddComponent<CanvasScaler>();
                scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
                scaler.referenceResolution = new Vector2(1440, 860);
                scaler.screenMatchMode = CanvasScaler.ScreenMatchMode.MatchWidthOrHeight;
                scaler.matchWidthOrHeight = 1;
            }

            panel = Element("Panel", (RectTransform)canvas.transform, 0, 0, Width, Height);
            panel.anchorMin = panel.anchorMax = new Vector2(headset ? .5f : 1, .5f);
            panel.pivot = new Vector2(headset ? .5f : 1, .5f);
            panel.anchoredPosition = new Vector2(headset ? 0 : -28, 0);
            panel.gameObject.AddComponent<Image>().color = Ink;
            Element("Accent", panel, 0, 0, Width, 5).gameObject.AddComponent<Image>().color = Mint;
            Label("toio   /   PLAYGROUND", panel, Padding, 17, 320, 42, 23, Color.white, true);
            status = Label("", panel, Padding, 55, 320, 52, 17, Mint);
            detail = Label("", panel, Padding, 656, 320, 70, 17, Subtle);
        }

        static RectTransform Element(string name, RectTransform parent, float x, float top, float w, float h)
        {
            var rt = (RectTransform)new GameObject(name, typeof(RectTransform)).transform;
            rt.SetParent(parent, false);
            rt.anchorMin = rt.anchorMax = rt.pivot = new Vector2(0, 1);
            rt.anchoredPosition = new Vector2(x, -top);
            rt.sizeDelta = new Vector2(w, h);
            return rt;
        }

        Text Label(string value, RectTransform parent, int x, int top, float w, int h,
                   int size, Color color, bool bold = false, bool center = false)
        {
            var text = Element("Label", parent, x, top, w, h).gameObject.AddComponent<Text>();
            text.font = font;
            text.fontSize = size;
            text.fontStyle = bold ? FontStyle.Bold : FontStyle.Normal;
            text.alignment = center ? TextAnchor.MiddleCenter : TextAnchor.MiddleLeft;
            text.color = color;
            text.text = value;
            text.raycastTarget = false;
            return text;
        }

        public void SetText(string connection, string hint)
        {
            status.text = connection;
            detail.text = hint;
        }

        public void Reset()
        {
            // Leave the accent and the three permanent labels in place.
            for (int i = panel.childCount - 1; i >= 4; i--)
                UnityEngine.Object.Destroy(panel.GetChild(i).gameObject);
            y = 106;
            buttons.Clear();
        }

        public void Section(string title)
        {
            Label(title, panel, Padding, y + 3, Width - 2 * Padding, 27, 14, Subtle, true);
            y += 34;
        }

        public void Row(params (string label, Action action, Color accent)[] items)
        {
            float w = (Width - Padding * 2f - 8 * (items.Length - 1)) / items.Length;
            float x = Padding;
            foreach (var (label, action, accent) in items)
            {
                var rect = Element(label, panel, x, y, w, 49);
                bool active = accent.a > 0;
                var background = rect.gameObject.AddComponent<Image>();
                background.color = active ? accent : Slate;
                Label(label, rect, 0, 0, w, 49, 18, active ? Ink : Color.white, true, true);
                buttons.Add((background, background.color, action));
                x += w + 8;
            }
            y += 57;
        }

        public void Place(ToioMRSetup setup, bool besideBoard)
        {
            if (!setup.ViewCamera) return;
            if (!headset)
            {
                var camera = setup.ViewCamera;
                if (aspect == camera.aspect) return;
                aspect = camera.aspect;
                const float panelWidth = (Width + 28f) / 860f;
                var size = setup.board.SizeMeters;
                camera.orthographicSize = Mathf.Max(size.y * .60f, size.x * .56f / Mathf.Max(.4f, aspect - panelWidth));
                camera.transform.position = setup.board.transform.position - camera.transform.forward
                    + camera.transform.right * (camera.orthographicSize * panelWidth);
                return;
            }
            var root = panel.parent;
            if (besideBoard)
            {
                var board = setup.board;
                root.SetPositionAndRotation(
                    board.transform.TransformPoint(board.SizeMeters.x / 2f + .131f, .145f, 0),
                    board.transform.rotation * Quaternion.Euler(46, 0, 0));
                placed = false;
            }
            else if (!placed)
            {
                var eye = setup.ViewCamera.transform;
                var forward = Vector3.ProjectOnPlane(eye.forward, Vector3.up).normalized;
                if (forward.sqrMagnitude < .5f || eye.position.sqrMagnitude < .0001f) return;
                root.SetPositionAndRotation(eye.position + forward * .58f - Vector3.up * .075f,
                    Quaternion.LookRotation(forward, Vector3.up));
                placed = true;
            }
        }

        public bool Point(Ray ray, bool click, out Vector3 hit)
        {
            hit = default;
            Vector2 local;
            if (headset)
            {
                var plane = new Plane(panel.forward, panel.position);
                if (!plane.Raycast(ray, out float distance)) return false;
                hit = ray.GetPoint(distance);
                local = panel.InverseTransformPoint(hit);
            }
            else
            {
                if (Mouse.current == null) return false;
                RectTransformUtility.ScreenPointToLocalPointInRectangle(panel,
                    Mouse.current.position.ReadValue(), null, out local);
            }
            bool inside = panel.rect.Contains(local);
            Action invoke = null;
            foreach (var (image, color, action) in buttons)
            {
                var rect = image.rectTransform;
                bool over = inside && rect.rect.Contains(rect.InverseTransformPoint(panel.TransformPoint(local)));
                image.color = over ? Color.Lerp(color, Color.white, .22f) : color;
                if (over && click) invoke = action;
            }
            invoke?.Invoke();
            return inside;
        }
    }
}
