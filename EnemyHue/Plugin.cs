using BepInEx;
using BepInEx.Configuration;
using BepInEx.Logging;
using HarmonyLib;
using RoR2;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.CompilerServices;
using System.Text.RegularExpressions;
using UnityEngine;

namespace RoR2EnemyHue
{
    /// <summary>
    /// Gives enemies a random hue. It only swaps the materials on enemy character models; it never touches
    /// scene lighting, fog, post-processing, skyboxes or stage props, so it works alongside Stage Aesthetic
    /// (and Cooler Stages) which only change those.
    /// </summary>
    [BepInPlugin(Guid, Name, Version)]
    public partial class Plugin : BaseUnityPlugin
    {
        public const string Guid = "com.kasai.ror2enemyhue";
        public const string Name = "RoR2EnemyHue";
        public const string Version = "0.5.0";

        internal static ManualLogSource Log;
        internal static Plugin Instance;
        internal bool FxEnabled => enabled.Value && recolorFx.Value;
        private ConfigEntry<bool> recolorFx;
        private readonly Dictionary<string, Tint> familyTint = new Dictionary<string, Tint>();
        private readonly Dictionary<int, Tint> bodyTint = new Dictionary<int, Tint>();
        private string tintScene;
        private ConfigEntry<bool> enabled, bosses, voidTeam, lunarTeam, log;
        private ConfigEntry<string> mode, exclude, stageMatch;
        private ConfigEntry<int> flameOffset;
        private ConfigEntry<bool> bossExact, lunarGroup, moonFlames;
        private ConfigEntry<int> lunarHue;
        private readonly HashSet<int> flameDone = new HashSet<int>();
        private string flameScene; private float flameStart;
        private ConfigEntry<int> spread;
        private string loggedScene;
        private ConfigEntry<int> hueMin, hueMax, satJitter, brightJitter;

        private readonly System.Random rng = new System.Random();
        private readonly ConditionalWeakTable<CharacterModel, object> done = new ConditionalWeakTable<CharacterModel, object>();
        private readonly List<(CharacterBody body, int tries)> pending = new List<(CharacterBody, int)>();

        private void Awake()
        {
            Log = Logger;
            Instance = this;
            enabled = Config.Bind("General", "Enabled", true, "Recolor enemies.");
            mode = Config.Bind("General", "Mode", "PerType",
                new ConfigDescription("PerSpawn = every enemy random. PerType = each enemy kind gets one random hue per stage (same for everyone in a multiplayer run). PerStage = every enemy on a stage shares one hue.",
                    new AcceptableValueList<string>("PerSpawn", "PerType", "PerStage")));
            bosses = Config.Bind("General", "Include bosses", true, "Recolor bosses and champions too.");
            voidTeam = Config.Bind("General", "Include void team", true, "Recolor Void enemies.");
            lunarTeam = Config.Bind("General", "Include lunar team", true, "Recolor Lunar enemies.");
            exclude = Config.Bind("General", "Exclude bodies", "", "Comma separated body names to leave alone, e.g. BrotherBody,ScavBody");
            stageMatch = Config.Bind("Stage", "Stage match", "Analogous",
                new ConfigDescription("Off = fully random. Match = enemies use the stage's color. Analogous = near the stage color (see Spread). Complement = opposite the stage color. The stage color is read from the live lighting/fog, so it follows Stage Aesthetic's variant.",
                    new AcceptableValueList<string>("Off", "Match", "Analogous", "Complement")));
            spread = Config.Bind("Stage", "Spread", 35, new ConfigDescription("Degrees of random hue variation around the stage color.", new AcceptableValueRange<int>(0, 180)));
            bossExact = Config.Bind("Stage", "Bosses use exact stage color", true, "Bosses and champions skip the spread and use the stage color (or its complement) exactly.");
            lunarGroup = Config.Bind("Lunar", "Lunar group shares one hue", true,
                "Lunar enemies, Perfected elites and Mithrix (all forms) share ONE hue for the whole run, ignoring stage match.");
            lunarHue = Config.Bind("Lunar", "Lunar hue", -1, new ConfigDescription("-1 = random per run, otherwise 0-359.", new AcceptableValueRange<int>(-1, 359)));
            moonFlames = Config.Bind("Lunar", "Recolor moon flames", true, "Moon stages' blue flames and fire props take the lunar group hue.");
            flameOffset = Config.Bind("Look", "Wisp flame hue offset", 150, new ConfigDescription("Wisp masks use the family hue; their flames (and fireballs) are this many degrees away, the same for every wisp.", new AcceptableValueRange<int>(0, 359)));
            hueMin = Config.Bind("Look", "Hue min", 0, new ConfigDescription("Lowest hue (0-359).", new AcceptableValueRange<int>(0, 359)));
            hueMax = Config.Bind("Look", "Hue max", 359, new ConfigDescription("Highest hue (0-359).", new AcceptableValueRange<int>(0, 359)));
            satJitter = Config.Bind("Look", "Saturation variation", 15, new ConfigDescription("Random +/- saturation change in percent.", new AcceptableValueRange<int>(0, 60)));
            brightJitter = Config.Bind("Look", "Brightness variation", 10, new ConfigDescription("Random +/- brightness change in percent.", new AcceptableValueRange<int>(0, 60)));
            recolorFx = Config.Bind("General", "Recolor enemy attack effects", true, "Enemy projectiles, muzzle flashes, acid, impacts etc. use the same hue as the enemy family that made them.");
            BindVoid();
            log = Config.Bind("Debug", "Log recolors", false, "Logs each enemy recolor.");

            CharacterBody.onBodyStartGlobal += OnBodyStart;
            new Harmony(Guid).PatchAll(typeof(EnemyFxPatches));
        }

        private void OnDestroy() => CharacterBody.onBodyStartGlobal -= OnBodyStart;

        private void OnBodyStart(CharacterBody body)
        {
            if (!enabled.Value || body == null) return;
            pending.Add((body, 0));
        }

        private void Update()
        {
            try { Tick(); } catch { }
            try { VoidTick(); } catch { }
            for (int i = pending.Count - 1; i >= 0; i--)
            {
                var (body, tries) = pending[i];
                bool finished = true;
                try { finished = TryApply(body, tries); } catch (Exception e) { Log.LogWarning(e.Message); }
                if (finished || tries >= 20) pending.RemoveAt(i);
                else pending[i] = (body, tries + 1);
            }
        }

        private bool IsEnemy(CharacterBody body)
        {
            var tc = body.teamComponent;
            if (tc == null) return false;
            if (body.isPlayerControlled) return false;
            switch (tc.teamIndex)
            {
                case TeamIndex.Monster: return true;
                case TeamIndex.Void: return voidTeam.Value;
                case TeamIndex.Lunar: return lunarTeam.Value;
                default: return false;
            }
        }

        // ---- families: enemies that look alike share one hue (and their effects follow)
        private static readonly string[] Families = {
            "beetle", "lemurian", "wisp", "golem", "imp", "jellyfish", "vulture", "hermit", "bison", "clay",
            "parent", "scav", "nullifier", "jailer", "reaver", "barnacle", "grovetender", "vagrant", "titan",
            "gravekeeper", "mushroom", "worm", "gup", "geep", "gip", "aurelionite", "devotee", "assassin" };
        private static readonly Regex Split = new Regex(@"(?<=[a-z0-9])(?=[A-Z])|[^A-Za-z0-9]+", RegexOptions.Compiled);

        private static string[] Tokens(string n) => Split.Split(n.Replace("(Clone)", "")).Where(x => x.Length > 0).Select(x => x.ToLowerInvariant()).ToArray();

        private static string FamilyOf(string name)
        {
            var tk = Tokens(name);
            foreach (var f in Families) if (tk.Contains(f)) return f;
            return null;
        }

        /// <summary>The tint an enemy body (or its attack effects) should use; Off when it should stay vanilla.</summary>
        internal Tint TintFor(CharacterBody body)
        {
            if (!enabled.Value || body == null || !IsEnemy(body)) return Tint.Off;
            string scene = UnityEngine.SceneManagement.SceneManager.GetActiveScene().name;
            if (scene != tintScene) { tintScene = scene; familyTint.Clear(); bodyTint.Clear(); }
            int id = body.GetInstanceID();
            if (bodyTint.TryGetValue(id, out var cached)) return cached;
            if (!bosses.Value && (body.isBoss || body.isChampion)) return Tint.Off;

            string bodyName = body.name.Replace("(Clone)", "").Trim();
            foreach (var ex in (exclude.Value ?? "").Split(new[] { ',' }, StringSplitOptions.RemoveEmptyEntries))
                if (bodyName.Equals(ex.Trim(), StringComparison.OrdinalIgnoreCase)) return Tint.Off;

            Tint t;
            string fam = FamilyOf(bodyName);
            if (voidOn.Value && IsVoid(body, bodyName)) { MeasureVoid(body); t = VoidTint(); }
            else if (lunarGroup.Value && IsLunar(body, bodyName)) t = LunarTint();
            else if (fam != null)
            {
                if (!familyTint.TryGetValue(fam, out t)) { t = Pick(fam, false); familyTint[fam] = t; }
            }
            else t = Pick(bodyName, body.isBoss || body.isChampion);
            if (bodyTint.Count > 4000) bodyTint.Clear();
            bodyTint[id] = t;
            return t;
        }

        private Tint FlameOf(Tint t) => new Tint((int)Mathf.Repeat(t.Hue + flameOffset.Value, 360f), t.Sat, t.Bright);

        /// <summary>Tint for an enemy's attack effects. Wisps: masks use the family hue, flames/fireballs the offset hue.</summary>
        internal Tint FxTintFor(CharacterBody body)
        {
            var t = TintFor(body);
            if (t.On && body != null && FamilyOf(body.name) == "wisp" && !(lunarGroup.Value && IsLunar(body, body.name))) return FlameOf(t);
            return t;
        }

        private static bool IsFlameRenderer(Renderer r, Material m)
        {
            if (r is ParticleSystemRenderer || r is TrailRenderer || r is LineRenderer) return true;
            var tk = Tokens(r.name);
            if (tk.Contains("fire") || tk.Contains("flame") || tk.Contains("ember") || tk.Contains("flames")) return true;
            return m != null && m.shader != null && m.shader.name.Contains("/FX/");
        }

        /// <summary>Tint for an effect that has no owner, from enemy-family words in its name (e.g. BeetleSpitImpact).</summary>
        internal Tint TintForEffectName(string effectName)
        {
            if (!enabled.Value) return Tint.Off;
            var tk = Tokens(effectName);
            if (voidOn.Value && voidFx.Value && HasVoidWord(effectName)) return VoidTint();
            if (lunarGroup.Value && tk.Contains("brother")) return LunarTint();
            foreach (var f in Families)
                if (tk.Contains(f) && familyTint.TryGetValue(f, out var t)) return f == "wisp" ? FlameOf(t) : t;
            return Tint.Off;
        }

        internal void LogFx(string name, CharacterBody body, Tint t)
        {
            if (log.Value) Log.LogInfo("[EnemyFx] " + name + " owner=" + (body != null ? body.name : "none") + " -> hue " + t.Hue);
        }

        /// <summary>Returns true when finished (applied or not applicable), false to retry next frame.</summary>
        private bool TryApply(CharacterBody body, int tries)
        {
            if (body == null) return true;
            if (tries < 3) return false; // let elite buffs and the model settle first
            if (!IsEnemy(body)) return true;
            if (!bosses.Value && (body.isBoss || body.isChampion)) return true;
            string bodyName = body.name.Replace("(Clone)", "").Trim();
            foreach (var ex in (exclude.Value ?? "").Split(new[] { ',' }, StringSplitOptions.RemoveEmptyEntries))
                if (bodyName.Equals(ex.Trim(), StringComparison.OrdinalIgnoreCase)) return true;

            var mt = body.modelLocator != null ? body.modelLocator.modelTransform : null;
            var model = mt != null ? mt.GetComponent<CharacterModel>() : null;
            if (model == null || model.baseRendererInfos == null || model.baseRendererInfos.Length == 0) return false;
            if (done.TryGetValue(model, out _)) return true;
            done.Add(model, null);

            var tint = TintFor(body);
            if (!tint.On) return true;
            var infos = model.baseRendererInfos;
            for (int i = 0; i < infos.Length; i++)
            {
                var info = infos[i];
                if (info.renderer == null || info.defaultMaterial == null) continue;
                bool wisp = FamilyOf(bodyName) == "wisp" && !(lunarGroup.Value && IsLunar(body, bodyName));
                var rt = wisp && IsFlameRenderer(info.renderer, info.defaultMaterial) ? FlameOf(tint) : tint;
                var mat = HueUtil.RecolorMaterial(info.defaultMaterial, rt, rt, false);
                if (mat == info.defaultMaterial) continue;
                info.defaultMaterial = mat;
                infos[i] = info;
                if (info.renderer.sharedMaterial == null || info.renderer.sharedMaterial != mat)
                    info.renderer.sharedMaterial = mat;
            }
            if (FamilyOf(bodyName) == "wisp" && !(lunarGroup.Value && IsLunar(body, bodyName)))
                foreach (var ps in model.GetComponentsInChildren<ParticleSystem>(true)) FxTint.Apply(ps.gameObject, FlameOf(tint));
            if (log.Value) Log.LogInfo("[Enemy] " + bodyName + " -> hue " + tint.Hue + " sat " + tint.Sat + " bright " + tint.Bright);
            return true;
        }

        private bool IsLunar(CharacterBody body, string bodyName)
        {
            if (body.teamComponent != null && body.teamComponent.teamIndex == TeamIndex.Lunar) return true;
            if (bodyName.StartsWith("Lunar", StringComparison.OrdinalIgnoreCase) || bodyName.StartsWith("Brother", StringComparison.OrdinalIgnoreCase)) return true;
            var idx = BuffCatalog.FindBuffIndex("AffixLunar");
            return idx != BuffIndex.None && body.HasBuff(idx);
        }

        private Tint LunarTint()
        {
            int h = lunarHue.Value;
            if (h < 0)
            {
                string seed = Run.instance != null ? Run.instance.seed.ToString() : "0";
                var r = new System.Random(Fnv(seed + "|lunar-group"));
                int lo = Math.Min(hueMin.Value, hueMax.Value), hi = Math.Max(hueMin.Value, hueMax.Value);
                h = r.Next(lo, hi + 1);
            }
            return new Tint(h, 0, 0);
        }

        private void Tick()
        {
            if (!moonFlames.Value || !lunarGroup.Value) return;
            string scene = UnityEngine.SceneManagement.SceneManager.GetActiveScene().name ?? "";
            if (scene != flameScene) { flameScene = scene; flameDone.Clear(); flameStart = Time.time; nextFlame = Time.time + 2f; }
            if (!scene.ToLowerInvariant().Contains("moon")) return;
            if (Time.time < nextFlame || Time.time - flameStart > 90f) return;
            nextFlame = Time.time + 4f; // props and flames keep spawning for a while, rescan a few times
            var tint = LunarTint();
            int n = 0;
            foreach (var ps in UnityEngine.Object.FindObjectsOfType<ParticleSystem>())
            {
                if (ps == null || flameDone.Contains(ps.GetInstanceID())) continue;
                if (ps.GetComponentInParent<CharacterBody>() != null) continue;
                if (!LooksLikeFlame(ps)) continue;
                flameDone.Add(ps.GetInstanceID());
                FxTint.Apply(ps.gameObject, tint);
                n++;
            }
            if (n > 0 && log.Value) Log.LogInfo("[Moon] recolored " + n + " flame systems to hue " + tint.Hue);
        }
        private float nextFlame;

        /// <summary>Blue-ish particle effect in the world (not on a character).</summary>
        private static bool LooksLikeFlame(ParticleSystem ps)
        {
            string n = ps.name.ToLowerInvariant();
            bool named = n.Contains("flame") || n.Contains("fire") || n.Contains("brazier") || n.Contains("torch") || n.Contains("lunar") || n.Contains("blue");
            Color c = ps.main.startColor.colorMax;
            Color.RGBToHSV(c, out float h, out float s, out float v);
            bool blue = s > 0.2f && v > 0.15f && h > 0.45f && h < 0.78f;
            if (!blue)
            {
                var r = ps.GetComponent<ParticleSystemRenderer>();
                var m = r != null ? r.sharedMaterial : null;
                if (m != null)
                    foreach (var p in new[] { "_TintColor", "_Color" })
                        if (m.HasProperty(p)) { Color.RGBToHSV(m.GetColor(p), out h, out s, out v); blue = s > 0.2f && v > 0.15f && h > 0.45f && h < 0.78f; break; }
            }
            return blue || (named && s > 0.15f);
        }

        private Tint Pick(string bodyName, bool boss)
        {
            string m = mode.Value;
            System.Random r;
            if (m == "PerSpawn") r = rng;
            else
            {
                string stage = UnityEngine.SceneManagement.SceneManager.GetActiveScene().name;
                string seed = Run.instance != null ? Run.instance.seed.ToString() : "0";
                r = new System.Random(Fnv(seed + "|" + stage + "|" + (m == "PerType" ? bodyName : "*")));
            }
            int lo = Math.Min(hueMin.Value, hueMax.Value), hi = Math.Max(hueMin.Value, hueMax.Value);
            int hue = r.Next(lo, hi + 1);
            float? sh = StageHue();
            if (sh.HasValue && stageMatch.Value != "Off")
            {
                float baseHue = sh.Value + (stageMatch.Value == "Complement" ? 180f : 0f);
                int sp = stageMatch.Value == "Match" ? 0 : spread.Value;
                if (boss && bossExact.Value) sp = 0;
                float off = sp == 0 ? 0f : (float)(r.NextDouble() * 2 - 1) * sp;
                hue = Mathf.RoundToInt(Mathf.Repeat(baseHue + off, 360f));
            }
            int sat = satJitter.Value == 0 ? 0 : r.Next(-satJitter.Value, satJitter.Value + 1);
            int br = brightJitter.Value == 0 ? 0 : r.Next(-brightJitter.Value, brightJitter.Value + 1);
            return new Tint(hue, sat, br);
        }

        /// <summary>
        /// The stage's dominant color, read from the live scene lighting. Stage Aesthetic recolors these, so this follows
        /// whichever variant was rolled. Returns null when the stage has no clear color.
        /// </summary>
        private float? StageHue()
        {
            var cands = new List<Color>();
            try
            {
                AddRampFog(cands);
                if (RenderSettings.fog) cands.Add(RenderSettings.fogColor);
                var sun = RenderSettings.sun;
                if (sun != null) cands.Add(sun.color);
                foreach (var l in UnityEngine.Object.FindObjectsOfType<Light>())
                    if (l != null && l.type == LightType.Directional && l.enabled) cands.Add(l.color);
                cands.Add(RenderSettings.ambientSkyColor);
                cands.Add(RenderSettings.ambientEquatorColor);
                cands.Add(RenderSettings.ambientLight);
                var sky = RenderSettings.skybox;
                if (sky != null)
                    foreach (var p in new[] { "_Tint", "_SkyTint", "_Color" })
                        if (sky.HasProperty(p)) { cands.Add(sky.GetColor(p)); break; }
            }
            catch { }
            float best = 0.12f; float? hue = null;
            foreach (var c in cands)
            {
                Color.RGBToHSV(c, out float h, out float sat, out float v);
                float score = sat * Mathf.Clamp01(v * 2f);
                if (score > best) { best = score; hue = h * 360f; }
            }
            string scene = UnityEngine.SceneManagement.SceneManager.GetActiveScene().name;
            if (loggedScene != scene) { loggedScene = scene; if (log.Value) Log.LogInfo("[Stage] " + scene + " color hue " + (hue.HasValue ? Mathf.RoundToInt(hue.Value).ToString() : "none")); }
            return hue;
        }

        /// <summary>Reads RoR2's ramp fog colors from the scene's post-processing volumes (what Stage Aesthetic edits), by reflection.</summary>
        private static void AddRampFog(List<Color> cands)
        {
            foreach (var mb in UnityEngine.Object.FindObjectsOfType<MonoBehaviour>())
            {
                if (mb == null || mb.GetType().Name != "PostProcessVolume") continue;
                var t = mb.GetType();
                object profile = t.GetProperty("sharedProfile")?.GetValue(mb, null) ?? t.GetProperty("profile")?.GetValue(mb, null);
                var settings = profile?.GetType().GetField("settings")?.GetValue(profile) as System.Collections.IEnumerable;
                if (settings == null) continue;
                foreach (var st in settings)
                {
                    if (st == null || st.GetType().Name != "RampFog") continue;
                    foreach (var f in new[] { "fogColorStart", "fogColorMid", "fogColorEnd" })
                    {
                        var param = st.GetType().GetField(f)?.GetValue(st);
                        var val = param?.GetType().GetField("value")?.GetValue(param);
                        if (val is Color col) cands.Insert(0, col);
                    }
                }
            }
        }

        private static int Fnv(string s)
        {
            unchecked
            {
                uint h = 2166136261;
                foreach (char c in s) { h ^= c; h *= 16777619; }
                return (int)h;
            }
        }
    }
}
