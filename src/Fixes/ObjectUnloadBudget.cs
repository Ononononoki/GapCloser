using System;
using System.Collections.Generic;
using System.Reflection;
using System.Reflection.Emit;
using BepInEx.Configuration;
using HarmonyLib;

namespace GapCloser.Fixes
{
    // every 64 m the game lets go of the zones that are out of range now (ZNetScene.RemoveObjects, 30 times a second), all
    // objects of a pass in one frame: near a big base 1000 and more, 40 ms and longer. outside the loading screen a pass
    // takes only a few of them here, the next passes find the rest again. ValheimCommunityPatch has a loop of its own that
    // takes 250 a pass (10 ms), so the same limit goes on its list
    internal static class ObjectUnloadBudget
    {
        private const string Name = "ObjectUnloadBudget";
        // a huge backlog goes faster: at most this many passes for all of it (about 2 seconds)
        private const int MaxPasses = 60;
        private const string PassType = "ValheimCommunityPatch.Patches.Performance.ZoneDiffRemovalPatch";
        // the code of its RemoveObjectsPrefix (fills the list new every pass) and Execute (unloads the list) on
        // ValheimCommunityPatch 0.39.1 to 0.51.0 and 0.52.0 to 0.52.1 (CodeCheck)
        private static readonly string[] CheckedFill = { "C6187CFA" }, CheckedUnload = { "3D12AF28", "0D2A9AF8" };

        private static ConfigEntry<int> _perPass;
        private static Func<ZNetScene, bool> _inLoadingScreen;
        private static List<ZNetView> _theirs;
        private static bool _patched, _loggedCut;

        public static void Apply(Harmony harmony, ConfigFile config)
        {
            _perPass = config.Bind(Sections.Fixes, Name, 60,
                "How many far objects the game lets go of at once while you travel, 30 times a second, so leaving a big base makes no long frames. 0 is the game's own way, all at once.");
            if (_perPass.Value <= 0 || !Plugin.GameMatches(Name)) return;
            var remove = AccessTools.Method(typeof(ZNetScene), "RemoveObjects");
            var loading = AccessTools.Method(typeof(ZNetScene), "InLoadingScreen");
            if (remove == null || loading == null)
            {
                Plugin.Log.LogWarning($"{Name}: the game's object unloading did not look as checked, off");
                return;
            }
            _inLoadingScreen = AccessTools.MethodDelegate<Func<ZNetScene, bool>>(loading);
            _patched = true;
            harmony.Patch(remove, transpiler: new HarmonyMethod(AccessTools.Method(typeof(ObjectUnloadBudget), nameof(Transpiler))));
            if (_patched) Plugin.Log.LogInfo($"{Name}: on, {_perPass.Value} objects a pass outside the loading screen");
            ApplyTheirs(harmony);
        }

        // ValheimCommunityPatch's prefix on RemoveObjects unloads the objects itself and skips the game's loop
        private static void ApplyTheirs(Harmony harmony)
        {
            var type = BepInEx.Bootstrap.Chainloader.PluginInfos.ContainsKey(ObjectLoadBudget.QueueGuid) ? Plugin.FindType(PassType) : null;
            // not installed, or a version before its own loop
            if (type == null) return;
            var fill = AccessTools.Method(type, "RemoveObjectsPrefix");
            var unload = AccessTools.Method(type, "Execute");
            _theirs = AccessTools.Field(type, "Removed")?.GetValue(null) as List<ZNetView>;
            if (fill == null || unload == null || _theirs == null)
            {
                Plugin.Log.LogInfo($"{Name}: ValheimCommunityPatch's own unloading does not look as checked, it keeps its own pace");
                return;
            }
            if (!Plugin.CodeMatches(Name, fill, CheckedFill) || !Plugin.CodeMatches(Name, unload, CheckedUnload)) return;
            harmony.Patch(unload, prefix: new HarmonyMethod(AccessTools.Method(typeof(ObjectUnloadBudget), nameof(BeforeTheirs))));
            Plugin.Log.LogInfo($"{Name}: also on ValheimCommunityPatch's own unloading (it replaces the game's loop)");
        }

        // its list holds everything out of range and is filled new every pass, so what is cut off here comes again
        private static void BeforeTheirs()
        {
            int take = Limit(_theirs.Count);
            if (take < _theirs.Count) _theirs.RemoveRange(take, _theirs.Count - take);
        }

        // the game's loop goes on while i < m_tempRemoved.Count
        internal static int Count(List<ZNetView> removed) => Limit(removed.Count);

        private static int Limit(int waiting)
        {
            int take = Take(waiting, _perPass.Value);
            if (take >= waiting || _inLoadingScreen(ZNetScene.instance)) return waiting;
            if (!_loggedCut)
            {
                _loggedCut = true;
                Plugin.Log.LogInfo($"{Name}: {take} of {waiting} far objects unloaded, the rest follow in the next passes, first time this session");
            }
            return take;
        }

        internal static int Take(int waiting, int perPass) => perPass <= 0 ? waiting : Math.Min(waiting, Math.Max(perPass, waiting / MaxPasses));

        // the one read of the list's count, in the check of the unloading loop: get_Count becomes Count
        private static IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> instructions)
        {
            var list = new List<CodeInstruction>(instructions);
            var count = AccessTools.PropertyGetter(typeof(List<ZNetView>), nameof(List<ZNetView>.Count));
            int at = -1, found = 0;
            for (int i = 1; i < list.Count - 1; i++)
                if (list[i].Calls(count) && list[i - 1].operand is FieldInfo field && field.Name == "m_tempRemoved" &&
                    (list[i + 1].opcode == OpCodes.Blt_S || list[i + 1].opcode == OpCodes.Blt))
                {
                    at = i;
                    found++;
                }
            if (found != 1)
            {
                Plugin.Log.LogWarning($"{Name}: the game's unloading loop has {found} checks of its list where 1 was checked, left as it is");
                _patched = false;
                return list;
            }
            list[at].opcode = OpCodes.Call;
            list[at].operand = AccessTools.Method(typeof(ObjectUnloadBudget), nameof(Count));
            return list;
        }
    }
}
