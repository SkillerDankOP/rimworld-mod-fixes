using System;
using System.Linq;
using System.Reflection;
using HarmonyLib;
using Verse;

namespace WaylithHotfixes;

internal static class EbfProtocolCheckFix
{
    public static bool Apply()
    {
        Type patch = AccessTools.TypeByName("EBF.Patches.PostFix_BodyPart_GetMaxHealth");
        MethodInfo postfix = patch == null ? null : AccessTools.Method(patch, "CheckEbfProtocolViolation");
        if (postfix == null)
        {
            return false;
        }
        MethodInfo original = AccessTools.Method(typeof(BodyPartDef), nameof(BodyPartDef.GetMaxHealth));
        if (Harmony.GetPatchInfo(original)?.Postfixes.Any(p => p.PatchMethod == postfix) == true)
        {
            HotfixMod.Harmony.Unpatch(original, postfix);
        }
        HotfixMod.Harmony.Patch(postfix, prefix: new HarmonyMethod(typeof(EbfProtocolCheckFix), nameof(Skip)));
        return true;
    }

    private static bool Skip()
    {
        return false;
    }
}
