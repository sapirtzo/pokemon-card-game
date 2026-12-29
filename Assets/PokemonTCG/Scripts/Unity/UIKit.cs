// Small helpers for building uGUI interfaces from code (no prefabs needed).
using System;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace PTCG
{
    public static class UIKit
    {
        static Font font;
        static Sprite rounded, circle, roundedSmall;

        public static readonly Color Bg = new Color32(18, 30, 40, 255);
        public static readonly Color Panel = new Color32(30, 46, 60, 245);
        public static readonly Color PanelLight = new Color32(44, 64, 82, 255);
        public static readonly Color Accent = new Color32(255, 196, 46, 255);
        public static readonly Color Good = new Color32(70, 190, 110, 255);
        public static readonly Color Bad = new Color32(220, 70, 70, 255);
        public static readonly Color Text = new Color32(235, 240, 245, 255);
        public static readonly Color TextDim = new Color32(160, 175, 190, 255);
        public static readonly Color Button = new Color32(56, 92, 128, 255);
        public static readonly Color ButtonHot = new Color32(208, 120, 32, 255);

        public static Font Font
        {
            get
            {
                if (font == null) font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
                return font;
            }
        }

        public static Sprite Rounded => rounded != null ? rounded : rounded = MakeRounded(64, 16);
        public static Sprite RoundedSmall => roundedSmall != null ? roundedSmall : roundedSmall = MakeRounded(32, 6);
        public static Sprite Circle => circle != null ? circle : circle = MakeRounded(64, 32);

        static Sprite MakeRounded(int size, int radius)
        {
            var tex = new Texture2D(size, size, TextureFormat.RGBA32, false);
            tex.wrapMode = TextureWrapMode.Clamp;
            tex.filterMode = FilterMode.Bilinear;
            var px = new Color32[size * size];
            for (int y = 0; y < size; y++)
                for (int x = 0; x < size; x++)
                {
                    float dx = Mathf.Max(0, Mathf.Max(radius - x - 0.5f, x + 0.5f - (size - radius)));
                    float dy = Mathf.Max(0, Mathf.Max(radius - y - 0.5f, y + 0.5f - (size - radius)));
                    float d = Mathf.Sqrt(dx * dx + dy * dy);
                    byte a = (byte)(Mathf.Clamp01(radius - d + 0.5f) * 255);
                    px[y * size + x] = new Color32(255, 255, 255, a);
                }
            tex.SetPixels32(px);
            tex.Apply();
            float b = Mathf.Min(radius, size / 2 - 1);
            return Sprite.Create(tex, new Rect(0, 0, size, size), new Vector2(0.5f, 0.5f), 100, 0, SpriteMeshType.FullRect, new Vector4(b, b, b, b));
        }

        public static RectTransform Rect(Transform parent, string name)
        {
            var go = new GameObject(name, typeof(RectTransform));
            var rt = (RectTransform)go.transform;
            rt.SetParent(parent, false);
            return rt;
        }

        /// <summary>Place a rect by its top-left corner (y grows downward) inside its parent.</summary>
        public static RectTransform Place(this RectTransform rt, float x, float y, float w, float h)
        {
            rt.anchorMin = rt.anchorMax = new Vector2(0, 1);
            rt.pivot = new Vector2(0, 1);
            rt.anchoredPosition = new Vector2(x, -y);
            rt.sizeDelta = new Vector2(w, h);
            return rt;
        }

        /// <summary>Center a rect at (cx, cy) measured from the parent's top-left.</summary>
        public static RectTransform PlaceCenter(this RectTransform rt, float cx, float cy, float w, float h)
        {
            rt.anchorMin = rt.anchorMax = new Vector2(0, 1);
            rt.pivot = new Vector2(0.5f, 0.5f);
            rt.anchoredPosition = new Vector2(cx, -cy);
            rt.sizeDelta = new Vector2(w, h);
            return rt;
        }

        public static RectTransform Stretch(this RectTransform rt, float left = 0, float top = 0, float right = 0, float bottom = 0)
        {
            rt.anchorMin = Vector2.zero;
            rt.anchorMax = Vector2.one;
            rt.pivot = new Vector2(0.5f, 0.5f);
            rt.offsetMin = new Vector2(left, bottom);
            rt.offsetMax = new Vector2(-right, -top);
            return rt;
        }

        public static Image Box(Transform parent, string name, Color color, Sprite sprite = null)
        {
            var rt = Rect(parent, name);
            var img = rt.gameObject.AddComponent<Image>();
            img.sprite = sprite ?? Rounded;
            img.type = UnityEngine.UI.Image.Type.Sliced;
            img.color = color;
            // every panel in the game uses the framed panel from the artwork (teal frame, gold corners)
            if (color == Panel && (sprite == null || sprite == Rounded) && PanelSprite != null)
            {
                img.sprite = PanelSprite;
                img.color = Color.white;
            }
            return img;
        }

        static Sprite panelSprite, btnFace, btnFrame;
        static bool themeLoaded;

        static void LoadTheme()
        {
            if (themeLoaded) return;
            themeLoaded = true;
            var p = UiTex("panel9");
            // the border shows about 32 UI pixels wide whatever the panel's size
            if (p != null) panelSprite = Sprite.Create(p, new Rect(0, 0, p.width, p.height), new Vector2(0.5f, 0.5f), 100f * 72f / 32f, 0, SpriteMeshType.FullRect, new Vector4(72, 72, 72, 72));
            var f = UiTex("btn_face");
            var r = UiTex("btn_frame");
            if (f != null && r != null)
            {
                btnFace = Sprite.Create(f, new Rect(0, 0, f.width, f.height), new Vector2(0.5f, 0.5f), 100f, 0, SpriteMeshType.FullRect, new Vector4(22, 22, 22, 22));
                btnFrame = Sprite.Create(r, new Rect(0, 0, r.width, r.height), new Vector2(0.5f, 0.5f), 100f, 0, SpriteMeshType.FullRect, new Vector4(22, 22, 22, 22));
            }
        }

        /// <summary>The framed panel sprite (null if the artwork is missing).</summary>
        public static Sprite PanelSprite { get { LoadTheme(); return panelSprite; } }

        /// <summary>The shared starfield background behind a screen (a plain colour if the artwork is missing).</summary>
        public static Graphic Background(Transform root, Color fallback)
        {
            var tex = UiTex("bg_space");
            if (tex == null)
            {
                var b = Box(root, "Bg", fallback, null);
                b.sprite = null;
                b.rectTransform.Stretch();
                return b;
            }
            var raw = Rect(root, "Background").gameObject.AddComponent<RawImage>();
            raw.texture = tex;
            raw.raycastTarget = false;
            raw.rectTransform.Place(0, 0, 1920, 1080);
            return raw;
        }

        // ------------------------------------------------------------------ shared look (same on every screen)

        static Texture2D UiTex(string name) => Resources.Load<Texture2D>("UI/" + name);

        /// <summary>A screen title: gold letters with a dark outline and a soft shadow, the same on every screen.</summary>
        public static Text Title(Transform parent, string text, float y = 14, int size = 60)
        {
            var t = Label(parent, text.ToUpperInvariant(), size, Color.white, TextAnchor.MiddleCenter, FontStyle.Bold);
            t.rectTransform.Place(0, y, 1920, size + 26);
            t.horizontalOverflow = HorizontalWrapMode.Overflow;
            var g = t.gameObject.AddComponent<TextGradient>();
            g.top = new Color32(255, 238, 160, 255);
            g.bottom = new Color32(232, 158, 38, 255);
            var o = t.gameObject.AddComponent<Outline>();
            o.effectColor = new Color32(74, 38, 6, 255);
            o.effectDistance = new Vector2(3, -3);
            var sh = t.gameObject.AddComponent<Shadow>();
            sh.effectColor = new Color(0, 0, 0, 0.55f);
            sh.effectDistance = new Vector2(0, -7);
            return t;
        }

        /// <summary>The same gold title style at a chosen place and size (for crowded screens like the Deck Builder).</summary>
        public static Text TitleAt(Transform parent, string text, float x, float y, float w, int size, TextAnchor anchor = TextAnchor.MiddleLeft)
        {
            var t = Label(parent, text.ToUpperInvariant(), size, Color.white, anchor, FontStyle.Bold);
            t.rectTransform.Place(x, y, w, size + 22);
            t.horizontalOverflow = HorizontalWrapMode.Overflow;
            var g = t.gameObject.AddComponent<TextGradient>();
            g.top = new Color32(255, 238, 160, 255);
            g.bottom = new Color32(232, 158, 38, 255);
            var o = t.gameObject.AddComponent<Outline>();
            o.effectColor = new Color32(74, 38, 6, 255);
            o.effectDistance = new Vector2(2, -2);
            return t;
        }

        static Sprite navSprite;

        /// <summary>The red Poké Ball button used for "Main menu" / "Back" on every screen (top-left by default).</summary>
        public static Button NavButton(Transform parent, string label, Action onClick, float x = 24, float y = 18)
        {
            var tex = UiTex("nav");
            if (tex == null)
            {
                var fb = MakeButton(parent, label, onClick, new Color32(80, 80, 80, 255), 22);
                fb.GetComponent<RectTransform>().Place(x, y + 6, 200, 56);
                return fb;
            }
            if (navSprite == null)
                // left part (Poké Ball) and right part (chevrons) keep their shape; the red bar stretches for longer labels
                navSprite = Sprite.Create(tex, new Rect(0, 0, tex.width, tex.height), new Vector2(0.5f, 0.5f), 100f * tex.height / 80f, 0,
                    SpriteMeshType.FullRect, new Vector4(96, 0, 70, 0));
            var rt = Rect(parent, "Nav " + label);
            var img = rt.gameObject.AddComponent<Image>();
            img.sprite = navSprite;
            img.type = UnityEngine.UI.Image.Type.Sliced;
            var b = rt.gameObject.AddComponent<Button>();
            b.targetGraphic = img;
            b.onClick.AddListener(() => onClick());
            float w = Mathf.Max(290, 170 + label.Length * 15);
            rt.Place(x, y, w, 80);
            var t = Label(rt, label, 26, Color.white, TextAnchor.MiddleLeft, FontStyle.Bold);
            t.rectTransform.Stretch(90, 0, 62, 4);
            t.horizontalOverflow = HorizontalWrapMode.Overflow;
            var sh = t.gameObject.AddComponent<Shadow>();
            sh.effectColor = new Color(0.25f, 0, 0, 0.8f);
            sh.effectDistance = new Vector2(2, -2);
            return b;
        }

        public static Text Label(Transform parent, string text, int size, Color color, TextAnchor anchor = TextAnchor.MiddleLeft, FontStyle style = FontStyle.Normal)
        {
            var rt = Rect(parent, "Text");
            var t = rt.gameObject.AddComponent<Text>();
            t.font = Font;
            t.text = text;
            t.fontSize = GameFiles.Mobile && size < 20 ? Math.Min(20, size + 3) : size;   // tiny text is hard to read on a phone
            t.color = color;
            t.alignment = anchor;
            t.fontStyle = style;
            t.supportRichText = true;
            t.horizontalOverflow = HorizontalWrapMode.Wrap;
            t.verticalOverflow = VerticalWrapMode.Truncate;
            t.raycastTarget = false;
            return t;
        }

        public static Button MakeButton(Transform parent, string label, Action onClick, Color? color = null, int fontSize = 22)
        {
            LoadTheme();
            var img = Box(parent, "Button: " + label, color ?? Button, btnFace);
            if (btnFrame != null)
            {
                // gold-edged metal frame over the coloured face (the face keeps the button's colour)
                var fr = Rect(img.transform, "Frame").Stretch();
                var fi = fr.gameObject.AddComponent<Image>();
                fi.sprite = btnFrame;
                fi.type = UnityEngine.UI.Image.Type.Sliced;
                fi.raycastTarget = false;
            }
            var b = img.gameObject.AddComponent<Button>();
            b.targetGraphic = img;
            var cb = b.colors;
            cb.highlightedColor = new Color(1.15f, 1.15f, 1.15f, 1);
            cb.pressedColor = new Color(0.8f, 0.8f, 0.8f, 1);
            cb.disabledColor = new Color(0.55f, 0.55f, 0.55f, 0.6f);
            b.colors = cb;
            if (onClick != null) b.onClick.AddListener(() => onClick());
            // ◀ / ▶ buttons: a drawn arrow, truly centred (the font's arrow characters sit off-centre)
            bool arrow = label == "◀" || label == "▶";
            if (arrow)
            {
                var ar = Rect(img.transform, "Arrow");
                ar.anchorMin = ar.anchorMax = new Vector2(0.5f, 0.5f);
                ar.pivot = new Vector2(0.5f, 0.5f);
                ar.anchoredPosition = Vector2.zero;
                ar.sizeDelta = new Vector2(26, 26);
                if (label == "◀") ar.localEulerAngles = new Vector3(0, 0, 180);
                var ai = ar.gameObject.AddComponent<Image>();
                ai.sprite = ArrowSprite;
                ai.raycastTarget = false;
                ai.color = Color.white;
                label = "";
            }
            var t = Label(img.transform, label, fontSize, Text, TextAnchor.MiddleCenter, FontStyle.Bold);
            t.rectTransform.Stretch(btnFrame != null ? 14 : 8, 2, btnFrame != null ? 14 : 8, 2);
            if (btnFrame != null)
            {
                var sh = t.gameObject.AddComponent<Shadow>();
                sh.effectColor = new Color(0, 0, 0, 0.6f);
                sh.effectDistance = new Vector2(1.5f, -2);
            }
            t.resizeTextForBestFit = true;
            t.resizeTextMinSize = 10;
            t.resizeTextMaxSize = fontSize;
            return b;
        }

        static Sprite arrowSprite;

        /// <summary>A right-pointing rounded triangle, drawn so it looks centred (its weight sits on the middle).</summary>
        static Sprite ArrowSprite
        {
            get
            {
                if (arrowSprite != null) return arrowSprite;
                const int S = 64;
                var tex = new Texture2D(S, S, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp };
                var px = new Color32[S * S];
                // triangle width W, shifted a little toward its point so it reads as centred
                float W = 46, H = 52, c = (S - 1) / 2f;
                float x0 = c - W * 5f / 12f, x1 = x0 + W, yTop = c + H / 2, yBot = c - H / 2;
                for (int y = 0; y < S; y++)
                    for (int x = 0; x < S; x++)
                    {
                        // distance inside the three edges (signed), for a soft anti-aliased edge
                        float dLeft = x - x0;
                        float k = (x1 - x0) / (H / 2);
                        float half = (x1 - x) / k;                     // half-height of the triangle at this x
                        float dEdge = (half - Mathf.Abs(y - c)) / Mathf.Sqrt(1 + 1 / (k * k));
                        float d = Mathf.Min(dLeft, dEdge);
                        px[y * S + x] = new Color32(255, 255, 255, (byte)(Mathf.Clamp01(d + 0.5f) * 255));
                    }
                tex.SetPixels32(px);
                tex.Apply();
                arrowSprite = Sprite.Create(tex, new Rect(0, 0, S, S), new Vector2(0.5f, 0.5f), 100f);
                return arrowSprite;
            }
        }

        public static void SetLabel(this Button b, string text)
        {
            var t = b.GetComponentInChildren<Text>();
            if (t != null) t.text = text;
        }

        public static InputField MakeInput(Transform parent, string placeholder, int fontSize = 22)
        {
            var bg = Box(parent, "Input", new Color32(12, 20, 28, 255));
            var input = bg.gameObject.AddComponent<InputField>();
            var text = Label(bg.transform, "", fontSize, Text);
            text.rectTransform.Stretch(10, 4, 10, 4);
            text.supportRichText = false;
            var ph = Label(bg.transform, placeholder, fontSize, TextDim, TextAnchor.MiddleLeft, FontStyle.Italic);
            ph.rectTransform.Stretch(10, 4, 10, 4);
            input.textComponent = text;
            input.placeholder = ph;
            input.targetGraphic = bg;
            return input;
        }

        /// <summary>A vertical (or horizontal) scroll view. Add children to the returned content.</summary>
        public static ScrollRect MakeScroll(Transform parent, bool vertical, out RectTransform content, Color? bg = null)
        {
            var img = Box(parent, "Scroll", bg ?? new Color(0, 0, 0, 0.25f));
            var sr = img.gameObject.AddComponent<ScrollRect>();
            var viewport = Rect(img.transform, "Viewport");
            float inset = img.sprite == PanelSprite && PanelSprite != null ? 22 : 4;   // stay inside the panel frame
            viewport.Stretch(inset, inset, inset, inset);
            viewport.gameObject.AddComponent<RectMask2D>();
            content = Rect(viewport, "Content");
            if (vertical)
            {
                content.anchorMin = new Vector2(0, 1);
                content.anchorMax = new Vector2(1, 1);
                content.pivot = new Vector2(0.5f, 1);
                content.sizeDelta = new Vector2(0, 0);
                var fit = content.gameObject.AddComponent<ContentSizeFitter>();
                fit.verticalFit = ContentSizeFitter.FitMode.PreferredSize;
            }
            else
            {
                content.anchorMin = new Vector2(0, 0);
                content.anchorMax = new Vector2(0, 1);
                content.pivot = new Vector2(0, 0.5f);
                content.sizeDelta = new Vector2(0, 0);
                var fit = content.gameObject.AddComponent<ContentSizeFitter>();
                fit.horizontalFit = ContentSizeFitter.FitMode.PreferredSize;
            }
            sr.viewport = viewport;
            sr.content = content;
            sr.horizontal = !vertical;
            sr.vertical = vertical;
            sr.movementType = ScrollRect.MovementType.Clamped;
            sr.scrollSensitivity = 30;
            return sr;
        }

        public static VerticalLayoutGroup VList(RectTransform content, float spacing = 6, int pad = 6)
        {
            var v = content.gameObject.AddComponent<VerticalLayoutGroup>();
            v.spacing = spacing;
            v.padding = new RectOffset(pad, pad, pad, pad);
            v.childControlWidth = true;
            v.childControlHeight = true;
            v.childForceExpandWidth = true;
            v.childForceExpandHeight = false;
            return v;
        }

        public static HorizontalLayoutGroup HList(RectTransform content, float spacing = 6, int pad = 6)
        {
            var h = content.gameObject.AddComponent<HorizontalLayoutGroup>();
            h.spacing = spacing;
            h.padding = new RectOffset(pad, pad, pad, pad);
            h.childControlWidth = false;
            h.childControlHeight = false;
            h.childForceExpandWidth = false;
            h.childForceExpandHeight = false;
            h.childAlignment = TextAnchor.MiddleLeft;
            return h;
        }

        public static LayoutElement Layout(this Component c, float prefW = -1, float prefH = -1)
        {
            // (no "??" here: Unity's fake-null objects in the editor would break it)
            var le = c.gameObject.GetComponent<LayoutElement>();
            if (le == null) le = c.gameObject.AddComponent<LayoutElement>();
            le.preferredWidth = prefW;
            le.preferredHeight = prefH;
            if (prefH > 0) le.minHeight = prefH;
            if (prefW > 0) le.minWidth = prefW;
            return le;
        }

        public static UIEvents Events(this Component c)
        {
            var e = c.gameObject.GetComponent<UIEvents>();
            if (e == null) e = c.gameObject.AddComponent<UIEvents>();
            return e;
        }

        public static void Clear(Transform t)
        {
            for (int i = t.childCount - 1; i >= 0; i--)
            {
                var go = t.GetChild(i).gameObject;
                go.SetActive(false); // layout groups ignore it right away; Destroy happens at the end of the frame
                UnityEngine.Object.Destroy(go);
            }
        }

        public static Color TypeColor(string type)
        {
            switch (type)
            {
                case "Grass": return new Color32(76, 170, 72, 255);
                case "Fire": return new Color32(226, 82, 46, 255);
                case "Water": return new Color32(52, 140, 222, 255);
                case "Lightning": return new Color32(240, 196, 30, 255);
                case "Psychic": return new Color32(160, 82, 200, 255);
                case "Fighting": return new Color32(196, 110, 52, 255);
                case "Darkness": return new Color32(40, 70, 82, 255);
                case "Metal": return new Color32(140, 150, 162, 255);
                case "Dragon": return new Color32(196, 160, 40, 255);
                case "Fairy": return new Color32(230, 120, 190, 255);
                default: return new Color32(200, 200, 196, 255);
            }
        }

        static readonly System.Collections.Generic.Dictionary<string, Sprite> energySprites = new System.Collections.Generic.Dictionary<string, Sprite>();

        /// <summary>The type's symbol (Colorless = a star); null if the picture is missing.</summary>
        public static Sprite EnergySprite(string type)
        {
            var key = (type ?? "").Trim().ToLowerInvariant();
            if (key == "" || key == "free") return null;
            if (energySprites.TryGetValue(key, out var sp)) return sp;
            var tex = UiTex("energy_" + key);
            sp = tex == null ? null : Sprite.Create(tex, new Rect(0, 0, tex.width, tex.height), new Vector2(0.5f, 0.5f), 100f);
            energySprites[key] = sp;
            return sp;
        }

        /// <summary>An Energy symbol as an image of the given size (layout-friendly).</summary>
        public static Image EnergyIcon(Transform parent, string type, float size)
        {
            var sp = EnergySprite(type);
            if (sp == null) return EnergyPipLetter(parent, type, size);
            var rt = Rect(parent, "Energy " + type);
            var img = rt.gameObject.AddComponent<Image>();
            img.sprite = sp;
            img.preserveAspect = true;
            img.raycastTarget = false;
            rt.sizeDelta = new Vector2(size, size);
            img.Layout(size, size);
            return img;
        }

        /// <summary>
        /// One line mixing text and Energy symbols, e.g. Row(parent, 17, "Weakness: ", Energy("Fire"), " ×2").
        /// Strings are rich text; Energy(...) parts become symbols the size of the text.
        /// </summary>
        public static RectTransform IconRow(Transform parent, int fontSize, params object[] parts)
        {
            var row = Rect(parent, "Row");
            var h = row.gameObject.AddComponent<HorizontalLayoutGroup>();
            h.spacing = 2;
            h.childControlWidth = true;
            h.childControlHeight = true;
            h.childForceExpandWidth = false;
            h.childForceExpandHeight = false;
            h.childAlignment = TextAnchor.MiddleLeft;
            float icon = Mathf.Round(fontSize * 1.35f);
            foreach (var p in parts)
            {
                if (p is EnergyToken e) EnergyIcon(row, e.type, icon);
                else if (p is string s && s.Length > 0)
                {
                    var t = Label(row, s, fontSize, Text, TextAnchor.MiddleLeft);
                    t.horizontalOverflow = HorizontalWrapMode.Overflow;
                }
            }
            row.Layout(-1, icon + 4);
            return row;
        }

        public struct EnergyToken { public string type; }
        public static EnergyToken Energy(string type) => new EnergyToken { type = type };

        /// <summary>A small Energy marker: the type's symbol (a letter in a coloured circle if the picture is missing).</summary>
        public static Image EnergyPip(Transform parent, string type, float size)
        {
            if (EnergySprite(type) != null)
            {
                var img = EnergyIcon(parent, type, size);
                var le = img.GetComponent<LayoutElement>();
                if (le != null) UnityEngine.Object.Destroy(le);
                return img;
            }
            return EnergyPipLetter(parent, type, size);
        }

        static Image EnergyPipLetter(Transform parent, string type, float size)
        {
            var img = Box(parent, "Energy " + type, TypeColor(type), Circle);
            img.rectTransform.sizeDelta = new Vector2(size, size);
            var t = Label(img.transform, Card.TypeLetter(type), Mathf.RoundToInt(size * 0.62f),
                type == "Lightning" || type == "Colorless" || type == "Metal" ? Color.black : Color.white, TextAnchor.MiddleCenter, FontStyle.Bold);
            t.rectTransform.Stretch();
            return img;
        }
    }

    /// <summary>Pointer callbacks for any UI element.</summary>
    public class UIEvents : MonoBehaviour, IPointerEnterHandler, IPointerExitHandler, IPointerClickHandler,
                            IPointerDownHandler, IPointerUpHandler, IPointerMoveHandler
    {
        public Action onEnter, onExit, onClick, onRightClick;

        // Phones have no right-click: holding a finger still on something does the same (e.g. enlarges a card).
        // Moving the finger (scrolling) cancels it. On PC nothing changes.
        const float LongPress = 0.5f, MaxMove = 25f;
        bool down, longFired;
        float downTime;
        Vector2 downPos;

        public void OnPointerEnter(PointerEventData e) => onEnter?.Invoke();
        public void OnPointerExit(PointerEventData e) { down = false; onExit?.Invoke(); }

        public void OnPointerDown(PointerEventData e)
        {
            longFired = false;
            if (!GameFiles.Mobile || onRightClick == null) return;
            down = true;
            downTime = Time.unscaledTime;
            downPos = e.position;
        }

        public void OnPointerMove(PointerEventData e)
        {
            if (down && Vector2.Distance(e.position, downPos) > MaxMove) down = false;
        }

        public void OnPointerUp(PointerEventData e) => down = false;

        void Update()
        {
            if (down && Time.unscaledTime - downTime >= LongPress)
            {
                down = false;
                longFired = true;
                onRightClick?.Invoke();
            }
        }

        public void OnPointerClick(PointerEventData e)
        {
            if (longFired) { longFired = false; return; }   // the long-press already did its job
            if (e.button == PointerEventData.InputButton.Right) onRightClick?.Invoke();
            else onClick?.Invoke();
        }
    }

    /// <summary>Makes a glow gently breathe (its alpha rises and falls).</summary>
    public class Breathe : MonoBehaviour
    {
        public Graphic graphic;
        float baseAlpha = -1;
        void Update()
        {
            if (graphic == null) return;
            var c = graphic.color;
            if (baseAlpha < 0) baseAlpha = c.a;
            c.a = baseAlpha * (0.75f + 0.25f * Mathf.Sin(Time.unscaledTime * 2.2f));
            graphic.color = c;
        }
    }

    /// <summary>Vertical colour gradient for a Text (used by the gold titles).</summary>
    public class TextGradient : BaseMeshEffect
    {
        public Color top = Color.white, bottom = Color.white;

        public override void ModifyMesh(VertexHelper vh)
        {
            if (!IsActive() || vh.currentVertCount == 0) return;
            var v = new UIVertex();
            float min = float.MaxValue, max = float.MinValue;
            for (int i = 0; i < vh.currentVertCount; i++) { vh.PopulateUIVertex(ref v, i); min = Mathf.Min(min, v.position.y); max = Mathf.Max(max, v.position.y); }
            float h = Mathf.Max(1, max - min);
            for (int i = 0; i < vh.currentVertCount; i++)
            {
                vh.PopulateUIVertex(ref v, i);
                var c = Color.Lerp(bottom, top, (v.position.y - min) / h);
                v.color = new Color32((byte)(c.r * 255), (byte)(c.g * 255), (byte)(c.b * 255), v.color.a);
                vh.SetUIVertex(v, i);
            }
        }
    }
}
