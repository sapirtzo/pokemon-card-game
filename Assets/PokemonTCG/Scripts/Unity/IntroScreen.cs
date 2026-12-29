// Animated intro shown when the game starts: energy orbs swirl into a gold ring, a fan of rare cards
// spreads out, a flash, and the title bursts in. Click anywhere to skip.
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using UnityEngine.UI;

namespace PTCG
{
    public class IntroScreen : MonoBehaviour
    {
        App app;
        RectTransform root, ring;
        readonly List<RectTransform> orbs = new List<RectTransform>();
        Text prompt;
        bool leaving, ringSpinning, promptOn;
        float ringAngle, promptTime;

        const float CX = 960, CY = 430, RingR = 330, OrbSize = 124, AutoEnd = 7.5f;
        static readonly string[] Types = { "Lightning", "Metal", "Water", "Darkness", "Fighting", "Psychic", "Grass", "Fire" };

        public static IntroScreen Create(App app, Transform parent)
        {
            var r = UIKit.Rect(parent, "Intro").Stretch();
            var s = r.gameObject.AddComponent<IntroScreen>();
            s.app = app;
            s.root = r;
            s.Build();
            return s;
        }

        static Texture2D Art(string name) => Resources.Load<Texture2D>("Intro/" + name);

        /// <summary>A few rare Pokémon cards for the fan, preferring ones whose images are ready to show instantly.</summary>
        static List<CardData> FanCards(int n)
        {
            var lib = CardLibrary.Instance;
            var rng = new System.Random();
            var rare = lib.db.all.Where(c => c.IsPokemon && !string.IsNullOrEmpty(c.image) && Album.TierOf(c.rarity) >= 4).ToList();
            var ready = rare.Where(lib.IsCached).ToList();
            var pool = ready.Count >= n ? ready : rare.Count >= n ? rare : lib.db.all.Where(c => c.IsPokemon && !string.IsNullOrEmpty(c.image)).ToList();
            return pool.OrderBy(_ => rng.Next()).GroupBy(c => c.name).Select(g => g.First()).Take(n).ToList();
        }

        void Build()
        {
            var bg = UIKit.Box(root, "Bg", new Color32(10, 14, 38, 255), null);
            bg.sprite = null;
            bg.rectTransform.Stretch(-2000, -2000, -2000, -2000);
            bg.raycastTarget = true;
            bg.Events().onClick = Skip;

            var glow = Fx.Raw(root, "Glow", Fx.Glow, new Color(1f, 0.77f, 0.18f, 0));
            glow.rectTransform.PlaceCenter(CX, CY, 1500, 1300);
            var glow2 = Fx.Raw(root, "Glow2", Fx.Glow, new Color(0.35f, 0.45f, 1f, 0));
            glow2.rectTransform.PlaceCenter(CX, CY, 2200, 1700);

            // the gold ring the orbs settle on
            ring = UIKit.Rect(root, "Ring");
            ring.anchorMin = ring.anchorMax = new Vector2(0, 1);
            ring.pivot = new Vector2(0.5f, 0.5f);
            ring.sizeDelta = new Vector2(10, 10);
            ring.anchoredPosition = new Vector2(CX, -CY);
            for (int i = 0; i < Types.Length; i++)
            {
                // the same type emblems the game uses everywhere (UI/energy_<type>); the old orb pictures only as a fallback
                var emblem = UIKit.EnergySprite(Types[i]);
                var img = Fx.Raw(ring, "Orb " + Types[i], emblem != null ? (Texture)emblem.texture : Art("orb-" + Types[i]), new Color(1, 1, 1, 0));
                var rt = img.rectTransform;
                rt.anchorMin = rt.anchorMax = new Vector2(0.5f, 0.5f);
                rt.pivot = new Vector2(0.5f, 0.5f);
                rt.sizeDelta = new Vector2(OrbSize, OrbSize);
                orbs.Add(rt);
            }

            StartCoroutine(Play(glow, glow2));
        }

        void SetOrb(int i, float radius, float angleDeg, float scale, float alpha, float spin)
        {
            var rt = orbs[i];
            float a = angleDeg * Mathf.Deg2Rad;
            rt.anchoredPosition = new Vector2(Mathf.Sin(a) * radius, Mathf.Cos(a) * radius);
            rt.localScale = Vector3.one * scale;
            rt.localRotation = Quaternion.Euler(0, 0, -ringAngle + spin);   // stay upright while the ring turns
            var img = rt.GetComponent<RawImage>();
            var c = img.color; c.a = alpha; img.color = c;
        }

        IEnumerator Play(RawImage glow, RawImage glow2)
        {
            // 1 - light comes up
            StartCoroutine(Fx.Tween(1.0f, k =>
            {
                if (glow == null) return;
                glow.color = new Color(1f, 0.77f, 0.18f, 0.32f * k);
                glow2.color = new Color(0.35f, 0.45f, 1f, 0.25f * k);
            }, Fx.EaseOut));

            // 2 - the eight energy orbs spiral in, one after another
            for (int i = 0; i < orbs.Count; i++)
            {
                int idx = i;
                float home = i * 360f / orbs.Count;
                StartCoroutine(Fx.Tween(1.0f, k =>
                {
                    if (this == null) return;
                    float radius = Mathf.Lerp(1100, RingR, k);
                    float ang = home - (1 - k) * 220;          // swirl in clockwise
                    SetOrb(idx, radius, ang, Mathf.Lerp(0.3f, 1, k), Mathf.Clamp01(k * 2.5f), (1 - k) * 540);
                }, Fx.EaseOut));
                yield return Fx.Wait(0.09f);
            }
            yield return Fx.Wait(0.55f);
            ringSpinning = true;

            // gold ring line fades in behind the orbs
            var ringLine = MakeRingLine();
            StartCoroutine(Fx.Tween(0.6f, k => { if (ringLine != null) ringLine.color = new Color(1f, 0.77f, 0.18f, 0.85f * k); }));

            // 3 - a fan of rare cards pops out of the centre
            var cards = FanCards(5);
            var holders = new List<RectTransform>();
            const float cw = 186, ch = 260;
            foreach (var c in cards)
            {
                var h = UIKit.Rect(root, "Card");
                h.PlaceCenter(CX, CY, cw, ch);
                h.pivot = new Vector2(0.5f, 0.1f);
                var v = CardView.Create(h, c, cw, ch);
                v.Rect.Stretch();
                foreach (var g in h.GetComponentsInChildren<Graphic>()) g.raycastTarget = false;
                h.localScale = Vector3.zero;
                holders.Add(h);
            }
            // outer cards underneath, the middle card on top
            for (int a = 0, b = holders.Count - 1; a <= b; a++, b--)
            {
                holders[a].SetAsLastSibling();
                if (b != a) holders[b].SetAsLastSibling();
            }
            if (holders.Count > 0) HoloShimmer.Add(holders[holders.Count / 2]);
            int n = holders.Count;
            yield return Fx.Tween(0.75f, k =>
            {
                for (int i = 0; i < n; i++)
                {
                    if (holders[i] == null) return;
                    float off = n == 1 ? 0 : (i - (n - 1) / 2f);
                    holders[i].localScale = Vector3.one * Mathf.LerpUnclamped(0, 1, k);
                    holders[i].localRotation = Quaternion.Euler(0, 0, -off * 10 * Mathf.Clamp01(k));
                    holders[i].anchoredPosition = new Vector2(CX + off * 58 * Mathf.Clamp01(k), -(CY + 105 + Mathf.Abs(off) * 14 * Mathf.Clamp01(k)));
                }
            }, Fx.Back);

            // 4 - flash and a burst of sparkles
            var flash = UIKit.Box(root, "Flash", new Color(1, 1, 1, 0.85f), null);
            flash.sprite = null;
            flash.raycastTarget = false;
            flash.rectTransform.Stretch(-2000, -2000, -2000, -2000);
            StartCoroutine(Fx.Tween(0.5f, k => { if (flash != null) flash.color = new Color(1, 1, 1, 0.85f * (1 - k)); }, Fx.EaseOut));
            Burst(18);

            // 5 - the title
            // the same gold title style as every screen's title (gradient, outline, shadow), just bigger
            var title = UIKit.Title(root, Application.productName, 0, 112);
            title.raycastTarget = false;
            title.rectTransform.PlaceCenter(CX, 878, 1800, 140);
            foreach (var ol in title.GetComponents<Outline>()) ol.effectDistance = new Vector2(4, -4);
            title.color = new Color(1, 1, 1, 0);
            // subtitle and prompt in the game's usual subtitle style
            var subColor = new Color32(190, 205, 220, 255);
            var sub = UIKit.Label(root, "T R A D I N G   C A R D   G A M E", 30, new Color(1, 1, 1, 0), TextAnchor.MiddleCenter, FontStyle.Bold);
            sub.raycastTarget = false;
            sub.rectTransform.PlaceCenter(CX, 958, 1800, 44);
            var subSh = sub.gameObject.AddComponent<Shadow>();
            subSh.effectColor = new Color(0, 0, 0, 0.7f);
            subSh.effectDistance = new Vector2(1, -2);
            StartCoroutine(Fx.Tween(0.6f, k =>
            {
                if (title == null) return;
                title.rectTransform.localScale = Vector3.one * Mathf.LerpUnclamped(2.4f, 1f, k);
                var c = title.color; c.a = Mathf.Clamp01(k * 1.6f); title.color = c;
            }, Fx.Back));
            yield return Fx.Wait(0.45f);
            yield return Fx.Tween(0.6f, k => { if (sub != null) sub.color = new Color(subColor.r / 255f, subColor.g / 255f, subColor.b / 255f, k); });

            // 6 - waiting for the player
            prompt = UIKit.Label(root, "Click anywhere to start", 24, new Color(1, 1, 1, 0), TextAnchor.MiddleCenter);
            prompt.raycastTarget = false;
            prompt.rectTransform.PlaceCenter(CX, 1030, 800, 36);
            var pSh = prompt.gameObject.AddComponent<Shadow>();
            pSh.effectColor = new Color(0, 0, 0, 0.7f);
            pSh.effectDistance = new Vector2(1, -2);
            promptOn = true;
            yield return Fx.Wait(AutoEnd - 4.6f);
            Skip();
        }

        RawImage MakeRingLine()
        {
            // a thin circle drawn once into a texture
            const int S = 512;
            var tex = new Texture2D(S, S, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp };
            var px = new Color32[S * S];
            float c = (S - 1) / 2f, r = S / 2f - 6;
            for (int y = 0; y < S; y++)
                for (int x = 0; x < S; x++)
                {
                    float d = Mathf.Abs(Mathf.Sqrt((x - c) * (x - c) + (y - c) * (y - c)) - r);
                    px[y * S + x] = new Color32(255, 255, 255, (byte)(Mathf.Clamp01(2.2f - d) * 255));
                }
            tex.SetPixels32(px);
            tex.Apply();
            var img = Fx.Raw(root, "RingLine", tex, new Color(1f, 0.77f, 0.18f, 0));
            img.rectTransform.PlaceCenter(CX, CY, RingR * 2 + 6, RingR * 2 + 6);
            img.transform.SetSiblingIndex(ring.GetSiblingIndex());   // behind the orbs
            var halo = Fx.Raw(root, "RingGlow", Fx.Glow, new Color(1f, 0.77f, 0.18f, 0.12f));
            halo.rectTransform.PlaceCenter(CX, CY, RingR * 2.6f, RingR * 2.6f);
            halo.transform.SetSiblingIndex(img.transform.GetSiblingIndex());
            return img;
        }

        void Burst(int count)
        {
            var tex = Art("sparkle");
            var rng = new System.Random();
            for (int i = 0; i < count; i++)
            {
                var s = Fx.Raw(root, "Sparkle", tex, new Color(1f, 0.95f, 0.75f, 1));
                float size = 30 + (float)rng.NextDouble() * 50;
                float ang = (float)(rng.NextDouble() * Mathf.PI * 2), dist = 260 + (float)rng.NextDouble() * 420;
                s.rectTransform.PlaceCenter(CX, CY + 60, size, size);
                var start = s.rectTransform.anchoredPosition;
                var end = start + new Vector2(Mathf.Cos(ang) * dist, Mathf.Sin(ang) * dist);
                float life = 0.8f + (float)rng.NextDouble() * 0.7f;
                StartCoroutine(Fx.Tween(life, k =>
                {
                    if (s == null) return;
                    s.rectTransform.anchoredPosition = Vector2.Lerp(start, end, k);
                    s.rectTransform.localRotation = Quaternion.Euler(0, 0, k * 180);
                    s.color = new Color(1f, 0.95f, 0.75f, 1 - k);
                }, Fx.EaseOut));
            }
        }

        void Update()
        {
            if (ringSpinning && !leaving)
            {
                ringAngle += Time.unscaledDeltaTime * 14f;
                ring.localRotation = Quaternion.Euler(0, 0, ringAngle);
                for (int i = 0; i < orbs.Count; i++)
                {
                    orbs[i].localRotation = Quaternion.Euler(0, 0, -ringAngle);
                    // a gentle bob so the ring feels alive
                    float s = 1 + 0.06f * Mathf.Sin(Time.unscaledTime * 3 + i);
                    orbs[i].localScale = Vector3.one * s;
                }
            }
            if (promptOn && prompt != null)
            {
                promptTime += Time.unscaledDeltaTime;
                prompt.color = new Color(1, 1, 1, Mathf.Clamp01(promptTime * 2) * (0.45f + 0.4f * Mathf.Sin(promptTime * 4)));
            }
        }

        void Skip()
        {
            if (leaving) return;
            leaving = true;
            StopAllCoroutines();
            StartCoroutine(Leave());
        }

        IEnumerator Leave()
        {
            var fade = UIKit.Box(root, "Fade", new Color(0, 0, 0, 0), null);
            fade.sprite = null;
            fade.raycastTarget = true;
            fade.rectTransform.Stretch(-2000, -2000, -2000, -2000);
            yield return Fx.Tween(0.35f, k => { if (fade != null) fade.color = new Color(0, 0, 0, k); });
            app.ShowMainMenu();
        }
    }
}
