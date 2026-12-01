using HarmonyLib;
using RoR2;
using RoR2.Projectile;
using UnityEngine;

namespace RoR2EnemyHue
{
    /// <summary>Enemy attack effects take the same hue as the enemy (and its whole family) that made them.</summary>
    [HarmonyPatch]
    internal static class EnemyFxPatches
    {
        [HarmonyPatch(typeof(EffectComponent), "Start")]
        [HarmonyPostfix]
        private static void EffectStart(EffectComponent __instance)
        {
            try
            {
                var p = Plugin.Instance;
                if (p == null || !p.FxEnabled) return;
                var body = __instance.GetComponentInParent<CharacterBody>();
                if (body == null && __instance.effectData != null && __instance.effectData.rootObject != null)
                    body = __instance.effectData.rootObject.GetComponent<CharacterBody>();
                string raw = __instance.gameObject.name.Replace("(Clone)", "");
                Tint t = body != null ? p.FxTintFor(body) : p.TintForEffectName(raw);
                if (t.On) { FxTint.Apply(__instance.gameObject, t); p.LogFx(raw, body, t); }
            }
            catch { }
        }

        private static System.Reflection.FieldInfo ghostField; private static bool ghostLooked;
        private static System.Reflection.FieldInfo GhostField()
        {
            if (ghostLooked) return ghostField;
            ghostLooked = true;
            foreach (var f in typeof(ProjectileController).GetFields(System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.NonPublic))
                if (typeof(Component).IsAssignableFrom(f.FieldType) && f.Name.ToLowerInvariant().Contains("ghost") && !f.Name.ToLowerInvariant().Contains("prefab")) { ghostField = f; break; }
            return ghostField;
        }

        [HarmonyPatch(typeof(ProjectileController), "Start")]
        [HarmonyPostfix]
        private static void ProjectileStart(ProjectileController __instance)
        {
            try
            {
                var p = Plugin.Instance;
                if (p == null || !p.FxEnabled || __instance.owner == null) return;
                var body = __instance.owner.GetComponent<CharacterBody>();
                if (body == null) return;
                Tint t = p.FxTintFor(body);
                if (!t.On) return;
                FxTint.Apply(__instance.gameObject, t);
                var f = GhostField();
                if (f != null && f.GetValue(__instance) is Component c && c != null) FxTint.Apply(c.gameObject, t);
                p.LogFx(__instance.gameObject.name.Replace("(Clone)", ""), body, t);
            }
            catch { }
        }
    }
}
