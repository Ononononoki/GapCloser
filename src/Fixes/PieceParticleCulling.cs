using System.Collections.Generic;
using BepInEx.Configuration;
using HarmonyLib;
using UnityEngine;

namespace GapCloser.Fixes
{
    // about half the particle systems of building pieces (fires, ovens, portals) keep simulating when no camera sees them, the
    // others pause and catch up when seen again. the game's look from above (every second) and its reflections (every 3) see the
    // whole base, so near a big one all its fires caught up at once: a frame of 10 to 50 ms each time. here a looping effect
    // catches up once, when it is first seen. from then on it rests off screen and goes on where it stopped. only the effects
    // change, lights are separate and not touched
    internal static class PieceParticleCulling
    {
        private const string Name = "PieceParticleCulling";
        // a piece this old was seen from above at least once, so its effects are in full swing
        private const float SettleSeconds = 5f;
        // effects looked at in one frame
        private const int PerFrame = 20;

        private static AccessTools.FieldRef<Piece, ZNetView> _view;
        // the prefabs with looping effects, by their hash
        private static readonly HashSet<int> Looping = new HashSet<int>();
        private static readonly List<ParticleSystem> Found = new List<ParticleSystem>();
        // effects that still catch up, and from when on they may rest
        private static readonly List<KeyValuePair<ParticleSystem, float>> Settling = new List<KeyValuePair<ParticleSystem, float>>();
        private static int _next;

        public static void Apply(Harmony harmony, ConfigFile config)
        {
            var enabled = config.Bind(Sections.Fixes, Name, true,
                "Fire, smoke and portal effects of buildings pause while no camera sees them and go on when seen.");
            if (!enabled.Value || !Plugin.GameMatches(Name)) return;
            // after every other mod has added its prefabs to the scene's list
            harmony.Patch(AccessTools.Method(typeof(ZNetScene), "Awake"),
                postfix: new HarmonyMethod(AccessTools.Method(typeof(PieceParticleCulling), nameof(SetPrefabs))) { priority = Priority.Last });
            if (AccessTools.Field(typeof(Piece), "m_nview") != null)
            {
                _view = AccessTools.FieldRefAccess<Piece, ZNetView>("m_nview");
                harmony.Patch(AccessTools.Method(typeof(Piece), "Awake"), postfix: new HarmonyMethod(AccessTools.Method(typeof(PieceParticleCulling), nameof(NewPiece))));
            }
            else Plugin.Log.LogWarning($"{Name}: a piece's network view not found, effects catch up each time they are seen");
            Plugin.Log.LogInfo($"{Name}: on");
        }

        private static void SetPrefabs(ZNetScene __instance)
        {
            int systems = 0, pieces = 0;
            Looping.Clear();
            Settling.Clear();
            foreach (var prefab in __instance.m_prefabs)
            {
                if (prefab == null || prefab.GetComponent<Piece>() == null) continue;
                bool changed = false, looping = false;
                foreach (var system in prefab.GetComponentsInChildren<ParticleSystem>(true))
                {
                    var main = system.main;
                    if (main.cullingMode == ParticleSystemCullingMode.AlwaysSimulate)
                    {
                        main.cullingMode = ParticleSystemCullingMode.PauseAndCatchup;
                        systems++;
                        changed = true;
                    }
                    if (CatchesUp(main)) looping = true;
                }
                if (changed) pieces++;
                // a ship or a cart moves on while nobody looks, its trail has to catch up
                if (looping && prefab.GetComponentInChildren<Rigidbody>(true) == null) Looping.Add(prefab.name.GetStableHashCode());
            }
            Plugin.Log.LogInfo($"{Name}: {systems} particle systems on {pieces} building pieces now pause off screen, {Looping.Count} pieces have looping ones");
        }

        private static bool CatchesUp(ParticleSystem.MainModule main) =>
            main.loop && (main.cullingMode == ParticleSystemCullingMode.PauseAndCatchup || main.cullingMode == ParticleSystemCullingMode.Automatic);

        private static void NewPiece(Piece __instance)
        {
            var view = _view(__instance);
            if (!view || !view.IsValid() || !Looping.Contains(view.GetZDO().GetPrefab())) return;
            __instance.GetComponentsInChildren(true, Found);
            foreach (var system in Found)
                if (CatchesUp(system.main)) Settling.Add(new KeyValuePair<ParticleSystem, float>(system, Time.time + SettleSeconds));
        }

        // from the plugin's LateUpdate: an effect that ran once does not need to catch up any more. one that never ran (an unlit
        // fire, not seen yet) stays in the list
        internal static void Frame()
        {
            for (int n = Mathf.Min(PerFrame, Settling.Count); n > 0; n--)
            {
                if (_next >= Settling.Count) _next = 0;
                var system = Settling[_next].Key;
                if (system)
                {
                    if (Time.time < Settling[_next].Value || system.time <= 0f) { _next++; continue; }
                    var main = system.main;
                    main.cullingMode = ParticleSystemCullingMode.Pause;
                }
                Settling[_next] = Settling[Settling.Count - 1];
                Settling.RemoveAt(Settling.Count - 1);
            }
        }
    }
}
