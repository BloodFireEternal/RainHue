using System.Collections.Generic;
using System.Text.RegularExpressions;
using UnityEngine;

namespace RoR2CharacterHue
{
    /// <summary>The four recolorable parts of a survivor.</summary>
    internal enum Part { Suit = 0, Bubble = 1, Lights = 2, Guns = 3 }

    /// <summary>
    /// Part-based recoloring. Hue replaces the hue exactly; saturation/brightness are adjustments.
    ///   Suit / Bubble / Weapons = diffuse color + texture of matching meshes
    ///   Lights                  = every emissive (glowing) channel on the body
    /// </summary>
    internal static class HueUtil
    {
        public static float MinSaturation = 0.12f;
        public static float MinValue = 0.08f;

        private static readonly string[] MainColorProps = { "_Color", "_TintColor", "_RimColor", "_Tint", "_FresnelColor" };
        private static readonly string[] EmColorProps = { "_EmColor", "_EmissionColor", "_GlowColor", "_EmissiveColor", "_FresnelColor", "_RimColor" };
        /// <summary>Every color property on the shader whose name says glow, emission, rim or fresnel (Wolfo-style: catches custom weapon shaders).</summary>
        internal static IEnumerable<string> GlowColorProps(Material m)
        {
            var sh = m.shader; if (sh == null) yield break;
            int n = sh.GetPropertyCount();
            for (int i = 0; i < n; i++)
            {
                if (sh.GetPropertyType(i) != UnityEngine.Rendering.ShaderPropertyType.Color) continue;
                string pn = sh.GetPropertyName(i); string l = pn.ToLowerInvariant();
                if ((l.Contains("emcolor") || l.Contains("emission") || l.Contains("emissive") || l == "_em") || l.Contains("glow") || l.Contains("rim") || l.Contains("fresnel")) yield return pn;
            }
        }
        private static readonly string[] MainTexProps = { "_MainTex" };
        private static readonly string[] EmTexProps = { "_EmTex", "_EmissionTex" };

        private static readonly Dictionary<(int, long, bool), Texture2D> TexCache = new Dictionary<(int, long, bool), Texture2D>();
        private static readonly Dictionary<(int, long, long, bool), Material> MatCache = new Dictionary<(int, long, long, bool), Material>();

        public static bool IsPurple(float hue01, float s) => s > 0.15f && hue01 > 0.653f && hue01 < 0.93f; // ~235-335 degrees
        private static bool Pass(Tint t, float hue01, float s)
        {
            if (t.Mode == 0) return true;
            bool p = IsPurple(hue01, s);
            return t.Mode == 1 ? p : !p;
        }

        /// <summary>Apply a tint to one color. forceSat tints greys too (for glows).</summary>
        public static Color SetTint(Color c, Tint t, bool forceSat = false)
        {
            if (!t.On) return c;
            Color.RGBToHSV(c, out float h0, out float s, out float v);
            if (!Pass(t, h0, s)) return c;
            float max = Mathf.Max(c.r, c.g, c.b);
            if (s < MinSaturation && !forceSat) return c;
            if (forceSat) s = Mathf.Max(s, 0.85f);
            s = Mathf.Clamp01(s * (1f + t.Sat / 100f));
            float bMul = 1f + t.Bright / 100f;
            Color o = Color.HSVToRGB(Mathf.Repeat(t.Hue, 360f) / 360f, s, Mathf.Clamp01(Mathf.Min(v, 1f) * bMul), false);
            if (max > 1f)
            {
                float nm = Mathf.Max(o.r, o.g, o.b);
                if (nm > 0.0001f) { float k = max * bMul / nm; o.r *= k; o.g *= k; o.b *= k; }
            }
            o.a = c.a;
            return o;
        }

        public static Texture2D RecolorTexture(Texture src, Tint t, bool glow)
        {
            if (src == null || !t.On || src.width < 2 || src.height < 2) return src as Texture2D;
            var key = (src.GetInstanceID(), t.Key, glow);
            if (TexCache.TryGetValue(key, out var cached) && cached != null) return cached;

            if (TexCache.Count > 160) { TexCache.Clear(); }
            int cw = src.width, ch = src.height;
            while (cw > 1024 || ch > 1024) { cw = Mathf.Max(1, cw / 2); ch = Mathf.Max(1, ch / 2); }
            var rt = RenderTexture.GetTemporary(cw, ch, 0,
                RenderTextureFormat.ARGB32, RenderTextureReadWrite.sRGB);
            var prev = RenderTexture.active;
            Graphics.Blit(src, rt);
            RenderTexture.active = rt;
            var tex = new Texture2D(cw, ch, TextureFormat.RGBA32, true, false);
            tex.ReadPixels(new Rect(0, 0, cw, ch), 0, 0);
            RenderTexture.active = prev;
            RenderTexture.ReleaseTemporary(rt);

            var px = tex.GetPixels32();
            float h01 = Mathf.Repeat(t.Hue, 360f) / 360f;
            float sMul = 1f + t.Sat / 100f, vMul = 1f + t.Bright / 100f;
            for (int i = 0; i < px.Length; i++)
            {
                var p = px[i];
                Color.RGBToHSV(p, out float ph, out float s, out float v);
                if (v < MinValue) continue;
                if (s < MinSaturation && !glow) continue;
                if (!Pass(t, ph, s)) continue;
                if (glow) s = Mathf.Lerp(s, Mathf.Max(s, 0.85f), Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(0.10f, 0.40f, v))); // dim backing pixels are not pushed to full color (no visible rectangles)
                Color o = Color.HSVToRGB(h01, Mathf.Clamp01(s * sMul), Mathf.Clamp01(v * vMul), false);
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

        // ---------------------------------------------------------------- region split (one texture, several parts)
        // Some survivors paint the helmet, body and glowing dots on ONE texture. Split by pixel:
        //   light  = pixels the emission map lights up      -> Lights tint
        //   bubble = bright, pale warm pixels (helmet glass) -> Bubble tint
        //   rest   = suit
        private static readonly Dictionary<(int, long, long, long, int), Texture2D> SplitTex = new Dictionary<(int, long, long, long, int), Texture2D>();
        private static readonly Dictionary<int, Vector2> Analysis = new Dictionary<int, Vector2>();
        private static readonly Dictionary<(int, long, long, long), Material> SplitMat = new Dictionary<(int, long, long, long), Material>();

        private static Color32[] ReadPixels(Texture src, out int w, out int h)
        {
            w = src.width; h = src.height;
            while (w > 1024 || h > 1024) { w = Mathf.Max(1, w / 2); h = Mathf.Max(1, h / 2); }
            if (SplitTex.Count > 120) SplitTex.Clear();
            var rt = RenderTexture.GetTemporary(w, h, 0, RenderTextureFormat.ARGB32, RenderTextureReadWrite.sRGB);
            var prev = RenderTexture.active;
            Graphics.Blit(src, rt);
            RenderTexture.active = rt;
            var tex = new Texture2D(w, h, TextureFormat.RGBA32, false, false);
            tex.ReadPixels(new Rect(0, 0, w, h), 0, 0);
            RenderTexture.active = prev;
            RenderTexture.ReleaseTemporary(rt);
            var px = tex.GetPixels32();
            Object.Destroy(tex);
            return px;
        }

        private static bool IsBubblePixel(float hue01, float s, float v) =>
            v > 0.68f && s > 0.07f && s < 0.68f && hue01 > 0.07f && hue01 < 0.22f;

        private static Texture FirstTex(Material m, string[] props)
        {
            foreach (var p in props) if (m.HasProperty(p)) { var t = m.GetTexture(p); if (t != null) return t; }
            return null;
        }

        /// <summary>x = fraction of bubble-looking pixels, y = fraction of emission-lit pixels (cached).</summary>
        public static Vector2 Analyze(Material m)
        {
            if (m == null) return Vector2.zero;
            if (Analysis.TryGetValue(m.GetInstanceID(), out var r)) return r;
            var main = FirstTex(m, MainTexProps); var em = FirstTex(m, EmTexProps);
            float b = 0, l = 0;
            if (main != null && main.width >= 2)
            {
                var px = ReadPixels(main, out int w, out int h);
                Color32[] ep = null; int ew = 0, eh = 0;
                if (em != null) ep = ReadPixels(em, out ew, out eh);
                int step = Mathf.Max(1, px.Length / 60000), n = 0, bc = 0, lc = 0;
                for (int i = 0; i < px.Length; i += step)
                {
                    n++;
                    Color.RGBToHSV(px[i], out float hh, out float s, out float v);
                    if (IsBubblePixel(hh, s, v)) bc++;
                    if (ep != null)
                    {
                        int x = (i % w) * ew / w, y = (i / w) * eh / h;
                        var e = ep[y * ew + x];
                        if (Mathf.Max(e.r, e.g, e.b) > 60) lc++;
                    }
                }
                b = n > 0 ? (float)bc / n : 0; l = n > 0 ? (float)lc / n : 0;
            }
            r = new Vector2(b, l);
            Analysis[m.GetInstanceID()] = r;
            return r;
        }

        private static Texture2D SplitTexture(Texture main, Texture em, Tint suit, Tint bubble, Tint glow, Tint purple)
        {
            var key = (main.GetInstanceID(), suit.Key, bubble.Key, glow.Key * 31 + purple.Key, em != null ? em.GetInstanceID() : 0);
            if (SplitTex.TryGetValue(key, out var c) && c != null) return c;
            var px = ReadPixels(main, out int w, out int h);
            Color32[] ep = null; int ew = 0, eh = 0;
            if (em != null) ep = ReadPixels(em, out ew, out eh);
            float sSuit = 1f + suit.Sat / 100f, vSuit = 1f + suit.Bright / 100f;
            for (int i = 0; i < px.Length; i++)
            {
                var p = px[i];
                Color.RGBToHSV(p, out float hh, out float s, out float v);
                if (v < MinValue) continue;
                Tint t; bool force = false; float floorS = 0f;
                bool light = false;
                if (purple.On && IsPurple(hh, s)) { t = purple; goto paint; }
                if (ep != null) { var e = ep[((i / w) * eh / h) * ew + (i % w) * ew / w]; light = Mathf.Max(e.r, e.g, e.b) > 60; }
                if (light) { if (!glow.On) continue; t = glow; force = true; }
                else if (IsBubblePixel(hh, s, v)) { if (!bubble.On) continue; t = bubble; floorS = 0.45f; }
                else { if (!suit.On) continue; if (s < MinSaturation) continue; t = suit; }
                paint:
                if (force) s = Mathf.Max(s, 0.85f);
                s = Mathf.Max(s, floorS);
                Color o = Color.HSVToRGB(Mathf.Repeat(t.Hue, 360f) / 360f, Mathf.Clamp01(s * (1f + t.Sat / 100f)), Mathf.Clamp01(v * (1f + t.Bright / 100f)), false);
                px[i] = new Color32((byte)(o.r * 255f + .5f), (byte)(o.g * 255f + .5f), (byte)(o.b * 255f + .5f), p.a);
            }
            var tex = new Texture2D(w, h, TextureFormat.RGBA32, true, false);
            tex.SetPixels32(px);
            tex.Apply(true, false);
            SplitTex[key] = tex;
            return tex;
        }

        /// <summary>Recolor a body material region by region: suit pixels, bubble (helmet) pixels and emission-lit pixels.</summary>
        public static Material RecolorMaterialSplit(Material src, Tint suit, Tint bubble, Tint glow, Tint? purpleIn = null)
        {
            Tint purple = purpleIn ?? Tint.Off;
            if (src == null || (!suit.On && !bubble.On && !glow.On && !purple.On)) return src;
            var key = (src.GetInstanceID(), suit.Key, bubble.Key, glow.Key * 31 + purple.Key);
            if (SplitMat.TryGetValue(key, out var cached) && cached != null) return cached;
            var m = new Material(src) { name = src.name + "_vanity" };
            if (suit.On || purple.On)
                foreach (var p in MainColorProps)
                    if (m.HasProperty(p))
                    {
                        var oc = m.GetColor(p); Color.RGBToHSV(oc, out float oh, out float os, out _);
                        m.SetColor(p, purple.On && IsPurple(oh, os) ? SetTint(oc, purple) : SetTint(oc, suit));
                    }
            var main = FirstTex(m, MainTexProps);
            var em = FirstTex(m, EmTexProps);
            if (main != null && main.width >= 2)
                foreach (var p in MainTexProps)
                    if (m.HasProperty(p) && m.GetTexture(p) == main) { m.SetTexture(p, SplitTexture(main, em, suit, bubble, glow, purple)); break; }
            if (glow.On)
            {
                foreach (var p in GlowColorProps(m))
                {
                    var c = m.GetColor(p);
                    if (Mathf.Max(c.r, c.g, c.b) > 0.02f) m.SetColor(p, SetTint(c, glow, true));
                }
                foreach (var p in EmTexProps)
                    if (m.HasProperty(p)) { var t = m.GetTexture(p); if (t != null) m.SetTexture(p, RecolorTexture(t, glow, true)); }
            }
            SplitMat[key] = m;
            return m;
        }

        /// <summary>
        /// main recolors diffuse color/texture, glow recolors emission color/texture. Either may be Off.
        /// fx = true for effect materials (also recolors _RemapTex ramps).
        /// </summary>
        public static Material RecolorMaterial(Material src, Tint main, Tint glow, bool fx)
        {
            if (src == null || (!main.On && !glow.On)) return src;
            var key = (src.GetInstanceID(), main.Key, glow.Key, fx);
            if (MatCache.TryGetValue(key, out var cached) && cached != null) return cached;

            var m = new Material(src) { name = src.name + "_vanity" };

            if (main.On)
            {
                foreach (var p in MainColorProps)
                    if (m.HasProperty(p)) m.SetColor(p, SetTint(m.GetColor(p), main));
                foreach (var p in MainTexProps)
                    if (m.HasProperty(p)) { var t = m.GetTexture(p); if (t != null) m.SetTexture(p, RecolorTexture(t, main, false)); }
                if (fx && m.HasProperty("_RemapTex"))
                { var t = m.GetTexture("_RemapTex"); if (t != null) m.SetTexture("_RemapTex", RecolorTexture(t, main, false)); }
            }

            if (glow.On)
            {
                foreach (var p in GlowColorProps(m))
                {
                    var c = m.GetColor(p);
                    if (Mathf.Max(c.r, c.g, c.b) > 0.02f) m.SetColor(p, SetTint(c, glow, true));
                }
                foreach (var p in EmTexProps)
                    if (m.HasProperty(p)) { var t = m.GetTexture(p); if (t != null) m.SetTexture(p, RecolorTexture(t, glow, true)); }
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
            return $"renderer='{(r != null ? r.name : "?")}' mesh='{mesh}' material='{(m != null ? m.name : "?")}' shader='{(m != null && m.shader != null ? m.shader.name : "?")}' glowProps=[{(m != null ? string.Join(",", new List<string>(HueUtil.GlowColorProps(m)).ToArray()) : "")}] -> {p}";
        }
    }
}
