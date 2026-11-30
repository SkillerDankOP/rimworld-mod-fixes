using System;
using System.IO;
using System.Reflection;
using HarmonyLib;
using RimWorld.IO;
using UnityEngine;
using Verse;

namespace WaylithHotfixes;

internal static class DdsFallback
{
    private static readonly string[] sourceExtensions = { ".png", ".jpg", ".jpeg", ".psd" };
    private static MethodInfo convert;
    private static Type filesystemFile;

    public static bool Apply()
    {
        convert = AccessTools.Method(typeof(ModContentLoader<Texture2D>), "LoadTextureViaImageConversion");
        filesystemFile = AccessTools.TypeByName("RimWorld.IO.FilesystemFile");
        if (convert == null || filesystemFile == null)
        {
            return false;
        }
        HotfixMod.Harmony.Patch(AccessTools.Method(typeof(ModDdsLoader), nameof(ModDdsLoader.TryLoadDds)),
            finalizer: new HarmonyMethod(typeof(DdsFallback), nameof(Finalizer)));
        return true;
    }

    private static Exception Finalizer(Exception __exception, VirtualFile file, ref Texture2D __result)
    {
        if (__exception == null || file == null)
        {
            return __exception;
        }
        string source = FindSource(file.FullPath);
        if (source == null)
        {
            return __exception;
        }
        try
        {
            object sourceFile = Activator.CreateInstance(filesystemFile, new FileInfo(source));
            __result = (Texture2D)convert.Invoke(null, new[] { sourceFile });
            __result.name = Path.GetFileNameWithoutExtension(file.Name);
        }
        catch (Exception e)
        {
            Log.Warning($"{HotfixMod.Tag} {file.FullPath} is not a valid DDS ({__exception.Message}) and {source} failed too: {e.Message}");
            return __exception;
        }
        Log.Warning($"{HotfixMod.Tag} {file.FullPath} is not a valid DDS ({__exception.Message}); loaded {Path.GetFileName(source)} instead. Delete or regenerate the .dds.");
        return null;
    }

    private static string FindSource(string ddsPath)
    {
        string stem = Path.ChangeExtension(ddsPath, null);
        foreach (string extension in sourceExtensions)
        {
            if (File.Exists(stem + extension))
            {
                return stem + extension;
            }
        }
        return null;
    }
}
