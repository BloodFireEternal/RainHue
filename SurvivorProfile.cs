using BepInEx.Configuration;
using System;
using System.Collections.Generic;
using System.Linq;

namespace RoR2CharacterHue
{
    /// <summary>
    /// Saved vanity settings for one survivor.
    /// Part hues are 0-359, or -1 for "off" (vanilla). Parts: Suit, Bubble, Lights, Guns.
    /// Follow values per skill: 0 = off, 1-4 = follow Suit/Bubble/Lights/Guns, 5 = follow the Attack color.
    /// </summary>
    internal class SurvivorProfile
    {
        public readonly string Display;
        public readonly string[] NamePrefixes;
        public readonly ConfigEntry<int>[] PartHue = new ConfigEntry<int>[4];
        public readonly ConfigEntry<int> AttackHue;
        /// <summary>Manual part assignment per mesh name: "name=part;name=part" (0 suit, 1 bubble, 3 weapons, 9 keep vanilla).</summary>
        public readonly ConfigEntry<string> Overrides;
        private readonly Dictionary<string, int> ov = new Dictionary<string, int>();
        private string ovParsedFrom = null;
        /// <summary>Which parts were found on the survivor's current model (filled in when a model is recolored).</summary>
        public readonly bool[] Present = { true, true, true, true };
        public readonly ConfigEntry<int>[] Follow = new ConfigEntry<int>[4]; // Primary, Secondary, Utility, Special

        private static readonly int[] DefaultFollow = { 4, 4, 1, 3 };
        private static readonly string[] PartNames = { "Suit color", "Bubble color", "Lights color", "Guns color" };
        private static readonly string[] SlotNames = { "Primary skill", "Secondary skill", "Utility skill", "Special skill" };

        public SurvivorProfile(ConfigFile cfg, string display, params string[] namePrefixes)
        {
            Display = display;
            NamePrefixes = namePrefixes;
            var range = new AcceptableValueRange<int>(-1, 359);
            for (int i = 0; i < 4; i++)
                PartHue[i] = cfg.Bind(display, PartNames[i], -1, new ConfigDescription("Hue 0-359, -1 = vanilla", range));
            Overrides = cfg.Bind(display, "Part overrides", "", "Manual mesh -> part assignments. Edit with the PARTS tab.");
            AttackHue = cfg.Bind(display, "Attack color", -1, new ConfigDescription("Hue 0-359, -1 = off", range));
            for (int i = 0; i < 4; i++)
                Follow[i] = cfg.Bind(display, SlotNames[i] + " follows", DefaultFollow[i],
                    new ConfigDescription("0 off, 1 suit, 2 bubble, 3 lights, 4 guns, 5 attack color",
                        new AcceptableValueRange<int>(0, 5)));
        }

        private void ParseOverrides()
        {
            if (ovParsedFrom == Overrides.Value) return;
            ovParsedFrom = Overrides.Value;
            ov.Clear();
            foreach (var pair in (Overrides.Value ?? "").Split(new[] { ';' }, StringSplitOptions.RemoveEmptyEntries))
            {
                int eq = pair.LastIndexOf('=');
                if (eq > 0 && int.TryParse(pair.Substring(eq + 1), out int v)) ov[pair.Substring(0, eq)] = v;
            }
        }

        /// <summary>-2 = automatic, 0 suit, 1 bubble, 3 weapons, 9 keep vanilla.</summary>
        public int GetOverride(string meshName)
        {
            ParseOverrides();
            return ov.TryGetValue(meshName ?? "", out int v) ? v : -2;
        }

        public void SetOverride(string meshName, int value)
        {
            ParseOverrides();
            if (value == -2) ov.Remove(meshName); else ov[meshName] = value;
            Overrides.Value = string.Join(";", ov.Select(kv => kv.Key + "=" + kv.Value).ToArray());
        }

        public bool Matches(string objectName)
        {
            foreach (var p in NamePrefixes) if (objectName.StartsWith(p, StringComparison.OrdinalIgnoreCase)) return true;
            return false;
        }

        public int[] PartHues() => new[] { PartHue[0].Value, PartHue[1].Value, PartHue[2].Value, PartHue[3].Value };

        /// <summary>Hue to use for a skill's attack FX, or -1 for "leave vanilla".</summary>
        public int FxHue(int slot)
        {
            int f = Follow[slot].Value;
            if (f == 0) return -1;
            if (f == 5) return AttackHue.Value;
            return PartHue[f - 1].Value;
        }

        public void Reset()
        {
            foreach (var e in PartHue) e.Value = -1;
            AttackHue.Value = -1;
            Overrides.Value = "";
            for (int i = 0; i < 4; i++) Follow[i].Value = DefaultFollow[i];
        }
    }
}
