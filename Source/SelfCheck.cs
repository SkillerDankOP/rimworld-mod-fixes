using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using HarmonyLib;
using RimWorld;
using Verse;

namespace WaylithHotfixes;

[StaticConstructorOnStartup]
internal static class SelfCheck
{
    private static readonly List<string> ok = new();
    private static readonly List<string> failed = new();
    private static readonly Dictionary<string, bool?> results = new();

    static SelfCheck()
    {
        LongEventHandler.ExecuteWhenFinished(Run);
    }

    private static void Run()
    {
        Check("Arsenal frag grenade research", () => Prereq("MakeFragGrenade", "Ferny_FragGrenades"));
        Check("Arsenal molotov research", () => Prereq("MakeMolotovCocktail", "Ferny_MolotovCocktails"));
        Check("Ammunition assign column", () =>
        {
            PawnColumnDef column = DefDatabase<PawnColumnDef>.GetNamedSilentFail("PA_AmmoCarry");
            return column == null ? null : DefDatabase<PawnTableDef>.GetNamedSilentFail("Assign")?.columns.Contains(column);
        });
        Check("Toughness damage stat part", () =>
        {
            Type part = AccessTools.TypeByName("ToughnessSkillMod.StatPart_ToughnessDamage");
            return part == null ? null : DefDatabase<StatDef>.GetNamedSilentFail("IncomingDamageFactor")?.parts?.Any(p => p.GetType() == part);
        });
        Check("EPOE modular parts drop items", () =>
        {
            List<HediffDef> modular = DefDatabase<HediffDef>.AllDefsListForReading.Where(h => h.defName.StartsWith("LTS_EPOE_Modular")).ToList();
            return modular.Count == 0 ? null : modular.All(h => h.spawnThingOnRemoved != null);
        });
        Check("no null melee capacities", () => !DefDatabase<ThingDef>.AllDefsListForReading.Any(d => d.tools?.Any(t => t.capacities?.Contains(null) == true) == true));
        Check("CE Integrated Implants tools", () =>
        {
            Type toolCE = AccessTools.TypeByName("CombatExtended.ToolCE");
            HediffDef blade = DefDatabase<HediffDef>.GetNamedSilentFail("LTS_ModuleArm_ArmBlade");
            return toolCE == null || blade == null ? null : blade.CompProps<HediffCompProperties_VerbGiver>()?.tools?.All(t => toolCE.IsInstanceOfType(t));
        });
        Check("HAR lovin patch", () => HasPatchFrom(AccessTools.Method(typeof(Pawn_RelationsTracker), nameof(Pawn_RelationsTracker.SecondaryLovinChanceFactor)), "AlienRace"));
        Check("Close Settlements patches", () =>
        {
            int count = Harmony.GetAllPatchedMethods().Count(m => Harmony.GetPatchInfo(m)?.Owners.Contains("Bar0th.CloseSettlements") == true);
            return AccessTools.TypeByName("CloseSettlements.CloseSettlementsMain") == null ? null : count >= 7;
        });
        Check("Mechs in Colonist Bar mood compat", () =>
        {
            Type cache = AccessTools.TypeByName("ColoredMoodBar13.MoodCache");
            return cache == null || AccessTools.TypeByName("BiotechPatch.MechsInColonistBar.CompatibilityPatch_ColoredMoodBar") == null
                ? null
                : Harmony.GetPatchInfo(AccessTools.Method(cache, "DoMood"))?.Owners.Contains("biotechpatch.1trickPwnyta") == true;
        });
        Check("Micro Comms Console init", () =>
        {
            Type mod = AccessTools.TypeByName("CosRimMicroComms.CosRimMicroCommsMod");
            return mod == null ? null : ((Dictionary<Type, Mod>)AccessTools.Field(typeof(LoadedModManager), "runningModClasses").GetValue(null)).ContainsKey(mod);
        });
        Check("CE removed launchers", () =>
        {
            ThingDef lance = DefDatabase<ThingDef>.GetNamedSilentFail("Gun_ChargeLance");
            return AccessTools.TypeByName("CombatExtended.ToolCE") == null || lance == null
                ? null
                : DefDatabase<ThingDef>.GetNamedSilentFail("Gun_ToxbombLauncher") == null && DefDatabase<ThingDef>.GetNamedSilentFail("Gun_SmokeLauncher") == null
                    && !DefDatabase<RecipeDef>.AllDefsListForReading.Any(r => r.ProducedThingDef == lance);
        });
        Check("Gravship Storage shelves need substructure", () =>
        {
            TerrainAffordanceDef substructure = DefDatabase<TerrainAffordanceDef>.GetNamedSilentFail("Substructure");
            List<ThingDef> shelves = DefDatabase<ThingDef>.AllDefsListForReading.Where(d => d.defName.StartsWith("sbz_") && d.defName.Contains("Gravship") && d.defName.Contains("Shelf")).ToList();
            List<string> missing = shelves.Where(d => d.terrainAffordanceNeeded != substructure).Select(d => d.defName).ToList();
            if (missing.Count > 0)
            {
                Log.Warning($"{HotfixMod.Tag} gravship shelves without substructure requirement: {string.Join(", ", missing)}");
            }
            return substructure == null || shelves.Count == 0 ? null : missing.Count == 0;
        });
        Check("Anomaly Patch backstory body type", () =>
        {
            BackstoryDef backstory = DefDatabase<BackstoryDef>.GetNamedSilentFail("UnknownAdulthood");
            return backstory == null ? null : backstory.bodyTypeGlobal == null;
        });
        Check("Faction Territories not loaded", () => !ModsConfig.IsActive("jaeger972.factionterritories"));
        Check("TD Find Lib float sub-menus", () =>
        {
            Type settings = AccessTools.TypeByName("TD_Find_Lib.Settings");
            return settings == null || !TdFindLibFloatSubMenuFix.FloatSubMenuActive ? null : (bool)AccessTools.Field(settings, "FloatSubMenuInstalled").GetValue(null);
        });
        Check("Useful Marks mood bar", () =>
        {
            ModContentPack moodBar = UsefulMarksMoodBarFix.MoodBar;
            if (moodBar == null || !ModsConfig.IsActive("Andromeda.UsefulMarks"))
            {
                return null;
            }
            Assembly facade = moodBar.assemblies.loadedAssemblies.FirstOrDefault(UsefulMarksMoodBarFix.IsFacade);
            return facade?.GetType("ColoredMoodBar13.GenMapUI2") != null;
        });
        Log.Message($"{HotfixMod.Tag} self-check ok: {string.Join(", ", ok)}");
        HotfixMod.Run(ContestArbitration.Name, () =>
        {
            ContestArbitration.Run();
            return true;
        });
        Log.Message($"{HotfixMod.Tag} self-check guards: {GuardReport.Summary()}");
        HotfixMod.Run("conflict report", () =>
        {
            ConflictReport.Write();
            return true;
        });
        if (failed.Count > 0)
        {
            Log.Warning($"{HotfixMod.Tag} self-check FAILED: {string.Join(", ", failed)}");
        }
        ErrorGate.Resolve(name => results.TryGetValue(name, out bool? result) ? result : null);
    }

    private static bool? Prereq(string recipe, string research)
    {
        ResearchProjectDef project = DefDatabase<ResearchProjectDef>.GetNamedSilentFail(research);
        RecipeDef def = DefDatabase<RecipeDef>.GetNamedSilentFail(recipe);
        return project == null || def == null ? null : def.researchPrerequisite == project || def.researchPrerequisites?.Contains(project) == true;
    }

    private static bool HasPatchFrom(MethodBase method, string assemblyName)
    {
        Patches info = Harmony.GetPatchInfo(method);
        return info != null && info.Prefixes.Concat(info.Postfixes).Concat(info.Transpilers).Any(p => p.PatchMethod.DeclaringType?.Assembly.GetName().Name == assemblyName);
    }

    private static void Check(string name, Func<bool?> check)
    {
        bool? result;
        try
        {
            result = check();
        }
        catch (Exception e)
        {
            failed.Add($"{name} ({e.GetType().Name}: {e.Message})");
            results[name] = false;
            return;
        }
        results[name] = result;
        if (result == true)
        {
            ok.Add(name);
        }
        else if (result == false)
        {
            failed.Add(name);
        }
    }
}
