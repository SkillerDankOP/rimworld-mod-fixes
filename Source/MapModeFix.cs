using System;
using System.Reflection;
using System.Threading.Tasks;
using HarmonyLib;
using Verse;

namespace WaylithHotfixes;

internal static class MapModeFix
{
    internal const string ShutdownName = "Map Mode Framework caching at shutdown";
    private const string Renamed = "WorldDrawLayer_Beautification";
    private const int ShutdownWaitMs = 5000;
    private static MethodInfo killQueue;
    private static FieldInfo currentTask;

    public static bool Apply()
    {
        Type compat = AccessTools.TypeByName("MapModeFramework.ModCompatibility");
        if (compat == null || AccessTools.TypeByName("ReGrowthCore." + Renamed) == null)
        {
            return false;
        }
        HotfixMod.Harmony.Patch(AccessTools.Method(compat, "PatchWorldLayer"), prefix: new HarmonyMethod(typeof(MapModeFix), nameof(Prefix)));
        return true;
    }

    private static void Prefix(string assemblyName, ref string worldLayerName)
    {
        if (assemblyName == "ReGrowthCore" && worldLayerName == "BiomesKitWorldLayer")
        {
            worldLayerName = Renamed;
        }
    }

    public static bool ApplyShutdown()
    {
        Type handler = AccessTools.TypeByName("MapModeFramework.TaskHandler");
        killQueue = handler == null ? null : AccessTools.Method(handler, "KillQueue");
        currentTask = handler == null ? null : AccessTools.Field(handler, "currentTask");
        MethodInfo dispose = FaultCensus.DisposeTarget();
        if (killQueue == null || currentTask == null || dispose == null)
        {
            return false;
        }
        GuardReport.Register(ShutdownName, true);
        HotfixMod.Harmony.Patch(dispose, prefix: new HarmonyMethod(typeof(MapModeFix), nameof(DrainAtShutdown)) { priority = Priority.First + 1 });
        return true;
    }

    private static void DrainAtShutdown()
    {
        try
        {
            if (currentTask.GetValue(null) is not Task task || task.IsCompleted)
            {
                return;
            }
            killQueue.Invoke(null, null);
            bool done;
            try
            {
                done = task.Wait(ShutdownWaitMs);
            }
            catch (AggregateException)
            {
                done = true;
            }
            GuardReport.Note(ShutdownName, "Map Mode Framework", "TaskHandler.currentTask",
                done ? "cancelled the running cache task and waited for it before the engine disposed the world" : $"cancelled the running cache task, still running after {ShutdownWaitMs} ms");
        }
        catch (Exception e)
        {
            Log.Warning($"{HotfixMod.Tag} {ShutdownName}: {e.Message}");
        }
    }
}
