using System;
using System.Reflection;
using HarmonyLib;
using RimWorld.IO;

namespace WaylithHotfixes;

internal static class GraphicsSettingsFix
{
    public static bool Apply()
    {
        Type patch = AccessTools.TypeByName("GraphicSetter.Patches.TextureLoadingPatch+LoadTexture_Patch");
        MethodInfo prefix = patch == null ? null : AccessTools.Method(patch, "Prefix");
        if (prefix == null)
        {
            return false;
        }
        HotfixMod.Harmony.Patch(prefix, prefix: new HarmonyMethod(typeof(GraphicsSettingsFix), nameof(DeferToVanilla)));
        return true;
    }

    private static bool DeferToVanilla(VirtualFile __0, ref bool __result)
    {
        try
        {
            if (__0 != null && __0.Exists && !__0.Name.EndsWith(".dds", StringComparison.OrdinalIgnoreCase))
            {
                return true;
            }
        }
        catch (Exception)
        {
            return true;
        }
        __result = true;
        return false;
    }
}
