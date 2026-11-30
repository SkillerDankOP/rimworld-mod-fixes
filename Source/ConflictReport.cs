using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Text;
using HarmonyLib;
using Verse;

namespace WaylithHotfixes;

internal static class ConflictReport
{
    private static readonly List<string> xmlContests = new();
    private static readonly object gate = new();

    public static void XmlContest(string key, string first, string second)
    {
        lock (gate)
        {
            xmlContests.Add($"{key}: {first} then {second}, the later one wins");
        }
    }

    public static void Write()
    {
        var owners = LoadedModManager.RunningModsListForReading
            .SelectMany(m => m.assemblies.loadedAssemblies.Select(a => (a, m.Name)))
            .GroupBy(p => p.a).ToDictionary(g => g.Key, g => g.First().Name);
        var rows = new List<(string method, List<string> mods)>();
        foreach (MethodBase method in Harmony.GetAllPatchedMethods().ToList())
        {
            Patches info = Harmony.GetPatchInfo(method);
            if (info == null)
            {
                continue;
            }
            var contesting = info.Prefixes.Where(p => p.PatchMethod.ReturnType == typeof(bool)).Select(p => (p, "skipping prefix"))
                .Concat(info.Transpilers.Select(p => (p, "transpiler")))
                .Select(x => $"{Owner(owners, x.p)} ({x.Item2})").Distinct().ToList();
            if (contesting.Select(c => c.Substring(0, c.LastIndexOf(" (", StringComparison.Ordinal))).Distinct().Count() > 1)
            {
                rows.Add(($"{method.DeclaringType?.FullName}.{method.Name}", contesting));
            }
        }
        string file = Path.Combine(GenFilePaths.SaveDataFolderPath, "ModFixes", "conflicts.txt");
        var text = new StringBuilder();
        text.AppendLine($"# methods where two or more mods can skip the original or rewrite it: {rows.Count}");
        foreach ((string method, List<string> mods) in rows.OrderBy(r => r.method))
        {
            text.AppendLine($"{method}: {string.Join("; ", mods)}");
        }
        lock (gate)
        {
            text.AppendLine($"# XML nodes replaced or removed by two mods: {xmlContests.Count}");
            xmlContests.ForEach(l => text.AppendLine(l));
        }
        File.WriteAllText(file, text.ToString());
        Log.Message($"{HotfixMod.Tag} conflict report: {rows.Count} contested methods, {xmlContests.Count} contested XML nodes; {file}");
    }

    private static string Owner(Dictionary<Assembly, string> owners, Patch patch)
    {
        Assembly assembly = patch.PatchMethod.DeclaringType?.Assembly;
        return assembly != null && owners.TryGetValue(assembly, out string mod) ? mod : patch.owner;
    }
}
