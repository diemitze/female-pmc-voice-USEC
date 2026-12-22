using System;
using System.Collections.Generic;
using Comfort.Common;
using EFT;
using UnityEngine;
using UnityEngine.Audio;

namespace FemalePMCSoundPatch
{
    internal static class DeathScream
    {
        private static readonly EPhraseTrigger[] Triggers = { EPhraseTrigger.OnDeath, EPhraseTrigger.OnAgony };

        // Native speech range; tune this if bot screams carry too far or not far enough.
        private const int BotScreamRolloff = 60;

        // Destroy(go, t) runs on scaled time, which a frozen or unloading raid never finishes.
        private static readonly List<(GameObject go, float deadline)> _pending = new List<(GameObject, float)>();

        internal static void Tick()
        {
            for (int i = _pending.Count - 1; i >= 0; i--)
            {
                if (Time.realtimeSinceStartup < _pending[i].deadline) continue;
                if (_pending[i].go != null) UnityEngine.Object.Destroy(_pending[i].go);
                _pending.RemoveAt(i);
            }
        }

        // False when this isn't our voice, so the native scream is left alone.
        internal static bool TryPlay(Player player)
        {
            var banks = player.Speaker?.PhrasesBanks;
            if (banks == null) return false;

            var pool = new List<AudioClip>();
            foreach (var trig in Triggers)
            {
                if (!banks.ContainsKey(trig)) continue;
                var clips = banks[trig]?.Clips;
                if (clips == null) continue;
                foreach (var tagged in clips)
                {
                    var ac = tagged?.Clip;
                    if (ac != null) pool.Add(ac);
                }
            }
            if (pool.Count == 0) return false;
            if (!pool[0].name.StartsWith(Plugin.VoiceClipPrefix, StringComparison.OrdinalIgnoreCase)) return false;

            var clip = pool[UnityEngine.Random.Range(0, pool.Count)];
            // Never fall back to the camera: a failed lookup made bot screams play at the listener.
            Vector3 pos = player.Transform != null ? player.Transform.position : player.Position;
            Play(player, clip, pos + Vector3.up * 1.4f, player.IsYourPlayer);
            return true;
        }

        private static void Play(Player player, AudioClip clip, Vector3 pos, bool local)
        {
            // The game's own path gives the same distance curve and wall occlusion as normal voice lines.
            if (!local && MonoBehaviourSingleton<BetterAudio>.Instantiated)
            {
                try
                {
                    var audio = MonoBehaviourSingleton<BetterAudio>.Instance;
                    var options = PlayOptions.Default;
                    options.volume = 1f;
                    options.occlusionTest = EOcclusionTest.Regular;
                    audio.PlayAtPoint(pos, clip, BetterAudio.AudioSourceGroupType.Speech, BotScreamRolloff, ref options, -1f);
                    return;
                }
                catch (Exception e) { Plugin.L.LogWarning("[DS] PlayAtPoint failed, using fallback: " + e.Message); }
            }

            var go = new GameObject("FemalePMC_DeathScream");
            go.transform.position = pos;
            var src = go.AddComponent<AudioSource>();
            src.clip = clip;
            if (local)
            {
                // The raid tears down within a second of your death and chopped the scream off.
                UnityEngine.Object.DontDestroyOnLoad(go);
                src.ignoreListenerPause = true;
                src.ignoreListenerVolume = true;
                src.bypassListenerEffects = true;
                src.bypassReverbZones = true;
                src.spatialBlend = 0f;
                src.volume = 0.75f;
            }
            else
            {
                // Bypassing the mixer ignored the volume slider and muffling, so under Fika's death
                // fade, bots dying after you screamed at full volume over a muted world.
                src.outputAudioMixerGroup = SpeechMixerFor(player);
                src.spatialBlend = 1f;
                src.spread = 0f;
                src.dopplerLevel = 0f;
                src.volume = 0.8f;
                // Linear 3-60m kept a 40m kill at a third of full volume, so it read as right next to you.
                src.rolloffMode = AudioRolloffMode.Logarithmic;
                src.minDistance = 1.5f;
                src.maxDistance = 70f;
            }
            src.Play();
            _pending.Add((go, Time.realtimeSinceStartup + clip.length + 0.5f));
        }

        // Same choice Player.UpdateMuffledState makes for an observed player's speech.
        internal static AudioMixerGroup SpeechMixerFor(Player player)
        {
            if (!MonoBehaviourSingleton<BetterAudio>.Instantiated) return null;
            var audio = MonoBehaviourSingleton<BetterAudio>.Instance;
            return player.Muffled ? audio.SimpleOccludedMixerGroup : audio.ObservedPlayerSpeechMixer;
        }
    }
}
