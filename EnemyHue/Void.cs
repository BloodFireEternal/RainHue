using BepInEx.Configuration;
using RoR2;
using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;

namespace RoR2EnemyHue
{
    /// <summary>
    /// The Void as one thing. Everything void (enemies, effects, props, portals, void stages' fog and light) gets the same
    /// hue ROTATION, measured against the average purple of the void models, so the Void keeps its internal shading
    /// but lands on a different random color each stage (or run).
    /// </summary>
    public partial class Plugin
    {
        private ConfigEntry<bool> voidOn, voidAreas, voidFx;
        private ConfigEntry<string> voidMode;
        private ConfigEntry<int> voidMinShift;
        private float? voidAvg;
        private readonly HashSet<int> voidDone = new HashSet<int>();
        private readonly Dictionary<int, float?> matHue = new Dictionary<int, float?>();
        private string voidScene; private float voidSceneStart, nextVoidScan; private bool voidSkyDone;

        private static readonly string[] VoidStems = { "void", "nullifier", "jailer", "reaver", "barnacle", "infestor", "devastator", "megacrab", "deepvoid" };

        private void BindVoid()
        {
            voidOn = Config.Bind("Void", "Enabled", true, "The whole Void shares one random color, based on the average purple of void models.");
            voidMode = Config.Bind("Void", "Mode", "PerStage", new ConfigDescription("PerStage = a new Void color every stage. PerRun = one Void color for the whole run.", new AcceptableValueList<string>("PerStage", "PerRun")));
            voidMinShift = Config.Bind("Void", "Minimum shift", 50, new ConfigDescription("The Void is always moved at least this many degrees away from vanilla purple.", new AcceptableValueRange<int>(0, 170)));
            voidAreas = Config.Bind("Void", "Recolor void areas", true, "Void stages' fog, lights, props and portals anywhere.");
            voidFx = Config.Bind("Void", "Recolor void effects", true, "Void explosions and effects with 'void' in their name.");
        }

        private static string[] Words(string n) => SurvivorWords.Split(n.Replace("(Clone)", "")).Where(x => x.Length > 0).Select(x => x.ToLowerInvariant()).ToArray();
        private static readonly System.Text.RegularExpressions.Regex SurvivorWords = new System.Text.RegularExpressions.Regex(@"(?<=[a-z0-9])(?=[A-Z])|[^A-Za-z0-9]+");

        internal static bool HasVoidWord(string name)
        {
            foreach (var w in Words(name)) foreach (var s in VoidStems) if (w == s || (s.Length > 4 && w.StartsWith(s))) return true;
            return false;
        }

        internal bool IsVoid(CharacterBody body, string bodyName)
        {
            if (body.teamComponent != null && body.teamComponent.teamIndex == TeamIndex.Void) return true;
            return HasVoidWord(bodyName);
        }

        /// <summary>Hue rotation that takes vanilla void purple to this stage's (or run's) random color.</summary>
        internal Tint VoidTint()
        {
            string seed = Run.instance != null ? Run.instance.seed.ToString() : "0";
            string key = voidMode.Value == "PerRun" ? "run" : (Run.instance != null ? Run.instance.stageClearCount.ToString() : "0") + "|" + UnityEngine.SceneManagement.SceneManager.GetActiveScene().name;
            var r = new System.Random(Fnv(seed + "|void|" + key));
            int min = Mathf.Clamp(voidMinShift.Value, 0, 170);
            int delta = r.Next(min, 360 - min + 1);
            return new Tint(delta, 0, 0, true);
        }

        /// <summary>Measure the average purple of this void body's materials (first measurement wins).</summary>
        private void MeasureVoid(CharacterBody body)
        {
            if (voidAvg.HasValue) return;
            var mt = body.modelLocator != null ? body.modelLocator.modelTransform : null;
            var model = mt != null ? mt.GetComponent<CharacterModel>() : null;
            if (model == null || model.baseRendererInfos == null) return;
            double sx = 0, sy = 0; int n = 0;
            foreach (var info in model.baseRendererInfos)
            {
                var h = HueUtil.AverageHue(info.defaultMaterial);
                if (!h.HasValue) continue;
                sx += Mathf.Cos(h.Value * Mathf.Deg2Rad); sy += Mathf.Sin(h.Value * Mathf.Deg2Rad); n++;
            }
            if (n == 0) return;
            voidAvg = Mathf.Repeat(Mathf.Atan2((float)sy, (float)sx) * Mathf.Rad2Deg, 360f);
            if (log.Value) Log.LogInfo("[Void] measured average void hue " + Mathf.RoundToInt(voidAvg.Value));
        }

        private float? MatHue(Material m)
        {
            if (m == null) return null;
            int id = m.GetInstanceID();
            if (!matHue.TryGetValue(id, out var h)) { h = HueUtil.AverageHue(m); matHue[id] = h; }
            return h;
        }

        private static bool Purple(float? h) => h.HasValue && h.Value > 235f && h.Value < 335f;

        /// <summary>Void props, portals and (on void stages) every purple thing in the scene: fog, lights, particles, meshes.</summary>
        private void VoidTick()
        {
            if (!voidOn.Value || !voidAreas.Value) return;
            string scene = UnityEngine.SceneManagement.SceneManager.GetActiveScene().name ?? "";
            if (scene != voidScene) { voidScene = scene; voidDone.Clear(); voidSceneStart = Time.time; nextVoidScan = Time.time + 2f; voidSkyDone = false; }
            if (Time.time < nextVoidScan) return;
            float age = Time.time - voidSceneStart;
            if (age > 240f) return;
            nextVoidScan = Time.time + (age < 30f ? 3f : 10f);

            var t = VoidTint();
            bool voidStage = scene.ToLowerInvariant().Contains("void");

            // anything named void at the top of the scene (portals, cells, seeds)
            foreach (var go in UnityEngine.SceneManagement.SceneManager.GetActiveScene().GetRootGameObjects())
            {
                if (go == null || voidDone.Contains(go.GetInstanceID())) continue;
                if (!HasVoidWord(go.name) || go.GetComponent<CharacterBody>() != null) continue;
                voidDone.Add(go.GetInstanceID());
                FxTint.Apply(go, t);
            }

            if (!voidStage) return;

            if (!voidSkyDone)
            {
                voidSkyDone = true;
                RenderSettings.fogColor = HueUtil.SetTint(RenderSettings.fogColor, t);
                RenderSettings.ambientLight = HueUtil.SetTint(RenderSettings.ambientLight, t);
                RenderSettings.ambientSkyColor = HueUtil.SetTint(RenderSettings.ambientSkyColor, t);
                RenderSettings.ambientEquatorColor = HueUtil.SetTint(RenderSettings.ambientEquatorColor, t);
                RenderSettings.ambientGroundColor = HueUtil.SetTint(RenderSettings.ambientGroundColor, t);
                var sky = RenderSettings.skybox;
                if (sky != null)
                {
                    var c = new Material(sky);
                    foreach (var p in new[] { "_Tint", "_SkyTint", "_Color", "_GroundColor" }) if (c.HasProperty(p)) c.SetColor(p, HueUtil.SetTint(c.GetColor(p), t));
                    RenderSettings.skybox = c;
                }
                RotateRampFog(t);
            }

            foreach (var l in UnityEngine.Object.FindObjectsOfType<Light>())
            {
                if (l == null || voidDone.Contains(l.GetInstanceID()) || l.GetComponentInParent<CharacterBody>() != null) continue;
                voidDone.Add(l.GetInstanceID());
                l.color = HueUtil.SetTint(l.color, t);
            }
            foreach (var ps in UnityEngine.Object.FindObjectsOfType<ParticleSystem>())
            {
                if (ps == null || voidDone.Contains(ps.GetInstanceID()) || ps.GetComponentInParent<CharacterBody>() != null) continue;
                voidDone.Add(ps.GetInstanceID());
                var pr = ps.GetComponent<ParticleSystemRenderer>();
                Color.RGBToHSV(ps.main.startColor.colorMax, out float h, out float s, out float v);
                bool purpleStart = s > 0.15f && h * 360f > 235f && h * 360f < 335f;
                if (purpleStart || (pr != null && Purple(MatHue(pr.sharedMaterial)))) FxTint.Apply(ps.gameObject, t);
            }
            foreach (var r in UnityEngine.Object.FindObjectsOfType<Renderer>())
            {
                if (r == null || r is ParticleSystemRenderer || voidDone.Contains(r.GetInstanceID()) || r.GetComponentInParent<CharacterBody>() != null) continue;
                voidDone.Add(r.GetInstanceID());
                var mats = r.sharedMaterials; bool ch = false;
                for (int i = 0; i < mats.Length; i++)
                    if (mats[i] != null && Purple(MatHue(mats[i]))) { mats[i] = HueUtil.RecolorMaterial(mats[i], t, t, false); ch = true; }
                if (ch) r.sharedMaterials = mats;
            }
            if (log.Value) Log.LogInfo("[Void] scanned " + scene + " (rotate " + t.Hue + " deg)");
        }

        /// <summary>RoR2's ramp fog (the stage's real fog color) lives in post-processing; rotate it by reflection.</summary>
        private static void RotateRampFog(Tint t)
        {
            foreach (var mb in UnityEngine.Object.FindObjectsOfType<MonoBehaviour>())
            {
                if (mb == null || mb.GetType().Name != "PostProcessVolume") continue;
                var ty = mb.GetType();
                object profile = ty.GetProperty("sharedProfile")?.GetValue(mb, null) ?? ty.GetProperty("profile")?.GetValue(mb, null);
                var settings = profile?.GetType().GetField("settings")?.GetValue(profile) as System.Collections.IEnumerable;
                if (settings == null) continue;
                foreach (var st in settings)
                {
                    if (st == null || st.GetType().Name != "RampFog") continue;
                    foreach (var f in new[] { "fogColorStart", "fogColorMid", "fogColorEnd" })
                    {
                        var param = st.GetType().GetField(f)?.GetValue(st);
                        var vf = param?.GetType().GetField("value");
                        if (vf != null && vf.GetValue(param) is Color col) vf.SetValue(param, HueUtil.SetTint(col, t));
                    }
                }
            }
        }
    }
}
