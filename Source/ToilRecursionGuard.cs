using System;
using HarmonyLib;
using Verse;
using Verse.AI;

namespace WaylithHotfixes;

internal static class ToilRecursionGuard
{
    private const int MaxDepth = 40;
    [ThreadStatic] private static int depth;

    public static bool Apply()
    {
        HotfixMod.Harmony.Patch(AccessTools.Method(typeof(JobDriver), "TryActuallyStartNextToil"),
            prefix: new HarmonyMethod(typeof(ToilRecursionGuard), nameof(Enter)) { priority = Priority.First },
            finalizer: new HarmonyMethod(typeof(ToilRecursionGuard), nameof(Leave)));
        return true;
    }

    private static bool Enter(JobDriver __instance, ref bool __state)
    {
        __state = true;
        if (++depth <= MaxDepth)
        {
            return true;
        }
        Pawn pawn = __instance.pawn;
        Log.WarningOnce($"{HotfixMod.Tag} {pawn} restarted toils of {__instance.job} {MaxDepth} times within one call; ending the job instead of overflowing the stack.",
            (pawn?.thingIDNumber ?? 0) ^ (__instance.job?.def?.shortHash ?? 0) ^ 0x7A11);
        if (pawn?.jobs != null && pawn.CurJob == __instance.job)
        {
            pawn.jobs.EndCurrentJob(JobCondition.Incompletable, startNewJob: false);
        }
        return false;
    }

    private static Exception Leave(Exception __exception, bool __state)
    {
        if (__state)
        {
            depth--;
        }
        return __exception;
    }
}
