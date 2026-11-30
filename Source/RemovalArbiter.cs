using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Text.RegularExpressions;
using System.Xml;
using HarmonyLib;
using Verse;

namespace WaylithHotfixes;

internal static class RemovalArbiter
{
    internal const string Name = "removed-target arbitration";
    private static readonly Regex Simple = new(@"^\s*/?Defs/([\w.]+)\[\s*defName\s*=\s*[""']([^""']+)[""']\s*\]((?:/[\w.]+)*)\s*$", RegexOptions.Compiled);
    private static readonly Regex Dangling = new(@"^Could not resolve cross-reference(?: to|: No) ([\w.]+) named (\S+?)(?= found| \(|$)", RegexOptions.Compiled);
    private static readonly Type[] Pathed =
    {
        typeof(PatchOperationAdd), typeof(PatchOperationInsert), typeof(PatchOperationReplace), typeof(PatchOperationAttributeAdd),
        typeof(PatchOperationAttributeSet), typeof(PatchOperationAttributeRemove), typeof(PatchOperationSetName), typeof(PatchOperationAddModExtension),
    };
    private static readonly Dictionary<string, (string mod, string file)> removed = new();
    private static readonly Dictionary<string, string> fileMods = new();
    private static readonly AccessTools.FieldRef<PatchOperationPathed, string> xpathField = AccessTools.FieldRefAccess<PatchOperationPathed, string>("xpath");
    private static FieldInfo successField;
    private static List<ModContentPack> roots;
    [ThreadStatic] private static string currentFile;

    public static bool Apply()
    {
        successField = AccessTools.Field(typeof(PatchOperation), "success");
        MethodInfo remove = AccessTools.Method(typeof(PatchOperationRemove), "ApplyWorker");
        if (GenCommandLine.CommandLineArgPassed("ModFixesNoArbitration") || successField == null || remove == null)
        {
            GuardReport.Register(Name, false, "-ModFixesNoArbitration");
            return false;
        }
        Patches info = Harmony.GetPatchInfo(remove);
        string[] replacing = info == null ? Array.Empty<string>() : info.Prefixes.Concat(info.Transpilers).Select(p => p.owner).Where(o => o != HotfixMod.Harmony.Id).Distinct().ToArray();
        if (replacing.Length > 0)
        {
            GuardReport.Register(Name, false, $"PatchOperationRemove.ApplyWorker has prefixes or transpilers from {string.Join(", ", replacing)}");
            Log.Warning($"{HotfixMod.Tag} {Name} is off: PatchOperationRemove.ApplyWorker has prefixes or transpilers from {string.Join(", ", replacing)}");
            return false;
        }
        GuardReport.Register(Name, true);
        HotfixMod.Harmony.Patch(AccessTools.Method(typeof(PatchOperation), nameof(PatchOperation.Apply)),
            prefix: new HarmonyMethod(typeof(RemovalArbiter), nameof(Enter)) { priority = Priority.First },
            finalizer: new HarmonyMethod(typeof(RemovalArbiter), nameof(Leave)));
        HotfixMod.Harmony.Patch(remove, prefix: new HarmonyMethod(typeof(RemovalArbiter), nameof(Remove)) { priority = Priority.First });
        var moot = new HarmonyMethod(typeof(RemovalArbiter), nameof(Moot));
        foreach (Type type in Pathed)
        {
            MethodInfo worker = AccessTools.DeclaredMethod(type, "ApplyWorker");
            if (worker != null)
            {
                HotfixMod.Harmony.Patch(worker, postfix: moot);
            }
        }
        return true;
    }

    public static bool DemoteDangling(string text)
    {
        if (removed.Count == 0 || !text.StartsWith("Could not resolve cross-reference", StringComparison.Ordinal))
        {
            return false;
        }
        Match match = Dangling.Match(text);
        if (!match.Success)
        {
            return false;
        }
        string full = match.Groups[1].Value;
        string type = full.Substring(full.LastIndexOf('.') + 1);
        string name = match.Groups[2].Value;
        if (!removed.TryGetValue($"{type}[{name}]", out (string mod, string file) by) && !removed.TryGetValue($"{full}[{name}]", out by) || by.mod == null)
        {
            return false;
        }
        GuardReport.Note(Name, by.mod, $"references to {type} {name}",
            $"{by.mod} removed {type}[{name}] ({by.file}); references to it stay unresolved as that removal intends and are logged as messages");
        Log.Message($"{HotfixMod.Tag} {Name}, {by.mod} removed this def: {text}");
        return true;
    }

    private static void Enter(PatchOperation __instance, out string __state)
    {
        __state = currentFile;
        currentFile = __instance.sourceFile ?? currentFile;
    }

    private static Exception Leave(Exception __exception, string __state)
    {
        currentFile = __state;
        return __exception;
    }

    private static bool Remove(PatchOperationRemove __instance, XmlDocument xml, ref bool __result)
    {
        string xpath = xpathField(__instance);
        XmlNode[] nodes = xml.SelectNodes(xpath).Cast<XmlNode>().ToArray();
        string file = __instance.sourceFile ?? currentFile;
        string mod = nodes.Length == 0 ? null : ModOf(file);
        foreach (XmlNode node in nodes)
        {
            string key = Key(node);
            if (key != null)
            {
                Record(key, mod, file);
            }
            node.ParentNode.RemoveChild(node);
        }
        __result = nodes.Length > 0 || Arbitrate(__instance, xpath, "Remove");
        return false;
    }

    private static void Moot(PatchOperationPathed __instance, ref bool __result)
    {
        if (!__result)
        {
            __result = Arbitrate(__instance, xpathField(__instance), __instance.GetType().Name.Replace("PatchOperation", ""));
        }
        else if (__instance is PatchOperationReplace && Simple.Match(xpathField(__instance) ?? "") is { Success: true } match)
        {
            string file = __instance.sourceFile ?? currentFile;
            Record($"{match.Groups[1].Value}[{match.Groups[2].Value}]{match.Groups[3].Value}", ModOf(file), file);
        }
    }

    private static void Record(string key, string mod, string file)
    {
        if (!removed.TryAdd(key, (mod, file)) && removed[key].mod is string first && mod != null && first != mod)
        {
            ConflictReport.XmlContest(key, first, mod);
        }
    }

    private static bool Arbitrate(PatchOperation operation, string xpath, string kind)
    {
        if (xpath == null || Convert.ToInt32(successField.GetValue(operation)) != 0)
        {
            return false;
        }
        Match match = Simple.Match(xpath);
        if (!match.Success)
        {
            return false;
        }
        string target = $"{match.Groups[1].Value}[{match.Groups[2].Value}]{match.Groups[3].Value}";
        string mod = ModOf(operation.sourceFile ?? currentFile);
        string defType = match.Groups[1].Value;
        if (GenTypes.GetTypeInAnyAssembly(defType) == null)
        {
            GuardReport.Note(Name, mod, $"{kind} patches of {defType} defs",
                $"found nothing because {defType} is not a loaded type, so the mod that defines these defs is not active; counted as applied so the rest of its patch runs");
            return true;
        }
        foreach ((string key, (string mod, string file) by) in Prefixes(target))
        {
            if (by.mod == null || by.mod == mod)
            {
                continue;
            }
            GuardReport.Note(Name, mod, $"{kind} {xpath.Trim()}",
                $"found nothing because {by.mod} removed or replaced {key} first ({by.file}); counted as applied so the rest of its patch runs");
            return true;
        }
        return false;
    }

    private static IEnumerable<(string, (string, string))> Prefixes(string target)
    {
        for (int cut = target.Length; cut > 0; cut = target.LastIndexOf('/', cut - 1))
        {
            string key = target.Substring(0, cut);
            if (removed.TryGetValue(key, out (string, string) by))
            {
                yield return (key, by);
            }
        }
    }

    private static string Key(XmlNode node)
    {
        var segments = new List<string>();
        for (XmlNode at = node; at != null; at = at.ParentNode)
        {
            XmlNode parent = at.ParentNode;
            if (parent == null || parent.NodeType == XmlNodeType.Document)
            {
                return null;
            }
            if (parent.ParentNode?.NodeType == XmlNodeType.Document)
            {
                string defName = at["defName"]?.InnerText;
                if (string.IsNullOrEmpty(defName))
                {
                    return null;
                }
                segments.Reverse();
                return $"{at.Name}[{defName.Trim()}]{string.Concat(segments.Select(s => "/" + s))}";
            }
            if (at.NodeType != XmlNodeType.Element)
            {
                return null;
            }
            segments.Add(at.Name);
        }
        return null;
    }

    private static string ModOf(string file)
    {
        if (file == null)
        {
            return null;
        }
        if (fileMods.TryGetValue(file, out string mod))
        {
            return mod;
        }
        roots ??= LoadedModManager.RunningModsListForReading.OrderByDescending(m => m.RootDir.Length).ToList();
        string full = file.Replace('\\', '/');
        mod = roots.FirstOrDefault(m => full.StartsWith(m.RootDir.Replace('\\', '/'), StringComparison.OrdinalIgnoreCase))?.Name;
        fileMods[file] = mod;
        return mod;
    }
}
