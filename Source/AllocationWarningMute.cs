using System;
using HarmonyLib;
using Verse;

namespace WaylithHotfixes;

internal static class AllocationWarningMute
{
    private const string CategoryName = "NativeAllocationRuntime";
    private static bool muted;

    public static bool Apply()
    {
        Type app = AccessTools.TypeByName("Waylith.EngineApplication");
        Type category = AccessTools.TypeByName("Brutal.Logging.LogCategory");
        if (app == null || category == null)
        {
            return false;
        }
        var dispose = AccessTools.Method(app, "Dispose", Type.EmptyTypes);
        if (dispose == null || AccessTools.Field(category, "IsCategoryEnabled") == null)
        {
            return false;
        }
        HotfixMod.Harmony.Patch(dispose, prefix: new HarmonyMethod(typeof(AllocationWarningMute), nameof(Mute)));
        return true;
    }

    private static void Mute()
    {
        if (muted)
        {
            return;
        }
        muted = true;
        try
        {
            Type category = AccessTools.TypeByName("Brutal.Logging.LogCategory");
            object instance = category == null ? null : Find(category);
            if (instance == null)
            {
                return;
            }
            AccessTools.Field(category, "IsCategoryEnabled").SetValue(instance, false);
            Log.Message($"{HotfixMod.Tag} muted {CategoryName} warnings from here to shutdown; earlier runs carry the full report");
        }
        catch (Exception e)
        {
            Log.Warning($"{HotfixMod.Tag} could not mute {CategoryName} at shutdown: {e.Message}");
        }
    }

    private static object Find(Type category)
    {
        object[] args = { CategoryName, null };
        var tryGet = AccessTools.Method(category, "TryGet");
        return tryGet != null && (bool)tryGet.Invoke(null, args) ? args[1] : null;
    }
}
