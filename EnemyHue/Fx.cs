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

        private static System.Reflection.PropertyInfo ghostProp; private static System.Reflection.FieldInfo ghostField; private static bool ghostLooked;
        private static GameObject GetGhost(ProjectileController pc)
        {
            if (!ghostLooked)
            {
                ghostLooked = true;
                const System.Reflection.BindingFlags fl = System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.NonPublic;
                ghostProp = typeof(ProjectileController).GetProperty("ghost", fl);
                if (ghostProp == null) ghostField = typeof(ProjectileController).GetField("ghost", fl);
            }
            try
            {
                object v = ghostProp != null ? ghostProp.GetValue(pc, null) : ghostField != null ? ghostField.GetValue(pc) : null;
                if (v is Component c && c != null) return c.gameObject;
                if (v is GameObject g && g != null) return g;
            }
            catch { }
            return null;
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
                var gh = GetGhost(__instance);
                if (gh != null) FxTint.Apply(gh, t);
                p.LogFx(__instance.gameObject.name.Replace("(Clone)", ""), body, t);
            }
            catch { }
        }
    }
}
