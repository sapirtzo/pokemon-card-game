// A vertical, scrollable list of albums (used by the Collection and the Store).
// Works for any number of albums: mouse wheel / drag / scrollbar, the selected row is highlighted,
// and each list remembers where it was scrolled to when you come back to the screen.
using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using UnityEngine.UI;

namespace PTCG
{
    public class AlbumList : MonoBehaviour
    {
        public const float RowH = 104, Gap = 8;

        static readonly Dictionary<string, float> savedScroll = new Dictionary<string, float>();

        public enum Thumb { Cover, Pack }

        ScrollRect scroll;
        string key;
        int selectedIndex;
        int count;

        /// <summary>
        /// key: remembers the scroll position per screen. line2: small text under the title.
        /// progress: 0..1 fill bar (negative = no bar). packs: count shown in the badge.
        /// </summary>
        public static AlbumList Create(Transform parent, string key, float x, float y, float w, float h,
            IList<Album> albums, IList<int> numbers, string selectedId, Thumb thumb, Action<Album> onPick,
            Func<Album, string> line2, Func<Album, float> progress, Func<Album, int> packs, string badgeWord = "pack")
        {
            // a solid dark backing, so the starfield never shows through the rows and their text
            var sr = UIKit.MakeScroll(parent, true, out var content, new Color(0.035f, 0.06f, 0.1f, 0.94f));
            var rt = sr.GetComponent<RectTransform>();
            rt.Place(x, y, w, h);
            var list = sr.gameObject.AddComponent<AlbumList>();
            list.scroll = sr;
            list.key = key;
            list.count = albums.Count;
            sr.scrollSensitivity = 40;

            // scrollbar on the right (hidden when everything fits)
            var viewport = sr.viewport;
            viewport.Stretch(6, 6, 22, 6);
            var bar = UIKit.Box(rt, "Scrollbar", new Color(1, 1, 1, 0.07f), UIKit.RoundedSmall);
            bar.rectTransform.anchorMin = new Vector2(1, 0);
            bar.rectTransform.anchorMax = new Vector2(1, 1);
            bar.rectTransform.pivot = new Vector2(1, 0.5f);
            bar.rectTransform.offsetMin = new Vector2(-16, 8);
            bar.rectTransform.offsetMax = new Vector2(-4, -8);
            var sb = bar.gameObject.AddComponent<Scrollbar>();
            sb.direction = Scrollbar.Direction.BottomToTop;
            var area = UIKit.Rect(bar.transform, "Area").Stretch();
            var handle = UIKit.Box(area, "Handle", new Color(1, 1, 1, 0.35f), UIKit.RoundedSmall);
            handle.rectTransform.Stretch();
            sb.handleRect = handle.rectTransform;
            sb.targetGraphic = handle;
            sr.verticalScrollbar = sb;
            sr.verticalScrollbarVisibility = ScrollRect.ScrollbarVisibility.AutoHide;

            var v = UIKit.VList(content, Gap, 4);
            list.selectedIndex = -1;
            for (int i = 0; i < albums.Count; i++)
            {
                var a = albums[i];
                bool on = a.id == selectedId;
                if (on) list.selectedIndex = i;
                var row = UIKit.Box(content, "Row " + a.title, on ? new Color(1f, 0.77f, 0.18f, 0.22f) : new Color(1, 1, 1, 0.05f), UIKit.RoundedSmall);
                row.Layout(-1, RowH);
                var baseColor = row.color;
                var ev = row.Events();
                ev.onClick = () => onPick(a);
                ev.onEnter = () => { if (row != null && !on) row.color = new Color(1, 1, 1, 0.12f); };
                ev.onExit = () => { if (row != null) row.color = baseColor; };
                var t = row.transform;
                if (on)
                {
                    var stripe = UIKit.Box(t, "Selected", UIKit.Accent, null);
                    stripe.sprite = null;
                    stripe.raycastTarget = false;
                    stripe.rectTransform.anchorMin = new Vector2(0, 0);
                    stripe.rectTransform.anchorMax = new Vector2(0, 1);
                    stripe.rectTransform.offsetMin = new Vector2(0, 6);
                    stripe.rectTransform.offsetMax = new Vector2(5, -6);
                }

                var num = UIKit.Label(t, (numbers != null ? numbers[i] : i + 1).ToString("00"), 20, on ? UIKit.Accent : UIKit.TextDim, TextAnchor.MiddleCenter, FontStyle.Bold);
                num.raycastTarget = false;
                num.rectTransform.Place(8, 0, 36, RowH);

                // thumbnail, fitted into its box without stretching
                var packTexs = thumb == Thumb.Pack ? PackArt.Textures(a) : null;
                var tex = thumb == Thumb.Cover ? CollectionStore.LoadArt(a.coverImage) : packTexs.FirstOrDefault();
                const float boxW = 74, boxH = 92;
                float tw = boxW, th = boxH;
                if (tex != null)
                {
                    float k = Mathf.Min(boxW / tex.width, boxH / tex.height);
                    tw = tex.width * k; th = tex.height * k;
                }
                var img = Fx.Raw(t, "Thumb", tex, Color.white);
                img.rectTransform.Place(48 + (boxW - tw) / 2, (RowH - th) / 2, tw, th);
                if (tex == null) img.color = new Color(1, 1, 1, 0.15f);
                if (packTexs != null && packTexs.Count > 1) PackCycler.Attach(packTexs, img);

                float tx = 48 + boxW + 14;
                // text runs from tx to just before the badge, measured from the row's own right edge
                const float badgeW = 84, rightPad = 10;
                float textRight = rightPad + badgeW + 12;
                var title = UIKit.Label(t, a.title, 23, UIKit.Text, TextAnchor.MiddleLeft, FontStyle.Bold);
                title.raycastTarget = false;
                title.horizontalOverflow = HorizontalWrapMode.Wrap;
                FromLeftToRight(title.rectTransform, tx, 10, textRight, 32);

                float p = progress != null ? progress(a) : -1;
                if (p >= 0)
                {
                    var pb = UIKit.Box(t, "Bar", new Color(1, 1, 1, 0.12f));
                    pb.raycastTarget = false;
                    FromLeftToRight(pb.rectTransform, tx, 48, textRight, 10);
                    var fill = UIKit.Box(pb.transform, "Fill", p >= 1 ? UIKit.Accent : UIKit.Good);
                    fill.raycastTarget = false;
                    fill.rectTransform.anchorMin = Vector2.zero;
                    fill.rectTransform.anchorMax = new Vector2(Mathf.Clamp01(p), 1);
                    fill.rectTransform.offsetMin = fill.rectTransform.offsetMax = Vector2.zero;
                }
                var sub = UIKit.Label(t, line2 != null ? line2(a) : "", 17, UIKit.TextDim, TextAnchor.MiddleLeft);
                sub.raycastTarget = false;
                sub.supportRichText = true;
                FromLeftToRight(sub.rectTransform, tx, p >= 0 ? 62 : 46, textRight, 30);

                // unopened packs badge
                int n = packs != null ? packs(a) : 0;
                var badge = UIKit.Box(t, "Packs", n > 0 ? UIKit.ButtonHot : new Color(1, 1, 1, 0.08f), UIKit.RoundedSmall);
                badge.raycastTarget = false;
                // pinned inside the row's right edge
                var brt = badge.rectTransform;
                brt.anchorMin = brt.anchorMax = new Vector2(1, 0.5f);
                brt.pivot = new Vector2(1, 0.5f);
                brt.anchoredPosition = new Vector2(-rightPad, 0);
                brt.sizeDelta = new Vector2(badgeW, 52);
                var bl = UIKit.Label(badge.transform, n > 0 ? $"{n}\n{badgeWord}{(n == 1 ? "" : "s")}" : $"no\n{badgeWord}s", 16, n > 0 ? Color.white : UIKit.TextDim, TextAnchor.MiddleCenter, FontStyle.Bold);
                bl.raycastTarget = false;
                bl.lineSpacing = 0.85f;
                bl.rectTransform.Stretch();
            }

            sr.onValueChanged.AddListener(_ => savedScroll[list.key] = sr.verticalNormalizedPosition);
            list.StartCoroutine(list.RestoreScroll());
            return list;
        }

        /// <summary>Place a rect from x (left) to `right` pixels before the parent's right edge, at y with height h.</summary>
        static void FromLeftToRight(RectTransform rt, float x, float y, float right, float h)
        {
            rt.anchorMin = new Vector2(0, 1);
            rt.anchorMax = new Vector2(1, 1);
            rt.pivot = new Vector2(0, 1);
            rt.offsetMin = new Vector2(x, -y - h);
            rt.offsetMax = new Vector2(-right, -y);
        }

        IEnumerator RestoreScroll()
        {
            yield return null;   // let the layout size the list first
            if (scroll == null) yield break;
            Canvas.ForceUpdateCanvases();
            float viewH = scroll.viewport.rect.height;
            float contentH = scroll.content.rect.height;
            if (contentH <= viewH + 1) yield break;
            float pos;
            if (savedScroll.TryGetValue(key, out var saved)) pos = saved;
            else pos = 1;
            // make sure the selected album is on screen
            if (selectedIndex >= 0)
            {
                float rowTop = 4 + selectedIndex * (RowH + Gap), rowBottom = rowTop + RowH;
                float maxScroll = contentH - viewH;
                float top = (1 - pos) * maxScroll;   // content offset at the top of the view
                if (rowTop < top) top = rowTop - Gap;
                else if (rowBottom > top + viewH) top = rowBottom - viewH + Gap;
                pos = 1 - Mathf.Clamp(top, 0, maxScroll) / maxScroll;
            }
            scroll.verticalNormalizedPosition = Mathf.Clamp01(pos);
            savedScroll[key] = scroll.verticalNormalizedPosition;
        }
    }
}
