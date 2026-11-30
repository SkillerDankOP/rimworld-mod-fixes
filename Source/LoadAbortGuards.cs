using System;
using System.IO;
using System.Linq;
using System.Reflection;
using HarmonyLib;
using RimWorld;
using Verse;

namespace WaylithHotfixes;

internal static class LoadAbortGuards
{
    internal const string DefOfName = "DefOf binding isolation";
    internal const string BackupName = "mod list backup before reset";
    private static readonly AccessTools.FieldRef<bool> earlyTry = AccessTools.StaticFieldRefAccess<bool>(AccessTools.Field(typeof(DefOfHelper), "earlyTry"));

    public static bool Apply()
    {
        GuardReport.Register(DefOfName, true);
        GuardReport.Register(BackupName, true);
        HotfixMod.Harmony.Patch(AccessTools.Method(typeof(DefOfHelper), "BindDefsFor"),
            prefix: new HarmonyMethod(typeof(LoadAbortGuards), nameof(BindDefsFor)) { priority = Priority.First });
        HotfixMod.Harmony.Patch(AccessTools.Method(typeof(ModsConfig), nameof(ModsConfig.Reset)),
            prefix: new HarmonyMethod(typeof(LoadAbortGuards), nameof(BackUp)) { priority = Priority.First });
        return true;
    }

    private static bool BindDefsFor(Type type)
    {
        FieldInfo[] fields = type.GetFields(BindingFlags.Static | BindingFlags.Public);
        Exception broken = null;
        foreach (FieldInfo field in fields)
        {
            try
            {
                _ = field.FieldType;
            }
            catch (Exception e)
            {
                broken = e;
                break;
            }
        }
        if (broken == null)
        {
            return true;
        }
        string mod = LoadedModManager.RunningModsListForReading.FirstOrDefault(m => m.assemblies.loadedAssemblies.Contains(type.Assembly))?.Name ?? type.Assembly.GetName().Name;
        int skipped = 0;
        foreach (FieldInfo field in fields)
        {
            Type fieldType;
            try
            {
                fieldType = field.FieldType;
            }
            catch (Exception e)
            {
                skipped++;
                if (GuardReport.Note(DefOfName, mod, $"{type.FullName}.{field.Name}", $"field type does not load ({e.GetType().Name}: {e.Message}); left null, the other fields bind"))
                {
                    Log.Error($"{HotfixMod.Tag} {DefOfName}: {mod} DefOf {type.FullName}.{field.Name} cannot bind, its type does not load (a missing or mismatched dependency?): {e.Message}");
                }
                continue;
            }
            Bind(field, fieldType);
        }
        return false;
    }

    private static void Bind(FieldInfo field, Type fieldType)
    {
        if (!GenTypes.IsDefThreaded(fieldType))
        {
            Log.Error(fieldType + " is not a Def.");
            return;
        }
        bool errorOnFail = !earlyTry();
        MayRequireAttribute mayRequire = field.TryGetAttribute<MayRequireAttribute>();
        if (mayRequire != null && !ModsConfig.IsActive(mayRequire.modId))
        {
            errorOnFail = false;
        }
        MayRequireAnyOfAttribute anyOf = field.TryGetAttribute<MayRequireAnyOfAttribute>();
        if (anyOf != null && !anyOf.modIds.Any(ModsConfig.IsActive))
        {
            errorOnFail = false;
        }
        string defName = field.TryGetAttribute<DefAliasAttribute>()?.defName ?? field.Name;
        if (fieldType == typeof(SoundDef))
        {
            SoundDef sound = SoundDef.Named(defName);
            if (sound.isUndefined && errorOnFail)
            {
                Log.Error("Could not find SoundDef named " + defName);
            }
            field.SetValue(null, sound);
            return;
        }
        field.SetValue(null, GenDefDatabase.GetDef(fieldType, defName, errorOnFail));
    }

    private static void BackUp()
    {
        string path = GenFilePaths.ModsConfigFilePath;
        string backup = Path.Combine(Path.GetDirectoryName(path), $"ModsConfig.before-reset-{DateTime.Now:yyyyMMdd-HHmmss}.xml");
        try
        {
            if (File.Exists(path))
            {
                File.Copy(path, backup, true);
                GuardReport.Note(BackupName, "RimWorld", "ModsConfig.Reset", $"copied the mod list to {backup} before the game resets it");
                Log.Warning($"{HotfixMod.Tag} the game is resetting the mod list to Core after a load error; the previous list is saved as {backup}. Copy it back over {path} to restore it.");
            }
        }
        catch (Exception e)
        {
            Log.Error($"{HotfixMod.Tag} could not back up {path} before the mod list reset: {e.Message}");
        }
    }
}
