using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using EFT;
using EFT.HealthSystem;
using Il2CppInterop.Runtime;

namespace FemalePMCSoundPatch
{
    // Failed reads count as healthy and unpained, so nothing is ever wrongly muted or marked hurt.
    internal static class Health
    {
        internal static bool IsAlive(Player p)
        {
            try { var hc = p.HealthController; return hc != null && hc.IsAlive; }
            catch { return false; }
        }

        internal static bool HasBlackedPart(Player p, params EBodyPart[] parts)
        {
            try
            {
                var hc = p.HealthController;
                if (hc == null) return false;
                var health = hc.Cast<IBaseHealthController>();
                foreach (var part in parts)
                {
                    var value = health.GetBodyPartHealth(part, false);
                    if (value.Maximum > 0f && value.Current <= 0f) return true;
                }
            }
            catch { }
            return false;
        }

        internal static bool IsInPain(Player p)
        {
            var names = EffectNames(p);
            // Exact name: a substring also caught the gym's MusclePain and muted whole raids.
            return !names.Exists(IsPainkiller) && names.Contains("Pain");
        }

        internal static bool HasPainkiller(Player p) => EffectNames(p).Exists(IsPainkiller);

        private static bool IsPainkiller(string name) =>
            name.IndexOf("painkiller", StringComparison.OrdinalIgnoreCase) >= 0 ||
            name.IndexOf("analg", StringComparison.OrdinalIgnoreCase) >= 0;

        // The wrapper only knows the interface, so ask IL2CPP for the real class name.
        private static List<string> EffectNames(Player p)
        {
            var names = new List<string>();
            try
            {
                var effects = p.HealthController?.GetAllEffects(EBodyPart.Common);
                if (effects == null) return names;
                var typed = effects.GetEnumerator();
                var cursor = typed.Cast<Il2CppSystem.Collections.IEnumerator>();
                while (cursor.MoveNext())
                {
                    var effect = typed.Current;
                    if (effect == null) continue;
                    var cls = IL2CPP.il2cpp_object_get_class(effect.Pointer);
                    names.Add(Marshal.PtrToStringAnsi(IL2CPP.il2cpp_class_get_name(cls)) ?? "");
                }
            }
            catch { }
            return names;
        }
    }
}
