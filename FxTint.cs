using HarmonyLib;
using RoR2;
using RoR2.Projectile;
using UnityEngine;

namespace RoR2CharacterHue
{
    /// <summary>Recolors every visual part of an effect/projectile with a tint.</summary>
    internal static class FxTint
    {
        public static void Apply(GameObject root, Tint t)
        {
            if (root == null || !t.On) return;

            foreach (var ps in root.GetComponentsInChildren<ParticleSystem>(true))
            {
                var main = ps.main;
                main.startColor = Re(main.startColor, t);
                var col = ps.colorOverLifetime;
                if (col.enabled) col.color = Re(col.color, t);
            }

            foreach (var r in root.GetComponentsInChildren<Renderer>(true))
            {
                var mats = r.sharedMaterials;
                bool changed = false;
                for (int i = 0; i < mats.Length; i++)
                {
                    if (mats[i] == null) continue;
                    mats[i] = HueUtil.RecolorMaterial(mats[i], t, t, true);
                    changed = true;
                }
                if (changed) r.sharedMaterials = mats;

                if (r is TrailRenderer tr) tr.colorGradient = Re(tr.colorGradient, t);
                if (r is LineRenderer lr) lr.colorGradient = Re(lr.colorGradient, t);
            }

            foreach (var l in root.GetComponentsInChildren<Light>(true))
                l.color = HueUtil.SetTint(l.color, t);
        }

        /// <summary>Solid models (canisters, bolts) take the body tint; particles, trails, lights and glows take the effect tint.</summary>
        public static void ApplyParts(GameObject root, Tint body, Tint fx)
        {
            if (root == null) return;
            if (fx.On) Apply(root, fx);
            if (!body.On) return;
            foreach (var r in root.GetComponentsInChildren<Renderer>(true))
            {
                if (r is ParticleSystemRenderer || r is TrailRenderer || r is LineRenderer) continue;
                var mats = r.sharedMaterials;
                bool changed = false;
                for (int i = 0; i < mats.Length; i++)
                {
                    var m = mats[i];
                    if (m == null || (m.shader != null && m.shader.name.Contains("/FX/"))) continue;
                    mats[i] = HueUtil.RecolorMaterial(m, body, fx.On ? fx : Tint.Off, false);
                    changed = true;
                }
                if (changed) r.sharedMaterials = mats;
            }
        }

        internal static Gradient Re(Gradient g, Tint t)
        {
            var o = new Gradient();
            var ck = g.colorKeys;
            for (int i = 0; i < ck.Length; i++) ck[i].color = HueUtil.SetTint(ck[i].color, t);
            o.SetKeys(ck, g.alphaKeys);
            o.mode = g.mode;
            return o;
        }

        internal static ParticleSystem.MinMaxGradient Re(ParticleSystem.MinMaxGradient g, Tint t)
        {
            switch (g.mode)
            {
                case ParticleSystemGradientMode.Color:
                    return new ParticleSystem.MinMaxGradient(HueUtil.SetTint(g.color, t));
                case ParticleSystemGradientMode.TwoColors:
                    return new ParticleSystem.MinMaxGradient(HueUtil.SetTint(g.colorMin, t), HueUtil.SetTint(g.colorMax, t));
                case ParticleSystemGradientMode.Gradient:
                    return new ParticleSystem.MinMaxGradient(Re(g.gradient, t));
                case ParticleSystemGradientMode.TwoGradients:
                    return new ParticleSystem.MinMaxGradient(Re(g.gradientMin, t), Re(g.gradientMax, t));
                default:
                    return g;
            }
        }

        /// <summary>Which skill slot an effect belongs to, guessed from its name. -1 = unknown.</summary>
        public static int GuessSlot(string rawName)
        {
            string n = rawName.ToLowerInvariant();
            if (n.Contains("tazer") || n.Contains("taser")) return 1;
            if (n.Contains("airstrike") || n.Contains("orbital") || n.Contains("hackingbeam")) return 3;
            if (n.Contains("probe") || n.Contains("supplydrop") || n.Contains("beacon")) return 2;
            if (n.Contains("captainshotgun") || n.Contains("vulcan") || n.Contains("captainprimary")) return 0;
            if (n.Contains("fmj") || n.Contains("phase")) return 1;
            if (n.Contains("roll") || n.Contains("dash") || n.Contains("slide") || n.Contains("dive")) return 2;
            if (n.Contains("barrage") || n.Contains("grenade") || n.Contains("suppress") || n.Contains("frag") || n.Contains("rain")) return 3;
            if (n.Contains("pistol") || n.Contains("default") || n.Contains("bullet") || n.Contains("tracer")) return 0;
            return -1;
        }

        /// <summary>Attack layer: 0 muzzle, 1 projectile, 2 impact, 3 area.</summary>
        public static int GuessLayer(string rawName, bool isProjectile, bool attachedToBody)
        {
            if (isProjectile) { string pn = rawName.ToLowerInvariant(); return (pn.Contains("mine") || pn.Contains("fist") || pn.Contains("hook")) ? 7 : 1; }
            string n = rawName.ToLowerInvariant();
            if (n.Contains("turret") || n.Contains("mine") || n.Contains("drone") || n.Contains("totem") || n.Contains("wall") || n.Contains("shield") || n.Contains("barrier") || n.Contains("bubble") || n.Contains("beacon") || n.Contains("pylon") || n.Contains("deploy")) return 5;
            if (n.Contains("aura") || n.Contains("buff") || n.Contains("sprint") || n.Contains("haste") || n.Contains("dash") || n.Contains("slide") || n.Contains("blink")) return 6;
            if (n.Contains("beam") || n.Contains("laser") || n.Contains("lightning") || n.Contains("chain") || n.Contains("tracer") || n.Contains("trail")) return 4;
            if (n.Contains("muzzle") || n.Contains("flash") || n.Contains("charge")) return 0;
            if (n.Contains("impact") || n.Contains("hit") || n.Contains("explo") || n.Contains("blast") || n.Contains("burst") || n.Contains("spark") || n.Contains("splat")) return 2;
            if (n.Contains("zone") || n.Contains("ward") || n.Contains("field") || n.Contains("ring") || n.Contains("pulse") || n.Contains("aura") || n.Contains("slam") || n.Contains("shockwave") || n.Contains("nova") || n.Contains("rain") || n.Contains("area")) return 3;
            if (n.Contains("tracer") || n.Contains("trail") || n.Contains("beam") || n.Contains("laser") || n.Contains("bullet") || n.Contains("arrow") || n.Contains("ghost")) return 1;
            return attachedToBody ? 0 : 2;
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
            Handle(body, __instance.gameObject, null, false);
        }

        private static System.Reflection.PropertyInfo ghostProp; private static System.Reflection.FieldInfo ghostField; private static bool ghostLooked;
        /// <summary>The spawned ghost (the visible flying model) of a projectile; a property or a field depending on the game version.</summary>
        internal static GameObject GetGhost(ProjectileController pc)
        {
            if (!ghostLooked)
            {
                ghostLooked = true;
                const System.Reflection.BindingFlags fl = System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.NonPublic;
                ghostProp = typeof(ProjectileController).GetProperty("ghost", fl);
                if (ghostProp == null) ghostField = typeof(ProjectileController).GetField("ghost", fl);
                Plugin.Log.LogInfo("[Diag] projectile ghost: " + (ghostProp != null ? "property" : ghostField != null ? "field" : "not found (using the ghost hook only)"));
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

        private static System.Reflection.FieldInfo authField, predField; private static bool ghostCtlLooked;
        [HarmonyPatch(typeof(ProjectileGhostController), "Start")]
        [HarmonyPostfix]
        private static void GhostStart(ProjectileGhostController __instance)
        {
            try
            {
                if (!ghostCtlLooked)
                {
                    ghostCtlLooked = true;
                    const System.Reflection.BindingFlags fl = System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.NonPublic;
                    authField = typeof(ProjectileGhostController).GetField("authorityTransform", fl);
                    predField = typeof(ProjectileGhostController).GetField("predictionTransform", fl);
                }
                var tr = (authField != null ? authField.GetValue(__instance) as Transform : null) ?? (predField != null ? predField.GetValue(__instance) as Transform : null);
                var pc = tr != null ? tr.GetComponent<ProjectileController>() : null;
                if (pc == null || pc.owner == null) return;
                var body = pc.owner.GetComponent<CharacterBody>();
                Handle(body, __instance.gameObject, null, true);
            }
            catch { }
        }

        [HarmonyPatch(typeof(ProjectileController), "Start")]
        [HarmonyPostfix]
        private static void ProjectileStart(ProjectileController __instance)
        {
            var body = __instance.owner != null ? __instance.owner.GetComponent<CharacterBody>() : null;
            GameObject ghost = GetGhost(__instance);
            Handle(body, __instance.gameObject, ghost, true);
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

        private static void Handle(CharacterBody body, GameObject fx, GameObject extra, bool projectile)
        {
            string raw = fx.name.Replace("(Clone)", "");
            bool recent = Time.time - Plugin.LastSlotTime < 1.5f && Plugin.LastSlot >= 0;
            bool owned = body != null;

            if (!owned)
            {
                // Impact/area effects have no owner. Count them as ours only right after our own skill fired.
                var lb = Plugin.LocalBody();
                var lp = lb != null ? Plugin.FindProfile(lb.name) : null;
                string low = raw.ToLowerInvariant();
                // delayed or ownerless effects (orbital strike, tazer blast) are matched by their own name
                bool byName = lp != null && FxTint.GuessSlot(raw) >= 0 && (lp.Display == "Captain" && (low.Contains("tazer") || low.Contains("airstrike") || low.Contains("orbital") || low.Contains("captain")));
                if (!byName && (projectile || !Plugin.RecolorUnowned.Value || Time.time - Plugin.LastSlotTime > 1.6f || Plugin.LastSlot < 0)) return;
                body = lb;
            }
            if (body != null && !Plugin.IsLocalPlayerBody(body))
            {
                int kind = Plugin.MinionKind(body);
                if (kind > 0)
                {
                    var me = Plugin.LocalBody();
                    var mp = me != null ? Plugin.FindProfile(me.name) : null;
                    var te = mp != null ? mp.Channel(kind == 1 ? "drones" : "turrets") : null;
                    if (te != null && !te.On && mp != null && kind != 1) { var rt = mp.ResolveFx(kind == 3 ? 1 : 3, 8); if (rt.On) { FxTint.Apply(fx, rt); if (extra != null) FxTint.Apply(extra, rt); } return; }
                    if (te != null && te.On) { FxTint.Apply(fx, te.Value); if (extra != null) FxTint.Apply(extra, te.Value); }
                }
                return;
            }
            if (body == null || !Plugin.IsLocalPlayerBody(body)) return;
            var profile = Plugin.FindProfile(body.name);
            if (profile == null) return;
            if (profile.Display == "Void Fiend")
            {
                bool cor = Plugin.IsCorrupted(body);
                if (profile.AltForm != cor) profile.AltForm = cor; // follow the form at once, not at the UI's pace
                if (raw.ToLowerInvariant().Contains("corrupt"))
                {
                    var ce = profile.CorruptEntry();
                    if (Plugin.DebugFx.Value) Plugin.Log.LogInfo($"[FX] {raw}  owner={body.name}  -> corrupted form  {(ce.On ? "hue " + ce.Hue.Value : "vanilla")}");
                    if (ce.On) { FxTint.Apply(fx, ce.Value); if (extra != null) FxTint.Apply(extra, ce.Value); }
                    return;
                }
            }
            Tint purpleHand = Tint.Off;
            if (profile.Display == "Void Fiend") { var he = profile.Channel("hand"); if (he.On) purpleHand = he.Value.With(1); }
            var chan = profile.MatchChannel(raw, out var chDef);
            if (chan != null)
            {
                if (Plugin.DebugFx.Value) Plugin.Log.LogInfo($"[FX] {raw}  owner={body.name}  -> channel {chDef.Id}  hue {chan.Hue.Value}");
                FxTint.Apply(fx, chan.Value);
                if (extra != null) FxTint.Apply(extra, chan.Value);
                return;
            }

            Tint tint = Tint.Off;
            string src;
            string item = ItemFx.Match(raw, body);
            if (item != null)
            {
                var e = profile.Item(item);
                if (e.On) tint = e.Value;
                src = "item " + item;
            }
            else
            {
                int nameSlot = FxTint.GuessSlot(raw);
                string lraw = raw.ToLowerInvariant();
                bool strong = lraw.Contains("tazer") || lraw.Contains("taser") || lraw.Contains("airstrike") || lraw.Contains("orbital") || lraw.Contains("probe") || lraw.Contains("supplydrop") || lraw.Contains("vulcan");
                int slot = strong && nameSlot >= 0 ? nameSlot : (recent ? Plugin.LastSlot : nameSlot);
                if (slot < 0) slot = 0;
                int layer = FxTint.GuessLayer(raw, projectile, owned);
                tint = profile.ResolveFx(slot, layer);
                src = $"skill {slot} layer {layer}{(recent ? "" : " (name)")}{(owned ? "" : " (unowned)")}";
            }

            if (Plugin.DebugFx.Value)
                Plugin.Log.LogInfo($"[FX] {raw}  owner={body.name}  -> {src}  {(tint.On ? "hue " + tint.Hue : "vanilla")}");

            if (purpleHand.On)
            {
                // Void Fiend: purple parts follow the void in its hand; other colors keep their skill color.
                FxTint.Apply(fx, purpleHand);
                if (extra != null) FxTint.Apply(extra, purpleHand);
                if (tint.On) { FxTint.Apply(fx, tint.With(2)); if (extra != null) FxTint.Apply(extra, tint.With(2)); }
            }
            else if (profile.Display == "MUL-T" && projectile)
            {
                // canisters and bolts keep the body color; their effects use the attack color
                var bodyT = profile.Layer(Plugin.LastSlot >= 0 ? Plugin.LastSlot : 0, 7).On ? profile.Layer(Plugin.LastSlot >= 0 ? Plugin.LastSlot : 0, 7).Value : profile.Part(3).Value;
                FxTint.ApplyParts(fx, bodyT, tint);
                if (extra != null) FxTint.ApplyParts(extra, bodyT, tint);
            }
            else if (tint.On)
            {
                FxTint.Apply(fx, tint);
                if (extra != null) FxTint.Apply(extra, tint);
            }
        }
    }
}

namespace RoR2CharacterHue
{
    /// <summary>Recolors the HUD skill icons to match the attack color of their skill.</summary>
    [HarmonyLib.HarmonyPatch]
    internal static class IconPatches
    {
        private static readonly System.Collections.Generic.Dictionary<UnityEngine.UI.Image, UnityEngine.Sprite> Orig =
            new System.Collections.Generic.Dictionary<UnityEngine.UI.Image, UnityEngine.Sprite>();
        private static readonly System.Collections.Generic.HashSet<UnityEngine.Sprite> Made = new System.Collections.Generic.HashSet<UnityEngine.Sprite>();
        private static readonly System.Collections.Generic.Dictionary<(int, long), UnityEngine.Sprite> Cache =
            new System.Collections.Generic.Dictionary<(int, long), UnityEngine.Sprite>();


        /// <summary>Also driven every frame from LateUpdate (in case the Update patch cannot attach).</summary>
        internal static void Apply(RoR2.UI.SkillIcon __instance)
        {
            try
            {
                var img = __instance.iconImage;
                if (img == null) return;
                var cur = img.sprite;
                if (cur != null && Made.Contains(cur)) Orig.TryGetValue(img, out cur); else Orig[img] = cur;
                if (cur == null) return;

                var body = Plugin.LocalBody();
                var profile = body != null ? Plugin.FindProfile(body.name) : null;
                var loc = body != null ? body.skillLocator : null;
                int slot = -1;
                if (loc != null && __instance.targetSkill != null)
                {
                    if (loc.primary == __instance.targetSkill) slot = 0;
                    else if (loc.secondary == __instance.targetSkill) slot = 1;
                    else if (loc.utility == __instance.targetSkill) slot = 2;
                    else if (loc.special == __instance.targetSkill) slot = 3;
                }
                var tint = profile != null && slot >= 0 ? profile.ResolveFx(slot, 1) : Tint.Off;
                if (!tint.On) { if (img.sprite != cur) img.sprite = cur; return; }

                var key = (cur.GetInstanceID(), tint.Key);
                if (!Cache.TryGetValue(key, out var made) || made == null)
                {
                    var tex = HueUtil.RecolorTexture(cur.texture, tint, false);
                    if (tex == null || tex == cur.texture) return;
                    made = UnityEngine.Sprite.Create(tex, cur.textureRect, new UnityEngine.Vector2(0.5f, 0.5f), cur.pixelsPerUnit);
                    Cache[key] = made; Made.Add(made);
                }
                if (img.sprite != made) img.sprite = made;
            }
            catch { }
        }
    }
}
