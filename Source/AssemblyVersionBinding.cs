using System;
using System.Linq;
using System.Reflection;
using Verse;

namespace WaylithHotfixes;

internal static class AssemblyVersionBinding
{
    internal const string Name = "assembly version binding";

    public static bool Apply()
    {
        bool on = !GenCommandLine.CommandLineArgPassed("ModFixesStrictBinding");
        GuardReport.Register(Name, on, "-ModFixesStrictBinding");
        if (on)
        {
            AppDomain.CurrentDomain.AssemblyResolve += Resolve;
        }
        return on;
    }

    private static Assembly Resolve(object sender, ResolveEventArgs args)
    {
        AssemblyName wanted;
        try
        {
            wanted = new AssemblyName(args.Name);
        }
        catch (Exception)
        {
            return null;
        }
        if (wanted.Name == null || wanted.Version == null)
        {
            return null;
        }
        Assembly match = AppDomain.CurrentDomain.GetAssemblies()
            .Where(a => !a.IsDynamic && string.Equals(a.GetName().Name, wanted.Name, StringComparison.OrdinalIgnoreCase) && a.GetName().Version != wanted.Version)
            .OrderByDescending(a => a.GetName().Version)
            .FirstOrDefault();
        if (match != null)
        {
            string requester = args.RequestingAssembly?.GetName().Name ?? "unknown assembly";
            string mod = LoadedModManager.RunningModsListForReading.FirstOrDefault(m => m.assemblies.loadedAssemblies.Contains(args.RequestingAssembly))?.Name ?? requester;
            GuardReport.Note(Name, mod, $"{requester} -> {wanted.Name} {wanted.Version}", $"bound to the loaded {wanted.Name} {match.GetName().Version}, as Mono did; API differences still show as type load errors");
        }
        return match;
    }
}
