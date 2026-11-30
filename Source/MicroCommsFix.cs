using System;
using System.Collections.Generic;
using System.Linq;
using HarmonyLib;
using Verse;

namespace WaylithHotfixes;

internal static class MicroCommsFix
{
    public static bool Apply()
    {
        return RetryModClass("CosRimMicroComms.CosRimMicroCommsMod");
    }

    internal static bool RetryModClass(string typeName)
    {
        Type type = AccessTools.TypeByName(typeName);
        var running = (Dictionary<Type, Mod>)AccessTools.Field(typeof(LoadedModManager), "runningModClasses").GetValue(null);
        if (type == null || running.ContainsKey(type))
        {
            return false;
        }
        ModContentPack pack = LoadedModManager.RunningModsListForReading.FirstOrDefault(m => m.assemblies.loadedAssemblies.Contains(type.Assembly));
        running[type] = (Mod)Activator.CreateInstance(type, pack);
        return true;
    }
}
