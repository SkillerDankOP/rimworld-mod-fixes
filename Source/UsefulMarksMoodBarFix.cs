using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using Verse;

namespace WaylithHotfixes;

internal static class UsefulMarksMoodBarFix
{
    internal static ModContentPack MoodBar => LoadedModManager.RunningModsListForReading.FirstOrDefault(m => m.PackageId.Equals("crashm.colorcodedmoodbar.11", StringComparison.OrdinalIgnoreCase));

    internal static bool IsFacade(Assembly assembly)
    {
        return assembly.GetName().Name == "CMColoredMoodBar";
    }

    public static bool Apply()
    {
        ModContentPack moodBar = MoodBar;
        if (moodBar == null || moodBar.assemblies.loadedAssemblies.Any(IsFacade) || !ModsConfig.IsActive("Andromeda.UsefulMarks"))
        {
            return false;
        }
        List<Assembly> holder = LoadedModManager.RunningModsListForReading.Select(m => m.assemblies.loadedAssemblies).FirstOrDefault(a => a.Any(IsFacade));
        if (holder == null)
        {
            return false;
        }
        Assembly facade = holder.First(IsFacade);
        holder.Remove(facade);
        moodBar.assemblies.loadedAssemblies.Add(facade);
        return true;
    }
}
