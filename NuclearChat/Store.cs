using System;
using System.Collections.Generic;
using UnityEngine;

namespace NuclearChat
{
    internal enum Feed { Chat, Kill }

    // One line of the panel: a game line, or a group of game lines.
    internal sealed class Entry
    {
        private static int nextId;

        internal readonly int Id = ++nextId;
        internal readonly Feed Feed;
        internal readonly string Text;
        internal readonly Group? Group;
        internal int Count = 1;
        internal bool Expanded;
        internal float Expire;   // Time.time: on screen while the chat is closed until then
        internal float Changed;  // Time.time of the last line that joined it
        internal float Real;     // realtimeSinceStartup of the last change, for the history limit
        internal string? Sender;
        internal string? Body;
        internal bool Continuation;

        // Height cache for the history window.
        internal string? MeasuredText;
        internal float MeasuredWidth;
        internal float MeasuredFont;
        internal float Height;

        internal Entry(Feed feed, string text, Group? group)
        {
            Feed = feed;
            Text = text;
            Group = group;
        }

        // Shown as a run line (indented, without the name) only right under a line of the same player.
        internal bool RunsAfter(Entry? above) => Continuation && Body != null && above != null && above.Sender == Sender;

        internal string Render(bool asRun, bool members)
        {
            string head;
            if (Group != null) head = Group.Render();
            else if (asRun && Body != null) head = "<indent=1.5em>" + Body + "</indent>";
            else head = Text;
            if (Count > 1) head += Style.Counter(Count);
            if (Group == null || Group.Members.Count < 2) return head;
            head = "<link=\"" + View.LinkPrefix + Id + "\">" + head + "</link>";
            if (!Expanded || !members) return head;
            var lines = new System.Text.StringBuilder(head);
            foreach (var member in Group.Members)
                lines.Append('\n').Append("<indent=1.5em><size=90%>").Append(member).Append("</size></indent>");
            if (Group.Dropped > 0)
                lines.Append('\n').Append("<indent=1.5em><size=90%>").Append(Style.Dim($"+{Group.Dropped} more")).Append("</size></indent>");
            return lines.ToString();
        }
    }

    internal static class Store
    {
        private const float RepeatWindow = 60f;
        private const float RunWindow = 60f;
        private const int RepeatSearch = 60;

        internal static readonly List<Entry> History = new List<Entry>();
        private static readonly Dictionary<string, Entry> OpenGroups = new Dictionary<string, Entry>();

        internal static bool Dirty = true;
        internal static int Added;

        private static Settings S => Plugin.Instance!;

        internal static void Add(Feed feed, string text)
        {
            float now = Time.time;
            var settings = S;
            bool grouping = settings.Grouping.Value;
            var source = Context.Source;
            if (Context.Drop) return;

            if (grouping && source != Source.None && TryGroup(feed, text, source, now)) return;

            // Own kills and deaths always get their own line.
            bool own = source == Source.Kill && Context.Kill != null && Context.Kill.Own;
            if (grouping && settings.RepeatCounter.Value && !own && TryRepeat(feed, text, now)) return;

            var entry = new Entry(feed, text, null);
            if (source == Source.PlayerChat && Context.Sender != null)
            {
                entry.Sender = Context.Sender;
                int split = text.IndexOf("</link> ", StringComparison.Ordinal);
                if (split > 0)
                {
                    entry.Body = text.Substring(split + "</link> ".Length);
                    entry.Continuation = IsRun(entry.Sender, now);
                }
            }
            Insert(entry, text.Length, now);
        }

        // The last chat line is from the same player, recent and still on screen.
        private static bool IsRun(string sender, float now)
        {
            for (int i = History.Count - 1; i >= 0; i--)
            {
                var e = History[i];
                if (e.Feed != Feed.Chat) continue;
                return e.Sender == sender && now - e.Changed <= RunWindow && e.Expire > now;
            }
            return false;
        }

        private static bool TryRepeat(Feed feed, string text, float now)
        {
            for (int i = History.Count - 1, n = 0; i >= 0 && n < RepeatSearch; i--, n++)
            {
                var e = History[i];
                if (now - e.Changed > RepeatWindow) break;
                if (e.Feed != feed || e.Group != null || e.Text != text) continue;
                e.Count++;
                Touch(e, text.Length, now);
                return true;
            }
            return false;
        }

        private static bool TryGroup(Feed feed, string text, Source source, float now)
        {
            var settings = S;
            Group? fresh = null;
            string key;
            switch (source)
            {
                case Source.Kill:
                {
                    var kill = Context.Kill;
                    if (kill == null || kill.Own) return false;
                    // The AI summary counts combat losses without a verb. Keep floods
                    // in the regular burst feed so the game's flood wording survives.
                    if (settings.FrontSummary.Value && !kill.PlayerInvolved && kill.Cause == KillCause.None)
                    {
                        key = "front";
                        if (Join(key, feed, text, now, g => ((FrontGroup)g).Add(kill, text))) return true;
                        var front = new FrontGroup(now);
                        if (!front.Add(kill, text)) return false;
                        fresh = front;
                        break;
                    }
                    if (!settings.KillBursts.Value) return false;
                    var parts = KillParts.Parse(kill, text);
                    if (parts == null) return false;
                    key = "kill:" + kill.Cause + ":" + parts.Key;
                    if (Join(key, feed, text, now, g => ((KillGroup)g).Add(parts, text))) return true;
                    var group = new KillGroup(now, settings.KillBurstWindow.Value);
                    group.Add(parts, text);
                    fresh = group;
                    break;
                }
                case Source.Join:
                case Source.Leave:
                {
                    if (!settings.JoinLeave.Value || Context.Name == null || Context.PlayerKey == null) return false;
                    var name = Context.Name;
                    var id = Context.PlayerKey;
                    bool join = source == Source.Join;
                    var arrival = Context.Arrival;
                    if (join && arrival == Arrival.Silent) return true;
                    if (join && arrival == Arrival.Here)
                    {
                        key = "here";
                        if (Join(key, feed, text, now, g => ((HereGroup)g).Add(name))) return true;
                        var here = new HereGroup(now, Style.ColorOf(text));
                        here.Add(name);
                        fresh = here;
                        break;
                    }
                    key = "people";
                    if (Join(key, feed, text, now, g => ((PeopleGroup)g).Add(id, name, join, arrival, text))) return true;
                    var people = new PeopleGroup(now);
                    people.Add(id, name, join, arrival, text);
                    fresh = people;
                    break;
                }
                case Source.JoinFaction:
                {
                    if (!settings.JoinLeave.Value) return false;
                    var parts = ListParts.Split(text, " joined ");
                    if (parts == null) return false;
                    key = "faction:" + parts.Value.rest;
                    if (Join(key, feed, text, now, g => ((ListGroup)g).Add(parts.Value.name, text))) return true;
                    var group = new ListGroup(now, "", " joined " + parts.Value.rest);
                    group.Add(parts.Value.name, text);
                    fresh = group;
                    break;
                }
                case Source.Repair:
                {
                    if (!settings.SmallEvents.Value) return false;
                    var parts = ListParts.Split(text, " was repaired");
                    if (parts == null) return false;
                    key = "repair";
                    if (Join(key, feed, text, now, g => ((ListGroup)g).Add(parts.Value.name, text))) return true;
                    var group = new ListGroup(now, "", " were repaired");
                    group.Add(parts.Value.name, text);
                    fresh = group;
                    break;
                }
                case Source.Deployed:
                {
                    if (!settings.SmallEvents.Value) return false;
                    var parts = ListParts.Split(text, " deployed at ");
                    if (parts == null) return false;
                    int grid = parts.Value.rest.LastIndexOf(" / ", StringComparison.Ordinal);
                    var airbase = grid > 0 ? parts.Value.rest.Substring(0, grid) : parts.Value.rest;
                    key = "deployed:" + airbase;
                    if (Join(key, feed, text, now, g => ((ListGroup)g).Add(parts.Value.name, text))) return true;
                    var group = new ListGroup(now, "", " deployed at " + airbase);
                    group.Add(parts.Value.name, text);
                    fresh = group;
                    break;
                }
                default:
                    return false;
            }
            var entry = new Entry(feed, text, fresh);
            OpenGroups[key] = entry;
            Insert(entry, text.Length, now);
            return true;
        }

        // Adds the line to the open group with this key, if there is one that still takes lines.
        private static bool Join(string key, Feed feed, string text, float now, Func<Group, bool> add)
        {
            if (!OpenGroups.TryGetValue(key, out var entry)) return false;
            var group = entry.Group!;
            if (entry.Feed != feed || !group.Takes(now) || !History.Contains(entry))
            {
                OpenGroups.Remove(key);
                return false;
            }
            if (!add(group)) return false;
            group.Last = now;
            Touch(entry, text.Length, now);
            return true;
        }

        private static void Insert(Entry entry, int rawLength, float now)
        {
            entry.Expire = now + Duration(entry.Feed, rawLength);
            entry.Changed = now;
            entry.Real = Time.realtimeSinceStartup;
            History.Add(entry);
            Added++;
            Dirty = true;
        }

        // A line joined this entry: it moves to the bottom and stays on screen for the new line's time.
        private static void Touch(Entry entry, int rawLength, float now)
        {
            entry.Expire = Mathf.Max(entry.Expire, now + Duration(entry.Feed, rawLength));
            entry.Changed = now;
            entry.Real = Time.realtimeSinceStartup;
            int index = History.LastIndexOf(entry);
            if (index != History.Count - 1)
            {
                if (index >= 0) History.RemoveAt(index);
                History.Add(entry);
                Added++;
            }
            Dirty = true;
        }

        // Counted like the game: base time plus time per character of the raw line, colour codes included.
        private static float Duration(Feed feed, int rawLength)
        {
            var settings = S;
            float baseTime = feed == Feed.Chat ? settings.ChatTime.Value : settings.KillFeedTime.Value;
            return baseTime + settings.TimePerCharacter.Value * rawLength;
        }

        internal static void Prune()
        {
            float oldest = Time.realtimeSinceStartup - S.HistoryMinutes.Value * 60f;
            int remove = 0;
            while (remove < History.Count && History[remove].Real < oldest) remove++;
            if (remove > 0)
            {
                History.RemoveRange(0, remove);
                Dirty = true;
            }
            if (OpenGroups.Count == 0) return;
            float now = Time.time;
            var closed = new List<string>();
            foreach (var pair in OpenGroups)
                if (!pair.Value.Group!.Takes(now)) closed.Add(pair.Key);
            foreach (var key in closed) OpenGroups.Remove(key);
        }

        internal static void Clear(Feed feed)
        {
            History.RemoveAll(e => e.Feed == feed);
            Dirty = true;
        }

        // Another server: start empty, like the game's box.
        internal static void Reset()
        {
            History.Clear();
            OpenGroups.Clear();
            Added = 0;
            Dirty = true;
        }

        // Another map on the same server: the history stays, but the old lines are off the
        // closed box and nothing new joins them.
        internal static void CloseAll()
        {
            OpenGroups.Clear();
            foreach (var e in History)
            {
                e.Expire = float.MinValue;
                e.Changed = float.MinValue;
            }
            Dirty = true;
        }

        internal static void Toggle(int id)
        {
            foreach (var e in History)
            {
                if (e.Id != id) continue;
                e.Expanded = !e.Expanded;
                Dirty = true;
                return;
            }
        }

        internal static int TakeAdded()
        {
            int added = Added;
            Added = 0;
            return added;
        }
    }

    internal static class Style
    {
        internal const string DimColor = "#FFFFFF99";

        internal static string Dim(string text) => "<color=" + DimColor + ">" + text + "</color>";

        internal static string Counter(int count) => " " + Dim("×" + count);

        // The colour tag a game line starts with, or nothing.
        internal static string ColorOf(string line)
        {
            if (!line.StartsWith("<color=", StringComparison.Ordinal)) return "";
            int end = line.IndexOf('>');
            return end > 0 ? line.Substring(0, end + 1) : "";
        }

        internal static string Colored(string tag, string text) => tag.Length > 0 ? tag + text + "</color>" : text;

        // Names in a list, each with its count, the first few only.
        internal static string List(List<(string part, int count)> items, int max = 6)
        {
            var sb = new System.Text.StringBuilder();
            int shown = Math.Min(items.Count, max);
            for (int i = 0; i < shown; i++)
            {
                if (i > 0) sb.Append(", ");
                sb.Append(items[i].part);
                if (items[i].count > 1) sb.Append(Counter(items[i].count));
            }
            if (items.Count > shown) sb.Append(", ").Append(Dim($"+{items.Count - shown}"));
            return sb.ToString();
        }

        internal static void Count(List<(string part, int count)> items, string part)
        {
            for (int i = 0; i < items.Count; i++)
            {
                if (items[i].part != part) continue;
                items[i] = (part, items[i].count + 1);
                return;
            }
            items.Add((part, 1));
        }
    }
}
