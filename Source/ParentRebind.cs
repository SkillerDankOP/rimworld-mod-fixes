using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Reflection.Emit;
using System.Text.RegularExpressions;
using System.Xml;
using HarmonyLib;
using Verse;

namespace WaylithHotfixes;

internal static class ParentRebind
{
    private const double MinScore = 0.5;
    private static readonly Type NodeType = AccessTools.Inner(typeof(XmlInheritance), "XmlInheritanceNode");
    private static readonly FieldInfo NodesByName = AccessTools.Field(typeof(XmlInheritance), "nodesByName");
    private static readonly FieldInfo ModField = AccessTools.Field(NodeType, "mod");
    private static readonly FieldInfo XmlField = AccessTools.Field(NodeType, "xmlNode");
    private static readonly MethodInfo GetBestParentFor = AccessTools.Method(typeof(XmlInheritance), "GetBestParentFor");
    private static readonly Regex Token = new("[A-Z]+(?![a-z])|[A-Z]?[a-z]+|[0-9]+");

    internal static readonly List<string> Rebound = new();

    public static void Install()
    {
        HotfixMod.Harmony.Patch(AccessTools.Method(typeof(XmlInheritance), "ResolveParentsAndChildNodesLinks"),
            transpiler: new HarmonyMethod(typeof(ParentRebind), nameof(Transpiler)));
    }

    private static IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> instructions)
    {
        int replaced = 0;
        foreach (CodeInstruction instruction in instructions)
        {
            if (instruction.Calls(GetBestParentFor))
            {
                replaced++;
                yield return new CodeInstruction(OpCodes.Call, AccessTools.Method(typeof(ParentRebind), nameof(Bind))) { labels = instruction.labels, blocks = instruction.blocks };
                yield return new CodeInstruction(OpCodes.Castclass, NodeType);
                continue;
            }
            yield return instruction;
        }
        if (replaced != 1)
        {
            throw new InvalidOperationException($"expected one GetBestParentFor call, found {replaced}");
        }
    }

    public static object Bind(object node, string parentName)
    {
        try
        {
            object rebound = TryRebind(node, parentName);
            if (rebound != null)
            {
                return rebound;
            }
        }
        catch (Exception e)
        {
            Log.Warning($"{HotfixMod.Tag} {DanglingReferenceRepair.Name}: rebinding parent {parentName} failed: {e.Message}");
        }
        return GetBestParentFor.Invoke(null, new[] { node, parentName });
    }

    private static object TryRebind(object node, string parentName)
    {
        var byName = (IDictionary)NodesByName.GetValue(null);
        var mod = (ModContentPack)ModField.GetValue(node);
        IList same = byName.Contains(parentName) ? (IList)byName[parentName] : null;
        if (mod == null || (same != null && same.Cast<object>().Any(c => ModOf(c) == null || ModOf(c).loadOrder <= mod.loadOrder)))
        {
            return null;
        }
        var xml = (XmlNode)XmlField.GetValue(node);
        HashSet<string> sources = Sources(xml, mod);
        object chosen;
        string how;
        if (same != null)
        {
            chosen = same.Cast<object>().OrderByDescending(c => sources.Contains(ModOf(c).PackageId)).ThenBy(c => ModOf(c).loadOrder).First();
            how = $"same name, provided by {ModOf(chosen).Name} which loads after {mod.Name}";
        }
        else
        {
            var scored = new List<(object node, string name, double score)>();
            foreach (DictionaryEntry entry in byName)
            {
                foreach (object candidate in (IList)entry.Value)
                {
                    var candidateXml = (XmlNode)XmlField.GetValue(candidate);
                    ModContentPack owner = ModOf(candidate);
                    if (candidateXml.Name != xml.Name || owner == null || owner == mod || !sources.Contains(owner.PackageId)
                        || !string.Equals(candidateXml.Attributes?["Abstract"]?.Value, "true", StringComparison.OrdinalIgnoreCase))
                    {
                        continue;
                    }
                    scored.Add((candidate, (string)entry.Key, Score(parentName, (string)entry.Key)));
                }
            }
            scored.Sort((a, b) => b.score.CompareTo(a.score));
            if (scored.Count == 0 || scored[0].score < MinScore || (scored.Count > 1 && scored[1].score >= scored[0].score))
            {
                return null;
            }
            chosen = scored[0].node;
            how = $"no {parentName} exists; closest abstract {xml.Name} of {ModOf(chosen).Name} is {scored[0].name} (name score {scored[0].score:0.00})";
        }
        string child = xml["defName"]?.InnerText ?? xml.Attributes?["Name"]?.Value ?? xml.Name;
        string target = ((XmlNode)XmlField.GetValue(chosen)).Attributes?["Name"]?.Value ?? parentName;
        Rebound.Add($"{mod.Name} {xml.Name} {child}: {parentName} -> {target}");
        if (xml.Name == nameof(ThingDef) && xml["defName"] != null)
        {
            ReboundThings.Add(child);
        }
        GuardReport.Note(DanglingReferenceRepair.Name, mod.Name, $"{xml.Name} {child} parent {parentName}", $"rebound to {target}: {how}");
        return chosen;
    }

    private static ModContentPack ModOf(object node)
    {
        return (ModContentPack)ModField.GetValue(node);
    }

    private static HashSet<string> Sources(XmlNode xml, ModContentPack mod)
    {
        var ids = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (string id in (xml.Attributes?["MayRequire"]?.Value ?? "").Split(','))
        {
            if (id.Trim().Length > 0)
            {
                ids.Add(id.Trim());
            }
        }
        ModMetaData meta = mod.ModMetaData;
        if (meta != null)
        {
            foreach (string id in meta.Dependencies.Select(d => d.packageId).Concat(meta.LoadAfter))
            {
                if (!string.IsNullOrEmpty(id))
                {
                    ids.Add(id);
                }
            }
        }
        return ids;
    }

    internal static double Score(string wanted, string candidate)
    {
        HashSet<string> a = Tokens(wanted), b = Tokens(candidate);
        if (a.Count == 0 || b.Count == 0)
        {
            return 0;
        }
        return (double)a.Intersect(b).Count() / a.Union(b).Count();
    }

    private static HashSet<string> Tokens(string name)
    {
        var tokens = new HashSet<string>();
        foreach (Match match in Token.Matches(name))
        {
            string token = match.Value.ToLowerInvariant();
            tokens.Add(token == "based" ? "base" : token);
        }
        return tokens;
    }

    private static readonly List<string> ReboundThings = new();

    public static void InstallCheck()
    {
        if ((Environment.GetEnvironmentVariable("MODFIXES_CHECKS") ?? "").Split(',').Contains("rebound"))
        {
            HotfixMod.Harmony.Patch(AccessTools.Method(typeof(Map), nameof(Map.FinalizeInit)), postfix: new HarmonyMethod(typeof(ParentRebind), nameof(CheckOnMap)));
        }
    }

    private static bool checkedOnce;

    private static void CheckOnMap(Map __instance)
    {
        if (checkedOnce)
        {
            return;
        }
        checkedOnce = true;
        Map map = __instance;
        LongEventHandler.ExecuteWhenFinished(() =>
        {
            foreach (string defName in ReboundThings)
            {
                ThingDef def = DefDatabase<ThingDef>.GetNamedSilentFail(defName);
                if (def == null)
                {
                    Log.Warning($"{HotfixMod.Tag} rebound check: {defName} is not in the def database");
                    continue;
                }
                try
                {
                    IntVec3 cell = CellFinder.RandomClosewalkCellNear(map.Center, map, 20, c => GenAdj.OccupiedRect(c, def.defaultPlacingRot, def.size).All(x => x.InBounds(map) && x.Standable(map)));
                    Thing thing = GenSpawn.Spawn(ThingMaker.MakeThing(def, def.MadeFromStuff ? RimWorld.GenStuff.DefaultStuffFor(def) : null), cell, map, WipeMode.Vanish);
                    for (int i = 0; i < 300; i++)
                    {
                        Find.TickManager.DoSingleTick();
                    }
                    string comps = thing is ThingWithComps withComps ? string.Join(", ", withComps.AllComps.Select(c => c.GetType().Name)) : "none";
                    bool ok = thing.Spawned && !thing.Destroyed && def.designationCategory != null;
                    Log.Message($"{HotfixMod.Tag} rebound check {(ok ? "ok" : "FAILED")}: {defName} class {def.thingClass?.Name}, designation {def.designationCategory?.defName ?? "none"}, spawned {thing.Spawned} after 300 ticks, comps {comps}");
                    if (thing.Spawned)
                    {
                        thing.Destroy();
                    }
                }
                catch (Exception e)
                {
                    Log.Warning($"{HotfixMod.Tag} rebound check FAILED: {defName}: {e}");
                }
            }
        });
    }
}
