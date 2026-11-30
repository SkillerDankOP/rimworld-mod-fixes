using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using HarmonyLib;
using Verse;

namespace WaylithHotfixes;

internal static class ErrorGate
{
    private sealed record Rule(string Check, string Source, string[] Needles);

    private static readonly Rule[] Rules =
    {
        new("Arsenal frag grenade research", "Progression: Arsenal", new[] { "[Progression: Arsenal", "Weapon_GrenadeFrag" }),
        new("Arsenal molotov research", "Progression: Arsenal", new[] { "[Progression: Arsenal", "Weapon_GrenadeMolotov" }),
        new("CE removed launchers", "Progression: Arsenal", new[] { "[Progression: Arsenal", "Gun_ToxbombLauncher" }),
        new("CE removed launchers", "Progression: Arsenal", new[] { "[Progression: Arsenal", "Gun_SmokeLauncher" }),
        new("CE removed launchers", "Progression: Arsenal", new[] { "[Progression: Arsenal", "Gun_ChargeLance" }),
        new("Ammunition assign column", "Progression: Ammunition", new[] { "[Progression: Ammunition", "PawnTableDef[defName=\"Assign\"]" }),
        new("Toughness damage stat part", "Toughness Skill", new[] { "[Toughness Skill", "IncomingDamageFactor" }),
        new("CE Integrated Implants tools", "Combat Extended", new[] { "[Combat Extended", "Integrated Implants" }),
        new("Gravship Storage shelves need substructure", "Progression: Storage", new[] { "[Progression: Storage", "sbzSmallGravshipShelfBase" }),
        new("Anomaly Patch backstory body type", "Anomaly Patch", new[] { "[1trickPwnyta's Anomaly Patch", "UnknownAdulthood", "bodyTypeGlobal" }),
        new("Close Settlements patches", "Close Settlements", new[] { "Error while instantiating a mod of type CloseSettlements.CloseSettlementsMain", "GetConfirmationDescriptions" }),
        new("Close Settlements patches", "Close Settlements", new[] { PatchClassIsolation.Name, "CloseSettlements.Patch_FilterGravshipProximityWarning" }),
        new("Micro Comms Console init", "Micro Comms Console", new[] { "Error while instantiating a mod of type CosRimMicroComms.CosRimMicroCommsMod" }),
        new("Faction Territories not loaded", "Temporary Patches", new[] { "[Temporary Patches] Faction Territories label suppressor: could not resolve target methods", "postfixMethod=False" }),
    };

    private sealed record Demotion(string Check, string[] Needles);

    private static readonly Demotion[] Demotions =
    {
        new("GAGARIN cache lifecycle", new[] { "GAGARIN: " }),
        new("Geological Landforms conflict scan", new[] { "[Geological Landforms", "Detected potential conflict" }),
        new("Map Preview conflict scan", new[] { "[Map Preview", "Detected potential conflict" }),
        new("MeleeAnim conflict scan", new[] { "[MeleeAnim]" }),
        new("Smart Minify weight notice", new[] { "[Smart Minify", "Weight modification disabled" }),
        new("typo lint", new[] { "Possible typo:" }),
        new("texture mask lint", new[] { "but its mask has" }),
        new("translation lint", new[] { "Translation data for language" }),
        new("storyteller notice", new[] { "There were no storytellers that could be changed to" }),
        new("save version notice", new[] { "Loaded file (Map) is from version" }),
    };

    private static readonly List<(Rule rule, string text, bool warning)> held = new();
    private static readonly HashSet<string> demotedRules = new();
    private static readonly HashSet<string> demotedTexts = new();
    private static readonly object demoteLock = new();
    private static readonly string HeldFile = Path.Combine(GenFilePaths.SaveDataFolderPath, "ModFixes", "held-errors.log");
    private static readonly string DemotedFile = Path.Combine(GenFilePaths.SaveDataFolderPath, "ModFixes", "demoted-warnings.log");
    private static bool open;
    private static bool reported;
    [ThreadStatic] private static bool bypass;
    [ThreadStatic] private static bool demoting;

    public static void Install()
    {
        Directory.CreateDirectory(Path.GetDirectoryName(HeldFile));
        File.WriteAllText(HeldFile, "");
        File.WriteAllText(DemotedFile, "");
        FaultCensus.Install();
        open = true;
        HotfixMod.Harmony.Patch(AccessTools.Method(typeof(Log), nameof(Log.Error), new[] { typeof(string) }),
            prefix: new HarmonyMethod(typeof(ErrorGate), nameof(ErrorPrefix)) { priority = Priority.First });
        HotfixMod.Harmony.Patch(AccessTools.Method(typeof(Log), nameof(Log.Warning), new[] { typeof(string) }),
            prefix: new HarmonyMethod(typeof(ErrorGate), nameof(WarningPrefix)) { priority = Priority.First });
    }

    public static void InstallReport()
    {
        HotfixMod.Harmony.Patch(AccessTools.Method(typeof(TickManager), nameof(TickManager.TickManagerUpdate)),
            postfix: new HarmonyMethod(typeof(ErrorGate), nameof(ReportUnused)));
        if (FaultCensus.DisposeTarget() is MethodInfo dispose)
        {
            HotfixMod.Harmony.Patch(dispose, prefix: new HarmonyMethod(typeof(ErrorGate), nameof(ReportAtShutdown)) { priority = Priority.First });
        }
    }

    private static void ReportAtShutdown()
    {
        Log.Message($"{HotfixMod.Tag} fault census at shutdown: {FaultCensus.Summary(8)}");
        Log.Message($"{HotfixMod.Tag} guards at shutdown: {GuardReport.Summary()}");
        FaultCensus.Flush(true);
    }

    private static void ReportUnused()
    {
        if (reported)
        {
            FaultCensus.Flush(false);
            return;
        }
        reported = true;
        Log.Message($"{HotfixMod.Tag} fault census at the first frame: {FaultCensus.Summary(5)}");
        Log.Message($"{HotfixMod.Tag} guards at the first frame: {GuardReport.Summary()}");
        FaultCensus.Flush(true);
        string[] unused;
        lock (demoteLock)
        {
            unused = Demotions.Select(d => d.Check).Distinct().Except(demotedRules).ToArray();
        }
        if (unused.Length > 0)
        {
            Log.Message($"{HotfixMod.Tag} demotion rules that matched nothing: {string.Join(", ", unused)}");
        }
    }

    private static bool ErrorPrefix(string text)
    {
        return Hold(text, false);
    }

    private static bool WarningPrefix(string text)
    {
        return Hold(text, true);
    }

    private static bool Hold(string text, bool warning)
    {
        if (bypass || text == null)
        {
            return true;
        }
        if (warning ? Demote(text) : RemovalArbiter.DemoteDangling(text))
        {
            return false;
        }
        Rule rule = open ? Rules.FirstOrDefault(r => r.Needles.All(text.Contains)) : null;
        if (rule == null)
        {
            return FaultCensus.Pass(text, warning);
        }
        lock (held)
        {
            held.Add((rule, text, warning));
            File.AppendAllText(HeldFile, $"[{rule.Check}]\n{text}\n\n");
        }
        return false;
    }

    private static bool Demote(string text)
    {
        if (demoting)
        {
            return false;
        }
        Demotion demotion = Demotions.FirstOrDefault(d => d.Needles.All(text.Contains));
        if (demotion == null)
        {
            return false;
        }
        lock (demoteLock)
        {
            demotedRules.Add(demotion.Check);
            if (demotedTexts.Add(demotion.Check + "\n" + text))
            {
                try
                {
                    File.AppendAllText(DemotedFile, $"[{demotion.Check}]\n{text}\n\n");
                }
                catch (Exception e)
                {
                    Log.Message($"{HotfixMod.Tag} could not append to {DemotedFile}: {e.Message}");
                }
            }
        }
        demoting = true;
        try
        {
            Log.Message(text);
        }
        finally
        {
            demoting = false;
        }
        return true;
    }

    public static void Resolve(Func<string, bool?> checkResult)
    {
        List<(Rule rule, string text, bool warning)> items;
        lock (held)
        {
            open = false;
            items = held.ToList();
        }
        var released = new List<(Rule rule, string text, bool warning)>();
        foreach ((Rule rule, string text, bool warning) in items)
        {
            if (checkResult(rule.Check) != true)
            {
                released.Add((rule, text, warning));
            }
        }
        bypass = true;
        try
        {
            foreach ((Rule rule, string text, bool warning) in released)
            {
                string message = $"{HotfixMod.Tag} check '{rule.Check}' did not pass, so this superseded message is shown after all:\n{text}";
                if (warning)
                {
                    Log.Warning(message);
                }
                else
                {
                    Log.Error(message);
                }
            }
        }
        finally
        {
            bypass = false;
        }
        int hidden = items.Count - released.Count;
        if (hidden > 0)
        {
            string bySource = string.Join(", ", items.Except(released).GroupBy(i => i.rule.Source).Select(g => $"{g.Key} {g.Count()}"));
            Log.Message($"{HotfixMod.Tag} held back {hidden} errors and warnings from mod patches these fixes supersede ({bySource}); each one's check passed. Full text: {HeldFile}");
        }
    }
}
