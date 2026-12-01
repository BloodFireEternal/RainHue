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
                var handE = profile.Display == "Void Fiend" ? profile.Channel("hand") : null;
                bool purpleLink = handE != null && handE.On && !profile.AltForm; // the black hole color also drives the body's purple
                if (purpleLink)
                {
                    // Void Fiend: every purple value follows the color of the void in its hand.
                    mat = HueUtil.RecolorMaterialSplit(orig[i], main.On ? main.With(2) : Tint.Off, part == Part.Suit ? tints[(int)Part.Bubble] : Tint.Off, glow, handE.Value.With(1));
                }
                else if (part == Part.Suit && !fxMat)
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

        // ---- allied minions (drones, turrets): one flat tint over the whole model
        private static readonly Dictionary<CharacterModel, Material[]> MinionOrig = new Dictionary<CharacterModel, Material[]>();
        private static readonly Dictionary<CharacterModel, long> MinionKey = new Dictionary<CharacterModel, long>();

        public static void ApplyFlat(CharacterModel model, Tint t, Tint glow)
        {
            if (model == null) return;
            var infos = model.baseRendererInfos;
            if (infos == null || infos.Length == 0) return;
            long fk = t.Key * 31 + glow.Key + 1;
            if (MinionKey.TryGetValue(model, out long k) && k == fk) return;
            if (!MinionOrig.TryGetValue(model, out var orig))
            {
                orig = new Material[infos.Length];
                for (int i = 0; i < infos.Length; i++) orig[i] = infos[i].defaultMaterial;
                MinionOrig[model] = orig;
            }
            for (int i = 0; i < infos.Length && i < orig.Length; i++)
            {
                var info = infos[i];
                if (orig[i] == null) continue;
                bool fx = orig[i].shader != null && orig[i].shader.name.Contains("/FX/");
                var mat = (t.On || glow.On) ? HueUtil.RecolorMaterial(orig[i], t, glow, fx) : orig[i];
                info.defaultMaterial = mat;
                if (info.renderer != null) info.renderer.sharedMaterial = mat;
                infos[i] = info;
            }
            MinionKey[model] = fk;
        }

        private static readonly HashSet<int> PodsDone = new HashSet<int>();

        /// <summary>Recolors the player's allies (drones, turrets) and, for Captain, supply pods/beacons.</summary>
        public static void RefreshAllies()
        {
            var me = Plugin.LocalBody();
            var profile = me != null ? Plugin.FindProfile(me.name) : null;
            if (profile == null) return;
            foreach (var b in CharacterBody.readOnlyInstancesList)
            {
                int kind = Plugin.MinionKind(b);
                if (kind == 0) continue;
                var mt = b.modelLocator != null ? b.modelLocator.modelTransform : null;
                var model = mt != null ? mt.GetComponent<CharacterModel>() : null;
                var e = profile.Channel(kind == 1 ? "drones" : "turrets");
                Tint armor = e.On ? e.Value : Tint.Off, glow = armor;
                if (!e.On && kind != 1)
                {
                    // placed things follow the attack that made them: armor and glow each have their own part
                    int slot = (kind == 3) ? 1 : (profile.Display == "Loader" ? 3 : 3);
                    armor = profile.ResolveFx(slot, 7);
                    glow = profile.ResolveFx(slot, 8);
                    if (profile.Layer(slot, 8).On == false && armor.On) glow = armor;
                }
                ApplyFlat(model, armor, glow);
            }
            if (profile.Display == "Captain")
            {
                var e = profile.Channel("pods");
                if (!e.On) return;
                foreach (var go in UnityEngine.SceneManagement.SceneManager.GetActiveScene().GetRootGameObjects())
                {
                    if (go == null || PodsDone.Contains(go.GetInstanceID())) continue;
                    string n = go.name.ToLowerInvariant();
                    if (!(n.Contains("supplydrop") || n.Contains("captainbeacon") || (n.Contains("captain") && n.Contains("beacon")))) continue;
                    PodsDone.Add(go.GetInstanceID());
                    FxTint.Apply(go, e.Value);
                }
            }
        }

        public static void ForgetPods() { PodsDone.Clear(); }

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
            bool doneFx = false;
            foreach (var model in Object.FindObjectsOfType<CharacterModel>())
            {
                var profile = Plugin.FindProfile(model.gameObject.name);
                if (profile == null) continue;
                var body = model.body;
                if (body != null && !Plugin.IsLocalPlayerBody(body)) continue;
                Apply(model, profile, force);
                if (force || Time.unscaledTime >= nextFx) { try { ApplyModelFx(model, profile); } catch { } doneFx = true; }
            }
            if (doneFx) { nextFx = Time.unscaledTime + 3f; }
        }
        private static float nextFx;

        private static readonly Dictionary<int, long> HandFx = new Dictionary<int, long>();

        /// <summary>
        /// Effects that live ON the model (Artificer's held fire/ice in her hands, glows, auras) are particle systems,
        /// not part of the model's renderers. Color them by the channel their name belongs to (fire / ice / lightning ...).
        /// </summary>
        private static void ApplyModelFx(CharacterModel model, SurvivorProfile profile)
        {
            var chans = profile.Channels();
            foreach (var ps in model.GetComponentsInChildren<ParticleSystem>(true))
            {
                if (ps == null) continue;
                // name of the effect plus its parents up to the model (e.g. MuzzleLeft/FireHand/Flames)
                var names = new List<string>();
                for (var t = ps.transform; t != null && t != model.transform; t = t.parent)
                {
                    string tn = t.name;
                    if (tn == "Hand" || tn == "ROOT" || tn == "base" || tn.EndsWith("Armature") || tn.StartsWith("Forearm") || tn.StartsWith("Upperarm") || tn.StartsWith("Shoulder") || tn == "Chest" || tn == "Stomach") break; // bones are not effect names
                    names.Add(tn);
                }
                var tokens = new List<string>();
                foreach (var n in names) foreach (var w in SurvivorProfile.WordSplit.Split(n)) if (w.Length > 0) tokens.Add(w.ToLowerInvariant());
                var arr = tokens.ToArray();
                if (profile.Display == "Void Fiend" && tokens.Exists(x => x.StartsWith("corrupt") && x != "corruption"))
                {
                    var ce = profile.CorruptEntry(); int cid = ps.GetInstanceID();
                    if (ce.On && !(HandFx.TryGetValue(cid, out long ck) && ck == ce.Value.Key)) { HandFx[cid] = ce.Value.Key; FxTint.Apply(ps.gameObject, ce.Value); }
                    continue;
                }
                foreach (var c in chans)
                {
                    if (c.Id == "drones" || c.Id == "turrets" || !c.Matches(arr)) continue;
                    var e = profile.Channel(c.Id);
                    if (!e.On) break;
                    int id = ps.GetInstanceID();
                    if (HandFx.TryGetValue(id, out long k) && k == e.Value.Key) break;
                    HandFx[id] = e.Value.Key;
                    FxTint.Apply(ps.gameObject, e.Value);
                    if (Plugin.DebugFx.Value) Plugin.Log.LogInfo("[ModelFx] " + string.Join("/", names.ToArray()) + " -> " + c.Id + " hue " + e.Hue.Value);
                    break;
                }
            }

            // meshes that are not part of the body proper (the Void Fiend's held black hole is one): match by object, mesh and material name
            var baseSet = new HashSet<Renderer>();
            if (model.baseRendererInfos != null) foreach (var bi in model.baseRendererInfos) if (bi.renderer != null) baseSet.Add(bi.renderer);
            foreach (var r in model.GetComponentsInChildren<Renderer>(true))
            {
                if (r == null || r is ParticleSystemRenderer || baseSet.Contains(r)) continue;
                var names = new List<string>();
                for (var t = r.transform; t != null && t != model.transform; t = t.parent) names.Add(t.name);
                var mf = r.GetComponent<MeshFilter>();
                if (mf != null && mf.sharedMesh != null) names.Add(mf.sharedMesh.name);
                if (r.sharedMaterial != null) names.Add(r.sharedMaterial.name);
                var tokens = new List<string>();
                foreach (var n in names) foreach (var w in SurvivorProfile.WordSplit.Split(n)) if (w.Length > 0) tokens.Add(w.ToLowerInvariant());
                var arr = tokens.ToArray();
                if (profile.Display == "Void Fiend" && tokens.Exists(x => x.StartsWith("corrupt") && x != "corruption"))
                {
                    var ce = profile.CorruptEntry(); int cid = r.GetInstanceID();
                    if (ce.On && !(HandFx.TryGetValue(cid, out long ck) && ck == ce.Value.Key)) { HandFx[cid] = ce.Value.Key; FxTint.Apply(r.gameObject, ce.Value); }
                    continue;
                }
                foreach (var c in chans)
                {
                    if (c.Id == "drones" || c.Id == "turrets" || !c.Matches(arr)) continue;
                    var e = profile.Channel(c.Id);
                    if (!e.On) break;
                    int id = r.GetInstanceID();
                    if (HandFx.TryGetValue(id, out long k) && k == e.Value.Key) break;
                    HandFx[id] = e.Value.Key;
                    FxTint.Apply(r.gameObject, e.Value);
                    if (Plugin.DebugFx.Value) Plugin.Log.LogInfo("[ModelFx] renderer " + string.Join("/", names.ToArray()) + " -> " + c.Id + " hue " + e.Hue.Value);
                    break;
                }
            }

            try { ApplyOverlays(model, profile); } catch (System.Exception oe) { if (Plugin.DebugFx.Value) Plugin.Log.LogWarning("[Overlay] " + oe.Message); }
            try { ApplyModelGlows(model, profile, baseSet); } catch (System.Exception ge) { if (Plugin.DebugFx.Value) Plugin.Log.LogWarning("[Glow] " + ge.Message); }

            if (Plugin.DebugFx.Value && ModelFxDumped.Add(model.gameObject.name))
            {
                foreach (var ps in model.GetComponentsInChildren<ParticleSystem>(true))
                    Plugin.Log.LogInfo("[ModelFx] found particle system on " + model.gameObject.name + ": " + ps.transform.name);
                foreach (var r in model.GetComponentsInChildren<Renderer>(true))
                    if (!(r is ParticleSystemRenderer) && !baseSet.Contains(r))
                        Plugin.Log.LogInfo("[ModelFx] found extra renderer on " + model.gameObject.name + ": " + r.transform.name + " material=" + (r.sharedMaterial != null ? r.sharedMaterial.name : "-"));
            }
        }



        // ---- shield / barrier / buff overlays: temporary overlays and extra overlay materials on the body
        private static readonly Dictionary<int, long> OverlayKey = new Dictionary<int, long>();
        private static readonly Dictionary<string, Material> OverlayMats = new Dictionary<string, Material>();

        private static bool OverlayTint(string matName, CharacterBody body, SurvivorProfile profile, out Tint tint)
        {
            tint = Tint.Off;
            if (string.IsNullOrEmpty(matName)) return false;
            string item = ItemFx.Match(matName, body);
            if (item == null) return false;
            var e = profile.Item(item);
            if (!e.On) return false;
            tint = e.Value;
            return true;
        }

        private static void ApplyOverlays(CharacterModel model, SurvivorProfile profile)
        {
            var body = model.body;
            var roots = new List<Transform> { model.transform };
            if (body != null && body.gameObject.transform != model.transform && !body.gameObject.transform.IsChildOf(model.transform)) roots.Add(body.gameObject.transform);
            foreach (var root in roots)
            {
                foreach (var ov in root.GetComponentsInChildren<TemporaryOverlay>(true))
                {
                    if (ov == null) continue;
                    var mi = ov.materialInstance;
                    string nm = ov.originalMaterial != null ? ov.originalMaterial.name : (mi != null ? mi.name : null);
                    if (mi == null || !OverlayTint(nm, body, profile, out var t)) continue;
                    int id = mi.GetInstanceID();
                    if (OverlayKey.TryGetValue(id, out long k) && k == t.Key) continue;
                    OverlayKey[id] = t.Key;
                    { var rc = HueUtil.RecolorMaterial(mi, t, t, true); if (rc != null && rc != mi) mi.CopyPropertiesFromMaterial(rc); }
                    if (Plugin.DebugFx.Value) Plugin.Log.LogInfo("[Overlay] temp " + nm);
                }
                foreach (var r in root.GetComponentsInChildren<Renderer>(true))
                {
                    if (r == null || r is ParticleSystemRenderer) continue;
                    var mats = r.sharedMaterials;
                    bool changed = false;
                    for (int i = 0; i < mats.Length; i++)
                    {
                        var sm = mats[i];
                        if (sm == null || !OverlayTint(sm.name, body, profile, out var t)) continue;
                        string ck = sm.name + "|" + t.Key;
                        if (!OverlayMats.TryGetValue(ck, out var nm2) || nm2 == null)
                        {
                            nm2 = HueUtil.RecolorMaterial(sm, t, t, true);
                            OverlayMats[ck] = nm2;
                        }
                        if (nm2 != null && nm2 != sm) { mats[i] = nm2; changed = true; }
                    }
                    if (changed) r.sharedMaterials = mats;
                }
            }
        }

        // ---- natural glows: lights, glowing particles and trails on the model follow the Lights color
        private static readonly Dictionary<int, Color> LightOrig = new Dictionary<int, Color>();
        private static readonly Dictionary<int, long> GlowKey = new Dictionary<int, long>();
        private static readonly Dictionary<int, (ParticleSystem.MinMaxGradient start, ParticleSystem.MinMaxGradient life, bool lifeOn)> PsOrig = new Dictionary<int, (ParticleSystem.MinMaxGradient, ParticleSystem.MinMaxGradient, bool)>();
        private static readonly Dictionary<int, Gradient> TrailOrig = new Dictionary<int, Gradient>();
        private static readonly string[] GlowWords = { "glow", "glowy", "light", "lights", "aura", "eye", "eyes", "flame", "flames", "fire", "sword", "blade", "trail", "ember", "embers", "energy", "core", "spark", "sparks", "halo", "shine" };

        private static void ApplyModelGlows(CharacterModel model, SurvivorProfile profile, HashSet<Renderer> baseSet)
        {
            Tint t = profile.PartTints()[(int)Part.Lights];
            long key = t.On ? t.Key : -1;
            var roots = new List<Transform> { model.transform };
            if (model.body != null && !model.body.gameObject.transform.IsChildOf(model.transform) && model.body.gameObject.transform != model.transform) roots.Add(model.body.gameObject.transform);

            foreach (var root in roots)
            {
                foreach (var l in root.GetComponentsInChildren<Light>(true))
                {
                    if (l == null) continue;
                    int id = l.GetInstanceID();
                    if (!LightOrig.ContainsKey(id)) LightOrig[id] = l.color;
                    if (GlowKey.TryGetValue(id, out long k) && k == key) continue;
                    GlowKey[id] = key;
                    l.color = t.On ? HueUtil.SetTint(LightOrig[id], t) : LightOrig[id];
                }
                foreach (var ps in root.GetComponentsInChildren<ParticleSystem>(true))
                {
                    if (ps == null) continue;
                    int id = ps.GetInstanceID();
                    if (HandFx.ContainsKey(id)) continue; // already claimed by an extra color channel
                    bool glowName = false;
                    for (var tr = ps.transform; tr != null && tr != root && !glowName; tr = tr.parent)
                        foreach (var w in SurvivorProfile.WordSplit.Split(tr.name)) { if (w.Length > 0 && System.Array.IndexOf(GlowWords, w.ToLowerInvariant()) >= 0) { glowName = true; break; } }
                    if (!glowName) continue;
                    if (GlowKey.TryGetValue(id, out long k) && k == key) continue;
                    GlowKey[id] = key;
                    var main = ps.main; var col = ps.colorOverLifetime;
                    if (!PsOrig.ContainsKey(id)) PsOrig[id] = (main.startColor, col.color, col.enabled);
                    var o = PsOrig[id];
                    if (t.On) FxTint.Apply(ps.gameObject, t); // same engine as every other effect: materials, ramps, gradients
                    else { main.startColor = o.start; if (o.lifeOn) col.color = o.life; }
                    if (Plugin.DebugFx.Value) Plugin.Log.LogInfo("[Glow] particle " + ps.transform.name + " on " + model.gameObject.name);
                }
                foreach (var tr in root.GetComponentsInChildren<TrailRenderer>(true))
                {
                    if (tr == null) continue;
                    int id = tr.GetInstanceID();
                    if (!TrailOrig.ContainsKey(id)) TrailOrig[id] = tr.colorGradient;
                    if (GlowKey.TryGetValue(id, out long k) && k == key) continue;
                    GlowKey[id] = key;
                    tr.colorGradient = t.On ? FxTint.Re(TrailOrig[id], t) : TrailOrig[id];
                }
            }
        }

        private static readonly HashSet<string> ModelFxDumped = new HashSet<string>();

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
