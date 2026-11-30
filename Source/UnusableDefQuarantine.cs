using System;
using System.Collections.Generic;
using System.Linq;
using HarmonyLib;
using Verse;

namespace WaylithHotfixes;

internal static class UnusableDefQuarantine
{
    internal const string Name = "unusable def quarantine";

    public static bool Apply()
    {
        GuardReport.Register(Name, true);
        HotfixMod.Harmony.Patch(AccessTools.Method(typeof(RimWorld.DefGenerator), nameof(RimWorld.DefGenerator.GenerateImpliedDefs_PreResolve)),
            prefix: new HarmonyMethod(typeof(UnusableDefQuarantine), nameof(Quarantine)) { priority = Priority.First });
        return true;
    }

    private static void Quarantine(bool hotReload)
    {
        if (hotReload)
        {
            return;
        }
        Drop(DefDatabase<ThingDef>.AllDefsListForReading.Where(d => d.thingClass == null).ToList(), "thingClass");
        Drop(DefDatabase<PawnKindDef>.AllDefsListForReading.Where(d => d.race == null).ToList(), "race");
        Drop(DefDatabase<RimWorld.WorkGiverDef>.AllDefsListForReading.Where(d => d.giverClass == null).ToList(), "giverClass");
    }

    private static void Drop<T>(List<T> defs, string field) where T : Def
    {
        if (defs.Count == 0)
        {
            return;
        }
        var remove = AccessTools.Method(typeof(DefDatabase<T>), "Remove");
        foreach (T def in defs)
        {
            string mod = def.modContentPack?.Name ?? "unknown mod";
            remove.Invoke(null, new object[] { def });
            GuardReport.Note(Name, mod, $"{typeof(T).Name} {def.defName}", $"has no {field} (its parent or type did not load), removed before implied defs are generated");
            Log.Error($"{HotfixMod.Tag} {Name}: {mod} {typeof(T).Name} {def.defName} has no {field}, usually because its ParentName or a type from a missing dependency did not load; removed so it cannot abort loading or new game creation.");
        }
    }
}
