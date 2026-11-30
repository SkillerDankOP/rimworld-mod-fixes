using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using HarmonyLib;
using Verse;

namespace WaylithHotfixes;

internal static class ContestArbitration
{
    internal const string Name = "contested decision arbitration";

    public static void Run()
    {
        string file = Path.Combine(GenFilePaths.SaveDataFolderPath, "ModFixes", "arbitration.txt");
        if (!File.Exists(file))
        {
            GuardReport.Register(Name, false, $"no {file}");
            return;
        }
        GuardReport.Register(Name, true);
        var owners = LoadedModManager.RunningModsListForReading
            .SelectMany(m => m.assemblies.loadedAssemblies.Select(a => (a, m.Name)))
            .GroupBy(p => p.a).ToDictionary(g => g.Key, g => g.First().Name);
        var methods = Harmony.GetAllPatchedMethods().ToList();
        foreach (string raw in File.ReadAllLines(file))
        {
            string line = raw.Trim();
            int split = line.IndexOf('=');
            if (line.Length == 0 || line.StartsWith("#", StringComparison.Ordinal) || split < 0)
            {
                continue;
            }
            string target = line.Substring(0, split).Trim();
            string winner = line.Substring(split + 1).Trim();
            MethodBase method = methods.FirstOrDefault(m => $"{m.DeclaringType?.FullName}.{m.Name}" == target);
            Patches info = method == null ? null : Harmony.GetPatchInfo(method);
            if (info == null)
            {
                Log.Warning($"{HotfixMod.Tag} {Name}: {target} is not patched, rule '{line}' ignored");
                continue;
            }
            List<Patch> skipping = info.Prefixes.Where(p => p.PatchMethod.ReturnType == typeof(bool)).ToList();
            string OwnerOf(Patch p) => p.PatchMethod.DeclaringType?.Assembly is Assembly a && owners.TryGetValue(a, out string mod) ? mod : p.owner;
            if (!skipping.Any(p => OwnerOf(p) == winner))
            {
                Log.Warning($"{HotfixMod.Tag} {Name}: {winner} has no skipping prefix on {target} (owners: {string.Join(", ", skipping.Select(OwnerOf).Distinct())}), rule ignored");
                continue;
            }
            foreach (Patch loser in skipping.Where(p => OwnerOf(p) != winner && p.owner != HotfixMod.Harmony.Id))
            {
                new Harmony(loser.owner).Unpatch(method, loser.PatchMethod);
                GuardReport.Note(Name, OwnerOf(loser), target, $"removed its prefix {loser.PatchMethod.DeclaringType?.Name}.{loser.PatchMethod.Name} so {winner} owns this decision ({file})");
            }
        }
    }
}
