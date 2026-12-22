using System;
using EFT;
using UnityEngine;

namespace FemalePMCSoundPatch
{
    // WTT CommonLib did this on 4.1: the game only knows voice bundles listed in this table.
    internal static class VoiceRegistry
    {
        private const string VoiceName = "FemalePMC";
        private const string BundlePath = "voices/FemalePMC/femaleusec_voice.bundle";

        private static bool _done;
        private static float _nextTry;

        internal static void Tick()
        {
            if (_done || Time.realtimeSinceStartup < _nextTry) return;
            _nextTry = Time.realtimeSinceStartup + 1f;
            try
            {
                var paths = InGameBundles._phrasesPaths;
                if (paths == null) return;
                paths[VoiceName] = BundlePath;
                _done = true;
                Plugin.L.LogInfo("Voice bundle path registered.");
            }
            catch (Exception e) { Plugin.L.LogError("[Voice] " + e); _nextTry += 30f; }
        }
    }
}
