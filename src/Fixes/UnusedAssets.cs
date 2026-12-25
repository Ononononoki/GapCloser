using System;
using BepInEx.Configuration;
using HarmonyLib;
using UnityEngine;

namespace GapCloser.Fixes
{
    // once an hour the game clears unused assets in the middle of play, one freeze of about half a second. here it happens behind
    // the black screen of a teleport, at most every 20 minutes like the game's own clears at a respawn and in bed. who does not
    // teleport gets the hourly one once they stand still for 5 seconds, an hour later at the latest
    internal static class UnusedAssets
    {
        private const string Name = "ClearAssetsOnBlackScreen";
        // the code of Game.CollectResourcesCheckPeriodic and Game.CollectResources on Valheim 1.0.32 (CodeCheck)
        private static readonly string[] CheckedPeriodic = { "53291A35" }, CheckedCollect = { "FE786550" };
        private const double AgainMinutes = 20, HourMinutes = 59, LatestMinutes = 119;
        private const float CalmSeconds = 5f;

        private static ConfigEntry<bool> _enabled;
        private static AccessTools.FieldRef<Game, DateTime> _last;
        private static bool _on, _waits, _loggedBlack;
        private static Vector3 _stoodAt;
        private static float _stirred;

        public static void Apply(Harmony harmony, ConfigFile config)
        {
            _enabled = config.Bind(Sections.Fixes, Name, true,
                "The game's hourly clearing of unused assets, a freeze of about half a second, happens behind the black screen of a teleport or while you stand still.");
            if (!Plugin.GameMatches(Name)) return;
            var periodic = AccessTools.Method(typeof(Game), "CollectResourcesCheckPeriodic", Type.EmptyTypes);
            var collect = AccessTools.Method(typeof(Game), "CollectResources", new[] { typeof(bool) });
            if (AccessTools.Field(typeof(Game), "m_lastCollectResources") == null)
            {
                Plugin.Log.LogWarning($"{Name}: the time of the game's last clearing not found, the fix stays off");
                return;
            }
            if (!Plugin.CodeMatches(Name, periodic, CheckedPeriodic) || !Plugin.CodeMatches(Name, collect, CheckedCollect)) return;
            _last = AccessTools.FieldRefAccess<Game, DateTime>("m_lastCollectResources");
            harmony.Patch(periodic, prefix: new HarmonyMethod(AccessTools.Method(typeof(UnusedAssets), nameof(BeforeHourly))));
            _on = true;
            Plugin.Log.LogInfo($"{Name}: on, unused assets are cleared behind the black screen of a teleport");
        }

        private static double Minutes(Game game) => (DateTime.Now - _last(game)).TotalMinutes;

        // a dedicated server has no player and keeps the game's clock
        private static bool BeforeHourly(Game __instance)
        {
            if (!_enabled.Value || !Player.m_localPlayer) return true;
            double minutes = Minutes(__instance);
            if (minutes < HourMinutes || minutes > LatestMinutes) return true;
            _waits = true;
            _stirred = Time.unscaledTime;
            return false;
        }

        // from the plugin's LateUpdate
        internal static void Frame()
        {
            if (!_on || !_enabled.Value) return;
            var player = Player.m_localPlayer;
            if (!player) return;
            bool black = player.IsTeleporting() && Hud.instance && Hud.instance.m_loadingScreen.alpha > 0.99f;
            if (!black && (!_waits || !Calm(player))) return;
            var game = Game.instance;
            if (!game || Minutes(game) < AgainMinutes) { _waits = false; return; }
            _waits = false;
            game.CollectResources(false);
            if (!black || _loggedBlack) return;
            _loggedBlack = true;
            Plugin.Log.LogInfo($"{Name}: cleared behind the black screen of a teleport, first time this session");
        }

        // no key, no look around and no move for a while, on foot, on a ship or on a cart
        private static bool Calm(Player player)
        {
            var at = player.transform.position;
            if (ZInput.GetMouseDelta() != Vector2.zero || (at - _stoodAt).sqrMagnitude > 0.01f || player.InAttack())
            {
                _stoodAt = at;
                _stirred = Time.unscaledTime;
            }
            return Time.unscaledTime - _stirred > CalmSeconds && (DateTime.Now - ZInput.instance.GetLastInputTimer()).TotalSeconds > CalmSeconds;
        }
    }
}
