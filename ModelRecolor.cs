using RoR2;
using System.Collections.Generic;
using UnityEngine;

namespace RoR2CharacterHue
{
    /// <summary>Applies part colors to CharacterModels (in-run and lobby display models).</summary>
    internal static class ModelRecolor
    {
        private static readonly Dictionary<CharacterModel, Material[]> Originals = new Dictionary<CharacterModel, Material[]>();
        private static readonly Dictionary<CharacterModel, long> Applied = new Dictionary<CharacterModel, long>();
        private static readonly HashSet<string> Dumped = new HashSet<string>();

        public static void Apply(CharacterModel model, SurvivorProfile profile, bool force = false)
        {
            if (model == null || profile == null) return;
            var infos = model.baseRendererInfos;
            if (infos == null || infos.Length == 0) return;

            int[] hues = profile.PartHues();
            long key = ((hues[0] + 1L) * 361 + hues[1] + 1) * 361 * 361 + (hues[2] + 1) * 361 + hues[3] + 1;
            if (!force && Applied.TryGetValue(model, out long done) && done == key) return;

            if (!Originals.TryGetValue(model, out var orig) || orig.Length != infos.Length)
            {
                orig = new Material[infos.Length];
                for (int i = 0; i < infos.Length; i++) orig[i] = infos[i].defaultMaterial;
                Originals[model] = orig;
            }

            bool dump = Dumped.Add(model.gameObject.name);
            int glow = hues[(int)Part.Lights];
            for (int i = 0; i < infos.Length; i++)
            {
                var info = infos[i];
                if (orig[i] == null) continue;
                var part = PartClassifier.Classify(info.renderer, orig[i]);
                if (dump) Plugin.Log.LogInfo($"[Parts] {model.gameObject.name}: " + PartClassifier.Describe(info.renderer, orig[i], part));

                int main = part == Part.Lights ? -1 : hues[(int)part];
                var mat = HueUtil.RecolorMaterial(orig[i], main, glow, false);
                info.defaultMaterial = mat;
                if (info.renderer != null) info.renderer.sharedMaterial = mat;
                infos[i] = info; // RendererInfo is a struct
            }
            Applied[model] = key;
        }

        /// <summary>Re-applies to every matching model currently in the scene (lobby preview, live edits).</summary>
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
    }
}
