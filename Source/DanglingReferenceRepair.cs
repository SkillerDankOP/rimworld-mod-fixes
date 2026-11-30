using Verse;

namespace WaylithHotfixes;

internal static class DanglingReferenceRepair
{
    internal const string Name = "dangling def reference repair";

    public static bool Apply()
    {
        GuardReport.Register(Name, true);
        ParentRebind.Install();
        ParentRebind.InstallCheck();
        LongEventHandler.ExecuteWhenFinished(Scrub);
        return true;
    }

    private static void Scrub()
    {
        foreach (StyleCategoryDef category in DefDatabase<StyleCategoryDef>.AllDefsListForReading)
        {
            int removed = category.thingDefStyles?.RemoveAll(s => s == null || s.ThingDef == null || s.StyleDef == null) ?? 0;
            if (removed > 0)
            {
                GuardReport.Note(Name, category.modContentPack?.Name ?? "unknown mod", $"StyleCategoryDef {category.defName}.thingDefStyles",
                    $"dropped {removed} entries whose thing or style def did not resolve");
            }
        }
    }
}
