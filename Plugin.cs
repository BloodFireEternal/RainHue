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
        public const string Version = "0.18.1";

        internal static ManualLogSource Log;
        internal static ConfigEntry<bool> GameStyle, PlaceInGame, ShowPalette, External;
        internal static ConfigEntry<bool> DebugFx;
        internal static ConfigEntry<bool> RecolorUnowned;
        internal static readonly List<SurvivorProfile> Profiles = new List<SurvivorProfile>();

        private void Awake()
        {
            Log = Logger;
            Instance = this;
            Config.SaveOnConfigSet = false; // saved on release / close instead of on every slider step
            DebugFx = Config.Bind("Debug", "Log FX names", false,
                "Logs every effect/projectile spawned by your survivor so skill matching can be tuned.");

            GameStyle = Config.Bind("UI", "Game style buttons", false, "Copy the game's own buttons for the armory. Off = the mod's own look (safer if buttons do not show).");
            External = Config.Bind("UI", "External mode", false, "On = never touch the game's own UI (no ARMORY tab, no hiding its panel). Only the floating PALETTE button / F8 opens the armory, to the right of the character selector. Use this if another mod edits the same screen.");
            ShowPalette = Config.Bind("UI", "Show palette button", false, "Show the floating PALETTE/ARMORY button (bottom-left). The ARMORY tab beside Loadout and the F8 key work either way.");
            PlaceInGame = Config.Bind("UI", "Place inside game panel", true, "Put the armory inside the game's character panel. Off = a plain overlay at the left edge. F9 switches live.");
            RecolorUnowned = Config.Bind("Effects", "Recolor impact/area effects", true,
                "Impact and area effects have no owner; when on, they are recolored if they appear right after one of your skills.");

            // Every vanilla survivor. Prefixes cover the body, the lobby display and the model name.
            AddSurvivor("Commando", "Commando");
            AddSurvivor("Huntress", "Huntress");
            AddSurvivor("Bandit", "Bandit2", "Bandit");
            AddSurvivor("MUL-T", "Toolbot");
            AddSurvivor("Engineer", "Engi");
            AddSurvivor("Artificer", "Mage");
            AddSurvivor("Mercenary", "Merc");
            AddSurvivor("REX", "Treebot");
            AddSurvivor("Loader", "Loader");
            AddSurvivor("Acrid", "Croco");
            AddSurvivor("Captain", "Captain");
            AddSurvivor("Railgunner", "Railgunner", "RailGunner");
            AddSurvivor("Void Fiend", "VoidSurvivor");
            AddSurvivor("Seeker", "Seeker");
            AddSurvivor("Chef", "Chef");
            AddSurvivor("False Son", "FalseSon");
            AddSurvivor("Heretic", "Heretic");

            // UI first, so a failing patch can never take the PALETTE button down with it.
            var ui = new GameObject("RoR2CharacterHueUI") { hideFlags = HideFlags.HideAndDontSave };
            DontDestroyOnLoad(ui);
            ui.AddComponent<VanityUI>();

            CharacterBody.onBodyStartGlobal += OnBodyStart;
            var harmony = new Harmony(Guid);
            foreach (var t in new[] { typeof(FxPatches), typeof(IconPatches) })
            {
                try { harmony.PatchAll(t); }
                catch (System.Exception e) { Logger.LogWarning("Patch " + t.Name + " failed (feature disabled): " + e.Message); }
            }

            Logger.LogInfo($"{Name} {Version} loaded.");
        }

        private void OnDestroy() => CharacterBody.onBodyStartGlobal -= OnBodyStart;

        private void AddSurvivor(string display, params string[] ids)
        {
            var prefixes = new List<string>();
            foreach (var id in ids) { prefixes.Add(id + "Body"); prefixes.Add(id + "Display"); prefixes.Add("mdl" + id); }
            Profiles.Add(new SurvivorProfile(Config, display, prefixes.ToArray()));
        }

        internal static SurvivorProfile FindProfile(string objectName)
        {
            foreach (var p in Profiles)
                if (p.Matches(objectName))
                {
                    // The Heretic always uses the look of the survivor you played before transforming.
                    if (p.Display == "Heretic" && LastReal != null) return LastReal;
                    return p;
                }
            return null;
        }

        /// <summary>0 = not ours, 1 = drone, 2 = turret/sentry: a minion owned by the local player.</summary>
        internal static int MinionKind(CharacterBody b)
        {
            try
            {
                if (b == null || b.master == null) return 0;
                var om = b.master.minionOwnership != null ? b.master.minionOwnership.ownerMaster : null;
                var pc = om != null ? om.playerCharacterMasterController : null;
                var nu = pc != null ? pc.networkUser : null;
                if (nu == null || !nu.isLocalPlayer) return 0;
                string n = b.name.ToLowerInvariant();
                if (n.Contains("turret") || n.Contains("sentry") || n.Contains("pylon")) return 2;
                if (n.Contains("mine")) return 3;
                if (n.Contains("drone")) return 1;
            }
            catch { }
            return 0;
        }

        /// <summary>True while a Void Fiend is in its Corrupted form (read by reflection, so a game update cannot break the build).</summary>
        internal static bool IsCorrupted(CharacterBody b)
        {
            try
            {
                if (b == null) return false;
                foreach (var mb in b.GetComponents<MonoBehaviour>())
                {
                    if (mb == null || mb.GetType().Name != "VoidSurvivorController") continue;
                    var t = mb.GetType();
                    var prop = t.GetProperty("isCorrupted");
                    if (prop != null && prop.GetValue(mb, null) is bool pb) return pb;
                    var field = t.GetField("isCorrupted");
                    if (field != null && field.GetValue(mb) is bool fb) return fb;
                }
            }
            catch { }
            return false;
        }

        internal static SurvivorProfile LastReal;

        internal static void NoteReal(SurvivorProfile p) { if (p != null && p.Display != "Heretic") LastReal = p; }

        internal static int LastSlot = -1;
        internal static float LastSlotTime = -100f;

        internal static CharacterBody LocalBody()
        {
            var lu = LocalUserManager.GetFirstLocalUser();
            return lu != null ? lu.cachedBody : null;
        }

        internal static bool IsLocalPlayerBody(CharacterBody body)
        {
            if (body == null) return false;
            var master = body.master;
            if (master != null && master.playerCharacterMasterController != null)
            {
                var nu = master.playerCharacterMasterController.networkUser;
                if (nu != null && nu.isLocalPlayer) return true;
            }
            foreach (var lu in LocalUserManager.readOnlyLocalUsersList)
                if (lu.cachedBody == body) return true;
            return false;
        }

        private static void OnBodyStart(CharacterBody body)
        {
            if (body == null || !IsLocalPlayerBody(body)) return;
            var profile = FindProfile(body.name);
            if (profile == null) return;
            NoteReal(profile);
            var mt = body.modelLocator != null ? body.modelLocator.modelTransform : null;
            if (mt == null) return;
            ModelRecolor.Apply(mt.GetComponent<CharacterModel>(), profile, true);
        }

        /// <summary>Called by the UI whenever a value changes, for a live preview.</summary>
        internal static void OnProfileChanged() { try { Instance.Config.Save(); } catch { } ModelRecolor.RefreshAll(true); }
        internal static Plugin Instance;
    }
}
