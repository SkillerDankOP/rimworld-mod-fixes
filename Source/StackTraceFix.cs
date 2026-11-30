using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Reflection;
using System.Text;
using HarmonyLib;
using Verse;

namespace WaylithHotfixes;

internal static class StackTraceFix
{
    private static Dictionary<Assembly, string> modByAssembly;
    private static int modCount = -1;

    public static bool Apply()
    {
        Type patch = AccessTools.TypeByName("BetterStacktraces.Src.Patches.ExtractStackTracePatch");
        MethodInfo prefix = patch == null ? null : AccessTools.Method(patch, "Prefix");
        if (prefix == null)
        {
            return false;
        }
        HotfixMod.Harmony.Patch(prefix, prefix: new HarmonyMethod(typeof(StackTraceFix), nameof(ReplacePrefix)));
        return true;
    }

    private static bool ReplacePrefix(ref string __0, ref bool __result)
    {
        try
        {
            __0 = Build();
        }
        catch (Exception)
        {
            __0 = Environment.StackTrace;
        }
        __result = false;
        return false;
    }

    private static string Build()
    {
        StackFrame[] frames = new StackTrace(1, true).GetFrames() ?? Array.Empty<StackFrame>();
        int start = Array.FindIndex(frames, f => f.GetMethod()?.Name.StartsWith("ExtractStackTrace", StringComparison.Ordinal) == true);
        var sb = new StringBuilder();
        for (int i = Math.Max(start, 0); i < frames.Length; i++)
        {
            StackFrame frame = frames[i];
            MethodBase method = frame.GetMethod();
            if (method == null)
            {
                continue;
            }
            Type declaring = method.DeclaringType;
            string typeName = declaring?.FullName ?? "<dynamic>";
            Assembly assembly = declaring?.Assembly;
            string mod = ModOf(assembly) ?? (typeName.Contains("Verse") || typeName.Contains("RimWorld") ? "Core" : "System");
            sb.Append('[').Append(mod).Append(", ").Append(assembly?.GetName().Name ?? "dynamic").Append(".dll] ");
            sb.Append(typeName).Append('.').Append(method.Name).Append('(');
            ParameterInfo[] parameters;
            try
            {
                parameters = method.GetParameters();
            }
            catch (Exception)
            {
                parameters = Array.Empty<ParameterInfo>();
            }
            for (int p = 0; p < parameters.Length; p++)
            {
                if (p != 0)
                {
                    sb.Append(", ");
                }
                sb.Append(parameters[p].ParameterType);
                if (!parameters[p].Name.NullOrEmpty())
                {
                    sb.Append(' ').Append(parameters[p].Name);
                }
            }
            sb.Append(')');
            string file = frame.GetFileName();
            if (file != null)
            {
                sb.Append(" at ").Append(file);
                int line = frame.GetFileLineNumber();
                if (line != 0)
                {
                    sb.Append(':').Append(line);
                }
            }
            sb.Append('\n');
        }
        return sb.ToString();
    }

    private static string ModOf(Assembly assembly)
    {
        if (assembly == null)
        {
            return null;
        }
        List<ModContentPack> mods = LoadedModManager.RunningModsListForReading;
        if (modByAssembly == null || modCount != mods.Count)
        {
            var map = new Dictionary<Assembly, string>();
            foreach (ModContentPack mod in mods)
            {
                foreach (Assembly loaded in mod.assemblies.loadedAssemblies)
                {
                    map.TryAdd(loaded, mod.Name);
                }
            }
            modByAssembly = map;
            modCount = mods.Count;
        }
        return modByAssembly.TryGetValue(assembly, out string name) ? name : null;
    }
}
