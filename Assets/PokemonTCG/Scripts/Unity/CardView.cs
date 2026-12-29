// Displays one card: the image from the gallery folder, or a generic placeholder (Energy, card back).
using System;
using System.Linq;
using UnityEngine;
using UnityEngine.UI;

namespace PTCG
{
    public class CardView : MonoBehaviour
    {
        public CardData data;
        public Card card;
        public Slot slot;
        RawImage art;
        Image glow, dim;
        RectTransform rt;

        public RectTransform Rect => rt;

        public static CardView Create(Transform parent, CardData d, float w, float h, bool faceDown = false)
        {
            var root = UIKit.Rect(parent, faceDown ? "Card (face down)" : "Card " + (d?.name ?? ""));
            root.sizeDelta = new Vector2(w, h);
            var v = root.gameObject.AddComponent<CardView>();
            v.rt = root;
            v.data = d;

            // highlight frame behind the card
            v.glow = UIKit.Box(root, "Glow", new Color(0, 0, 0, 0), UIKit.Rounded);
            v.glow.rectTransform.Stretch(-6, -6, -6, -6);
            v.glow.raycastTarget = false;

            if (faceDown || d == null) BuildBack(root, w);
            else if (string.IsNullOrEmpty(d.image)) BuildPlaceholder(root, d, w, h);
            else
            {
                var frame = UIKit.Box(root, "Frame", new Color32(30, 30, 30, 255), UIKit.RoundedSmall);
                frame.rectTransform.Stretch();
                v.art = UIKit.Rect(root, "Art").gameObject.AddComponent<RawImage>();
                v.art.rectTransform.Stretch(1, 1, 1, 1);
                v.art.color = new Color(1, 1, 1, 0);
                var nameTag = UIKit.Label(root, d.name, Mathf.Max(10, (int)(w / 9)), Color.white, TextAnchor.MiddleCenter);
                nameTag.rectTransform.Stretch(4, 4, 4, 4);
                nameTag.name = "Loading name";
                var lib = CardLibrary.Instance;
                if (lib != null)
                {
                    bool hi = w >= CardLibrary.HiResWidth;
                    var tex = lib.GetIfLoaded(d, hi);
                    if (tex != null) v.SetTexture(tex, nameTag);
                    else lib.Request(d, t => { if (v != null) v.SetTexture(t, nameTag); }, hi);
                }
            }

            v.dim = UIKit.Box(root, "Dim", new Color(0, 0, 0, 0), UIKit.RoundedSmall);
            v.dim.rectTransform.Stretch();
            v.dim.raycastTarget = false;

            // a transparent image on top makes the whole card clickable
            var hit = UIKit.Box(root, "Hit", new Color(0, 0, 0, 0), UIKit.RoundedSmall);
            hit.rectTransform.Stretch();
            return v;
        }

        void SetTexture(Texture2D t, Text nameTag)
        {
            if (art == null) return;
            art.texture = t;
            art.color = Color.white;
            if (nameTag != null) nameTag.gameObject.SetActive(false);
        }

        static void BuildBack(RectTransform root, float w)
        {
            // An original, generic card back: layered rounded panels with a simple diamond motif.
            var outer = UIKit.Box(root, "Back", new Color32(28, 52, 104, 255), UIKit.RoundedSmall);
            outer.rectTransform.Stretch();
            var inner = UIKit.Box(root, "BackInner", new Color32(46, 86, 160, 255), UIKit.RoundedSmall);
            inner.rectTransform.Stretch(w * 0.07f, w * 0.07f, w * 0.07f, w * 0.07f);
            var diamond = UIKit.Box(inner.transform, "Diamond", new Color32(230, 180, 60, 255), UIKit.RoundedSmall);
            diamond.rectTransform.anchorMin = diamond.rectTransform.anchorMax = new Vector2(0.5f, 0.5f);
            diamond.rectTransform.sizeDelta = new Vector2(w * 0.38f, w * 0.38f);
            diamond.rectTransform.localRotation = Quaternion.Euler(0, 0, 45);
            var core = UIKit.Box(diamond.transform, "Core", new Color32(28, 52, 104, 255), UIKit.RoundedSmall);
            core.rectTransform.Stretch(w * 0.07f, w * 0.07f, w * 0.07f, w * 0.07f);
        }

        static void BuildPlaceholder(RectTransform root, CardData d, float w, float h)
        {
            // Generic Energy card (no official artwork): coloured panel, a big type letter and the name.
            var type = d.IsEnergy ? d.ProvidedEnergy : d.MainType;
            var col = UIKit.TypeColor(type);
            var bg = UIKit.Box(root, "Placeholder", new Color32(245, 242, 232, 255), UIKit.RoundedSmall);
            bg.rectTransform.Stretch();
            var band = UIKit.Box(root, "Band", col, UIKit.RoundedSmall);
            band.rectTransform.Stretch(w * 0.06f, w * 0.06f, w * 0.06f, h * 0.3f);
            var pip = UIKit.EnergyPip(band.transform, type, w * 0.5f);
            pip.rectTransform.anchorMin = pip.rectTransform.anchorMax = new Vector2(0.5f, 0.5f);
            pip.rectTransform.anchoredPosition = Vector2.zero;
            var name = UIKit.Label(root, d.name, Mathf.Max(10, (int)(w / 9)), new Color32(30, 30, 30, 255), TextAnchor.MiddleCenter, FontStyle.Bold);
            name.rectTransform.anchorMin = new Vector2(0, 0);
            name.rectTransform.anchorMax = new Vector2(1, 0.3f);
            name.rectTransform.offsetMin = new Vector2(4, 2);
            name.rectTransform.offsetMax = new Vector2(-4, -2);
        }

        public void SetHighlight(bool on, Color? c = null)
        {
            if (glow != null) glow.color = on ? (c ?? UIKit.Accent) : new Color(0, 0, 0, 0);
        }

        public void SetDim(bool on)
        {
            if (dim != null) dim.color = on ? new Color(0, 0, 0, 0.55f) : new Color(0, 0, 0, 0);
        }

        /// <summary>Overlays for a Pokémon in play: HP, damage, attached Energy, Tool and Special Conditions.</summary>
        public void ShowSlot(Slot s, float w, float h)
        {
            slot = s;
            int fs = Mathf.Max(11, (int)(w / 9));

            var hp = UIKit.Box(rt, "HP", new Color(0, 0, 0, 0.75f), UIKit.RoundedSmall);
            hp.rectTransform.Place(w * 0.04f, h - fs * 1.45f - 2, w * 0.92f, fs * 1.4f);
            hp.raycastTarget = false;
            var hpt = UIKit.Label(hp.transform, $"HP {Mathf.Max(0, s.Remaining)}/{s.MaxHp}", fs, s.damage > 0 ? new Color32(255, 140, 120, 255) : Color.white, TextAnchor.MiddleCenter, FontStyle.Bold);
            hpt.rectTransform.Stretch();

            if (s.damage > 0)
            {
                var dmg = UIKit.Box(rt, "Damage", new Color32(200, 30, 30, 235), UIKit.Circle);
                dmg.rectTransform.PlaceCenter(w * 0.5f, h * 0.42f, w * 0.42f, w * 0.42f);
                dmg.raycastTarget = false;
                var dt = UIKit.Label(dmg.transform, s.damage.ToString(), (int)(w * 0.17f), Color.white, TextAnchor.MiddleCenter, FontStyle.Bold);
                dt.rectTransform.Stretch();
            }

            float pip = Mathf.Max(14, w * 0.17f);
            int i = 0;
            foreach (var e in s.energy)
            {
                var p = UIKit.EnergyPip(rt, e.data.ProvidesAnyType ? "Colorless" : e.data.ProvidedEnergy, pip);
                p.rectTransform.Place(w * 0.03f + (i % 6) * (pip * 0.92f), h + 2 + (i / 6) * pip * 0.92f, pip, pip);
                p.raycastTarget = false;
                if (e.data.IsSpecialEnergy)
                {
                    var star = UIKit.Label(p.transform, "*", (int)(pip * 0.6f), Color.white, TextAnchor.UpperRight, FontStyle.Bold);
                    star.rectTransform.Stretch(0, -4, -2, 0);
                }
                i++;
            }

            float y = h * 0.62f;
            if (s.tool != null)
            {
                var tb = UIKit.Box(rt, "Tool", new Color32(90, 60, 150, 230), UIKit.RoundedSmall);
                tb.rectTransform.Place(w * 0.04f, y, w * 0.92f, fs * 1.3f);
                tb.raycastTarget = false;
                UIKit.Label(tb.transform, "Tool: " + s.tool.Name, fs - 2, Color.white, TextAnchor.MiddleCenter).rectTransform.Stretch(2, 0, 2, 0);
                y += fs * 1.4f;
            }
            var cond = s.ConditionText();
            if (cond != "")
            {
                var cb = UIKit.Box(rt, "Conditions", new Color32(150, 30, 120, 235), UIKit.RoundedSmall);
                cb.rectTransform.Place(w * 0.04f, y, w * 0.92f, fs * 1.3f);
                cb.raycastTarget = false;
                UIKit.Label(cb.transform, cond, fs - 2, Color.white, TextAnchor.MiddleCenter, FontStyle.Bold).rectTransform.Stretch(2, 0, 2, 0);
            }
        }
    }
}
