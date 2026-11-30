using System;
using System.Collections.Generic;
using System.Reflection;
using HarmonyLib;
using RimWorld.Planet;
using Verse;

namespace WaylithHotfixes;

internal static class CloseSettlementsFix
{
    private const string HarmonyId = "Bar0th.CloseSettlements";
    private static Func<IEnumerable<TaggedString>, PlanetTile, Building, IEnumerable<TaggedString>> filter;

    public static bool Apply()
    {
        Type broken = AccessTools.TypeByName("CloseSettlements.Patch_FilterGravshipProximityWarning");
        if (broken == null)
        {
            return false;
        }
        filter = AccessTools.Method(broken, "Postfix").CreateDelegate<Func<IEnumerable<TaggedString>, PlanetTile, Building, IEnumerable<TaggedString>>>();
        var harmony = new Harmony(HarmonyId);
        harmony.UnpatchAll(HarmonyId);
        foreach (Type type in AccessTools.GetTypesFromAssembly(broken.Assembly))
        {
            if (type == broken || !type.IsDefined(typeof(HarmonyPatch), false))
            {
                continue;
            }
            try
            {
                harmony.CreateClassProcessor(type).Patch();
            }
            catch (Exception e)
            {
                Log.Warning($"{HotfixMod.Tag} Close Settlements patch {type.Name} still fails: {e.InnerException?.Message ?? e.Message}");
            }
        }
        harmony.Patch(AccessTools.Method(typeof(SettlementProximityGoodwillUtility), "GetConfirmationDescriptions"),
            postfix: new HarmonyMethod(typeof(CloseSettlementsFix), nameof(FilterPostfix)));
        return true;
    }

    private static IEnumerable<TaggedString> FilterPostfix(IEnumerable<TaggedString> __result, PlanetTile tile)
    {
        return filter(__result, tile, null);
    }
}
