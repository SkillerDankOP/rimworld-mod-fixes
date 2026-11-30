using System;
using System.IO;
using System.Linq;
using System.Reflection;
using Verse;

namespace WaylithHotfixes;

internal static class TdFindLibFloatSubMenuFix
{
    internal const string AssemblyName = "TDFindLib_FloatSubMenu";

    internal static bool FloatSubMenuActive => ModsConfig.IsActive("kathanon.FloatSubMenu") || ModsConfig.IsActive("kathanon.FloatSubMenu_steam");

    public static bool Apply()
    {
        ModContentPack tdFind = LoadedModManager.RunningModsListForReading.FirstOrDefault(m => m.PackageId.Equals("memegoddess.tdfindlib", StringComparison.OrdinalIgnoreCase));
        if (tdFind == null || !FloatSubMenuActive || AppDomain.CurrentDomain.GetAssemblies().Any(a => a.GetName().Name == AssemblyName))
        {
            return false;
        }
        string path = Path.Combine(tdFind.RootDir, "1.6", "ModSupport", "FloatSubMenu", "Assemblies", AssemblyName + ".dll");
        if (!File.Exists(path))
        {
            return false;
        }
        Assembly assembly = Assembly.LoadFrom(path);
        assembly.GetTypes();
        GenTypes.ClearCache();
        tdFind.assemblies.loadedAssemblies.Add(assembly);
        return true;
    }
}
