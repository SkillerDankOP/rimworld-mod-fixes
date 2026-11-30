using System;
using System.Collections.Generic;
using System.Reflection;
using System.Reflection.Emit;
using HarmonyLib;
using UnityEngine;

namespace WaylithHotfixes;

internal static class GrowthVatsDebugLogFix
{
    public static bool Apply()
    {
        Type type = AccessTools.TypeByName("GrowthVatsOverclocked.ClassExtensions.ClassExtension_Pawn_AgeTracker");
        MethodInfo postfix = type == null ? null : AccessTools.Method(type, "BirthdayBiological_Postfix");
        if (postfix == null)
        {
            return false;
        }
        HotfixMod.Harmony.Patch(postfix, transpiler: new HarmonyMethod(typeof(GrowthVatsDebugLogFix), nameof(Transpiler)));
        return true;
    }

    private static IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> instructions)
    {
        return new CodeMatcher(instructions)
            .MatchStartForward(
                new CodeMatch(OpCodes.Ldstr, "testing patch"),
                new CodeMatch(OpCodes.Call, AccessTools.Method(typeof(Debug), nameof(Debug.LogWarning), new[] { typeof(object) })))
            .ThrowIfInvalid("Growth Vats Overclocked debug log not found")
            .RemoveInstructions(2)
            .InstructionEnumeration();
    }
}
