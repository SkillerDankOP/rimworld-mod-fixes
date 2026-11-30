using System;
using HarmonyLib;
using RimWorld;
using Verse;

namespace WaylithHotfixes;

internal static class RepeatableResearchFix
{
    public static bool Apply()
    {
        Type statPart = AccessTools.TypeByName("RepeatableResearch.StatPart_RepeatableResearch");
        if (statPart == null)
        {
            return false;
        }
        HotfixMod.Harmony.Patch(AccessTools.Method(statPart, "TransformValue"), prefix: new HarmonyMethod(typeof(RepeatableResearchFix), nameof(SkipTransform)));
        HotfixMod.Harmony.Patch(AccessTools.Method(statPart, "ExplanationPart"), prefix: new HarmonyMethod(typeof(RepeatableResearchFix), nameof(SkipExplanation)));
        return true;
    }

    private static bool NeedsPlayerFaction(StatRequest req)
    {
        try
        {
            return req.HasThing && req.Thing is Pawn && Current.Game?.World?.factionManager?.OfPlayer == null;
        }
        catch (Exception)
        {
            return false;
        }
    }

    private static bool SkipTransform(StatRequest req)
    {
        return !NeedsPlayerFaction(req);
    }

    private static bool SkipExplanation(StatRequest req, ref string __result)
    {
        if (!NeedsPlayerFaction(req))
        {
            return true;
        }
        __result = null;
        return false;
    }
}
