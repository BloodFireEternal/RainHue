using BepInEx;
using BepInEx.Configuration;
using BepInEx.Logging;
using HarmonyLib;
using RoR2;
using System.Collections.Generic;
using UnityEngine;

namespace RoR2CharacterHue
{
    [BepInPlugin(Guid, Name, Version)]
    public class Plugin : BaseUnityPlugin
    {
        public const string Guid = "com.kasai.ror2characterhue";
        public const string Name = "RoR2CharacterHue";
        public const string Version = "0.2.0";

        internal static ManualLogSource Log;
        internal static ConfigEntry<bool> DebugFx;
        internal static readonly List<SurvivorProfile> Profiles = new List<SurvivorProfile>();

        private void Awake()
        {
            Log = Logger;
            DebugFx = Config.Bind("Debug", "Log FX names", true,
                "Logs every effect/projectile spawned by your survivor so skill matching can be tuned.");

            // Add survivors here as they get supported (display name, object-name prefixes).
            Profiles.Add(new SurvivorProfile(Config, "Commando",
                new[] { "CommandoBody", "CommandoDisplay", "mdlCommando" }));

            CharacterBody.onBodyStartGlobal += OnBodyStart;
            new Harmony(Guid).PatchAll(typeof(FxPatches));

            var ui = new GameObject("RoR2CharacterHueUI") { hideFlags = HideFlags.HideAndDontSave };
            DontDestroyOnLoad(ui);
            ui.AddComponent<VanityUI>();

            Logger.LogInfo($"{Name} {Version} loaded.");
        }

        private void OnDestroy() => CharacterBody.onBodyStartGlobal -= OnBodyStart;

        internal static SurvivorProfile FindProfile(string objectName)
        {
            foreach (var p in Profiles) if (p.Matches(objectName)) return p;
            return null;
        }

        internal static bool IsLocalPlayerBody(CharacterBody body)
        {
            foreach (var lu in LocalUserManager.readOnlyLocalUsersList)
                if (lu.cachedBody == body) return true;
            return false;
        }

        private static void OnBodyStart(CharacterBody body)
        {
            if (body == null || !IsLocalPlayerBody(body)) return;
            var profile = FindProfile(body.name);
            if (profile == null) return;
            var mt = body.modelLocator != null ? body.modelLocator.modelTransform : null;
            if (mt == null) return;
            ModelRecolor.Apply(mt.GetComponent<CharacterModel>(), profile, true);
        }

        /// <summary>Called by the UI whenever a value changes, for a live preview.</summary>
        internal static void OnProfileChanged() => ModelRecolor.RefreshAll(true);
    }
}
