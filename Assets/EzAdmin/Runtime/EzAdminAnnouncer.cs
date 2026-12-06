// Copyright (c) 2026 EzAdmin. All rights reserved.
// Licensed under the EzAdmin Client License. See LICENSE-CLIENT.txt.

using System.Collections;
using UnityEngine;
using UnityEngine.UI;

namespace EzAdmin.Client
{

    [DisallowMultipleComponent]
    public sealed class EzAdminAnnouncer : MonoBehaviour
    {
        private const float VrDistance = 1.6f;
        private const float VrScale = 0.0012f;

        private static EzAdminAnnouncer _instance;

        private Canvas _canvas;
        private Text _text;
        private Coroutine _hide;
        private bool _vr;

        public static void Show(string message, float seconds = 8f)
        {
            if (string.IsNullOrEmpty(message)) return;
            if (_instance == null)
            {
                var go = new GameObject("EzAdmin Announcer");
                DontDestroyOnLoad(go);
                _instance = go.AddComponent<EzAdminAnnouncer>();
            }
            _instance.Display(message, Mathf.Clamp(seconds, 3f, 30f));
        }

        private static bool IsVr()
        {
            return UnityEngine.XR.XRSettings.isDeviceActive;
        }

        private void Display(string message, float seconds)
        {
            bool vr = IsVr();
            if (_canvas == null || vr != _vr) Build(vr);
            _text.text = message;
            _canvas.gameObject.SetActive(true);
            if (_vr) PlaceInFrontOfCamera(true);
            if (_hide != null) StopCoroutine(_hide);
            _hide = StartCoroutine(HideSoon(seconds));
        }

        private IEnumerator HideSoon(float seconds)
        {
            yield return new WaitForSecondsRealtime(seconds);
            if (_canvas != null) _canvas.gameObject.SetActive(false);
        }

        private void LateUpdate()
        {

            if (_vr && _canvas != null && _canvas.gameObject.activeSelf) PlaceInFrontOfCamera(false);
        }

        private void PlaceInFrontOfCamera(bool snap)
        {
            var cam = Camera.main;
            if (cam == null) return;
            Vector3 forward = cam.transform.forward;
            forward.y = 0f;
            if (forward.sqrMagnitude < 0.001f) forward = cam.transform.up;
            forward.Normalize();
            Vector3 target = cam.transform.position + forward * VrDistance + Vector3.up * 0.25f;
            Transform t = _canvas.transform;
            t.position = snap ? target : Vector3.Lerp(t.position, target, Time.unscaledDeltaTime * 3f);
            t.rotation = Quaternion.LookRotation(t.position - cam.transform.position, Vector3.up);
        }

        private void Build(bool vr)
        {
            if (_canvas != null) Destroy(_canvas.gameObject);
            _vr = vr;

            var root = new GameObject("EzAdmin Announcement", typeof(RectTransform));
            root.transform.SetParent(transform, false);
            _canvas = root.AddComponent<Canvas>();
            if (vr)
            {
                _canvas.renderMode = RenderMode.WorldSpace;
                var rt = (RectTransform)root.transform;
                rt.sizeDelta = new Vector2(760, 200);
                root.transform.localScale = Vector3.one * VrScale;
            }
            else
            {
                _canvas.renderMode = RenderMode.ScreenSpaceOverlay;
                _canvas.sortingOrder = 650;
                var scaler = root.AddComponent<CanvasScaler>();
                scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
                scaler.referenceResolution = new Vector2(1600, 900);
                scaler.matchWidthOrHeight = 0.5f;
            }

            var card = new GameObject("Card", typeof(RectTransform), typeof(Image));
            card.transform.SetParent(root.transform, false);
            var image = card.GetComponent<Image>();
            image.color = new Color32(0x0B, 0x0F, 0x14, 0xF2);
            image.raycastTarget = false;
            var outline = card.AddComponent<Outline>();
            outline.effectColor = new Color32(0x4A, 0xDE, 0x80, 0x99);
            outline.effectDistance = new Vector2(2, -2);
            var crt = (RectTransform)card.transform;
            if (vr)
            {
                crt.anchorMin = Vector2.zero;
                crt.anchorMax = Vector2.one;
                crt.offsetMin = crt.offsetMax = Vector2.zero;
            }
            else
            {
                crt.anchorMin = crt.anchorMax = crt.pivot = new Vector2(0.5f, 1f);
                crt.anchoredPosition = new Vector2(0, -24);
                crt.sizeDelta = new Vector2(720, 0);
                card.AddComponent<ContentSizeFitter>().verticalFit = ContentSizeFitter.FitMode.PreferredSize;
            }
            var column = card.AddComponent<VerticalLayoutGroup>();
            column.padding = new RectOffset(22, 22, 14, 18);
            column.spacing = 6;
            column.childControlWidth = column.childControlHeight = true;
            column.childForceExpandWidth = true;
            column.childForceExpandHeight = false;

            Font font = LoadFont();
            MakeText(card.transform, font, "Announcement", vr ? 30 : 15, FontStyle.Bold, new Color32(0x4A, 0xDE, 0x80, 0xFF));
            _text = MakeText(card.transform, font, "", vr ? 40 : 20, FontStyle.Normal, Color.white);
            root.SetActive(false);
        }

        private static Text MakeText(Transform parent, Font font, string value, int size, FontStyle style, Color colour)
        {
            var go = new GameObject("Text", typeof(RectTransform));
            go.transform.SetParent(parent, false);
            var text = go.AddComponent<Text>();
            text.font = font;
            text.text = value;
            text.fontSize = size;
            text.fontStyle = style;
            text.color = colour;
            text.alignment = TextAnchor.UpperLeft;
            text.horizontalOverflow = HorizontalWrapMode.Wrap;
            text.verticalOverflow = VerticalWrapMode.Overflow;
            text.raycastTarget = false;
            return text;
        }

        private static Font LoadFont()
        {
            string[] parts = Application.unityVersion.Split('.');
            int major = 0, minor = 0;
            if (parts.Length > 1)
            {
                int.TryParse(parts[0], out major);
                int.TryParse(parts[1], out minor);
            }
            bool legacyRuntime = major > 2022 || (major == 2022 && minor >= 2);
            return Resources.GetBuiltinResource<Font>(legacyRuntime ? "LegacyRuntime.ttf" : "Arial.ttf");
        }
    }
}
