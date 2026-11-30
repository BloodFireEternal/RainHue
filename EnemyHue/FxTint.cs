using UnityEngine;

namespace RoR2EnemyHue
{
    /// <summary>Recolors every visual part of an effect/prop with a tint.</summary>
    internal static class FxTint
    {
        public static void Apply(GameObject root, Tint t)
        {
            if (root == null || !t.On) return;
            foreach (var ps in root.GetComponentsInChildren<ParticleSystem>(true))
            {
                var main = ps.main;
                main.startColor = Re(main.startColor, t);
                var col = ps.colorOverLifetime;
                if (col.enabled) col.color = Re(col.color, t);
            }
            foreach (var r in root.GetComponentsInChildren<Renderer>(true))
            {
                var mats = r.sharedMaterials;
                bool changed = false;
                for (int i = 0; i < mats.Length; i++)
                {
                    if (mats[i] == null) continue;
                    mats[i] = HueUtil.RecolorMaterial(mats[i], t, t, true);
                    changed = true;
                }
                if (changed) r.sharedMaterials = mats;
                if (r is TrailRenderer tr) tr.colorGradient = Re(tr.colorGradient, t);
                if (r is LineRenderer lr) lr.colorGradient = Re(lr.colorGradient, t);
            }
            foreach (var l in root.GetComponentsInChildren<Light>(true))
                l.color = HueUtil.SetTint(l.color, t);
        }

        private static Gradient Re(Gradient g, Tint t)
        {
            var o = new Gradient();
            var ck = g.colorKeys;
            for (int i = 0; i < ck.Length; i++) ck[i].color = HueUtil.SetTint(ck[i].color, t);
            o.SetKeys(ck, g.alphaKeys);
            o.mode = g.mode;
            return o;
        }

        private static ParticleSystem.MinMaxGradient Re(ParticleSystem.MinMaxGradient g, Tint t)
        {
            switch (g.mode)
            {
                case ParticleSystemGradientMode.Color: return new ParticleSystem.MinMaxGradient(HueUtil.SetTint(g.color, t));
                case ParticleSystemGradientMode.TwoColors: return new ParticleSystem.MinMaxGradient(HueUtil.SetTint(g.colorMin, t), HueUtil.SetTint(g.colorMax, t));
                case ParticleSystemGradientMode.Gradient: return new ParticleSystem.MinMaxGradient(Re(g.gradient, t));
                case ParticleSystemGradientMode.TwoGradients: return new ParticleSystem.MinMaxGradient(Re(g.gradientMin, t), Re(g.gradientMax, t));
                default: return g;
            }
        }
    }
}
