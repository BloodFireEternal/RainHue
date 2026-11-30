using RoR2;
using System.Collections.Generic;
using UnityEngine;

namespace RoR2CharacterHue
{
    /// <summary>Applies body palettes to CharacterModels (in-run and lobby display models).</summary>
    internal static class ModelRecolor
    {
        private static readonly Dictionary<CharacterModel, Material[]> Originals = new Dictionary<CharacterModel, Material[]>();
        private static readonly Dictionary<CharacterModel, long> Applied = new Dictionary<CharacterModel, long>();

        public static void Apply(CharacterModel model, SurvivorProfile profile, bool force = false)
        {
            if (model == null || profile == null) return;
            var infos = model.baseRendererInfos;
            if (infos == null || infos.Length == 0) return;

            float[] hues = profile.BodyHues();
            long key = HueUtil.Key(hues);
            if (!force && Applied.TryGetValue(model, out long done) && done == key) return;

            if (!Originals.TryGetValue(model, out var orig) || orig.Length != infos.Length)
            {
                orig = new Material[infos.Length];
                for (int i = 0; i < infos.Length; i++) orig[i] = infos[i].defaultMaterial;
                Originals[model] = orig;
            }

            bool any = HueUtil.AnyEnabled(hues);
            for (int i = 0; i < infos.Length; i++)
            {
                var info = infos[i];
                if (orig[i] == null) continue;
                var mat = any ? HueUtil.RecolorMaterial(orig[i], hues, false) : orig[i];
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
                // In a run, only the local player's own body is recolored (no multiplayer sync yet).
                var body = model.body;
                if (body != null && !Plugin.IsLocalPlayerBody(body)) continue;
                Apply(model, profile, force);
            }
        }
    }
}
