using System;
using System.Collections.Generic;
using System.Linq;
using Comfort.Common;
using EFT;
using UnityEngine;

namespace FemalePMCSoundPatch
{
    internal static class Breath
    {
        private static readonly Dictionary<int, AudioSource> _breath = new Dictionary<int, AudioSource>();
        private static readonly Dictionary<int, Player> _breathOwner = new Dictionary<int, Player>();
        private static readonly Dictionary<int, float> _firstSeen = new Dictionary<int, float>();
        private static readonly Dictionary<int, float> _windedSince = new Dictionary<int, float>();
        // Debounced, so a flickering limb-health read can't restart the loop.
        private static readonly Dictionary<int, bool> _blackedState = new Dictionary<int, bool>();
        private static readonly Dictionary<int, float> _blackedFlipSince = new Dictionary<int, float>();
        private static readonly Dictionary<int, bool> _legState = new Dictionary<int, bool>();
        private static readonly Dictionary<int, float> _legFlipSince = new Dictionary<int, float>();
        // Health reads as garbage ("blacked") at spawn, so hurt breath waits for one healthy read.
        private static readonly Dictionary<int, bool> _healthyConfirmed = new Dictionary<int, bool>();

        private const float BlackedRise = 1.5f;   // hurt this long before the loop starts
        private const float BlackedFall = 1.5f;   // clear this long before it stops
        private const float WindedDebounce = 2f;
        private const float WindedStaminaFrac = 0.25f;
        private const float BreathSprintVolume = 0.9f;
        private const float BreathHurtVolume = 0.8f;
        private static float _nextCheck;

        // GameWorld already exists on the loading screen, so the spawn guards anchor to the real
        // spawn (GameWorld.OnGameStarted) instead. Negative = not started yet.
        internal static float RaidStartTime = float.NegativeInfinity;
        private const float SpawnSettle = 6f;

        // Kept apart from the breath loop so pain stays audible under painkillers or while winded.
        private static float _nextLocalHit;
        private static AudioSource _localHitSrc;
        private const float HitGruntMinGap = 3f;
        private const float HitGruntMaxGap = 6f;
        private const float HitGruntVolume = 0.9f;
        private const float MovingSqrSpeed = 9f; // (3 m/s)^2 horizontal: running, not walking

        internal static Player LocalPlayer;
        internal static int LocalSpeakerId = int.MinValue;

        internal static void Tick()
        {
            if (Time.time < _nextCheck) return;
            _nextCheck = Time.time + 0.3f;
            try
            {
                var gw = Singleton<GameWorld>.Instance;
                if (gw == null) { CleanupAll(); RaidStartTime = float.NegativeInfinity; return; }

                // HealthController is still initialising for a few seconds after spawn. If the start
                // signal never fired we fall through to the per-player grace guards below.
                if (RaidStartTime >= 0f && (Time.time - RaidStartTime) < SpawnSettle) return;

                var players = new List<Player>();
                var list = gw.AllAlivePlayersList;
                if (list != null)
                    for (int i = 0; i < list.Count; i++)
                        players.Add(list[i]);
                var mainPlayer = gw.MainPlayer;
                if (mainPlayer != null && !players.Any(x => x != null && x.Pointer == mainPlayer.Pointer))
                    players.Add(mainPlayer);

                int mainRawId = mainPlayer != null ? mainPlayer.Id : int.MinValue;

                var seen = new HashSet<int>();
                foreach (var p in players)
                {
                    if (p == null || !Health.IsAlive(p)) continue;
                    var hurtClip = FindBreathClip(p, "breath_hurt");
                    var sprintClip = FindBreathClip(p, "breath_sprint");
                    if (hurtClip == null && sprintClip == null) continue;
                    int rawId = p.Id;
                    bool local = p.IsYourPlayer || rawId == mainRawId;
                    int id = local ? 0 : rawId;
                    if (!seen.Add(id)) continue;
                    if (local) { LocalPlayer = p; LocalSpeakerId = p.Speaker.Id; }

                    if (!_firstSeen.ContainsKey(id)) _firstSeen[id] = Time.time;
                    if ((Time.time - _firstSeen[id]) < 3f) { StopFor(id); continue; }

                    // The game ties coughing to the stomach and the running grunt to the legs.
                    bool rawBlacked = Health.HasBlackedPart(p, EBodyPart.Stomach);
                    bool rawLeg = Health.HasBlackedPart(p, EBodyPart.LeftLeg, EBodyPart.RightLeg);
                    if (!rawBlacked && !rawLeg) _healthyConfirmed[id] = true;
                    bool blacked = Debounce(_blackedState, _blackedFlipSince, id, rawBlacked);
                    bool legBlacked = Debounce(_legState, _legFlipSince, id, rawLeg);
                    // Local only: bots are often first seen already hurt, and waiting for a healthy
                    // read left their pain breath masked by winded.
                    if (local)
                    {
                        bool healthySeen = _healthyConfirmed.TryGetValue(id, out var hc) && hc;
                        blacked = blacked && healthySeen;
                        legBlacked = legBlacked && healthySeen;
                    }
                    bool windedRaw = IsOutOfStamina(p);

                    // Debounced so a brief dip (e.g. grenade concussion) doesn't fire it.
                    if (windedRaw) { if (!_windedSince.ContainsKey(id)) _windedSince[id] = Time.time; }
                    else { _windedSince.Remove(id); }
                    bool winded = windedRaw && _windedSince.TryGetValue(id, out var ws) && (Time.time - ws) >= WindedDebounce;

                    AudioClip want;
                    if (local)
                    {
                        // The game already does winded breath for the local player.
                        want = (blacked && !winded && !Health.HasPainkiller(p)) ? hurtClip : null;
                        HandleLocalHitGrunts(p, legBlacked);
                    }
                    else
                    {
                        if (Health.HasBlackedPart(p, EBodyPart.Head, EBodyPart.Chest)) { StopFor(id); continue; }
                        want = blacked ? hurtClip : (winded ? sprintClip : null);
                    }
                    if (want != null) EnsurePlaying(id, p, want);
                    else StopFor(id);
                }

                foreach (var id in _breath.Keys.ToList())
                {
                    if (seen.Contains(id)) continue;
                    _breathOwner.TryGetValue(id, out var owner);
                    if (owner == null || !Health.IsAlive(owner)) RemoveFor(id);
                }
            }
            catch (Exception e) { Plugin.L.LogError("[Breath] " + e); }
        }

        private static bool Debounce(Dictionary<int, bool> state, Dictionary<int, float> flipSince, int id, bool raw)
        {
            if (!state.TryGetValue(id, out var cur)) { cur = false; state[id] = false; }
            if (raw == cur) { flipSince.Remove(id); return cur; }
            if (!flipSince.TryGetValue(id, out var since)) { since = Time.time; flipSince[id] = since; }
            float need = raw ? BlackedRise : BlackedFall;
            if (Time.time - since >= need) { state[id] = raw; flipSince.Remove(id); return raw; }
            return cur;
        }

        internal static void Kill(Player p)
        {
            try
            {
                if (p == null) return;
                RemoveFor(p.Id);
                foreach (var kv in _breathOwner.ToList())
                    if (kv.Value != null && kv.Value.Pointer == p.Pointer) RemoveFor(kv.Key);
            }
            catch { }
        }

        private static void EnsurePlaying(int id, Player p, AudioClip clip)
        {
            if (!_breath.TryGetValue(id, out var src) || src == null)
            {
                var go = new GameObject("FemalePMC_Breath");
                go.transform.SetParent(p.gameObject.transform, false);

                src = go.AddComponent<AudioSource>();
                src.loop = true;
                src.playOnAwake = false;

                bool local = p.IsYourPlayer;
                src.spatialBlend = local ? 0f : 1f;
                if (!local)
                {
                    // Linear 3-50m outside the mixer kept far bots loud and unmuffled, so their
                    // breathing sounded like it was right next to you. Same fix as the death scream.
                    src.spread = 0f;
                    src.dopplerLevel = 0f;
                    src.rolloffMode = AudioRolloffMode.Logarithmic;
                    src.minDistance = 1.5f;
                    src.maxDistance = 40f;
                }
                _breath[id] = src;
            }
            // Muffling changes as bots move behind walls, so refresh it every tick.
            if (src.spatialBlend > 0f) src.outputAudioMixerGroup = DeathScream.SpeechMixerFor(p);
            _breathOwner[id] = p;
            if (src.clip == null || src.clip.Pointer != clip.Pointer)
            {
                src.Stop();
                src.clip = clip;
                // Per clip, since a bot can go from sprint breath to hurt breath on one source.
                src.volume = clip.name.IndexOf("sprint", StringComparison.OrdinalIgnoreCase) >= 0
                    ? BreathSprintVolume : BreathHurtVolume;
            }
            if (!src.isPlaying) src.Play();
        }

        private static void StopFor(int id)
        {
            if (_breath.TryGetValue(id, out var src) && src != null && src.isPlaying) src.Stop();
        }

        private static void RemoveFor(int id)
        {
            if (_breath.TryGetValue(id, out var src) && src != null)
                UnityEngine.Object.Destroy(src.gameObject);
            _breath.Remove(id);
            _breathOwner.Remove(id);
            _firstSeen.Remove(id);
            _windedSince.Remove(id);
            _blackedState.Remove(id);
            _blackedFlipSince.Remove(id);
            _legState.Remove(id);
            _legFlipSince.Remove(id);
            _healthyConfirmed.Remove(id);
        }

        internal static void CleanupAll()
        {
            foreach (var kv in _breath)
                if (kv.Value != null) UnityEngine.Object.Destroy(kv.Value.gameObject);
            _breath.Clear();
            _breathOwner.Clear();
            _firstSeen.Clear();
            _windedSince.Clear();
            _blackedState.Clear();
            _blackedFlipSince.Clear();
            _legState.Clear();
            _legFlipSince.Clear();
            _healthyConfirmed.Clear();
            LocalPlayer = null;
            LocalSpeakerId = int.MinValue;
            if (_localHitSrc != null) UnityEngine.Object.Destroy(_localHitSrc.gameObject);
            _localHitSrc = null;
            _nextLocalHit = 0f;
        }

        // Involuntary sounds; every other phrase is muted while the local player is badly hurt.
        internal static bool SuppressLocalCallout(EPhraseTrigger trig)
        {
            if (trig == EPhraseTrigger.OnBeingHurt || trig == EPhraseTrigger.OnAgony ||
                trig == EPhraseTrigger.OnDeath || trig == EPhraseTrigger.OnBreath) return false;
            var p = LocalPlayer;
            if (p == null) return false;
            return (_breath.TryGetValue(0, out var s) && s != null && s.isPlaying) || Health.IsInPain(p);
        }

        private static bool IsOutOfStamina(Player p)
        {
            var stam = p.Physical?.Stamina;
            return stam != null && stam.TotalCapacity != null && stam.NormalValue < WindedStaminaFrac;
        }

        // Bypasses the callout-mute hook on purpose.
        private static void HandleLocalHitGrunts(Player p, bool blacked)
        {
            var vel = p.Velocity;
            if (!blacked || new Vector2(vel.x, vel.z).sqrMagnitude <= MovingSqrSpeed) return;
            if (Time.time < _nextLocalHit) return;
            var clip = FindHitClip(p);
            if (clip == null) { _nextLocalHit = Time.time + HitGruntMaxGap; return; }

            if (_localHitSrc == null)
            {
                var go = new GameObject("FemalePMC_HitGrunt");
                go.transform.SetParent(p.gameObject.transform, false);
                _localHitSrc = go.AddComponent<AudioSource>();
                _localHitSrc.spatialBlend = 0f;
                _localHitSrc.playOnAwake = false;
            }
            _localHitSrc.PlayOneShot(clip, HitGruntVolume);
            _nextLocalHit = Time.time + clip.length + UnityEngine.Random.Range(HitGruntMinGap, HitGruntMaxGap);
        }

        private static AudioClip FindHitClip(Player p)
        {
            try
            {
                var banks = p.Speaker?.PhrasesBanks;
                if (banks == null) return null;
                var pool = new List<AudioClip>();
                var cursor = banks.GetEnumerator();
                while (cursor.MoveNext())
                {
                    var clips = cursor.Current.Value?.Clips;
                    if (clips == null) continue;
                    foreach (var tagged in clips)
                    {
                        var ac = tagged?.Clip;
                        // FemalePMC_hit are the self-pain grunts; exclude FemalePMC_enemy_hit.
                        if (ac != null && ac.name.StartsWith(Plugin.VoiceClipPrefix + "hit", StringComparison.OrdinalIgnoreCase))
                            pool.Add(ac);
                    }
                }
                if (pool.Count == 0) return null;
                return pool[UnityEngine.Random.Range(0, pool.Count)];
            }
            catch { return null; }
        }

        private static AudioClip FindBreathClip(Player p, string suffix)
        {
            try
            {
                var banks = p.Speaker?.PhrasesBanks;
                if (banks == null || !banks.ContainsKey(EPhraseTrigger.OnBreath)) return null;
                var clips = banks[EPhraseTrigger.OnBreath]?.Clips;
                if (clips == null) return null;
                foreach (var tagged in clips)
                {
                    var ac = tagged?.Clip;
                    if (ac != null
                        && ac.name.StartsWith(Plugin.VoiceClipPrefix, StringComparison.OrdinalIgnoreCase)
                        && ac.name.IndexOf(suffix, StringComparison.OrdinalIgnoreCase) >= 0)
                        return ac;
                }
                return null;
            }
            catch { return null; }
        }

        internal static bool IsLocalWindedDebounced() =>
            _windedSince.TryGetValue(0, out var ws) && (Time.time - ws) >= WindedDebounce;
    }
}
