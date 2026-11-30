using System;
using System.Linq;
using System.Reflection;
using HarmonyLib;
using RimWorld;

namespace WaylithHotfixes;

internal static class LovinConflictFix
{
    public static bool Apply()
    {
        Type anomalyPatch = AccessTools.TypeByName("AnomalyPatch.CreepJoinerLove.Patch_Pawn_RelationsTracker");
        if (AccessTools.TypeByName("AlienRace.HarmonyPatches") == null || anomalyPatch == null)
        {
            return false;
        }
        MethodInfo original = AccessTools.Method(typeof(Pawn_RelationsTracker), nameof(Pawn_RelationsTracker.SecondaryLovinChanceFactor));
        MethodInfo transpiler = AccessTools.Method(anomalyPatch, "Transpiler");
        if (Harmony.GetPatchInfo(original)?.Transpilers.Any(p => p.PatchMethod == transpiler) != true)
        {
            return false;
        }
        HotfixMod.Harmony.Unpatch(original, transpiler);
        return true;
    }
}
