using BepInEx.Configuration;

namespace RoR2CharacterHue
{
    /// <summary>A color edit: hue replaces the hue (0-359, -1 = off); sat/bright are -100..100 adjustments.</summary>
    internal struct Tint
    {
        public int Hue, Sat, Bright;
        /// <summary>0 = every color, 1 = only purple colors (Void Fiend's void), 2 = everything except purple.</summary>
        public int Mode;
        public Tint(int hue, int sat, int bright, int mode = 0) { Hue = hue; Sat = sat; Bright = bright; Mode = mode; }
        public Tint With(int mode) { var t = this; t.Mode = mode; return t; }
        public bool On => Hue >= 0;
        public static readonly Tint Off = new Tint(-1, 0, 0);
        public long Key => On ? (Hue + 1L) * 1000000L + (Sat + 100) * 1000L + (Bright + 100) + Mode * 100000000000L : 0L;
    }

    /// <summary>One saved, editable color (hue + saturation + brightness). Config entries are created on first use.</summary>
    internal class TintEntry
    {
        private readonly ConfigFile cfg;
        private readonly string section, label;
        private ConfigEntry<int> hue, sat, bright;
        public readonly int DefaultHue;

        public TintEntry(ConfigFile cfg, string section, string label, int defaultHue)
        {
            this.cfg = cfg; this.section = section; this.label = label; DefaultHue = defaultHue;
        }

        private void Ensure()
        {
            if (hue != null) return;
            hue = cfg.Bind(section, label + " hue", -1, new ConfigDescription("Hue 0-359, -1 = off (vanilla)", new AcceptableValueRange<int>(-1, 359)));
            sat = cfg.Bind(section, label + " saturation", 0, new ConfigDescription("-100..100", new AcceptableValueRange<int>(-100, 100)));
            bright = cfg.Bind(section, label + " brightness", 0, new ConfigDescription("-100..100", new AcceptableValueRange<int>(-100, 100)));
        }

        public ConfigEntry<int> Hue { get { Ensure(); return hue; } }
        public ConfigEntry<int> Sat { get { Ensure(); return sat; } }
        public ConfigEntry<int> Bright { get { Ensure(); return bright; } }
        public bool On => Hue.Value >= 0;
        public Tint Value => new Tint(Hue.Value, Sat.Value, Bright.Value);

        public void Reset() { Hue.Value = -1; Sat.Value = 0; Bright.Value = 0; }
    }
}
