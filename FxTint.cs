using HarmonyLib;
using RoR2;
using RoR2.Projectile;
using UnityEngine;

namespace RoR2CharacterHue
{
    /// <summary>Recolors every visual part of an effect/projectile to a single hue.</summary>
    internal static class FxTint
    {
        public static void Apply(GameObject root, float hue)
        {
            if (root == null || hue < 0) return;

            foreach (var ps in root.GetComponentsInChildren<ParticleSystem>(true))
            {
                var main = ps.main;
                main.startColor = Re(main.startColor, hue);
                var col = ps.colorOverLifetime;
                if (col.enabled) col.color = Re(col.color, hue);
            }

            foreach (var r in root.GetComponentsInChildren<Renderer>(true))
            {
                var mats = r.sharedMaterials;
                bool changed = false;
                for (int i = 0; i < mats.Length; i++)
                {
                    if (mats[i] == null) continue;
                    mats[i] = HueUtil.RecolorMaterial(mats[i], Mathf.RoundToInt(hue), Mathf.RoundToInt(hue), true);
                    changed = true;
                }
                if (changed) r.sharedMaterials = mats;

                if (r is TrailRenderer tr) tr.colorGradient = Re(tr.colorGradient, hue);
                if (r is LineRenderer lr) lr.colorGradient = Re(lr.colorGradient, hue);
            }

            foreach (var l in root.GetComponentsInChildren<Light>(true))
                l.color = HueUtil.SetHue(l.color, hue);
        }

        private static Gradient Re(Gradient g, float hue)
        {
            var o = new Gradient();
            var ck = g.colorKeys;
            for (int i = 0; i < ck.Length; i++) ck[i].color = HueUtil.SetHue(ck[i].color, hue);
            o.SetKeys(ck, g.alphaKeys);
            o.mode = g.mode;
            return o;
        }

        private static ParticleSystem.MinMaxGradient Re(ParticleSystem.MinMaxGradient g, float hue)
        {
            switch (g.mode)
            {
                case ParticleSystemGradientMode.Color:
                    return new ParticleSystem.MinMaxGradient(HueUtil.SetHue(g.color, hue));
                case ParticleSystemGradientMode.TwoColors:
                    return new ParticleSystem.MinMaxGradient(HueUtil.SetHue(g.colorMin, hue), HueUtil.SetHue(g.colorMax, hue));
                case ParticleSystemGradientMode.Gradient:
                    return new ParticleSystem.MinMaxGradient(Re(g.gradient, hue));
                case ParticleSystemGradientMode.TwoGradients:
                    return new ParticleSystem.MinMaxGradient(Re(g.gradientMin, hue), Re(g.gradientMax, hue));
                default:
                    return g;
            }
        }

        /// <summary>Which skill slot an effect belongs to, guessed from its prefab name. -1 = unknown.</summary>
        public static int GuessSlot(string rawName)
        {
            string n = rawName.Replace("(Clone)", "").ToLowerInvariant();
            if (n.Contains("fmj") || n.Contains("phaseround") || n.Contains("phase")) return 1;
            if (n.Contains("roll") || n.Contains("dash") || n.Contains("slide") || n.Contains("dive")) return 2;
            if (n.Contains("barrage") || n.Contains("grenade") || n.Contains("suppress") || n.Contains("frag")) return 3;
            if (n.Contains("pistol") || n.Contains("default") || n.Contains("bullet") || n.Contains("tracer")) return 0;
            return -1;
        }
    }

    /// <summary>Harmony hooks that catch effects and projectiles as they spawn.</summary>
    [HarmonyPatch]
    internal static class FxPatches
    {
        [HarmonyPatch(typeof(EffectComponent), "Start")]
        [HarmonyPostfix]
        private static void EffectStart(EffectComponent __instance)
        {
            var body = __instance.GetComponentInParent<CharacterBody>();
            if (body == null && __instance.effectData != null && __instance.effectData.rootObject != null)
                body = __instance.effectData.rootObject.GetComponent<CharacterBody>();
            Handle(body, __instance.gameObject);
        }

        [HarmonyPatch(typeof(ProjectileController), "Start")]
        [HarmonyPostfix]
        private static void ProjectileStart(ProjectileController __instance)
        {
            var body = __instance.owner != null ? __instance.owner.GetComponent<CharacterBody>() : null;
            Handle(body, __instance.gameObject);
        }

        [HarmonyPatch(typeof(CharacterBody), "OnSkillActivated")]
        [HarmonyPostfix]
        private static void SkillActivated(CharacterBody __instance, GenericSkill skill)
        {
            if (!Plugin.IsLocalPlayerBody(__instance)) return;
            var sl = __instance.skillLocator;
            if (sl == null) return;
            int slot = skill == sl.primary ? 0 : skill == sl.secondary ? 1 : skill == sl.utility ? 2 : skill == sl.special ? 3 : -1;
            if (slot < 0) return;
            Plugin.LastSlot = slot;
            Plugin.LastSlotTime = Time.time;
        }

        private static void Handle(CharacterBody body, GameObject fx)
        {
            if (body == null || !Plugin.IsLocalPlayerBody(body)) return;
            var profile = Plugin.FindProfile(body.name);
            if (profile == null) return;

            // Best source: the skill the player just activated. Fallback: guess from the effect's name.
            bool recent = Time.time - Plugin.LastSlotTime < 1.5f && Plugin.LastSlot >= 0;
            int slot = recent ? Plugin.LastSlot : FxTint.GuessSlot(fx.name);
            if (Plugin.DebugFx.Value)
                Plugin.Log.LogInfo($"[FX] {fx.name.Replace("(Clone)", "")}  owner={body.name}  slot={(slot < 0 ? "unknown->0" : slot.ToString())}{(recent ? " (from skill)" : " (from name)")}");
            if (slot < 0) slot = 0;

            int hue = profile.FxHue(slot);
            if (hue >= 0) FxTint.Apply(fx, hue);
        }
    }
}
