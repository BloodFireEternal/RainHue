using RoR2;
using System.Collections.Generic;

namespace RoR2CharacterHue
{
    /// <summary>
    /// Maps item effects to the items that cause them, so each item's on-hit / on-kill / missile effects
    /// can have their own color. Effect-name keywords are best guesses and are tuned from the [FX] log.
    /// </summary>
    internal static class ItemFx
    {
        // lowercase effect/projectile-name keyword -> candidate ItemDef.name values
        private static readonly (string kw, string[] items)[] Map =
        {
            ("missile",        new[] { "Missile", "MoreMissile" }),
            ("plasmashrimp",   new[] { "MoreMissile" }),
            ("ignite",         new[] { "IgniteOnKill" }),
            ("gasoline",       new[] { "IgniteOnKill" }),
            ("behemoth",       new[] { "Behemoth" }),
            ("chainlightning", new[] { "ChainLightning" }),
            ("lightningstrike",new[] { "LightningStrikeOnHit" }),
            ("stickybomb",     new[] { "StickyBomb" }),
            ("stungrenade",    new[] { "StunChanceOnHit" }),
            ("firework",       new[] { "Firework" }),
            ("thorns",         new[] { "Thorns" }),
            ("razorwire",      new[] { "Thorns" }),
            ("icering",        new[] { "IceRing" }),
            ("ringice",        new[] { "IceRing" }),
            ("firering",       new[] { "FireRing" }),
            ("ringfire",       new[] { "FireRing" }),
            ("nova",           new[] { "NovaOnHeal", "NovaOnLowHealth" }),
            ("bleed",          new[] { "BleedOnHit", "BleedOnHitAndExplode" }),
            ("explodeondeath", new[] { "ExplodeOnDeath" }),
            ("willowisp",      new[] { "ExplodeOnDeath" }),
            ("bounce",         new[] { "BounceNearby" }),
            ("sprintwisp",     new[] { "SprintWisp" }),
            ("ghost",          new[] { "GhostOnKill" }),
            ("dagger",         new[] { "Dagger" }),
        };

        /// <summary>Items that can show in the item list (those with a known effect).</summary>
        public static readonly HashSet<string> Known = BuildKnown();

        private static HashSet<string> BuildKnown()
        {
            var set = new HashSet<string>();
            foreach (var (_, items) in Map) foreach (var i in items) set.Add(i);
            return set;
        }

        /// <summary>The owned item that most likely produced this effect, or null.</summary>
        public static string Match(string effectName, CharacterBody body)
        {
            if (body == null || body.inventory == null) return null;
            string n = effectName.ToLowerInvariant();
            foreach (var (kw, items) in Map)
            {
                if (!n.Contains(kw)) continue;
                foreach (var item in items)
                {
                    var idx = ItemCatalog.FindItemIndex(item);
                    if (idx != ItemIndex.None && body.inventory.GetItemCount(idx) > 0) return item;
                }
            }
            return null;
        }

        public static string DisplayName(string itemName)
        {
            var idx = ItemCatalog.FindItemIndex(itemName);
            if (idx == ItemIndex.None) return itemName;
            var def = ItemCatalog.GetItemDef(idx);
            if (def == null) return itemName;
            string s = Language.GetString(def.nameToken);
            return string.IsNullOrEmpty(s) ? itemName : s;
        }

        /// <summary>Owned items that have a known effect.</summary>
        public static List<string> OwnedWithEffects(CharacterBody body)
        {
            var list = new List<string>();
            if (body == null || body.inventory == null) return list;
            foreach (var idx in body.inventory.itemAcquisitionOrder)
            {
                var def = ItemCatalog.GetItemDef(idx);
                if (def != null && Known.Contains(def.name) && !list.Contains(def.name)) list.Add(def.name);
            }
            return list;
        }
    }
}
