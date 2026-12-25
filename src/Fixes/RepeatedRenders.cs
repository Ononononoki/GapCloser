using System;
using System.Collections.Generic;
using BepInEx.Configuration;
using HarmonyLib;
using UnityEngine;

namespace GapCloser.Fixes
{
    // two pictures the game draws again and again, each one long frame near a big base: the reflections every 3 seconds (20 to 50 ms
    // for the side that looks at the base) and what lies under the open sky every second (6 to 14 ms, so rain and snow stop at
    // roofs). both show the same as before while the player stays in place, so there they rest. moving, building and a change of
    // the weather draw them on the game's own clock
    internal static class RepeatedRenders
    {
        private const string Name = "SkipRepeatedRenders";
        // the code of ReflectionUpdate.Update and DepthCamera.RenderDepth on Valheim 1.0.32 (CodeCheck)
        private static readonly string[] CheckedReflection = { "7487F244" }, CheckedDepth = { "6D9DF22D" };
        // how far the player goes before the next picture, and how long one lasts in place
        private const float ReflectionMeters = 2f, ReflectionSeconds = 12f;
        private const float DepthMeters = 5f, DepthHeight = 3f, DepthSeconds = 10f;

        private static ConfigEntry<bool> _enabled;
        private static AccessTools.FieldRef<ReflectionUpdate, float> _timer;
        private static List<Piece> _all;
        private static Vector3 _reflectionAt, _depthAt;
        private static float _reflectionTime = float.NegativeInfinity, _depthTime = float.NegativeInfinity;
        private static string _weather;
        private static int _pieces;

        public static void Apply(Harmony harmony, ConfigFile config)
        {
            _enabled = config.Bind(Sections.Fixes, Name, true,
                "While you stay in one place the game's reflections are drawn every 12 seconds instead of every 3, and its look from above for rain and snow every 10 seconds instead of every second. Near a big base each of them makes one long frame. Moving, building and a change of the weather draw them as before.");
            if (!Plugin.GameMatches(Name)) return;
            var update = AccessTools.Method(typeof(ReflectionUpdate), "Update", Type.EmptyTypes);
            var start = AccessTools.Method(typeof(ReflectionUpdate), "UpdateReflection", Type.EmptyTypes);
            var depth = AccessTools.Method(typeof(DepthCamera), "RenderDepth", Type.EmptyTypes);
            if (update == null || start == null || depth == null || AccessTools.Field(typeof(ReflectionUpdate), "m_updateTimer") == null)
            {
                Plugin.Log.LogWarning($"{Name}: the game's reflection update or depth camera not found, the fix stays off");
                return;
            }
            if (Plugin.CodeMatches(Name, update, CheckedReflection))
            {
                _timer = AccessTools.FieldRefAccess<ReflectionUpdate, float>("m_updateTimer");
                harmony.Patch(update, prefix: new HarmonyMethod(AccessTools.Method(typeof(RepeatedRenders), nameof(BeforeReflections))));
                harmony.Patch(start, postfix: new HarmonyMethod(AccessTools.Method(typeof(RepeatedRenders), nameof(ReflectionStarts))));
            }
            // the list of all building pieces, it counts every one that comes or goes
            _all = AccessTools.Field(typeof(Piece), "s_allPieces")?.GetValue(null) as List<Piece>;
            if (_all != null && Plugin.CodeMatches(Name, depth, CheckedDepth))
                harmony.Patch(depth, prefix: new HarmonyMethod(AccessTools.Method(typeof(RepeatedRenders), nameof(BeforeDepth))));
            Plugin.Log.LogInfo($"{Name}: on, reflections and the look from above rest while you stay in place");
        }

        // holds the game's clock right before its next picture. the blend from the last one is over by then, so the finished
        // picture just stays. another mod that wants one now sets the clock to infinity (ValheimCommunityPatch after a teleport)
        private static void BeforeReflections(ReflectionUpdate __instance)
        {
            if (!_enabled.Value || !ZNet.instance) return;
            ref float timer = ref _timer(__instance);
            float step = Time.deltaTime;
            if (timer + step <= __instance.m_interval || float.IsInfinity(timer)) return;
            if (Time.time - _reflectionTime >= ReflectionSeconds || Weather() != _weather
                || (ZNet.instance.GetReferencePosition() - _reflectionAt).sqrMagnitude > ReflectionMeters * ReflectionMeters) return;
            timer = __instance.m_interval - step - 0.001f;
        }

        private static void ReflectionStarts()
        {
            _reflectionTime = Time.time;
            _reflectionAt = ZNet.instance.GetReferencePosition();
            _weather = Weather();
        }

        private static string Weather() => EnvMan.instance ? EnvMan.instance.GetCurrentEnvironment()?.m_name : null;

        // the picture covers 50 m around its middle and stays where it was drawn in the world, so it holds for a few steps
        private static bool BeforeDepth()
        {
            if (!_enabled.Value || !Player.m_localPlayer) return true;
            var at = Player.m_localPlayer.transform.position;
            int pieces = Plugin.ListVersion(_all);
            float x = at.x - _depthAt.x, z = at.z - _depthAt.z;
            if (Time.time - _depthTime < DepthSeconds && pieces == _pieces && x * x + z * z < DepthMeters * DepthMeters && Mathf.Abs(at.y - _depthAt.y) < DepthHeight) return false;
            _depthTime = Time.time;
            _depthAt = at;
            _pieces = pieces;
            return true;
        }
    }
}
