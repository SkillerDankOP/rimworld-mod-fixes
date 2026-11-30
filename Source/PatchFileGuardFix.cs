using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using HarmonyLib;
using Verse;

namespace WaylithHotfixes;

internal static class PatchFileGuardFix
{
    public static bool Apply()
    {
        HotfixMod.Harmony.Patch(AccessTools.Method(typeof(DirectXmlLoader), nameof(DirectXmlLoader.XmlAssetsInModFolder)),
            postfix: new HarmonyMethod(typeof(PatchFileGuardFix), nameof(DropUnreadable)));
        Type rwLayout = AccessTools.TypeByName("RWLayoutMod.MiscFixes");
        MethodInfo transpiler = rwLayout == null ? null : AccessTools.Method(rwLayout, "LoadPatches_transpiler");
        if (transpiler != null)
        {
            HotfixMod.Harmony.Patch(transpiler, prefix: new HarmonyMethod(typeof(PatchFileGuardFix), nameof(SkipRwLayout)));
        }
        return true;
    }

    private static void DropUnreadable(ModContentPack mod, string folderPath, ref LoadableXmlAsset[] __result)
    {
        if (folderPath != "Patches/" || __result.All(a => a.xmlDoc != null))
        {
            return;
        }
        foreach (LoadableXmlAsset asset in __result.Where(a => a.xmlDoc == null))
        {
            Log.Error($"{HotfixMod.Tag} skipped unreadable XML patch {asset.FullFilePath} from {mod.PackageIdPlayerFacing}; report it to that mod's author.");
        }
        __result = __result.Where(a => a.xmlDoc != null).ToArray();
    }

    private static bool SkipRwLayout(IEnumerable<CodeInstruction> instructions, ref IEnumerable<CodeInstruction> __result)
    {
        __result = instructions;
        return false;
    }
}
