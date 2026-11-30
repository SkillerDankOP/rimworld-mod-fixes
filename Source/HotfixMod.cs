using System;
using System.Collections.Generic;
using HarmonyLib;
using Verse;

namespace WaylithHotfixes;

public class HotfixMod : Mod
{
    internal const string Tag = "[Mod Fixes]";
    internal static readonly Harmony Harmony = new("skillerdankop.modfixes");

    public HotfixMod(ModContentPack content) : base(content)
    {
        ErrorGate.Install();
        ErrorGate.InstallReport();
        var applied = new List<string>();
        foreach ((string name, Func<bool> fix) in new (string, Func<bool>)[]
        {
            (AssemblyVersionBinding.Name, AssemblyVersionBinding.Apply),
            (LoadAbortGuards.DefOfName, LoadAbortGuards.Apply),
            (PatchClassIsolation.Name, PatchClassIsolation.Apply),
            (HeadlessInputGuard.Name, HeadlessInputGuard.Apply),
            (DanglingReferenceRepair.Name, DanglingReferenceRepair.Apply),
            (UnusableDefQuarantine.Name, UnusableDefQuarantine.Apply),
            ("Better Stacktraces", StackTraceFix.Apply),
            ("Graphics Settings+ pack textures", GraphicsSettingsFix.Apply),
            ("invalid DDS fallback", DdsFallback.Apply),
            ("engine allocation warnings at shutdown", AllocationWarningMute.Apply),
            ("Repeatable Research before player faction", RepeatableResearchFix.Apply),
            ("Map Mode Framework ReGrowth layer", MapModeFix.Apply),
            (MapModeFix.ShutdownName, MapModeFix.ApplyShutdown),
            ("unreadable XML patch guard", PatchFileGuardFix.Apply),
            ("Growth Vats debug log", GrowthVatsDebugLogFix.Apply),
            ("toil restart recursion guard", ToilRecursionGuard.Apply),
            (ResearchLayoutFix.Name, ResearchLayoutFix.Apply),
        })
        {
            if (Run(name, fix))
            {
                applied.Add(name);
            }
        }
        LatePhase.Install(content,
            (RemovalArbiter.Name, RemovalArbiter.Apply),
            ("Micro Comms Console init", MicroCommsFix.Apply),
            ("HAR vs Anomaly Patch lovin transpiler", LovinConflictFix.Apply),
            ("Close Settlements patches", CloseSettlementsFix.Apply),
            ("EBF protocol check", EbfProtocolCheckFix.Apply),
            ("TD Find Lib float sub-menus", TdFindLibFloatSubMenuFix.Apply),
            ("Useful Marks mood bar", UsefulMarksMoodBarFix.Apply));
        Log.Message($"{Tag} applied: {(applied.Count == 0 ? "nothing" : string.Join(", ", applied))}");
    }

    internal static bool Run(string name, Func<bool> fix)
    {
        try
        {
            return fix();
        }
        catch (Exception e)
        {
            Log.Error($"{Tag} {name} failed: {e}");
            return false;
        }
    }
}
