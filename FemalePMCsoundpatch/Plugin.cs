using System;
using BepInEx;
using BepInEx.Logging;
using BepInEx.Unity.IL2CPP;
using HarmonyLib;
using Il2CppInterop.Runtime.Injection;
using UnityEngine;

namespace FemalePMCSoundPatch
{
    [BepInPlugin("com.20fpsguy.femalepmcvoice", "Female PMC Voice", "2.0.0")]
    public class Plugin : BasePlugin
    {
        internal static ManualLogSource L;
        internal const string VoiceClipPrefix = "FemalePMC_";

        public override void Load()
        {
            L = base.Log;
            ClassInjector.RegisterTypeInIl2Cpp<Driver>();
            var go = new GameObject("FemalePMCVoice");
            UnityEngine.Object.DontDestroyOnLoad(go);
            go.hideFlags = HideFlags.HideAndDontSave;
            go.AddComponent<Driver>();

            var harmony = new Harmony("com.20fpsguy.femalepmcvoice.patches");
            foreach (var patch in new[] { typeof(GameStartedPatch), typeof(SpeakPatch), typeof(DeathScreamPatch), typeof(OtherPlayerBreathPatch) })
            {
                try { harmony.CreateClassProcessor(patch).Patch(); }
                catch (Exception e) { L.LogWarning($"{patch.Name} skipped: {e.Message}"); }
            }
            L.LogInfo("Female PMC voice fixes loaded.");
        }
    }

    public class Driver : MonoBehaviour
    {
        public Driver(IntPtr ptr) : base(ptr) { }

        private void Update()
        {
            VoiceRegistry.Tick();
            DeathScream.Tick();
            Breath.Tick();
        }
    }
}
