using RoR2;
using System.Collections.Generic;
using UnityEngine;

namespace RoR2CharacterHue
{
    /// <summary>Applies part colors to CharacterModels (in-run and lobby display models), skin-aware.</summary>
    internal static class ModelRecolor
    {
        private static readonly Dictionary<CharacterModel, Material[]> Originals = new Dictionary<CharacterModel, Material[]>();
        private static readonly Dictionary<CharacterModel, Material[]> LastSet = new Dictionary<CharacterModel, Material[]>();
        private static readonly Dictionary<CharacterModel, long> Applied = new Dictionary<CharacterModel, long>();
        private static readonly HashSet<string> Dumped = new HashSet<string>();

        public static void Apply(CharacterModel model, SurvivorProfile profile, bool force = false)
        {
            if (model == null || profile == null) return;
            var infos = model.baseRendererInfos;
            if (infos == null || infos.Length == 0) return;

            Tint[] tints = profile.PartTints();
            long key = 17;
            unchecked { foreach (var t in tints) key = key * 1000003L + t.Key; }

            // Skin changes replace the renderer materials with the new skin's own. Detect that and
            // treat whatever we did NOT put there as the new original.
            if (!Originals.TryGetValue(model, out var orig) || orig.Length != infos.Length)
            {
                orig = new Material[infos.Length];
                Originals[model] = orig;
                LastSet[model] = new Material[infos.Length];
            }
            var last = LastSet[model];
            bool skinChanged = false;
            for (int i = 0; i < infos.Length; i++)
            {
                var cur = infos[i].defaultMaterial;
                if (cur != null && cur != last[i]) { orig[i] = cur; skinChanged = true; }
            }

            if (!force && !skinChanged && Applied.TryGetValue(model, out long done) && done == key) return;

            string sig = model.gameObject.name + "|";
            foreach (var m in orig) sig += (m != null ? m.name : "-") + ",";
            bool dump = Dumped.Add(sig);

            bool hasBubble = false, hasGuns = false, hasGlow = false;
            Tint glow = tints[(int)Part.Lights];
            for (int i = 0; i < infos.Length; i++)
            {
                var info = infos[i];
                if (orig[i] == null) continue;
                int forced = info.renderer != null ? profile.GetOverride(info.renderer.name) : -2;
                if (forced == 9) // keep vanilla
                {
                    info.defaultMaterial = orig[i];
                    if (info.renderer != null) info.renderer.sharedMaterial = orig[i];
                    infos[i] = info; last[i] = orig[i];
                    continue;
                }
                var part = forced >= 0 ? (Part)forced : PartClassifier.Classify(info.renderer, orig[i]);
                if (part == Part.Bubble) hasBubble = true;
                if (part == Part.Guns) hasGuns = true;
                if (HasGlow(orig[i])) hasGlow = true;
                if (dump) Plugin.Log.LogInfo($"[Parts] {model.gameObject.name}: " + PartClassifier.Describe(info.renderer, orig[i], part));

                Tint main = tints[(int)part];
                bool fxMat = orig[i].shader != null && orig[i].shader.name.Contains("/FX/");
                Material mat;
                if (part == Part.Suit && !fxMat)
                {
                    // Suit-class bodies are split by region: helmet pixels -> Bubble, emission-lit pixels -> Lights.
                    var an = HueUtil.Analyze(orig[i]);
                    if (an.x > 0.003f) hasBubble = true;
                    mat = HueUtil.RecolorMaterialSplit(orig[i], tints[(int)Part.Suit], tints[(int)Part.Bubble], glow);
                }
                else mat = HueUtil.RecolorMaterial(orig[i], main, glow, fxMat);
                info.defaultMaterial = mat;
                if (info.renderer != null) info.renderer.sharedMaterial = mat;
                infos[i] = info; // RendererInfo is a struct
                last[i] = mat;
            }
            profile.Present[(int)Part.Bubble] = hasBubble;
            profile.Present[(int)Part.Guns] = hasGuns;
            profile.Present[(int)Part.Lights] = hasGlow;
            Applied[model] = key;
        }

        private static bool HasGlow(Material m)
        {
            foreach (var p in new[] { "_EmColor", "_EmissionColor" })
                if (m.HasProperty(p)) { var c = m.GetColor(p); if (Mathf.Max(c.r, c.g, c.b) > 0.02f) return true; }
            foreach (var p in new[] { "_EmTex", "_EmissionTex" })
                if (m.HasProperty(p) && m.GetTexture(p) != null) return true;
            return false;
        }

        /// <summary>Re-applies to every matching model currently in the scene (lobby preview, live edits, skin swaps).</summary>
        public static void RefreshAll(bool force)
        {
            foreach (var model in Object.FindObjectsOfType<CharacterModel>())
            {
                var profile = Plugin.FindProfile(model.gameObject.name);
                if (profile == null) continue;
                var body = model.body;
                if (body != null && !Plugin.IsLocalPlayerBody(body)) continue;
                Apply(model, profile, force);
            }
        }

        /// <summary>The lobby/in-run model of the local survivor, or null.</summary>
        public static CharacterModel ModelInScene()
        {
            foreach (var model in Object.FindObjectsOfType<CharacterModel>())
            {
                var profile = Plugin.FindProfile(model.gameObject.name);
                if (profile != null && (model.body == null || Plugin.IsLocalPlayerBody(model.body))) return model;
            }
            return null;
        }

        /// <summary>The profile of the survivor currently shown in the lobby, or null.</summary>
        public static SurvivorProfile ProfileInScene()
        {
            var m = ModelInScene();
            var pr = m != null ? Plugin.FindProfile(m.gameObject.name) : null;
            Plugin.NoteReal(pr);
            return pr;
        }
    }
}
