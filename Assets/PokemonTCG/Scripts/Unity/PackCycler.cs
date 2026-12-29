// Pack art for albums with more than one wrapper (e.g. Black Bolt / White Flare):
// the picture cross-fades to the next wrapper every few seconds. All packs on screen change together.
using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using UnityEngine.UI;

namespace PTCG
{
    public static class PackArt
    {
        /// <summary>All wrapper textures of an album that could be loaded (first = main pack).</summary>
        public static List<Texture2D> Textures(Album a) =>
            a.PackImages.Select(CollectionStore.LoadArt).Where(t => t != null).ToList();

        /// <summary>A RawImage showing the album's pack; cycles between wrappers if it has several.</summary>
        public static RawImage Make(Transform parent, string name, Album a, Color color)
        {
            var texs = Textures(a);
            var r = Fx.Raw(parent, name, texs.FirstOrDefault(), color);
            if (texs.Count > 1) PackCycler.Attach(texs, r);
            return r;
        }
    }

    public class PackCycler : MonoBehaviour
    {
        public const float Interval = 5f;    // seconds each wrapper is shown
        public const float Fade = 0.5f;      // cross-fade time

        List<Texture2D> texs;
        RawImage[] targets, overlays;
        bool started;

        /// <summary>
        /// Cycles the given images (pieces of the same pack, e.g. the body and the tear-off strip) together.
        /// Disable the component to freeze on the current wrapper.
        /// </summary>
        public static PackCycler Attach(List<Texture2D> texs, params RawImage[] targets)
        {
            var c = targets[0].gameObject.AddComponent<PackCycler>();
            c.texs = texs;
            c.targets = targets;
            c.overlays = new RawImage[targets.Length];
            for (int i = 0; i < targets.Length; i++)
            {
                var o = Fx.Raw(targets[i].transform, "NextWrapper", null, Color.clear);
                o.rectTransform.Stretch();
                o.uvRect = targets[i].uvRect;
                o.raycastTarget = false;
                c.overlays[i] = o;
            }
            c.Apply(Current(texs.Count), -1, 0);
            return c;
        }

        /// <summary>The wrapper showing right now (same for every pack on screen).</summary>
        public static int Current(int count)
        {
            if (count <= 1) return 0;
            return (int)(Time.unscaledTime / Interval) % count;
        }

        void Update()
        {
            int n = texs.Count;
            float t = Time.unscaledTime / Interval;
            int cur = (int)t % n;
            float phase = (t - Mathf.Floor(t)) * Interval;
            if (started && phase < Fade)
            {
                float k = phase / Fade;
                Apply((cur - 1 + n) % n, cur, k * k * (3 - 2 * k));
            }
            else Apply(cur, -1, 0);
            started = true;
        }

        void Apply(int shown, int next, float blend)
        {
            for (int i = 0; i < targets.Length; i++)
            {
                if (targets[i] == null) continue;
                targets[i].texture = texs[shown];
                var o = overlays[i];
                if (o == null) continue;
                o.uvRect = targets[i].uvRect;
                if (next < 0) { o.color = Color.clear; continue; }
                o.texture = texs[next];
                var c = targets[i].color;
                o.color = new Color(c.r, c.g, c.b, c.a * blend);
            }
        }

        void OnDisable()
        {
            if (overlays == null) return;
            // finish on whichever wrapper is mostly visible
            for (int i = 0; i < overlays.Length; i++)
            {
                if (overlays[i] == null || targets[i] == null) continue;
                if (overlays[i].color.a > 0.5f * targets[i].color.a && overlays[i].texture != null) targets[i].texture = overlays[i].texture;
                overlays[i].color = Color.clear;
            }
        }
    }
}
