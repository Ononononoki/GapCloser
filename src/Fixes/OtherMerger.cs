using System;
using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using BepInEx.Bootstrap;
using BepInEx.Configuration;
using HarmonyLib;
using UnityEngine;

namespace GapCloser.Fixes
{
    // ValheimCommunityPatch 0.46.0 and later draws building pieces as merged meshes of its own (Building Render Batching)
    // and copies each renderer's shadow mode when it builds a cell. a piece OcclusionCulling had hidden at that moment was
    // baked as shadows only and stayed out of view. while its setting is on: every piece of a cell gets its own renderer
    // settings back right before the cell is read, OcclusionCulling tests and hides the merged meshes like pieces, and
    // PieceBatching stands down (two mods never merge the same pieces). where its code is not the checked code,
    // OcclusionCulling leaves the pieces alone instead
    internal static class OtherMerger
    {
        private const string Name = "OtherMerger";
        internal const string Guid = "MidnightsFX.ValheimCommunityPatch";
        private const string Section = "Client config";
        private const string Key = "Building Render Batching";
        private const string MergeType = "ValheimCommunityPatch.PieceMerge";
        private const string CellType = "ValheimCommunityPatch.PieceCell";
        private const string EntryType = "ValheimCommunityPatch.PieceEntry";
        // the code of PieceMerge.Snapshot on ValheimCommunityPatch 0.46.0 (CodeCheck), the one place it reads shadow modes
        private static readonly string[] CheckedCode = { "FDF90FF9" };

        private static Harmony _harmony;
        private static bool _looked, _was, _hooked, _blind, _loggedRestore, _loggedMeshes;
        private static ConfigEntry<bool> _setting;
        private static FieldInfo _pieces, _wear, _rootField;
        private static object _merge;
        private static GameObject _root;
        private static readonly List<MeshRenderer> Found = new List<MeshRenderer>();

        public static void Apply(Harmony harmony, ConfigFile config)
        {
            _harmony = harmony;
            Look();
        }

        // true while the other mod's merger is switched on (its setting can change while playing)
        internal static bool On
        {
            get
            {
                if (!_looked) Look();
                bool on = _blind || (_setting != null && _setting.Value);
                if (on == _was) return on;
                _was = on;
                Plugin.Log.LogInfo($"{Name}: ValheimCommunityPatch's '{Key}' is {(on ? "on" : "off")} at {DateTime.Now:HH:mm:ss}, PieceBatching {(on ? "stands down" : "works again")}, OcclusionCulling {(!on ? "works on its own" : _hooked ? "hides beside it" : "leaves the pieces alone")}");
                return on;
            }
        }

        // true while OcclusionCulling must not change a piece's renderers: the other merger is on and can not be told
        // to read them clean
        internal static bool PiecesOff => On && !_hooked;

        private static void Look()
        {
            if (!Chainloader.PluginInfos.TryGetValue(Guid, out var info))
            {
                _looked = true;
                return;
            }
            // the other plugin has not started yet: look again at the next call
            if (info.Instance == null || _harmony == null) return;
            _looked = true;
            var assembly = info.Instance.GetType().Assembly;
            var merge = assembly.GetType(MergeType);
            // a version before its merger
            if (merge == null) return;
            if (!info.Instance.Config.TryGetEntry(Section, Key, out _setting) || _setting == null)
            {
                // its merger is there but can not be asked: it counts as on, and the pieces are left alone
                _blind = true;
                Plugin.Log.LogWarning($"{Name}: ValheimCommunityPatch {info.Metadata.Version} has a building merger but no '{Key}' setting, PieceBatching stands down and OcclusionCulling leaves the pieces alone");
                return;
            }
            var cell = assembly.GetType(CellType);
            var entry = assembly.GetType(EntryType);
            var snapshot = AccessTools.Method(merge, "Snapshot");
            _pieces = cell != null ? AccessTools.Field(cell, "Pieces") : null;
            _wear = entry != null ? AccessTools.Field(entry, "W") : null;
            _rootField = AccessTools.Field(merge, "_root");
            bool shape = snapshot != null && !snapshot.IsStatic && snapshot.GetParameters().Length == 1 && snapshot.GetParameters()[0].ParameterType == cell
                && _pieces != null && typeof(IEnumerable).IsAssignableFrom(_pieces.FieldType) && _wear != null && _wear.FieldType == typeof(WearNTear)
                && _rootField != null && _rootField.FieldType == typeof(GameObject);
            if (!shape)
                Plugin.Log.LogWarning($"{Name}: ValheimCommunityPatch {info.Metadata.Version}'s merger does not look as checked, OcclusionCulling leaves the pieces alone while '{Key}' is on");
            else if (Plugin.CodeMatches(Name, snapshot, CheckedCode))
            {
                _harmony.Patch(snapshot, prefix: new HarmonyMethod(AccessTools.Method(typeof(OtherMerger), nameof(BeforeSnapshot))));
                _hooked = true;
                Plugin.Log.LogInfo($"{Name}: on for ValheimCommunityPatch {info.Metadata.Version}, pieces get their own renderer settings back before it reads a cell, its merged meshes are tested like pieces");
            }
        }

        // right before the other merger reads a cell's renderers: what OcclusionCulling changed on its pieces goes back
        private static void BeforeSnapshot(object __instance, object __0)
        {
            try
            {
                _merge = __instance;
                int restored = 0;
                if (__0 != null && _pieces.GetValue(__0) is IEnumerable entries)
                {
                    foreach (var entry in entries)
                    {
                        var wear = entry != null ? _wear.GetValue(entry) as WearNTear : null;
                        if (wear == null) continue;
                        if (OcclusionCulling.Restore(wear.GetComponent<Piece>())) restored++;
                    }
                }
                else restored = OcclusionCulling.RestoreAll();
                if (_loggedRestore || restored == 0) return;
                _loggedRestore = true;
                Plugin.Log.LogInfo($"{Name}: {restored} hidden pieces got their renderer settings back before ValheimCommunityPatch read their cell, first time this session");
            }
            catch (Exception e)
            {
                // never into the other mod's code: everything back, and the pieces are left alone from here on
                _hooked = false;
                OcclusionCulling.RestoreAll();
                Plugin.Log.LogWarning($"{Name}: putting pieces back failed ({e.GetType().Name}: {e.Message}), OcclusionCulling leaves the pieces alone while '{Key}' is on");
            }
        }

        // once a second with OcclusionCulling's list: the other merger's meshes are tested and hidden like pieces
        internal static void AddMeshes()
        {
            if (!_hooked || !On) return;
            if (_root == null)
            {
                if (_merge == null) return;
                _root = _rootField.GetValue(_merge) as GameObject;
                if (_root == null) return;
            }
            _root.GetComponentsInChildren(false, Found);
            int added = 0;
            foreach (var renderer in Found)
                if (OcclusionCulling.AddBatch(renderer)) added++;
            Found.Clear();
            if (_loggedMeshes || added == 0) return;
            _loggedMeshes = true;
            Plugin.Log.LogInfo($"{Name}: {added} merged meshes of ValheimCommunityPatch are tested like pieces now, first time this session");
        }
    }
}
