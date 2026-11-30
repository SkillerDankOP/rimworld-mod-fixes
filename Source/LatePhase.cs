using System;
using System.Collections.Generic;
using System.Xml;
using HarmonyLib;
using Verse;

namespace WaylithHotfixes;

internal static class LatePhase
{
    private static ModContentPack own;
    private static readonly List<PatchOperation> deferred = new();
    private static readonly List<(string name, Func<bool> fix)> fixes = new();
    private static readonly AccessTools.FieldRef<ModContentPack, List<PatchOperation>> patchesField = AccessTools.FieldRefAccess<ModContentPack, List<PatchOperation>>("patches");
    private static bool ran;

    private static List<PatchOperation> OwnPatches => patchesField(own);

    public static void Install(ModContentPack content, params (string name, Func<bool> fix)[] lateFixes)
    {
        own = content;
        fixes.AddRange(lateFixes);
        var target = AccessTools.Method(typeof(LoadedModManager), nameof(LoadedModManager.ApplyPatches));
        HotfixMod.Harmony.Patch(target,
            prefix: new HarmonyMethod(typeof(LatePhase), nameof(BeforeModPatches)) { priority = Priority.First },
            postfix: new HarmonyMethod(typeof(LatePhase), nameof(AfterModPatches)) { priority = Priority.Last });
    }

    private static void BeforeModPatches()
    {
        if (ran)
        {
            return;
        }
        var applied = new List<string>();
        foreach ((string name, Func<bool> fix) in fixes)
        {
            if (HotfixMod.Run(name, fix))
            {
                applied.Add(name);
            }
        }
        Log.Message($"{HotfixMod.Tag} applied after all mod constructors: {(applied.Count == 0 ? "nothing" : string.Join(", ", applied))}");
        deferred.AddRange(own.Patches);
        OwnPatches.Clear();
    }

    private static void AfterModPatches(XmlDocument xmlDoc)
    {
        if (ran)
        {
            return;
        }
        ran = true;
        foreach (PatchOperation operation in deferred)
        {
            try
            {
                operation.Apply(xmlDoc);
            }
            catch (Exception e)
            {
                Log.Error($"{HotfixMod.Tag} XML repair {operation.sourceFile} failed: {e}");
            }
        }
        OwnPatches.AddRange(deferred);
        Log.Message($"{HotfixMod.Tag} applied {deferred.Count} XML repairs after all mod patches");
    }
}
