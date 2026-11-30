using BepInEx;
using BepInEx.Configuration;
using BepInEx.Logging;
using RoR2;
using System;
using System.Collections.Generic;
using System.Runtime.CompilerServices;
using UnityEngine;

namespace RoR2EnemyHue
{
    /// <summary>
    /// Gives enemies a random hue. It only swaps the materials on enemy character models; it never touches
    /// scene lighting, fog, post-processing, skyboxes or stage props, so it works alongside Stage Aesthetic
    /// (and Cooler Stages) which only change those.
    /// </summary>
    [BepInPlugin(Guid, Name, Version)]
    public class Plugin : BaseUnityPlugin
    {
        public const string Guid = "com.kasai.ror2enemyhue";
        public const string Name = "RoR2EnemyHue";
        public const string Version = "0.3.0";

        internal static ManualLogSource Log;
        private ConfigEntry<bool> enabled, bosses, voidTeam, lunarTeam, log;
        private ConfigEntry<string> mode, exclude, stageMatch;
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
            hueMin = Config.Bind("Look", "Hue min", 0, new ConfigDescription("Lowest hue (0-359).", new AcceptableValueRange<int>(0, 359)));
            hueMax = Config.Bind("Look", "Hue max", 359, new ConfigDescription("Highest hue (0-359).", new AcceptableValueRange<int>(0, 359)));
            satJitter = Config.Bind("Look", "Saturation variation", 15, new ConfigDescription("Random +/- saturation change in percent.", new AcceptableValueRange<int>(0, 60)));
            brightJitter = Config.Bind("Look", "Brightness variation", 10, new ConfigDescription("Random +/- brightness change in percent.", new AcceptableValueRange<int>(0, 60)));
            log = Config.Bind("Debug", "Log recolors", false, "Logs each enemy recolor.");

            CharacterBody.onBodyStartGlobal += OnBodyStart;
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

            var tint = IsLunar(body, bodyName) && lunarGroup.Value ? LunarTint() : Pick(bodyName, body.isBoss || body.isChampion);
            var infos = model.baseRendererInfos;
            for (int i = 0; i < infos.Length; i++)
            {
                var info = infos[i];
                if (info.renderer == null || info.defaultMaterial == null) continue;
                var mat = HueUtil.RecolorMaterial(info.defaultMaterial, tint, tint, false);
                if (mat == info.defaultMaterial) continue;
                info.defaultMaterial = mat;
                infos[i] = info;
                if (info.renderer.sharedMaterial == null || info.renderer.sharedMaterial != mat)
                    info.renderer.sharedMaterial = mat;
            }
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
