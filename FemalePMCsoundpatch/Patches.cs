using System;
using EFT;
using HarmonyLib;
using UnityEngine;

namespace FemalePMCSoundPatch
{
    [HarmonyPatch(typeof(GameWorld), nameof(GameWorld.OnGameStarted))]
    internal static class GameStartedPatch
    {
        [HarmonyPostfix]
        private static void Postfix()
        {
            Breath.RaidStartTime = Time.time;
            Breath.CleanupAll();
            Plugin.L.LogDebug("[Breath] Raid started; spawn-settle window begins.");
        }
    }

    // Hooked here instead of BaseSpeaker.Play, whose Nullable parameter breaks IL2CPP detours.
    [HarmonyPatch(typeof(SpeakerManager), nameof(SpeakerManager.FreeToSpeak))]
    internal static class SpeakPatch
    {
        [HarmonyPrefix]
        private static bool Prefix(EPhraseTrigger trigger, int id, ref bool __result)
        {
            try
            {
                if (Breath.LocalPlayer == null || id != Breath.LocalSpeakerId) return true;

                bool allow = trigger == EPhraseTrigger.OnBreath
                    ? Breath.IsLocalWindedDebounced()
                    // Deliberate, Y menu and F1 included: you can't talk while in pain until a painkiller.
                    : !Breath.SuppressLocalCallout(trigger);
                if (allow) return true;
                __result = false;
                return false;
            }
            catch (Exception e) { Plugin.L.LogError("[Speak] " + e); return true; }
        }
    }

    [HarmonyPatch(typeof(Player), nameof(Player.OnDead))]
    internal static class DeathScreamPatch
    {
        [HarmonyPrefix]
        private static void Prefix(Player __instance, out bool __state)
        {
            __state = false;
            try
            {
                Breath.Kill(__instance);
                __state = DeathScream.TryPlay(__instance);
            }
            catch (Exception e) { Plugin.L.LogError("[DS] " + e); }
        }

        // Only when we played our own scream, or the native one is muted and nothing plays.
        [HarmonyPostfix]
        private static void Postfix(Player __instance, bool __state)
        {
            try
            {
                if (__state) __instance.Speaker?.Shut();
            }
            catch (Exception e) { Plugin.L.LogError("[DS] Postfix: " + e); }
        }
    }

    // The breath loop already covers other players, so their native breath played on top of it.
    // Hooked here, not PlayPhraseClip, because that one-line wrapper is inlined.
    [HarmonyPatch(typeof(Player), nameof(Player.PlaySpeechFromTime))]
    internal static class OtherPlayerBreathPatch
    {
        [HarmonyPrefix]
        private static bool Prefix(Player __instance, TaggedClip clip)
        {
            if (__instance == null || __instance.IsYourPlayer) return true;
            var name = clip?.Clip != null ? clip.Clip.name : null;
            return name == null || !name.StartsWith(Plugin.VoiceClipPrefix + "breath", StringComparison.OrdinalIgnoreCase);
        }
    }
}
