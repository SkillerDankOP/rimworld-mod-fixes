using System.Collections.Generic;
using System.Linq;
using Verse;

namespace WaylithHotfixes;

internal static class GuardReport
{
    private sealed class Guard
    {
        public string Name;
        public bool On;
        public string Why;
        public readonly Dictionary<string, int> Sites = new();
        public readonly List<string> Covers = new();
    }

    private static readonly Dictionary<string, Guard> guards = new();
    private static readonly object gate = new();

    public static void Register(string name, bool on, string why = null)
    {
        lock (gate)
        {
            guards[name] = new Guard { Name = name, On = on, Why = why };
        }
    }

    public static void Covers(string name, string mod, string method)
    {
        lock (gate)
        {
            if (guards.TryGetValue(name, out Guard guard))
            {
                guard.Covers.Add($"{mod} {method}");
            }
        }
    }

    public static bool Note(string name, string mod, string method, string detail)
    {
        string site = $"{mod} {method}";
        bool first;
        lock (gate)
        {
            if (!guards.TryGetValue(name, out Guard guard))
            {
                return false;
            }
            guard.Sites.TryGetValue(site, out int count);
            guard.Sites[site] = count + 1;
            first = count == 0;
        }
        if (first)
        {
            Log.Message($"{HotfixMod.Tag} guard '{name}' acted for {mod} {method}: {detail}");
        }
        return first;
    }

    public static string Summary()
    {
        lock (gate)
        {
            return string.Join("; ", guards.Values.Select(g =>
            {
                string state = g.On ? "on" : $"off{(g.Why == null ? "" : $" ({g.Why})")}";
                string covers = g.Covers.Count == 0 ? "" : $", covers {string.Join(", ", g.Covers.Take(12))}{(g.Covers.Count > 12 ? $" and {g.Covers.Count - 12} more" : "")}";
                string acted = g.Sites.Count == 0 ? ", no sites yet" : $", acted for {string.Join(", ", g.Sites.OrderByDescending(s => s.Value).Take(12).Select(s => $"{s.Key} x{s.Value}"))}";
                return $"{g.Name} [{state}{covers}{acted}]";
            }));
        }
    }
}
