using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Text;
using System.Text.RegularExpressions;
using HarmonyLib;
using Verse;

namespace WaylithHotfixes;

internal static class FaultCensus
{
    internal const string DamperGuard = "log flood damper";
    private const int Shown = 3;
    private const int MethodShown = 10;
    private const int TextKeys = 8192;
    private const string Unattributed = "vanilla or unattributed";

    private sealed class Site
    {
        public string Level, Mod, Method, Head, Sample;
        public int Count;
        public bool Damped;
    }

    private static readonly Regex Frame = new(@"^\s*at (?:\(wrapper [^)]*\) )?(?<m>[^\s(]+)\s?\((?<rest>.*)$", RegexOptions.Compiled);
    private static readonly Regex FrameAssembly = new(@" in (?<a>[^:\s]+?)(?:\.dll)?:token", RegexOptions.Compiled);
    private static readonly Regex Numbers = new(@"0x[0-9A-Fa-f]+|\d+", RegexOptions.Compiled);
    private static readonly Regex Color = new(@"</?color[^>]*>", RegexOptions.Compiled);
    private static readonly HashSet<string> LoggerMethods = new() { "Error", "Warning", "ErrorOnce", "WarningOnce", "Message", "Log", "LogError", "LogWarning", "Warn" };

    private static readonly Dictionary<string, Site> sites = new();
    private static readonly Dictionary<string, Site> byText = new();
    private static readonly Dictionary<string, int> methodWarnings = new();
    private static readonly object gate = new();
    private static Dictionary<Assembly, string> assemblyMod;
    private static Dictionary<string, string> assemblyNameMod;
    private static List<(string ns, string mod)> namespaceMod;
    private static List<string> modNames;
    private static Assembly own;
    private static string file;
    private static bool damp;
    private static bool dirty;
    private static DateTime lastWrite;
    [ThreadStatic] private static bool inside;

    public static void Install()
    {
        own = typeof(FaultCensus).Assembly;
        file = Path.Combine(GenFilePaths.SaveDataFolderPath, "ModFixes", "fault-census.json");
        damp = !GenCommandLine.CommandLineArgPassed("ModFixesNoDamp");
        GuardReport.Register(DamperGuard, damp, "-ModFixesNoDamp");
    }

    public static bool Pass(string text, bool warning)
    {
        if (inside || text.StartsWith(HotfixMod.Tag, StringComparison.Ordinal))
        {
            return true;
        }
        inside = true;
        try
        {
            Site site;
            string reason = null;
            lock (gate)
            {
                string textKey = text.Length > 1024 ? text.Substring(0, 1024) : text;
                if (!byText.TryGetValue(textKey, out site))
                {
                    (string mod, string method) = Attribute(text);
                    string head = Head(text);
                    string level = warning ? "WARN" : "ERROR";
                    string key = $"{level}|{Numbers.Replace(head, "#")}|{mod}|{method}";
                    if (!sites.TryGetValue(key, out site))
                    {
                        site = new Site { Level = level, Mod = mod, Method = method, Head = head, Sample = text.Length > 1500 ? text.Substring(0, 1500) : text };
                        sites[key] = site;
                    }
                    if (byText.Count < TextKeys)
                    {
                        byText[textKey] = site;
                    }
                }
                site.Count++;
                dirty = true;
                if (!damp || site.Damped)
                {
                    return !site.Damped;
                }
                if (site.Level == "WARN" && site.Count == 1)
                {
                    string method = $"{site.Mod}|{site.Method}";
                    methodWarnings.TryGetValue(method, out int distinct);
                    methodWarnings[method] = ++distinct;
                    if (distinct > MethodShown)
                    {
                        site.Damped = true;
                        if (distinct > MethodShown + 1)
                        {
                            return false;
                        }
                        reason = $"warned with {MethodShown} different texts; later ones are counted, not printed (totals in {file})";
                    }
                }
                if (reason == null)
                {
                    if (site.Count <= Shown)
                    {
                        return true;
                    }
                    site.Damped = true;
                    reason = $"'{site.Head}' repeated {Shown} times; later copies are counted, not printed (totals in {file})";
                }
            }
            GuardReport.Note(DamperGuard, site.Mod, site.Method, reason);
            return false;
        }
        catch (Exception e)
        {
            Log.Message($"{HotfixMod.Tag} fault census could not classify a message: {e.GetType().Name}: {e.Message}");
            return true;
        }
        finally
        {
            inside = false;
        }
    }

    private static string Head(string text)
    {
        int end = text.IndexOf('\n');
        string head = Color.Replace(end < 0 ? text : text.Substring(0, end), "").Trim();
        return head.Length > 160 ? head.Substring(0, 160) : head;
    }

    private static void EnsureMaps()
    {
        if (assemblyMod != null)
        {
            return;
        }
        assemblyMod = new Dictionary<Assembly, string>();
        assemblyNameMod = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        var spaces = new Dictionary<string, string>();
        modNames = new List<string>();
        foreach (ModContentPack mod in LoadedModManager.RunningModsListForReading)
        {
            modNames.Add(mod.Name);
            foreach (Assembly assembly in mod.assemblies.loadedAssemblies)
            {
                string name = assembly.GetName().Name;
                if (assembly == own || name == "0Harmony" || assemblyMod.ContainsKey(assembly))
                {
                    continue;
                }
                assemblyMod[assembly] = mod.Name;
                assemblyNameMod.TryAdd(name, mod.Name);
                Type[] types;
                try
                {
                    types = assembly.GetTypes();
                }
                catch (ReflectionTypeLoadException e)
                {
                    types = e.Types.Where(t => t != null).ToArray();
                }
                foreach (Type type in types)
                {
                    if (!string.IsNullOrEmpty(type.Namespace))
                    {
                        spaces.TryAdd(type.Namespace, mod.Name);
                    }
                }
            }
        }
        namespaceMod = spaces.OrderByDescending(kv => kv.Key.Length).Select(kv => (kv.Key, kv.Value)).ToList();
        modNames = modNames.OrderByDescending(n => n.Length).ToList();
    }

    private static string ModOfTypeName(string method)
    {
        foreach ((string ns, string mod) in namespaceMod)
        {
            if (method.Length > ns.Length && method.StartsWith(ns, StringComparison.Ordinal) && method[ns.Length] == '.')
            {
                return mod;
            }
        }
        return null;
    }

    private static (string mod, string method) Attribute(string text)
    {
        EnsureMaps();
        string firstFrame = null;
        foreach (string line in text.Split('\n'))
        {
            Match frame = Frame.Match(line);
            if (!frame.Success)
            {
                continue;
            }
            string method = frame.Groups["m"].Value;
            firstFrame ??= method;
            Match assembly = FrameAssembly.Match(frame.Groups["rest"].Value);
            if (assembly.Success && assemblyNameMod.TryGetValue(assembly.Groups["a"].Value, out string byAssembly))
            {
                return (byAssembly, method);
            }
            if (!assembly.Success && ModOfTypeName(method) is string byName)
            {
                return (byName, method);
            }
        }
        string tag = Tag(text);
        string bare = Color.Replace(text.Length > 200 ? text.Substring(0, 200) : text, "");
        string tagged = tag == null ? null : modNames.FirstOrDefault(n => bare.StartsWith("[" + n, StringComparison.OrdinalIgnoreCase))
            ?? modNames.FirstOrDefault(n => tag.Length > 3 && n.StartsWith(tag, StringComparison.OrdinalIgnoreCase));
        if (tagged != null)
        {
            return (tagged, firstFrame ?? "(logged by tag)");
        }
        foreach (StackFrame frame in new StackTrace(2, false).GetFrames())
        {
            MethodBase method = frame.GetMethod();
            Type type = method?.DeclaringType;
            if (type == null || LoggerMethods.Contains(method.Name) || !assemblyMod.TryGetValue(type.Assembly, out string mod))
            {
                continue;
            }
            return (mod, $"{type.FullName}.{method.Name}");
        }
        return (tag ?? Unattributed, firstFrame ?? "");
    }

    private static string Tag(string text)
    {
        string head = Color.Replace(text.Length > 200 ? text.Substring(0, 200) : text, "");
        if (!head.StartsWith("[", StringComparison.Ordinal))
        {
            return null;
        }
        int end = head.IndexOfAny(new[] { ']', '|' }, 1);
        int dash = head.IndexOf(" - ", StringComparison.Ordinal);
        if (dash > 0 && (end < 0 || dash < end))
        {
            end = dash;
        }
        return end > 2 ? head.Substring(1, end - 1).Trim() : null;
    }

    public static void Flush(bool force)
    {
        List<Site> rows;
        lock (gate)
        {
            if (!dirty || (!force && DateTime.UtcNow - lastWrite < TimeSpan.FromSeconds(30)))
            {
                return;
            }
            dirty = false;
            lastWrite = DateTime.UtcNow;
            rows = sites.Values.OrderByDescending(s => s.Count).ToList();
        }
        var json = new StringBuilder("{\n \"sites\": [\n");
        for (int i = 0; i < rows.Count; i++)
        {
            Site s = rows[i];
            json.Append($"  {{\"level\": {Quote(s.Level)}, \"mod\": {Quote(s.Mod)}, \"method\": {Quote(s.Method)}, \"count\": {s.Count}, \"damped\": {(s.Damped ? "true" : "false")}, \"head\": {Quote(s.Head)}, \"sample\": {Quote(s.Sample)}}}");
            json.Append(i + 1 < rows.Count ? ",\n" : "\n");
        }
        json.Append(" ]\n}\n");
        try
        {
            File.WriteAllText(file, json.ToString());
        }
        catch (Exception e)
        {
            Log.Message($"{HotfixMod.Tag} could not write {file}: {e.Message}");
        }
    }

    public static string Summary(int top)
    {
        lock (gate)
        {
            int errors = sites.Values.Where(s => s.Level == "ERROR").Sum(s => s.Count);
            int warnings = sites.Values.Where(s => s.Level == "WARN").Sum(s => s.Count);
            string worst = string.Join("; ", sites.Values.OrderByDescending(s => s.Count).Take(top).Select(s => $"{s.Mod} {s.Method} {s.Level} x{s.Count}{(s.Damped ? " (damped)" : "")}"));
            return $"{errors} errors and {warnings} warnings at {sites.Count} sites{(worst.Length == 0 ? "" : $"; most frequent: {worst}")}; full table {file}";
        }
    }

    private static string Quote(string value)
    {
        var sb = new StringBuilder("\"");
        foreach (char c in value ?? "")
        {
            switch (c)
            {
                case '"': sb.Append("\\\""); break;
                case '\\': sb.Append("\\\\"); break;
                case '\n': sb.Append("\\n"); break;
                case '\r': break;
                case '\t': sb.Append("\\t"); break;
                default:
                    if (c < 0x20)
                    {
                        sb.Append($"\\u{(int)c:x4}");
                    }
                    else
                    {
                        sb.Append(c);
                    }
                    break;
            }
        }
        return sb.Append('"').ToString();
    }

    internal static MethodInfo DisposeTarget()
    {
        Type app = AccessTools.TypeByName("Waylith.EngineApplication");
        return app == null ? null : AccessTools.Method(app, "Dispose", Type.EmptyTypes);
    }
}
