using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Reflection.Emit;
using HarmonyLib;
using RimWorld.Planet;
using UnityEngine;
using Verse;

namespace WaylithHotfixes;

internal static class HeadlessInputGuard
{
    internal const string Name = "headless input event";
    private static readonly string[] UpdateMethods = { nameof(WorldComponent.WorldComponentUpdate), nameof(MapComponent.MapComponentUpdate), nameof(GameComponent.GameComponentUpdate) };
    private static Event placeholder;

    public static bool Apply()
    {
        bool headless = IsHeadless();
        GuardReport.Register(Name, headless, "windowed, the GUI sets Event.current");
        if (!headless)
        {
            return false;
        }
        var fill = new HarmonyMethod(typeof(HeadlessInputGuard), nameof(Fill)) { priority = Priority.First };
        HotfixMod.Harmony.Patch(AccessTools.Method(typeof(Game), nameof(Game.UpdatePlay)), prefix: fill);
        HotfixMod.Harmony.Patch(AccessTools.Method(typeof(Game), nameof(Game.UpdateEntry)), prefix: fill);
        LongEventHandler.ExecuteWhenFinished(Scan);
        return true;
    }

    private static bool IsHeadless()
    {
        Type app = AccessTools.TypeByName("Waylith.EngineApplication");
        object instance = app == null ? null : AccessTools.Property(app, "Instance")?.GetValue(null);
        object options = instance == null ? null : AccessTools.Property(app, "Options")?.GetValue(instance);
        return options != null && AccessTools.Property(options.GetType(), "Headless")?.GetValue(options) is true;
    }

    private static void Fill()
    {
        if (Event.current == null)
        {
            if (placeholder == null)
            {
                GuardReport.Note(Name, "engine", "Game.UpdatePlay", "Event.current was null on the main thread; set an Ignore event as a windowed game would hold");
            }
            Event.current = placeholder ??= new Event { type = EventType.Ignore };
        }
    }

    private static void Scan()
    {
        MethodInfo getter = AccessTools.PropertyGetter(typeof(Event), nameof(Event.current));
        var bases = new[] { typeof(WorldComponent), typeof(MapComponent), typeof(GameComponent) };
        var seen = new HashSet<MethodInfo>();
        foreach (ModContentPack mod in LoadedModManager.RunningModsListForReading)
        {
            foreach (Assembly assembly in mod.assemblies.loadedAssemblies)
            {
                foreach (Type type in SafeTypes(assembly).Where(t => bases.Any(b => b.IsAssignableFrom(t))))
                {
                    foreach (string name in UpdateMethods)
                    {
                        MethodInfo method = type.GetMethod(name, BindingFlags.Instance | BindingFlags.Public | BindingFlags.DeclaredOnly, null, Type.EmptyTypes, null);
                        if (method != null && seen.Add(method) && Reads(method, getter))
                        {
                            GuardReport.Covers(Name, mod.Name, $"{type.FullName}.{name}");
                        }
                    }
                }
            }
        }
    }

    private static bool Reads(MethodInfo method, MethodInfo getter)
    {
        try
        {
            return PatchProcessor.ReadMethodBody(method).Any(op => op.Key == OpCodes.Call && Equals(op.Value, getter));
        }
        catch (Exception e)
        {
            Log.Message($"{HotfixMod.Tag} {Name} could not read {method.DeclaringType?.FullName}.{method.Name}: {e.GetType().Name}");
            return false;
        }
    }

    internal static IEnumerable<Type> SafeTypes(Assembly assembly)
    {
        try
        {
            return assembly.GetTypes();
        }
        catch (ReflectionTypeLoadException e)
        {
            return e.Types.Where(t => t != null);
        }
    }
}
