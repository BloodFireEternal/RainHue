using System.Collections.Generic;
using UnityEngine;

namespace RoR2CharacterHue
{
    /// <summary>The three color regions of a survivor.</summary>
    internal enum Region { None = -1, Primary = 0, Secondary = 1, Tertiary = 2 }

    /// <summary>
    /// Region-based recoloring. A pixel's ORIGINAL hue decides which region it belongs to:
    ///   Primary   = yellow-ish pixels (Commando's suit)
    ///   Secondary = blue-ish pixels   (Commando's extra parts)
    ///   Tertiary  = any other colorful pixel (marks, edges, details)
    /// Greys/blacks/whites are never touched. The slider value REPLACES the hue
    /// (0-359 degrees), keeping the pixel's saturation and brightness, so the result
    /// matches the slider color exactly.
    /// A hue of -1 means "region disabled" (vanilla look).
    /// </summary>
    internal static class HueUtil
    {
        // Region bands in degrees. Tune these if a survivor's colors land in the wrong region.
        public static float PrimaryMin = 25f, PrimaryMax = 75f;
        public static float SecondaryMin = 170f, SecondaryMax = 260f;
        public static float MinSaturation = 0.18f;
        public static float MinValue = 0.10f;

        private static readonly string[] BodyColorProps =
            { "_Color", "_EmColor", "_EmissionColor", "_TintColor", "_RimColor", "_Tint", "_FresnelColor" };
        private static readonly string[] BodyTexProps = { "_MainTex", "_EmTex", "_EmissionTex" };
        private static readonly string[] FxTexProps = { "_MainTex", "_EmTex", "_RemapTex" };

        private static readonly Dictionary<(int, long), Texture2D> TexCache = new Dictionary<(int, long), Texture2D>();
        private static readonly Dictionary<(int, long, bool), Material> MatCache = new Dictionary<(int, long, bool), Material>();

        public static Region Classify(float h01, float s, float v)
        {
            if (s < MinSaturation || v < MinValue) return Region.None;
            float d = h01 * 360f;
            if (d >= PrimaryMin && d <= PrimaryMax) return Region.Primary;
            if (d >= SecondaryMin && d <= SecondaryMax) return Region.Secondary;
            return Region.Tertiary;
        }

        public static long Key(float[] hues)
        {
            long k = 0;
            for (int i = 0; i < 3; i++) k = k * 361 + (Mathf.RoundToInt(hues[i]) + 1);
            return k;
        }

        public static bool AnyEnabled(float[] hues) => hues[0] >= 0 || hues[1] >= 0 || hues[2] >= 0;

        /// <summary>Replace a color's hue, keeping S/V and alpha. Preserves HDR brightness.</summary>
        public static Color SetHue(Color c, float hueDeg)
        {
            Color.RGBToHSV(c, out _, out float s, out float v);
            float max = Mathf.Max(c.r, c.g, c.b);
            Color o = Color.HSVToRGB(Mathf.Repeat(hueDeg, 360f) / 360f, s, Mathf.Min(v, 1f), false);
            if (max > 1f)
            {
                float nm = Mathf.Max(o.r, o.g, o.b);
                if (nm > 0.0001f) { float k = max / nm; o.r *= k; o.g *= k; o.b *= k; }
            }
            o.a = c.a;
            return o;
        }

        public static Color RecolorByRegion(Color c, float[] hues)
        {
            Color.RGBToHSV(c, out float h, out float s, out float v);
            var r = Classify(h, s, Mathf.Min(v, 1f));
            if (r == Region.None) return c;
            float target = hues[(int)r];
            return target < 0 ? c : SetHue(c, target);
        }

        public static Texture2D RecolorTexture(Texture src, float[] hues, bool fx)
        {
            if (src == null || !AnyEnabled(hues) || src.width < 2 || src.height < 2) return src as Texture2D;
            var key = (src.GetInstanceID(), Key(hues));
            if (TexCache.TryGetValue(key, out var cached) && cached != null) return cached;

            // Game textures usually aren't CPU-readable: copy through a RenderTexture.
            var rt = RenderTexture.GetTemporary(src.width, src.height, 0,
                RenderTextureFormat.ARGB32, RenderTextureReadWrite.sRGB);
            var prev = RenderTexture.active;
            Graphics.Blit(src, rt);
            RenderTexture.active = rt;
            var tex = new Texture2D(src.width, src.height, TextureFormat.RGBA32, true, false);
            tex.ReadPixels(new Rect(0, 0, src.width, src.height), 0, 0);
            RenderTexture.active = prev;
            RenderTexture.ReleaseTemporary(rt);

            var px = tex.GetPixels32();
            for (int i = 0; i < px.Length; i++)
            {
                var p = px[i];
                if (p.r == p.g && p.g == p.b) continue;
                Color.RGBToHSV(p, out float h, out float s, out float v);
                var region = Classify(h, s, v);
                if (region == Region.None) continue;
                float target = hues[(int)region];
                if (target < 0) continue;
                Color o = Color.HSVToRGB(Mathf.Repeat(target, 360f) / 360f, s, v, false);
                px[i] = new Color32((byte)(o.r * 255f + .5f), (byte)(o.g * 255f + .5f), (byte)(o.b * 255f + .5f), p.a);
            }
            tex.SetPixels32(px);
            tex.Apply(true, false);
            tex.name = src.name + "_vanity";
            tex.wrapMode = src.wrapMode;
            tex.filterMode = src.filterMode;
            TexCache[key] = tex;
            return tex;
        }

        public static Material RecolorMaterial(Material src, float[] hues, bool fx)
        {
            if (src == null || !AnyEnabled(hues)) return src;
            var key = (src.GetInstanceID(), Key(hues), fx);
            if (MatCache.TryGetValue(key, out var cached) && cached != null) return cached;

            var m = new Material(src) { name = src.name + "_vanity" };
            foreach (var p in BodyColorProps)
                if (m.HasProperty(p)) m.SetColor(p, RecolorByRegion(m.GetColor(p), hues));
            foreach (var p in fx ? FxTexProps : BodyTexProps)
                if (m.HasProperty(p))
                {
                    var t = m.GetTexture(p);
                    if (t != null) m.SetTexture(p, RecolorTexture(t, hues, fx));
                }
            MatCache[key] = m;
            return m;
        }

        /// <summary>FX helper: every colorful pixel/color becomes one hue.</summary>
        public static Material RecolorMaterialSingle(Material src, float hue) =>
            RecolorMaterial(src, new[] { hue, hue, hue }, true);
    }
}
