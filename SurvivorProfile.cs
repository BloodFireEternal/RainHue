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
        public static readonly string[] LayerLabels = { "Muzzle", "Projectile", "Impact", "Area", "Beam / Trail", "Deployable", "Aura / Dash", "Armor / Body", "Glow" };
        public const int LayerCount = 9;
        private const string LayerKeys = "MPIATDBRG"; // Muzzle Projectile Impact Area Trail Deployable Buff

        // Skills per survivor (default loadout, alternates after "/") and which effect layers actually exist for them.
        private static readonly Dictionary<string, string[]> SkillTable = new Dictionary<string, string[]>
        {
            { "Commando",   new[] { "Double Tap|MTI", "Phase Round / Blast|MTI", "Tactical Dive / Slide|B", "Suppressive Fire / Frag|MTIPA" } },
            { "Huntress",   new[] { "Strafe / Flurry|MPI", "Laser Glaive|PTI", "Blink / Phase Blink|BA", "Arrow Rain / Ballista|MPAI" } },
            { "Bandit",     new[] { "Burst / Blast|MTI", "Serrated Shiv|PI", "Smoke Bomb|AB", "Lights Out / Desperado|MTI" } },
            { "MUL-T",      new[] { "Nailgun / Rebar|MPIRG", "Blast Canister|PIARG", "Transport Mode|BA", "Power Mode / Retool|B" } },
            { "Engineer",   new[] { "Bouncing Grenades|PIA", "Pressure Mines|DAIRG", "Bubble Shield|DBG", "TR12 / TR58 Turret|DMTIRG" } },
            { "Artificer",  new[] { "Flame Bolt / Charged Bolt|MPI", "Nano-Bomb / Lightning|PIA", "Snapfreeze|DA", "Flamethrower / Ion Surge|MTAB" } },
            { "Mercenary",  new[] { "Laser Sword|MIB", "Whirlwind|AB", "Blinding Assault|TB", "Eviscerate|IB" } },
            { "REX",        new[] { "Bramble Volley|MPI", "Drill / Seed Burst|PI", "Tangling Growth|AD", "Seed Barrage / Harvest|PAIM" } },
            { "Loader",     new[] { "Knuckleboom|MI", "Grapple Fist|PTIRG", "Charged Gauntlet / Thunderslam|BIA", "M551 Pylon|DAIRG" } },
            { "Acrid",      new[] { "Vicious Wounds|IB", "Neurotoxin|MPI", "Caustic Leap|AI", "Epidemic|PIA" } },
            { "Captain",    new[] { "Vulcan Shotgun|MTI", "Power Tazer|MPIAT", "Orbital Probe / Supply Beacon|DARG", "Orbital Strike / Beacon|MAIT" } },
            { "Railgunner", new[] { "Pulse Cannon|MTI", "Sniper Rifle|MTI", "Polar Field|AB", "Supercharge / Cryocharge|MTIB" } },
            { "Void Fiend", new[] { "Drown / Suppress|MBI", "Flood / Corrupted Cannon|MPI", "Trespass|BAT", "Corrupted Cannon / Flood|MPA" } },
            { "Seeker",     new[] { "Spirit Punch|MI", "Unseen Hand|PI", "Meditate / Sojourn|BA", "Palm Blast|PAI" } },
            { "Chef",       new[] { "Dice|PI", "Sear|MI", "Roll|B", "Boost / Oil|AD" } },
            { "False Son",  new[] { "Club|IM", "Slash / Tendrils|PTI", "Dash|B", "Special|AIB" } },
        };

        // ---- extra color channels: magic elements, acid, allies and pods (matched by effect/body name words)
        public class ChannelDef
        {
            public string Id, Label; public string[] Stems;
            public ChannelDef(string id, string label, params string[] stems) { Id = id; Label = label; Stems = stems; }
            public bool Matches(string[] tokens)
            {
                foreach (var t in tokens) foreach (var s in Stems)
                    if (s.EndsWith("*") ? t.StartsWith(s.Substring(0, s.Length - 1)) : t == s) return true;
                return false;
            }
        }
        public static readonly ChannelDef Drones = new ChannelDef("drones", "Drones", "drone*");
        public static readonly ChannelDef Turrets = new ChannelDef("turrets", "Sentries / Turrets", "turret*", "sentry");
        private static readonly ChannelDef Pods = new ChannelDef("pods", "Pods & Beacons", "supplydrop*", "beacon*", "pod", "probe");
        private static readonly ChannelDef Hand = new ChannelDef("hand", "Black hole", "tentacle*", "palm", "claw*", "orb*", "sphere*", "hole*", "blackhole", "singularity", "vortex*", "ball", "ballz", "core", "gravity*", "cannon", "blaster", "crab*", "crush*", "corruption");
        private static readonly ChannelDef Acid = new ChannelDef("acid", "Acid / Poison", "acid", "poison*", "caustic", "neurotoxin", "blight", "venom*");
        private static readonly ChannelDef Fire = new ChannelDef("fire", "Fire magic", "fire", "flame*", "ignit*", "burn*", "oil*", "sear*");
        private static readonly ChannelDef Ice = new ChannelDef("ice", "Ice magic", "ice", "frost*", "freez*", "snap*", "cryo*", "polar*");
        private static readonly ChannelDef Lightning = new ChannelDef("lightning", "Lightning magic", "lightning", "ion", "shock*", "electr*", "nano*", "thunder*", "pylon*", "zap*", "spark*");

        public List<ChannelDef> Channels()
        {
            var l = new List<ChannelDef>();
            if (Display == "Acrid") l.Add(Acid);
            if (Display == "Void Fiend") l.Add(Hand);
            if (Display == "Artificer") { l.Add(Fire); l.Add(Ice); l.Add(Lightning); }
            if (Display == "Captain") l.Add(Pods);
            if (Display == "Loader") l.Add(Lightning);
            if (Display == "Railgunner") l.Add(Ice);
            if (Display == "Chef") l.Add(Fire);
            l.Add(Drones); l.Add(Turrets);
            return l;
        }
        public ChannelDef ChannelById(string id) { foreach (var c in Channels()) if (c.Id == id) return c; return null; }
        public TintEntry Channel(string id) => Entry("ch_" + id, id, 100);
        public static readonly System.Text.RegularExpressions.Regex WordSplit = new System.Text.RegularExpressions.Regex(@"(?<=[a-z0-9])(?=[A-Z])|[^A-Za-z0-9]+");
        /// <summary>The first enabled channel whose words appear in this effect name, or null.</summary>
        public TintEntry MatchChannel(string effectName, out ChannelDef def)
        {
            def = null;
            var tokens = WordSplit.Split(effectName.Replace("(Clone)", "")).Where(x => x.Length > 0).Select(x => x.ToLowerInvariant()).ToArray();
            foreach (var c in Channels())
            {
                if (c == Drones || c == Turrets) continue; // allies are matched by body, not effect name
                if (c.Matches(tokens)) { var e = Channel(c.Id); if (e.On) { def = c; return e; } }
            }
            return null;
        }

        public string SkillName(int slot)
        {
            if (SkillTable.TryGetValue(Display, out var t) && slot < t.Length) return t[slot].Split('|')[0];
            return SlotShort[slot];
        }

        /// <summary>Effect layers that exist for this skill (indexes into LayerLabels).</summary>
        public int[] AllowedLayers(int slot)
        {
            if (SkillTable.TryGetValue(Display, out var t) && slot < t.Length)
            {
                var l = new List<int>();
                foreach (char c in t[slot].Split('|')[1]) { int i = LayerKeys.IndexOf(c); if (i >= 0) l.Add(i); }
                if (l.Count > 0) return l.ToArray();
            }
            return new[] { 0, 1, 2, 3 };
        }

        /// <summary>Maps a guessed layer onto one this skill really has.</summary>
        public int MapLayer(int slot, int layer)
        {
            var a = AllowedLayers(slot);
            if (Array.IndexOf(a, layer) >= 0) return layer;
            int[] chain = layer == 7 ? new[] { 5, 1 } : layer == 8 ? new[] { 7, 5, 1 } : layer == 4 ? new[] { 1, 2 } : layer == 5 ? new[] { 3, 2 } : layer == 6 ? new[] { 3, 0 } : layer == 0 ? new[] { 1, 4 } : layer == 3 ? new[] { 2, 1 } : new[] { 2, 3 };
            foreach (var c in chain) if (Array.IndexOf(a, c) >= 0) return c;
            return a[0];
        }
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

        /// <summary>Void Fiend's Corrupted form keeps its own set of colors. True = reading/editing that set.</summary>
        public bool AltForm;

        /// <summary>The Corrupted form's single color, whatever form is being edited.</summary>
        public TintEntry CorruptEntry() { bool o = AltForm; AltForm = true; try { return Part(0); } finally { AltForm = o; } }

        private TintEntry Entry(string id, string label, int defHue)
        {
            if (AltForm && Display == "Void Fiend" && !id.StartsWith("item_") && !id.StartsWith("ch_hand") && !id.StartsWith("fx_")) { id = "alt_all"; label = "Corrupted form"; } // one setting for the whole Corrupted form and its skills
            if (!entries.TryGetValue(id, out var e)) { e = new TintEntry(cfg, Display, label, defHue); entries[id] = e; }
            return e;
        }

        public TintEntry Part(int i) => Entry("part" + i, PartLabels[i], PartDefaultHue[i]);
        public TintEntry AllAttacks => Entry("all", "All attacks", 190);
        public TintEntry Skill(int s) => Entry("skill" + s, SlotLabels[s], 30 + s * 80);
        public TintEntry Layer(int s, int l) => Entry("layer" + s + "_" + l, SlotLabels[s] + " " + LayerLabels[l], 30 + s * 80);
        public TintEntry Item(string itemName) => Entry("item_" + itemName, "Item " + itemName, 300);

        public Tint[] PartTints()
        {
            var t = new[] { Part(0).Value, Part(1).Value, Part(2).Value, Part(3).Value };
            // MUL-T: its lights and glows belong to the attack effects, so they follow the attack color unless set on their own
            if (Display == "MUL-T" && !Part(2).On) t[2] = ResolveFx(0, 0);
            return t;
        }

        /// <summary>Color for an attack effect: layer's own color, else the skill's own color, else what the skill follows.</summary>
        public Tint ResolveFx(int slot, int layer)
        {
            layer = MapLayer(slot, layer);
            var l = Layer(slot, layer);
            if (l.On) return l.Value;
            // corrupted-form / extra layers share the skill's base layers, so one setting colors everything
            for (int b = 0; layer >= 4 && layer < 7 && b < 2; b++) { if (b == layer) continue; var bl = Layer(slot, MapLayer(slot, b)); if (bl.On) return bl.Value; }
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
            for (int i = 0; i < 4; i++) { Part(i); Skill(i); for (int l = 0; l < LayerCount; l++) Layer(i, l); }
            foreach (var c in Channels()) Channel(c.Id);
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
            for (int i = 0; i < 4; i++) { Part(i); Skill(i); for (int l = 0; l < LayerCount; l++) Layer(i, l); }
            foreach (var c in Channels()) Channel(c.Id);
            var _ = AllAttacks;
            foreach (var e in entries.Values) e.Reset();
            for (int i = 0; i < 4; i++) Follow[i].Value = DefaultFollow[i];
            Overrides.Value = "";
        }
    }
}
