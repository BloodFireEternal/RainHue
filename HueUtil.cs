using System.Collections.Generic;
using System.Text.RegularExpressions;
using UnityEngine;

namespace RoR2CharacterHue
{
    /// <summary>The four recolorable parts of a survivor.</summary>
    internal enum Part { Suit = 0, Bubble = 1, Lights = 2, Guns = 3 }

    /// <summary>
    /// Part-based recoloring.
    ///   Suit   = the main body materials
    ///   Bubble = glass / visor / dome materials
    ///   Lights = every emissive (glowing) channel on the body: chest lights, glowing marks, etc.
    ///   Guns   = weapon materials
    /// A hue value replaces the hue exactly (0-359), keeping each pixel's brightness.
    /// -1 means "part disabled" (vanilla).
    /// </summary>
    internal static class HueUtil
    {
        public static float MinSaturation = 0.12f;
        public static float MinValue = 0.08f;

        private static readonly string[] MainColorProps = { "_Color", "_TintColor", "_RimColor", "_Tint", "_FresnelColor" };
        private static readonly string[] EmColorProps = { "_EmColor", "_EmissionColor" };
        private static readonly string[] MainTexProps = { "_MainTex" };
        private static readonly string[] EmTexProps = { "_EmTex", "_EmissionTex" };

        private static readonly Dictionary<(int, int, bool), Texture2D> TexCache = new Dictionary<(int, int, bool), Texture2D>();
        private static readonly Dictionary<(int, int, int, bool), Material> MatCache = new Dictionary<(int, int, int, bool), Material>();

        /// <summary>Replace a color's hue, keeping brightness and alpha. forceSat tints greys too (for glows).</summary>
        public static Color SetHue(Color c, float hueDeg, bool forceSat = false)
        {
            Color.RGBToHSV(c, out _, out float s, out float v);
            float max = Mathf.Max(c.r, c.g, c.b);
            if (s < MinSaturation && !forceSat) return c;
            if (forceSat) s = Mathf.Max(s, 0.85f);
            Color o = Color.HSVToRGB(Mathf.Repeat(hueDeg, 360f) / 360f, s, Mathf.Min(v, 1f), false);
            if (max > 1f)
            {
                float nm = Mathf.Max(o.r, o.g, o.b);
                if (nm > 0.0001f) { float k = max / nm; o.r *= k; o.g *= k; o.b *= k; }
            }
            o.a = c.a;
            return o;
        }

        public static Texture2D RecolorTexture(Texture src, int hue, bool glow)
        {
            if (src == null || hue < 0 || src.width < 2 || src.height < 2) return src as Texture2D;
            var key = (src.GetInstanceID(), hue, glow);
            if (TexCache.TryGetValue(key, out var cached) && cached != null) return cached;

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
            float h01 = Mathf.Repeat(hue, 360f) / 360f;
            for (int i = 0; i < px.Length; i++)
            {
                var p = px[i];
                Color.RGBToHSV(p, out _, out float s, out float v);
                if (v < MinValue) continue;
                if (s < MinSaturation && !glow) continue;
                if (glow) s = Mathf.Max(s, 0.85f);
                Color o = Color.HSVToRGB(h01, s, v, false);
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

        /// <summary>
        /// mainHue recolors diffuse color/texture, glowHue recolors emission color/texture.
        /// Either may be -1 (leave alone). fx = true for effect materials (also recolors _RemapTex ramps).
        /// </summary>
        public static Material RecolorMaterial(Material src, int mainHue, int glowHue, bool fx)
        {
            if (src == null || (mainHue < 0 && glowHue < 0)) return src;
            var key = (src.GetInstanceID(), mainHue, glowHue, fx);
            if (MatCache.TryGetValue(key, out var cached) && cached != null) return cached;

            var m = new Material(src) { name = src.name + "_vanity" };

            if (mainHue >= 0)
            {
                foreach (var p in MainColorProps)
                    if (m.HasProperty(p)) m.SetColor(p, SetHue(m.GetColor(p), mainHue));
                foreach (var p in MainTexProps)
                    if (m.HasProperty(p)) { var t = m.GetTexture(p); if (t != null) m.SetTexture(p, RecolorTexture(t, mainHue, false)); }
                if (fx && m.HasProperty("_RemapTex"))
                { var t = m.GetTexture("_RemapTex"); if (t != null) m.SetTexture("_RemapTex", RecolorTexture(t, mainHue, false)); }
            }

            if (glowHue >= 0)
            {
                foreach (var p in EmColorProps)
                    if (m.HasProperty(p))
                    {
                        var c = m.GetColor(p);
                        // only tint real glows (skip black = "no emission")
                        if (Mathf.Max(c.r, c.g, c.b) > 0.02f) m.SetColor(p, SetHue(c, glowHue, true));
                    }
                foreach (var p in EmTexProps)
                    if (m.HasProperty(p)) { var t = m.GetTexture(p); if (t != null) m.SetTexture(p, RecolorTexture(t, glowHue, true)); }
            }

            MatCache[key] = m;
            return m;
        }
    }

    /// <summary>Guesses which part a renderer belongs to from its object, mesh and material names.</summary>
    internal static class PartClassifier
    {
        private static readonly HashSet<string> Bubble = new HashSet<string>
            { "bubble", "visor", "glass", "lens", "dome", "goggle", "goggles", "cockpit", "canopy", "bulb" };

        private static readonly HashSet<string> Gun = new HashSet<string>
        {
            "gun", "weapon", "pistol", "blaster", "rifle", "cannon", "launcher", "bow", "staff", "sword",
            "knife", "knives", "blade", "gauntlet", "drill", "hammer", "shotgun", "revolver", "railgun",
            "spear", "wand", "scepter", "handgun", "nailgun", "spatula", "cleaver", "claw",
            "arrow", "quiver", "bolt", "dagger", "shuriken", "tomahawk", "chakram", "hook", "harpoon",
            "kunai", "katana", "saber", "rapier", "mace", "flail", "whip", "grapple", "wrench", "ladle",
            "sniper", "barrel", "muzzle", "scope", "magazine", "clip", "trigger", "sight", "string",
            "projectile", "ammo", "grenade", "orb"
        };

        private static readonly Regex Split = new Regex(@"(?<=[a-z0-9])(?=[A-Z])|[^A-Za-z0-9]+", RegexOptions.Compiled);

        public static Part Classify(Renderer r, Material m)
        {
            string mesh = null;
            if (r is SkinnedMeshRenderer smr && smr.sharedMesh != null) mesh = smr.sharedMesh.name;
            else
            {
                var mf = r != null ? r.GetComponent<MeshFilter>() : null;
                if (mf != null && mf.sharedMesh != null) mesh = mf.sharedMesh.name;
            }
            string all = (r != null ? r.name : "") + " " + (m != null ? m.name : "") + " " + (mesh ?? "");

            bool gun = false;
            foreach (var raw in Split.Split(all))
            {
                if (raw.Length == 0) continue;
                string t = raw.ToLowerInvariant();
                string s = t.EndsWith("s") ? t.Substring(0, t.Length - 1) : t;
                if (Bubble.Contains(t) || Bubble.Contains(s)) return Part.Bubble;
                if (Gun.Contains(t) || Gun.Contains(s)) gun = true;
            }
            if (gun) return Part.Guns;
            // Attack-effect renderers that live on the model (arrow quads, charge flashes) belong to the weapon.
            if (m != null && m.shader != null && m.shader.name.Contains("/FX/")) return Part.Guns;
            return Part.Suit;
        }

        public static string Describe(Renderer r, Material m, Part p)
        {
            string mesh = (r is SkinnedMeshRenderer smr && smr.sharedMesh != null) ? smr.sharedMesh.name : "-";
            return $"renderer='{(r != null ? r.name : "?")}' mesh='{mesh}' material='{(m != null ? m.name : "?")}' shader='{(m != null && m.shader != null ? m.shader.name : "?")}' -> {p}";
        }
    }
}
