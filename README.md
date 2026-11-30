Some favourite mods throw errors or stop loading under RimWorld 1.7. Mod Fixes repairs the ones it knows, contains the ones it doesn't, and tells you which mod is to blame.

> **Still in active development.** This mod is new, so bugs can slip through. If something breaks, a comment saying what happened (with your Player.log from the RimWorld Logs folder) helps most. Replies can take a little while, thanks for your patience.

## Why Mod Fixes?
- **One broken patch no longer takes a mod down**: if one Harmony patch class fails, the rest of that mod still loads.
- **Fewer false alarms**: an XML patch whose target another mod already removed counts as applied, so the rest of its patch file still runs.
- **A readable log**: repeated errors are damped, and a fault census lists them by mod and method.
- **Reports, not guesses**: when two mods fight over the same patch, a report in your save data folder says which ones and who won.

## Fixed mods
- Graphics Settings+ texture loading, and a fallback for invalid DDS textures
- Better Stacktraces
- Humanoid Alien Races next to Anomaly Patch (lovin transpilers)
- Close Settlements and Micro Comms Console
- Mechs in Colonist Bar with Colored Mood Bar, and Useful Marks on the coloured mood bar
- Map Mode Framework next to ReGrowth
- TD Find Lib float sub-menus
- Growth Vats Overclocked debug spam
- Unreadable XML patch files (replaces RWLayout's guard)
- XML patch repairs for Combat Extended add-ons, EPOE Modular, Toughness Skill and more

## Requirements
- RimWorld 1.7 and [Harmony](https://steamcommunity.com/sharedfiles/filedetails/?id=2009463077).
- Place it right after Harmony, so its guards cover every mod that loads after it. The fixes themselves work at any position.

## Notes
- Errors from a mod's own patch that Mod Fixes replaces stay hidden unless the matching self-check fails.
- Reports live in your RimWorld save data folder, under the mod's own folder.
- Launch options: -ModFixesNoDamp turns the log damper off, -ModFixesNoArbitration the patch arbitration.
- Safe to add or remove at any time; it changes no save data.

## More mods by SkillerDankOP
- [Performance Helper](https://steamcommunity.com/sharedfiles/filedetails/?id=3848549396)
- [Minds](https://steamcommunity.com/sharedfiles/filedetails/?id=3848547369)

## Source and issues
[github.com/SkillerDankOP/rimworld-mod-fixes](https://github.com/SkillerDankOP/rimworld-mod-fixes)

## Building
- .NET 10 SDK and RimWorld 1.7 with Harmony. `dotnet build Source/WaylithHotfixes.csproj -c Release` also builds the Colored Mood Bar facade, which needs that mod installed (`-p:CmbDir=...`).
- `python tools/check.py` checks the patches and About.xml; CI runs it on every push.

## Repository layout
- `Mod/`: the mod folder as it ships; `LoadFolders.xml` loads `1.7/ColoredMoodBar` only beside CM Color Coded Mood Bar.
- `Source/`: the C# fixes and guards.
- `Facades/`: the type-forwarding assembly for Colored Mood Bar.
- `Tests/`: load-abort fixture mods and the script that boots them.
- `tools/`: log scanners for bug reports, and the CI check.

## Steam Workshop
[Mod Fixes](https://steamcommunity.com/sharedfiles/filedetails/?id=3848549353)
