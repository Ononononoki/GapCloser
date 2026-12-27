using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using BepInEx;
using BepInEx.Bootstrap;
using BepInEx.Configuration;
using BepInEx.Logging;
using HarmonyLib;
using GapCloser.Fixes;
using UnityEngine;

namespace GapCloser
{
    // fixes for the game and for other mods, each one only where the code it relies on is the checked code, and fast teleports
    [BepInPlugin(ModGuid, ModName, ModVersion)]
    [BepInDependency(AzuCraftyBoxesForgeRecipes.TargetGuid, BepInDependency.DependencyFlags.SoftDependency)]
    [BepInDependency(ValheimPlusProcreation.TargetGuid, BepInDependency.DependencyFlags.SoftDependency)]
    [BepInDependency(ExtraSlotsFindSlot.TargetGuid, BepInDependency.DependencyFlags.SoftDependency)]
    [BepInDependency(ObjectLoadBudget.QueueGuid, BepInDependency.DependencyFlags.SoftDependency)]
    [DefaultExecutionOrder(30000)]
    public class Plugin : BaseUnityPlugin
    {
        public const string ModGuid = "onononoki.GapCloser";
        public const string ModName = "GapCloser";
        public const string ModVersion = "1.3.10";

        // the game versions the fixes of the game's own code were checked against, only for the log: each fix's checks of
        // the game code it relies on decide
        private static readonly string[] CheckedGameVersions = { "1.0.20", "1.0.21", "1.0.30", "1.0.31", "1.0.32" };

        internal static ManualLogSource Log;
        private static ConfigEntry<bool> _force;
        private Harmony _harmony;

        private void Awake()
        {
            Log = Logger;
            MoveOldSettings();
            _force = Config.Bind(Sections.General, "ForceOnUntestedVersions", false,
                "Turns the fixes on also where the game's or another mod's code they rely on changed. At your own risk, the log names each one.");
            _harmony = new Harmony(ModGuid);
            ApplyFix(nameof(AzuCraftyBoxesForgeRecipes), AzuCraftyBoxesForgeRecipes.Apply);
            ApplyFix(nameof(ValheimPlusProcreation), ValheimPlusProcreation.Apply);
            ApplyFix(nameof(TriggerWarningSpam), TriggerWarningSpam.Apply);
            ApplyFix(nameof(RecipeChecks), RecipeChecks.Apply);
            ApplyFix(nameof(WishboneForgeWarning), WishboneForgeWarning.Apply);
            ApplyFix(nameof(DundrImpact), DundrImpact.Apply);
            ApplyFix(nameof(RecipeCleanup), RecipeCleanup.Apply);
            ApplyFix(nameof(ErrorGuards), ErrorGuards.Apply);
            ApplyFix(nameof(AzuCraftyBoxesCraftingList), AzuCraftyBoxesCraftingList.Apply);
            ApplyFix(nameof(PieceParticleCulling), PieceParticleCulling.Apply);
            ApplyFix(nameof(ValheimPlusChestCounts), ValheimPlusChestCounts.Apply);
            ApplyFix(nameof(ValheimPlusSpawnArea), ValheimPlusSpawnArea.Apply);
            ApplyFix(nameof(ExtraSlotsFindSlot), ExtraSlotsFindSlot.Apply);
            ApplyFix(nameof(ExtraSlotsCountItems), ExtraSlotsCountItems.Apply);
            ApplyFix(nameof(AzuCraftyBoxesChestNames), AzuCraftyBoxesChestNames.Apply);
            // the sun shadow setting is bound before occlusion, which hands it its shaders
            ApplyFix(nameof(SunShadows), SunShadows.Apply);
            ApplyFix(nameof(OtherMerger), OtherMerger.Apply);
            ApplyFix(nameof(OcclusionCulling), OcclusionCulling.Apply);
            ApplyFix(nameof(RockSupport), RockSupport.Apply);
            ApplyFix(nameof(ObjectLoadBudget), ObjectLoadBudget.Apply);
            ApplyFix(nameof(ObjectUnloadBudget), ObjectUnloadBudget.Apply);
            ApplyFix(nameof(HiddenLights), HiddenLights.Apply);
            ApplyFix(nameof(PieceBatching), PieceBatching.Apply);
            ApplyFix(nameof(ChestReloadSkip), ChestReloadSkip.Apply);
            ApplyFix(nameof(SmokeOption), SmokeOption.Apply);
            ApplyFix(nameof(RepeatedRenders), RepeatedRenders.Apply);
            ApplyFix(nameof(UnusedAssets), UnusedAssets.Apply);
            ApplyFix(nameof(AzuCraftyBoxesBuildCounts), AzuCraftyBoxesBuildCounts.Apply);
            ApplyFix(nameof(BenchmarkAll), BenchmarkAll.Apply);
        }

        // plugin identities are available after the loader finishes creating the plugins
        private void Start()
        {
            ApplyFix(nameof(FastTeleport), FastTeleport.Apply);
        }

        // the sections before 1.3.0, and where their settings are now
        private static readonly Dictionary<string, string> OldSections = new Dictionary<string, string>
        {
            { "General", Sections.General }, { "Options", Sections.Options }, { "Fixes", Sections.Fixes },
            { "RockSupport", Sections.RockSupport }, { "Debug", Sections.Debug }
        };

        // test and log settings that moved to the debug section, the rock ones with a clearer name
        private static readonly Dictionary<string, string> ToDebug = new Dictionary<string, string>
        {
            { "Fixes.OcclusionCullingKey", "OcclusionCullingKey" },
            { "Fixes.OcclusionCullingBenchmarkKey", "OcclusionCullingBenchmarkKey" },
            { "Fixes.OcclusionCullingLogLines", "OcclusionCullingLogLines" },
            { "Fixes.BenchmarkKey", "BenchmarkKey" },
            { "Fixes.ChestReloadSkipSelfCheck", "ChestReloadSkipSelfCheck" },
            { "Fixes.AzuCraftyBoxesBuildCountsSelfCheck", "AzuCraftyBoxesBuildCountsSelfCheck" },
            { "RockSupport.SelfCheck", "RockSupportSelfCheck" },
            { "RockSupport.LogChecks", "RockSupportLogChecks" }
        };

        // settings of test tools that are not in GapCloser any more
        private static readonly HashSet<string> Dropped = new HashSet<string>
        {
            "Fixes.SmoothPacing", "Fixes.SmoothPacingKey", "Fixes.OpenSkySmoke", "Fixes.ShadowBenchmarkKey"
        };

        // before anything is bound: a value set in an older cfg moves with its setting to the new sections. it runs once,
        // the old lines are gone from the file with the first save
        private void MoveOldSettings()
        {
            var orphans = AccessTools.Property(typeof(ConfigFile), "OrphanedEntries")?.GetValue(Config, null) as Dictionary<ConfigDefinition, string>;
            if (orphans == null)
            {
                Log.LogWarning("the settings of an older version could not be read, they are back at their defaults");
                return;
            }
            int moved = 0, dropped = 0;
            foreach (var old in orphans.Keys.ToList())
            {
                if (!OldSections.TryGetValue(old.Section, out var section)) continue;
                string id = old.Section + "." + old.Key;
                string value = orphans[old];
                orphans.Remove(old);
                if (Dropped.Contains(id))
                {
                    dropped++;
                    continue;
                }
                var now = ToDebug.TryGetValue(id, out var key) ? new ConfigDefinition(Sections.Debug, key) : new ConfigDefinition(section, old.Key);
                if (!orphans.ContainsKey(now)) orphans[now] = value;
                moved++;
            }
            if (moved + dropped > 0) Log.LogInfo($"settings moved to the new sections: {moved} with their values, {dropped} of removed test tools dropped");
        }

        // a fix that can not be patched (possible when forced on an unchecked version) leaves the other fixes working
        private void ApplyFix(string name, Action<Harmony, ConfigFile> apply)
        {
            try
            {
                apply(_harmony, Config);
            }
            catch (Exception e)
            {
                Log.LogError($"{name}: could not be applied ({e.GetType().Name}: {e.Message}), the other fixes still work");
            }
        }

        // runs after every other script of the frame
        private void LateUpdate()
        {
            RecipeChecks.Flush();
            FastTeleport.Frame();
            Benchmark.Frame();
            PieceBatching.Frame();
            OcclusionCulling.Frame();
            HiddenLights.Frame();
            RockSupport.Frame();
            ChestReloadSkip.Frame();
            PieceParticleCulling.Frame();
            UnusedAssets.Frame();
            ConflictScan.Frame();
            BenchmarkAll.Frame();
        }

        // true when the other mod is installed. a version other than the checked ones is only logged: the fix's own checks of
        // the code it relies on decide (CodeMatches, or the places a transpiler counts)
        internal static bool TargetMatches(string fix, string guid, string[] versions)
        {
            if (!Chainloader.PluginInfos.TryGetValue(guid, out var info))
            {
                Log.LogInfo($"{fix}: {guid} is not installed, not needed");
                return false;
            }
            string installed = info.Metadata.Version.ToString();
            if (Array.IndexOf(versions, installed) < 0)
                Log.LogInfo($"{fix}: {guid} {installed} is not a checked version ({string.Join(", ", versions)}), the code the fix relies on decides");
            return true;
        }

        // true when the other mod's method has code the fix was checked against, otherwise logs which method changed
        internal static bool CodeMatches(string fix, MethodBase method, params string[] known)
        {
            string print = CodeCheck.Of(method);
            if (print != null && Array.IndexOf(known, print) >= 0) return true;
            string what = method == null ? "a method" : $"{method.DeclaringType}.{method.Name}";
            if (_force.Value)
            {
                Log.LogWarning($"{fix}: {what} is not the checked code ({print ?? "unreadable"}, checked {string.Join(", ", known)}), forced on by ForceOnUntestedVersions");
                return true;
            }
            Log.LogWarning($"{fix}: {what} is not the checked code ({print ?? "unreadable"}, checked {string.Join(", ", known)}), the fix stays off (ForceOnUntestedVersions turns it on)");
            return false;
        }

        // true when the other mod has the member that does a fix's work, as its newer versions do. the fix is not needed then
        internal static bool DoneByMod(string fix, string guid, Type type, string member)
        {
            if (type == null || type.GetMember(member, AccessTools.all).Length == 0) return false;
            Log.LogInfo($"{fix}: this version of {guid} does it itself, not needed");
            return true;
        }

        // ForceOnUntestedVersions, for a fix with a check of its own (the graphics API)
        internal static bool ForceOnUntested => _force.Value;

        // true on every game version. a version other than the checked ones is only logged: the fix's own checks of the
        // game code it relies on decide (CodeMatches, the places a transpiler counts, the members it reads)
        internal static bool GameMatches(string fix)
        {
            string installed = global::Version.CurrentVersion.ToString();
            if (Array.IndexOf(CheckedGameVersions, installed) < 0)
                Log.LogInfo($"{fix}: Valheim {installed} is not a checked version ({string.Join(", ", CheckedGameVersions)}), the game code the fix relies on decides");
            return true;
        }

        // a type of any loaded dll by its full name. every name is read once: harmony's search goes through all types each time
        private static Dictionary<string, Type> _types;

        internal static Type FindType(string name)
        {
            if (_types == null)
            {
                _types = new Dictionary<string, Type>();
                foreach (var assembly in AccessTools.AllAssemblies())
                    foreach (var type in AccessTools.GetTypesFromAssembly(assembly))
                        if (type.FullName != null && !_types.ContainsKey(type.FullName)) _types[type.FullName] = type;
            }
            return _types.TryGetValue(name, out var found) ? found : AccessTools.TypeByName(name);
        }

        // the change counter of a list: every add and remove moves it, so an unchanged list need not be walked again
        internal static readonly AccessTools.FieldRef<List<Piece>, int> ListVersion = AccessTools.FieldRefAccess<List<Piece>, int>("_version");
    }
}
