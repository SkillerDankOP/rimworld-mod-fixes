using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Reflection.Emit;
using HarmonyLib;
using UnityEngine;
using Verse;

namespace WaylithHotfixes;

internal static class ResearchLayoutFix
{
    internal const string Name = "research layout overlaps";
    private const float StepX = 0.5f, StepY = 0.25f, MaxY = 6.5f;
    private static string pendingError;
    private static readonly AccessTools.FieldRef<ResearchProjectDef, float> X = AccessTools.FieldRefAccess<ResearchProjectDef, float>("x");
    private static readonly AccessTools.FieldRef<ResearchProjectDef, float> Y = AccessTools.FieldRefAccess<ResearchProjectDef, float>("y");

    public static bool Apply()
    {
        GuardReport.Register(Name, true);
        MethodInfo target = AccessTools.Method(typeof(ResearchProjectDef), nameof(ResearchProjectDef.GenerateNonOverlappingCoordinates));
        HotfixMod.Harmony.Patch(target, transpiler: new HarmonyMethod(typeof(ResearchLayoutFix), nameof(Transpiler)),
            postfix: new HarmonyMethod(typeof(ResearchLayoutFix), nameof(Postfix)));
        return true;
    }

    private static IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> instructions)
    {
        MethodInfo error = AccessTools.Method(typeof(Log), nameof(Log.Error), new[] { typeof(string) });
        int replaced = 0;
        foreach (CodeInstruction instruction in instructions)
        {
            if (instruction.Calls(error))
            {
                replaced++;
                yield return new CodeInstruction(OpCodes.Call, AccessTools.Method(typeof(ResearchLayoutFix), nameof(Defer))) { labels = instruction.labels, blocks = instruction.blocks };
                continue;
            }
            yield return instruction;
        }
        if (replaced != 1)
        {
            throw new InvalidOperationException($"expected one Log.Error in GenerateNonOverlappingCoordinates, found {replaced}");
        }
    }

    private static void Defer(string text)
    {
        pendingError = text;
    }

    private static bool Overlap(ResearchProjectDef a, ResearchProjectDef b)
    {
        return a != b && a.tab == b.tab && Mathf.Abs(X(a) - X(b)) < 0.5f && Mathf.Abs(Y(a) - Y(b)) < 0.25f;
    }

    private static void Postfix()
    {
        string error = pendingError;
        pendingError = null;
        if (error == null)
        {
            return;
        }
        List<ResearchProjectDef> all = DefDatabase<ResearchProjectDef>.AllDefsListForReading;
        int before = all.Sum(a => all.Count(b => Overlap(a, b))) / 2;
        var moved = new List<string>();
        foreach (IGrouping<RimWorld.ResearchTabDef, ResearchProjectDef> tab in all.GroupBy(p => p.tab))
        {
            var placed = new List<ResearchProjectDef>();
            List<ResearchProjectDef> members = tab.ToList();
            foreach (ResearchProjectDef project in members)
            {
                if (placed.Any(p => Overlap(p, project)) && FreeCell(project, members, out Vector2 cell))
                {
                    moved.Add($"{project.defName} ({project.modContentPack?.Name ?? "?"}) {X(project):0.##},{Y(project):0.##} -> {cell.x:0.##},{cell.y:0.##}");
                    X(project) = cell.x;
                    Y(project) = cell.y;
                }
                placed.Add(project);
            }
        }
        int after = all.Sum(a => all.Count(b => Overlap(a, b))) / 2;
        string tabs = string.Join(", ", all.Where(a => all.Any(b => Overlap(a, b))).Select(p => p.tab?.defName ?? "?").Distinct());
        GuardReport.Note(Name, "vanilla", "ResearchProjectDef.GenerateNonOverlappingCoordinates",
            $"200 relaxation passes left {before} overlapping pairs; moved {moved.Count} projects to the nearest free cell, {after} pairs remain{(after > 0 ? $" in {tabs}" : "")}: {string.Join("; ", moved.Take(20))}{(moved.Count > 20 ? $" and {moved.Count - 20} more" : "")}");
        if (after > 0)
        {
            Log.Error($"{error} {after} overlapping pairs remain in {tabs}.");
        }
    }

    private static bool FreeCell(ResearchProjectDef project, List<ResearchProjectDef> members, out Vector2 cell)
    {
        for (int ring = 1; ring <= 400; ring++)
        {
            for (int dx = -ring; dx <= ring; dx++)
            {
                for (int dy = -ring; dy <= ring; dy++)
                {
                    if (Math.Max(Math.Abs(dx), Math.Abs(dy)) != ring)
                    {
                        continue;
                    }
                    float x = X(project) + dx * StepX, y = Y(project) + dy * StepY;
                    if (x < 0f || y < 0f || y > MaxY)
                    {
                        continue;
                    }
                    if (!members.Any(p => p != project && Mathf.Abs(X(p) - x) < 0.5f && Mathf.Abs(Y(p) - y) < 0.25f))
                    {
                        cell = new Vector2(x, y);
                        return true;
                    }
                }
            }
        }
        cell = default;
        return false;
    }
}
