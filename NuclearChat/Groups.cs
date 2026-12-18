using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;

namespace NuclearChat
{
    internal abstract class Group
    {
        private const int MaxMembers = 40;

        internal readonly float Started;
        internal float Last;
        internal readonly List<string> Members = new List<string>();
        internal int Dropped;

        protected Group(float now)
        {
            Started = now;
            Last = now;
        }

        // Seconds after the last line in which a new line still joins, and the most
        // seconds one group stays open.
        protected virtual float Window => 30f;
        protected virtual float MaxAge => 120f;

        internal bool Takes(float now) => now - Last <= Window && now - Started <= MaxAge;

        protected void Remember(string line)
        {
            if (Members.Count < MaxMembers) Members.Add(line);
            else Dropped++;
        }

        // One line only: exactly as the game wrote it.
        internal virtual string Render() => Members.Count == 1 && Dropped == 0 ? Members[0] : RenderGroup();

        protected abstract string RenderGroup();
    }

    // "<a>, <b> x2 were repaired", "<a>, <b> deployed at <airbase>", "<a>, <b> joined <faction>".
    internal sealed class ListGroup : Group
    {
        private readonly string prefix;
        private readonly string suffix;
        private readonly List<(string part, int count)> items = new List<(string, int)>();

        internal ListGroup(float now, string prefix, string suffix) : base(now)
        {
            this.prefix = prefix;
            this.suffix = suffix;
        }

        internal bool Add(string part, string line)
        {
            Style.Count(items, part);
            Remember(line);
            return true;
        }

        protected override string RenderGroup() => prefix + Style.List(items) + suffix;
    }

    internal static class ListParts
    {
        // "<name><marker><rest>", the name being the game's coloured name.
        internal static (string name, string rest)? Split(string line, string marker)
        {
            int at = line.IndexOf(marker, StringComparison.Ordinal);
            if (at <= 0) return null;
            return (line.Substring(0, at), line.Substring(at + marker.Length));
        }
    }

    // Joins and leaves: "Joined: A, B, +3. Left: C. Reconnected: D."
    internal sealed class PeopleGroup : Group
    {
        // By player ID: the name can change with the player number or server tag.
        private readonly List<(string id, string name)> joined = new List<(string, string)>();
        private readonly List<(string id, string name)> left = new List<(string, string)>();
        private readonly List<(string id, string name)> back = new List<(string, string)>();
        private string joinColor = "";

        internal PeopleGroup(float now) : base(now) { }

        internal bool Add(string id, string name, bool join, Arrival arrival, string line)
        {
            if (join && joinColor.Length == 0) joinColor = Style.ColorOf(line);
            foreach (var list in new[] { joined, left, back }) list.RemoveAll(p => p.id == id);
            (!join ? left : arrival == Arrival.Back ? back : joined).Add((id, name));
            Remember(line);
            return true;
        }

        // The game has no line for a reconnect, so a single one is written by the mod too.
        internal override string Render() => back.Count > 0 ? RenderGroup() : base.Render();

        protected override string RenderGroup()
        {
            var parts = new List<string>();
            if (joined.Count > 0) parts.Add(Style.Colored(joinColor, "Joined: " + Names(joined)));
            if (left.Count > 0) parts.Add("Left: " + Names(left));
            if (back.Count > 0) parts.Add(Style.Colored(joinColor, "Reconnected: " + Names(back)));
            return string.Join(". ", parts);
        }

        private static string Names(List<(string id, string name)> people)
            => Style.List(people.Select(p => (p.name, 1)).ToList());
    }

    // The players who were on the server before you: "Already here: A, B, +14".
    internal sealed class HereGroup : Group
    {
        private readonly List<(string part, int count)> names = new List<(string, int)>();
        private readonly string color;

        internal HereGroup(float now, string color) : base(now) { this.color = color; }

        internal bool Add(string name)
        {
            names.Add((name, 1));
            Remember(name);
            return true;
        }

        internal override string Render() => RenderGroup();

        protected override string RenderGroup() => Style.Colored(color, "Already here: " + Style.List(names));
    }
    // The coloured pieces of one kill line, taken from the line the game wrote:
    // "<killer> <verb> <victim>" or "<victim> <verb>".
    internal sealed class KillParts
    {
        internal string Key = "";
        internal string? Killer;
        internal string Verb = "";
        internal string Victim = "";
        internal string VictimColor = "";
        internal KillType Type;

        private const int ColorTagLength = 17; // <color=#RRGGBBAA>
        private const int CloseTagLength = 8;  // </color>

        internal static KillParts? Parse(KillInfo kill, string line)
        {
            bool hasKiller = kill.Killer != null;
            var verb = kill.Type.GetVerb(hasKiller, kill.Cause);
            int victimLength = ColorTagLength + kill.Victim.unitName.Length + CloseTagLength;
            var parts = new KillParts { Verb = verb, Type = kill.Type };
            if (hasKiller)
            {
                int killerLength = ColorTagLength + kill.Killer!.unitName.Length + CloseTagLength;
                if (line.Length != killerLength + 1 + verb.Length + 1 + victimLength) return null;
                parts.Killer = line.Substring(0, killerLength);
                parts.Victim = line.Substring(line.Length - victimLength);
                parts.Key = kill.Killer.id.ToString();
            }
            else
            {
                if (line.Length != victimLength + 1 + verb.Length) return null;
                parts.Victim = line.Substring(0, victimLength);
                parts.Key = "none:" + verb;
            }
            if (!parts.Victim.StartsWith("<color=#", StringComparison.Ordinal)) return null;
            if (parts.Killer != null && !parts.Killer.StartsWith("<color=#", StringComparison.Ordinal)) return null;
            parts.VictimColor = parts.Victim.Substring(8, 8);
            return parts;
        }
    }

    internal static class KillNames
    {
        internal static string Noun(KillType type, int count)
        {
            switch (type)
            {
                case KillType.Aircraft: return "aircraft";
                case KillType.Vehicle: return count == 1 ? "vehicle" : "vehicles";
                case KillType.Building: return count == 1 ? "building" : "buildings";
                case KillType.Missile: return count == 1 ? "missile" : "missiles";
                case KillType.Ship: return count == 1 ? "ship" : "ships";
                default: return "units";
            }
        }

        // "14 vehicles, 6 buildings, 3 aircraft", largest first.
        internal static string Counts(IEnumerable<(KillType type, int count)> counts)
            => string.Join(", ", counts.Where(c => c.count > 0).OrderByDescending(c => c.count).Select(c => $"{c.count} {Noun(c.type, c.count)}"));
    }

    // Kills by one attacker (or without one, by verb) close together.
    internal sealed class KillGroup : Group
    {
        private const int ListLimit = 4;

        private readonly float window;
        private string? killer;
        private readonly List<(string verb, string victim, string color, KillType type, int count)> items = new List<(string, string, string, KillType, int)>();

        internal KillGroup(float now, float window) : base(now) { this.window = window; }

        protected override float Window => window;

        internal bool Add(KillParts parts, string line)
        {
            killer ??= parts.Killer;
            int index = items.FindIndex(i => i.verb == parts.Verb && i.victim == parts.Victim);
            if (index >= 0) items[index] = (items[index].verb, items[index].victim, items[index].color, items[index].type, items[index].count + 1);
            else items.Add((parts.Verb, parts.Victim, parts.VictimColor, parts.Type, 1));
            Remember(line);
            return true;
        }

        protected override string RenderGroup()
        {
            return items.Count > ListLimit ? Summary() : Listed();
        }

        private string Listed()
        {
            var sb = new StringBuilder();
            if (killer != null)
            {
                sb.Append(killer);
                foreach (var verbGroup in items.GroupBy(i => i.verb))
                {
                    if (sb.Length > killer.Length) sb.Append(';');
                    sb.Append(' ').Append(verbGroup.Key).Append(' ');
                    sb.Append(Style.List(verbGroup.Select(i => (i.victim, i.count)).ToList(), ListLimit));
                }
                return sb.ToString();
            }
            sb.Append(Style.List(items.Select(i => (i.victim, i.count)).ToList(), ListLimit));
            if (items[0].verb.Length > 0) sb.Append(' ').Append(Plural(items[0].verb));
            return sb.ToString();
        }

        private string Summary()
        {
            var counts = items.GroupBy(i => i.type).Select(g => (g.Key, g.Sum(i => i.count))).ToList();
            int total = counts.Sum(c => c.Item2);
            var text = KillNames.Counts(counts);
            var colors = items.Select(i => i.color).Distinct().ToList();
            if (colors.Count == 1) text = "<color=#" + colors[0] + ">" + text + "</color>";
            if (killer == null)
                return text + (items[0].verb.Length > 0 ? " " + Plural(items[0].verb) : "");
            var verbs = items.Select(i => i.verb).Distinct().ToList();
            if (verbs.Count == 1) return killer + " " + verbs[0] + " " + text;
            return killer + " destroyed " + total + " targets: " + text;
        }

        private static string Plural(string verb)
            => verb.StartsWith("was ", StringComparison.Ordinal) ? "were " + verb.Substring(4) : verb;
    }

    // AI against AI: "Front: <BDF lost 4 vehicles, 1 ship>; <PALA lost 7 vehicles>".
    internal sealed class FrontGroup : Group
    {
        private const float Period = 20f;
        private readonly Dictionary<string, (string color, Dictionary<KillType, int> counts)> sides = new Dictionary<string, (string, Dictionary<KillType, int>)>();
        private readonly List<string> order = new List<string>();

        internal FrontGroup(float now) : base(now) { }

        protected override float Window => Period;
        protected override float MaxAge => Period;

        internal bool Add(KillInfo kill, string line)
        {
            var hq = kill.Victim.GetHQ();
            var side = hq != null && hq.faction != null ? hq.faction.factionName : "Neutral";
            string color = "";
            if (line.Length > 0)
            {
                // The victim is the last coloured name of the line.
                int at = line.LastIndexOf("<color=#", StringComparison.Ordinal);
                if (at >= 0 && line.Length >= at + 16) color = line.Substring(at + 8, 8);
            }
            if (!sides.TryGetValue(side, out var entry))
            {
                entry = (color, new Dictionary<KillType, int>());
                sides[side] = entry;
                order.Add(side);
            }
            entry.counts.TryGetValue(kill.Type, out int n);
            entry.counts[kill.Type] = n + 1;
            Remember(line);
            return true;
        }

        // Even a single kill shows as the summary, so the front line looks the same every time.
        internal override string Render() => RenderGroup();

        protected override string RenderGroup()
        {
            var parts = new List<string>();
            foreach (var side in order)
            {
                var (color, counts) = sides[side];
                var text = side + " lost " + KillNames.Counts(counts.Select(c => (c.Key, c.Value)));
                parts.Add(color.Length > 0 ? "<color=#" + color + ">" + text + "</color>" : text);
            }
            return "Front: " + string.Join("; ", parts);
        }
    }
}
