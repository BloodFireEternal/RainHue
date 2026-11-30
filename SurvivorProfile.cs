using BepInEx.Configuration;
using System;
using System.Collections.Generic;
using System.Linq;

namespace RoR2CharacterHue
{
    /// <summary>
    /// Saved vanity settings for one survivor: part colors, attack colors (per skill and per attack layer),
    /// item-effect colors, and manual mesh assignments. Everything is a TintEntry (hue + sat + brightness).
    /// </summary>
    internal class SurvivorProfile
    {
        public static readonly string[] PartLabels = { "Suit", "Bubble", "Lights", "Weapons" };
        public static readonly string[] SlotLabels = { "Primary skill", "Secondary skill", "Utility skill", "Special skill" };
        public static readonly string[] SlotShort = { "PRIMARY", "SECONDARY", "UTILITY", "SPECIAL" };
        public static readonly string[] LayerLabels = { "Muzzle", "Projectile", "Impact", "Area" };
        private static readonly int[] PartDefaultHue = { 48, 200, 120, 0 };
        private static readonly int[] DefaultFollow = { 4, 4, 1, 3 };

        public readonly string Display;
        public readonly string[] NamePrefixes;
        private readonly ConfigFile cfg;
        private readonly Dictionary<string, TintEntry> entries = new Dictionary<string, TintEntry>();

        /// <summary>Per skill: 0 off, 1-4 follow Suit/Bubble/Lights/Weapons, 5 follow "All attacks".</summary>
        public readonly ConfigEntry<int>[] Follow = new ConfigEntry<int>[4];
        public readonly ConfigEntry<string> Overrides;
        /// <summary>Which parts were found on the survivor's current model (filled in when a model is recolored).</summary>
        public readonly bool[] Present = { true, true, true, true };

        private readonly Dictionary<string, int> ov = new Dictionary<string, int>();
        private string ovParsedFrom = null;

        public SurvivorProfile(ConfigFile cfg, string display, params string[] namePrefixes)
        {
            this.cfg = cfg; Display = display; NamePrefixes = namePrefixes;
            for (int i = 0; i < 4; i++)
                Follow[i] = cfg.Bind(display, SlotLabels[i] + " follows", DefaultFollow[i],
                    new ConfigDescription("0 off, 1 suit, 2 bubble, 3 lights, 4 weapons, 5 all attacks", new AcceptableValueRange<int>(0, 5)));
            Overrides = cfg.Bind(display, "Part overrides", "", "Manual mesh -> part assignments. Edit with the MESHES view.");
        }

        private TintEntry Entry(string id, string label, int defHue)
        {
            if (!entries.TryGetValue(id, out var e)) { e = new TintEntry(cfg, Display, label, defHue); entries[id] = e; }
            return e;
        }

        public TintEntry Part(int i) => Entry("part" + i, PartLabels[i], PartDefaultHue[i]);
        public TintEntry AllAttacks => Entry("all", "All attacks", 190);
        public TintEntry Skill(int s) => Entry("skill" + s, SlotLabels[s], 30 + s * 80);
        public TintEntry Layer(int s, int l) => Entry("layer" + s + "_" + l, SlotLabels[s] + " " + LayerLabels[l], 30 + s * 80);
        public TintEntry Item(string itemName) => Entry("item_" + itemName, "Item " + itemName, 300);

        public Tint[] PartTints() => new[] { Part(0).Value, Part(1).Value, Part(2).Value, Part(3).Value };

        /// <summary>Color for an attack effect: layer's own color, else the skill's own color, else what the skill follows.</summary>
        public Tint ResolveFx(int slot, int layer)
        {
            var l = Layer(slot, layer);
            if (l.On) return l.Value;
            var s = Skill(slot);
            if (s.On) return s.Value;
            int f = Follow[slot].Value;
            if (f == 0) return Tint.Off;
            if (f == 5) return AllAttacks.On ? AllAttacks.Value : Tint.Off;
            var p = Part(f - 1);
            return p.On ? p.Value : Tint.Off;
        }

        // ---- mesh overrides: "name=part;name=part" (0 suit, 1 bubble, 3 weapons, 9 keep vanilla)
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

        /// <summary>Everything about this survivor's look as text lines: "id=hue,sat,bright", "follow0=n", "meshes=...".</summary>
        public string Export()
        {
            for (int i = 0; i < 4; i++) { Part(i); Skill(i); for (int l = 0; l < 4; l++) Layer(i, l); }
            var _ = AllAttacks;
            var sb = new System.Text.StringBuilder();
            foreach (var kv in entries)
                sb.AppendLine(kv.Key + "=" + kv.Value.Hue.Value + "," + kv.Value.Sat.Value + "," + kv.Value.Bright.Value);
            for (int i = 0; i < 4; i++) sb.AppendLine("follow" + i + "=" + Follow[i].Value);
            sb.AppendLine("meshes=" + Overrides.Value);
            return sb.ToString();
        }

        public void Import(string text)
        {
            Reset();
            foreach (var raw in (text ?? "").Split('\n'))
            {
                var line = raw.Trim();
                int eq = line.IndexOf('=');
                if (eq <= 0) continue;
                string key = line.Substring(0, eq), val = line.Substring(eq + 1);
                if (key == "meshes") { Overrides.Value = val; continue; }
                if (key.StartsWith("follow") && int.TryParse(key.Substring(6), out int fi) && fi >= 0 && fi < 4 && int.TryParse(val, out int fv))
                { Follow[fi].Value = Math.Max(0, Math.Min(5, fv)); continue; }
                var parts = val.Split(',');
                if (parts.Length != 3 || !int.TryParse(parts[0], out int h) || !int.TryParse(parts[1], out int s) || !int.TryParse(parts[2], out int b)) continue;
                TintEntry e = null;
                if (key.StartsWith("item_")) e = Item(key.Substring(5));
                else if (!entries.TryGetValue(key, out e)) continue;
                e.Hue.Value = Math.Max(-1, Math.Min(359, h));
                e.Sat.Value = Math.Max(-100, Math.Min(100, s));
                e.Bright.Value = Math.Max(-100, Math.Min(100, b));
            }
        }

        public void Reset()
        {
            for (int i = 0; i < 4; i++) { Part(i); Skill(i); for (int l = 0; l < 4; l++) Layer(i, l); }
            var _ = AllAttacks;
            foreach (var e in entries.Values) e.Reset();
            for (int i = 0; i < 4; i++) Follow[i].Value = DefaultFollow[i];
            Overrides.Value = "";
        }
    }
}
