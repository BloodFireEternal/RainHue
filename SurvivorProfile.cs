using BepInEx.Configuration;

namespace RoR2CharacterHue
{
    /// <summary>
    /// Saved vanity settings for one survivor.
    /// Hues are 0-359, or -1 for "off" (vanilla).
    /// Follow values per skill: 0 = off, 1/2/3 = follow color 1/2/3, 4 = follow the Attack color.
    /// </summary>
    internal class SurvivorProfile
    {
        public readonly string Display;
        public readonly string[] NamePrefixes;
        public readonly ConfigEntry<int>[] RegionHue = new ConfigEntry<int>[3];
        public readonly ConfigEntry<int> AttackHue;
        public readonly ConfigEntry<int>[] Follow = new ConfigEntry<int>[4]; // Primary, Secondary, Utility, Special
        private static readonly int[] DefaultFollow = { 1, 2, 3, 1 };
        private static readonly string[] RegionNames = { "Primary color", "Secondary color", "Tertiary color" };
        private static readonly string[] SlotNames = { "Primary skill", "Secondary skill", "Utility skill", "Special skill" };

        public SurvivorProfile(ConfigFile cfg, string display, string[] namePrefixes)
        {
            Display = display;
            NamePrefixes = namePrefixes;
            var range = new AcceptableValueRange<int>(-1, 359);
            for (int i = 0; i < 3; i++)
                RegionHue[i] = cfg.Bind(display, RegionNames[i], -1, new ConfigDescription("Hue 0-359, -1 = vanilla", range));
            AttackHue = cfg.Bind(display, "Attack color", -1, new ConfigDescription("Hue 0-359, -1 = off", range));
            for (int i = 0; i < 4; i++)
                Follow[i] = cfg.Bind(display, SlotNames[i] + " follows", DefaultFollow[i],
                    new ConfigDescription("0 off, 1-3 color 1-3, 4 attack color", new AcceptableValueRange<int>(0, 4)));
        }

        public bool Matches(string objectName)
        {
            foreach (var p in NamePrefixes) if (objectName.StartsWith(p)) return true;
            return false;
        }

        public float[] BodyHues() => new float[] { RegionHue[0].Value, RegionHue[1].Value, RegionHue[2].Value };

        /// <summary>Hue to use for a skill's attack FX, or -1 for "leave vanilla".</summary>
        public int FxHue(int slot)
        {
            int f = Follow[slot].Value;
            if (f == 0) return -1;
            if (f == 4) return AttackHue.Value;
            return RegionHue[f - 1].Value;
        }

        public void Reset()
        {
            foreach (var e in RegionHue) e.Value = -1;
            AttackHue.Value = -1;
            for (int i = 0; i < 4; i++) Follow[i].Value = DefaultFollow[i];
        }
    }
}
