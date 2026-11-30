// Small uGUI helpers shared by the HUD and the pause menu: boxes, labels, big sweaty-hand buttons, generated sprites.
using UnityEngine;
using UnityEngine.Events;
using UnityEngine.UI;

namespace GCH
{
    public static class Ui
    {
        public struct Btn { public Image bg; public Text icon, caption; public Button button; }

        /// <summary>A coloured box. Anchors both at a point: placed by pos/size. Full-stretch anchors: fills the parent.</summary>
        public static Image Img(RectTransform parent, string name, Vector2 aMin, Vector2 aMax, Vector2 pivot, Vector2 pos, Vector2 size, Color c)
        {
            var go = new GameObject(name, typeof(Image)); go.transform.SetParent(parent, false);
            var im = go.GetComponent<Image>(); im.color = c;
            var r = im.rectTransform; r.anchorMin = aMin; r.anchorMax = aMax; r.pivot = pivot; r.anchoredPosition = pos; r.sizeDelta = size;
            if (aMin == Vector2.zero && aMax == Vector2.one) { r.offsetMin = r.offsetMax = Vector2.zero; }
            return im;
        }

        /// <summary>Text anchored at anchorAt (default top left), pivot on the same side, top edge at pos.</summary>
        public static Text Label(RectTransform parent, Font font, string s, int size, Color c, Vector2 pos, Vector2 box, TextAnchor anchor, FontStyle style = FontStyle.Normal, Vector2? anchorAt = null)
        {
            var go = new GameObject("T", typeof(Text)); go.transform.SetParent(parent, false);
            var t = go.GetComponent<Text>(); t.font = font; t.text = s; t.fontSize = size; t.color = c; t.alignment = anchor; t.fontStyle = style;
            t.raycastTarget = false; t.supportRichText = true; t.horizontalOverflow = HorizontalWrapMode.Wrap; t.verticalOverflow = VerticalWrapMode.Overflow;
            var r = t.rectTransform; var a = anchorAt ?? new Vector2(0, 1);
            r.anchorMin = r.anchorMax = a; r.pivot = new Vector2(a.x, 1); r.anchoredPosition = pos; r.sizeDelta = box;
            return t;
        }

        /// <summary>A big button placed from the parent's top left. Tall buttons show the caption under the icon.</summary>
        public static Btn Button(RectTransform parent, Font font, string caption, string icon, Vector2 pos, Vector2 size, UnityAction onTap, int iconSize = 44)
        {
            var b = new Btn();
            b.bg = Img(parent, "Btn " + caption, new Vector2(0, 1), new Vector2(0, 1), new Vector2(0, 1), pos, size, Hud.Panel);
            var outline = b.bg.gameObject.AddComponent<Outline>(); outline.effectColor = new Color(Hud.Ink.r, Hud.Ink.g, Hud.Ink.b, 0.45f); outline.effectDistance = new Vector2(2, -2);
            bool tall = size.y >= 100;
            b.icon = Label(b.bg.rectTransform, font, icon, iconSize, Hud.Ink, Vector2.zero, Vector2.zero, TextAnchor.MiddleCenter, FontStyle.Bold);
            Fill(b.icon.rectTransform, tall ? new Vector2(0, 0.3f) : Vector2.zero, Vector2.one);
            if (tall)
            {
                b.caption = Label(b.bg.rectTransform, font, caption, 15, Hud.Ink, Vector2.zero, Vector2.zero, TextAnchor.MiddleCenter);
                Fill(b.caption.rectTransform, new Vector2(0, 0.08f), new Vector2(1, 0.34f));
            }
            b.button = b.bg.gameObject.AddComponent<UnityEngine.UI.Button>(); b.button.targetGraphic = b.bg; b.button.onClick.AddListener(onTap);
            return b;
        }

        public static void Fill(RectTransform r, Vector2 aMin, Vector2 aMax) { r.anchorMin = aMin; r.anchorMax = aMax; r.pivot = new Vector2(0.5f, 0.5f); r.offsetMin = r.offsetMax = Vector2.zero; }

        /// <summary>Set a one-line value and shrink its font (from max) until it fits the label's width, so units never wrap away.</summary>
        public static void Fit(Text t, string s, int max, int min = 36)
        {
            if (t.text == s) return;
            t.horizontalOverflow = HorizontalWrapMode.Overflow;
            t.text = s; t.fontSize = max;
            float w = t.rectTransform.rect.width - 24;   // keep clear of the cell dividers (bold glyphs measure a little narrow)
            for (int i = 0; i < 6 && t.fontSize > min && t.preferredWidth > w; i++)
                t.fontSize = Mathf.Max(min, (int)(t.fontSize * w / t.preferredWidth) - 1);
            // top-anchored text: push a shrunk value down so its baseline stays level with its neighbours
            var r = t.rectTransform;
            if (!fitTop.TryGetValue(t, out float y0)) fitTop[t] = y0 = r.anchoredPosition.y;
            r.anchoredPosition = new Vector2(r.anchoredPosition.x, y0 - (max - t.fontSize) * 0.9f);
        }
        static readonly System.Collections.Generic.Dictionary<Text, float> fitTop = new System.Collections.Generic.Dictionary<Text, float>();

        public static void Shadow(Text t) { var s = t.gameObject.AddComponent<UnityEngine.UI.Shadow>(); s.effectColor = new Color(0, 0, 0, 0.8f); s.effectDistance = new Vector2(2, -2); }

        static Sprite disc, vfade;

        /// <summary>White anti-aliased disc, for map dots.</summary>
        public static Sprite Disc()
        {
            if (disc != null) return disc;
            const int N = 32; var t = new Texture2D(N, N, TextureFormat.RGBA32, false) { filterMode = FilterMode.Bilinear, wrapMode = TextureWrapMode.Clamp };
            var px = new Color32[N * N];
            for (int y = 0; y < N; y++) for (int x = 0; x < N; x++)
            {
                float d = Vector2.Distance(new Vector2(x + 0.5f, y + 0.5f), new Vector2(N / 2f, N / 2f));
                px[y * N + x] = new Color32(255, 255, 255, (byte)(255 * Mathf.Clamp01(N / 2f - d)));
            }
            t.SetPixels32(px); t.Apply(false);
            return disc = Sprite.Create(t, new Rect(0, 0, N, N), new Vector2(0.5f, 0.5f));
        }

        /// <summary>White, opaque at the bottom fading to clear at the top.</summary>
        public static Sprite VerticalFade()
        {
            if (vfade != null) return vfade;
            const int N = 64; var t = new Texture2D(1, N, TextureFormat.RGBA32, false) { filterMode = FilterMode.Bilinear, wrapMode = TextureWrapMode.Clamp };
            var px = new Color32[N];
            for (int y = 0; y < N; y++) { float a = 1 - y / (N - 1f); px[y] = new Color32(255, 255, 255, (byte)(255 * a * a)); }
            t.SetPixels32(px); t.Apply(false);
            return vfade = Sprite.Create(t, new Rect(0, 0, 1, N), new Vector2(0.5f, 0.5f));
        }
    }
}
