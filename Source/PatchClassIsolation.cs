using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using HarmonyLib;
using Verse;

namespace WaylithHotfixes;

internal static class PatchClassIsolation
{
    internal const string Name = "patch class isolation";

    public static bool Apply()
    {
        GuardReport.Register(Name, true);
        var all = AccessTools.Method(typeof(Harmony), nameof(Harmony.PatchAll), new[] { typeof(Assembly) });
        var uncategorized = AccessTools.Method(typeof(Harmony), nameof(Harmony.PatchAllUncategorized), new[] { typeof(Assembly) });
        var category = AccessTools.Method(typeof(Harmony), nameof(Harmony.PatchCategory), new[] { typeof(Assembly), typeof(string) });
        if (all == null)
        {
            return false;
        }
        HotfixMod.Harmony.Patch(all, prefix: new HarmonyMethod(typeof(PatchClassIsolation), nameof(PatchAll)) { priority = Priority.First });
        if (uncategorized != null)
        {
            HotfixMod.Harmony.Patch(uncategorized, prefix: new HarmonyMethod(typeof(PatchClassIsolation), nameof(PatchAllUncategorized)) { priority = Priority.First });
        }
        if (category != null)
        {
            HotfixMod.Harmony.Patch(category, prefix: new HarmonyMethod(typeof(PatchClassIsolation), nameof(PatchCategory)) { priority = Priority.First });
        }
        return true;
    }

    private static bool PatchAll(Harmony __instance, Assembly assembly)
    {
        Run(__instance, assembly, _ => true);
        return false;
    }

    private static bool PatchAllUncategorized(Harmony __instance, Assembly assembly)
    {
        Run(__instance, assembly, p => string.IsNullOrEmpty(p.Category));
        return false;
    }

    private static bool PatchCategory(Harmony __instance, Assembly assembly, string category)
    {
        Run(__instance, assembly, p => p.Category == category);
        return false;
    }

    private static void Run(Harmony harmony, Assembly assembly, Func<PatchClassProcessor, bool> wanted)
    {
        var failed = new List<(Type type, Exception error)>();
        int applied = 0;
        foreach (Type type in AccessTools.GetTypesFromAssembly(assembly))
        {
            try
            {
                if (!type.HasHarmonyAttribute())
                {
                    continue;
                }
                PatchClassProcessor processor = harmony.CreateClassProcessor(type);
                if (!wanted(processor))
                {
                    continue;
                }
                processor.Patch();
                applied++;
            }
            catch (Exception e)
            {
                failed.Add((type, e));
            }
        }
        if (failed.Count == 0)
        {
            return;
        }
        string mod = LoadedModManager.RunningModsListForReading.FirstOrDefault(m => m.assemblies.loadedAssemblies.Contains(assembly))?.Name ?? assembly.GetName().Name;
        foreach ((Type type, Exception error) in failed)
        {
            string site = type?.FullName ?? "(unknown patch class)";
            GuardReport.Note(Name, mod, site, $"failed and was skipped, {applied} other patch classes of {assembly.GetName().Name} applied");
            Log.Error($"{HotfixMod.Tag} {Name}: {mod} patch class {site} (Harmony id {harmony.Id}) failed and was skipped; {applied} of {applied + failed.Count} patch classes in {assembly.GetName().Name} still applied. {error}");
        }
    }
}
