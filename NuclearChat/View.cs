using HarmonyLib;
using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace NuclearChat
{
    // Draws the messages into the game's own chat box: the same text objects, font,
    // colours, background and links. The game's two feeds stay empty while the mod runs;
    // the mod writes the text of both feed objects itself.
    internal static class View
    {
        internal const string LinkPrefix = "nuclearchat:";
        private const int WheelLines = 3;

        private static readonly AccessTools.FieldRef<MessageUI, TextMeshProUGUI> MessageText =
            AccessTools.FieldRefAccess<MessageUI, TextMeshProUGUI>("messageText");
        private static readonly AccessTools.FieldRef<MessageUI, TextMeshProUGUI> KillFeedText =
            AccessTools.FieldRefAccess<MessageUI, TextMeshProUGUI>("killFeedText");
        private static readonly AccessTools.FieldRef<MessageUI, GameObject> MessageBackground =
            AccessTools.FieldRefAccess<MessageUI, GameObject>("messageBackground");
        private static readonly AccessTools.FieldRef<MessageUI, ChatBox> Chat =
            AccessTools.FieldRefAccess<MessageUI, ChatBox>("chat");
        private static readonly AccessTools.FieldRef<MessageUI, MessageFeed> MessageFeedRef =
            AccessTools.FieldRefAccess<MessageUI, MessageFeed>("messageFeed");
        private static readonly AccessTools.FieldRef<MessageUI, MessageFeed> KillFeedRef =
            AccessTools.FieldRefAccess<MessageUI, MessageFeed>("killFeed");
        private static readonly AccessTools.FieldRef<ChatBox, TMP_InputField> ChatInput =
            AccessTools.FieldRefAccess<ChatBox, TMP_InputField>("input");

        private static MessageUI? ui;
        private static TextMeshProUGUI? chatText;
        private static TextMeshProUGUI? killText;
        private static RectTransform? box;
        private static RectTransform? chatArea;
        private static RectTransform? killArea;
        private static VerticalLayoutGroup? chatAreaLayout;
        private static LayoutElement? openSize;
        private static ChatBox? chat;
        private static MessageFeed? chatFeed;
        private static MessageFeed? killFeed;

        // The game's values, put back when the mod is switched off.
        private static float gameWidth;
        private static float gameChatFont;
        private static float gameKillFont;
        private static TextAnchor gameAlignment;

        private static bool applied;
        private static bool open;
        private static int offset;
        private static float nextExpiry = float.MaxValue;
        private static string shownChat = "";
        private static string shownKill = "";
        private static bool settingsChanged = true;
        private static bool subscribed;

        internal static bool HasVisible { get; private set; }

        internal static Feed? FeedOf(MessageFeed feed)
        {
            if (feed == chatFeed) return Feed.Chat;
            if (feed == killFeed) return Feed.Kill;
            return null;
        }

        internal static void Attach(MessageUI instance)
        {
            ui = instance;
            chatText = MessageText(instance);
            killText = KillFeedText(instance);
            box = MessageBackground(instance).GetComponent<RectTransform>();
            chat = Chat(instance);
            chatFeed = MessageFeedRef(instance);
            killFeed = KillFeedRef(instance);
            chatArea = chatText.transform.parent as RectTransform;
            killArea = killText.transform.parent as RectTransform;
            chatAreaLayout = chatArea != null ? chatArea.GetComponent<VerticalLayoutGroup>() : null;
            openSize = null;
            gameWidth = box.sizeDelta.x;
            gameChatFont = chatText.fontSize;
            gameKillFont = killText.fontSize;
            gameAlignment = chatAreaLayout != null ? chatAreaLayout.childAlignment : TextAnchor.UpperLeft;
            applied = false;
            open = false;
            offset = 0;
            shownChat = shownKill = "";
            HasVisible = false;
            Session.NewBox();
            if (!subscribed && Plugin.Instance != null)
            {
                Plugin.Instance.Changed += () => { settingsChanged = true; Store.Dirty = true; };
                subscribed = true;
            }
            Plugin.Log?.LogInfo($"Attached to the chat box (width {gameWidth}, font {gameChatFont}).");
            WarnChatUi();
        }

        private static bool warnedChatUi;

        // Chat UI (registry ID NO_ChatUI) takes over the same box; say so once in the box itself.
        private static void WarnChatUi()
        {
            if (warnedChatUi || !BepInEx.Bootstrap.Chainloader.PluginInfos.ContainsKey("NO_ChatUI")) return;
            warnedChatUi = true;
            const string text = "NuclearChat: the Chat UI mod is also installed. Both change this chat box; turn one of them off.";
            Plugin.Log?.LogWarning(text);
            Store.Add(Feed.Chat, "<color=#FFB800FF>" + text + "</color>");
        }

        internal static void Tick(MessageUI instance)
        {
            var settings = Plugin.Instance;
            if (settings == null) return;
            if (instance != ui) Attach(instance);
            if (chatText == null || killText == null || box == null || chat == null) return;

            if (!settings.Enabled.Value)
            {
                if (applied) Restore();
                return;
            }
            if (!applied || settingsChanged) Apply(settings);

            Store.Prune();
            int added = Store.TakeAdded();

            bool nowOpen = chat.gameObject.activeSelf;
            if (nowOpen != open)
            {
                open = nowOpen;
                offset = 0;
                SetOpenLayout(settings);
                Store.Dirty = true;
            }
            if (open)
            {
                if (offset > 0 && added > 0) offset += added;
                Scroll(settings);
                Click();
            }

            float now = Time.time;
            if (Store.Dirty || now >= nextExpiry)
            {
                Store.Dirty = false;
                Render(settings, now);
            }
        }

        private static void Apply(Settings settings)
        {
            // Lines the game queued before the mod took over would otherwise write over the text later.
            chatFeed?.Clear();
            killFeed?.Clear();
            box!.sizeDelta = new Vector2(settings.Width.Value, box.sizeDelta.y);
            chatText!.fontSize = settings.FontSize.Value;
            killText!.fontSize = settings.FontSize.Value;
            applied = true;
            settingsChanged = false;
            SetOpenLayout(settings);
            Store.Dirty = true;
        }

        private static void Restore()
        {
            open = false;
            SetOpenLayout(null);
            box!.sizeDelta = new Vector2(gameWidth, box.sizeDelta.y);
            chatText!.fontSize = gameChatFont;
            killText!.fontSize = gameKillFont;
            chatText.SetText(string.Empty);
            killText.SetText(string.Empty);
            shownChat = shownKill = "";
            HasVisible = false;
            applied = false;
        }

        // While the chat is open the chat area has a fixed height and holds the newest lines
        // at the bottom, just above the text field; the kill feed area joins the history.
        private static void SetOpenLayout(Settings? settings)
        {
            if (chatArea == null) return;
            bool on = open && settings != null;
            if (on && openSize == null)
            {
                openSize = chatArea.GetComponent<LayoutElement>() ?? chatArea.gameObject.AddComponent<LayoutElement>();
            }
            if (openSize != null)
            {
                openSize.enabled = on;
                if (on)
                {
                    openSize.minHeight = settings!.HistoryHeight.Value;
                    openSize.preferredHeight = settings.HistoryHeight.Value;
                }
            }
            if (chatAreaLayout != null) chatAreaLayout.childAlignment = on ? TextAnchor.LowerLeft : gameAlignment;
            if (killArea != null) killArea.gameObject.SetActive(!(on && settings!.HistoryKillFeed.Value));
            if (box != null) LayoutRebuilder.MarkLayoutForRebuild(box);
        }

        private static void Scroll(Settings settings)
        {
            int before = offset;
            if (chatArea != null && RectTransformUtility.RectangleContainsScreenPoint(chatArea, Input.mousePosition, null))
            {
                float wheel = Input.mouseScrollDelta.y;
                if (wheel > 0f) offset += WheelLines;
                else if (wheel < 0f) offset -= WheelLines;
            }
            int page = Mathf.Max(1, visibleCount - 1);
            if (Input.GetKeyDown(KeyCode.PageUp)) offset += page;
            if (Input.GetKeyDown(KeyCode.PageDown)) offset -= page;
            if (Input.GetKeyDown(KeyCode.End) && Input.GetKey(KeyCode.LeftControl)) offset = 0;
            offset = Mathf.Clamp(offset, 0, Mathf.Max(0, HistoryCount(settings) - 1));
            if (offset != before) Store.Dirty = true;
        }

        // A click on a grouped line shows or hides its single lines.
        private static void Click()
        {
            if (chatText == null || !Input.GetMouseButtonDown(0)) return;
            int link = TMP_TextUtilities.FindIntersectingLink(chatText, Input.mousePosition, null);
            if (link < 0 || link >= chatText.textInfo.linkCount) return;
            var id = chatText.textInfo.linkInfo[link].GetLinkID();
            if (!id.StartsWith(LinkPrefix, System.StringComparison.Ordinal)) return;
            if (!int.TryParse(id.Substring(LinkPrefix.Length), out int entry)) return;
            Store.Toggle(entry);
            // The click took the focus from the text field; give it back so typing goes on.
            var input = chat != null ? ChatInput(chat) : null;
            if (input != null) input.ActivateInputField();
        }

        private static int visibleCount;

        private static int HistoryCount(Settings settings)
        {
            if (settings.HistoryKillFeed.Value) return Store.History.Count;
            int n = 0;
            foreach (var e in Store.History) if (e.Feed == Feed.Chat) n++;
            return n;
        }

        private static void Render(Settings settings, float now)
        {
            bool runs = settings.Grouping.Value && settings.ChatRuns.Value;
            nextExpiry = float.MaxValue;
            int killLines = Mathf.Min(settings.MaxLines.Value, 5 * PlayerSettings.killFeedNbLines);
            string kill = Recent(Feed.Kill, killLines, now, runs);
            string chatLines;
            if (open)
            {
                chatLines = Window(settings, runs);
                if (settings.HistoryKillFeed.Value) kill = "";
            }
            else
            {
                chatLines = Recent(Feed.Chat, settings.MaxLines.Value, now, runs);
            }
            Set(chatText!, ref shownChat, chatLines);
            Set(killText!, ref shownKill, kill);
            HasVisible = open || chatLines.Length > 0 || kill.Length > 0;
        }

        private static void Set(TextMeshProUGUI text, ref string shown, string value)
        {
            if (value == shown) return;
            shown = value;
            text.SetText(value);
        }

        // The newest lines of one feed that are still on screen while the chat is closed.
        private static string Recent(Feed feed, int max, float now, bool runs)
        {
            var shown = new List<Entry>();
            for (int i = Store.History.Count - 1; i >= 0 && shown.Count < max; i--)
            {
                var e = Store.History[i];
                if (e.Feed != feed || e.Expire <= now) continue;
                shown.Add(e);
                if (e.Expire < nextExpiry) nextExpiry = e.Expire;
            }
            shown.Reverse();
            var lines = new List<string>(shown.Count);
            for (int i = 0; i < shown.Count; i++)
                lines.Add(shown[i].Render(runs && shown[i].RunsAfter(i > 0 ? shown[i - 1] : null), false));
            return string.Join("\n", lines);
        }

        // The history lines that fit the open box, ending `offset` lines above the newest.
        private static string Window(Settings settings, bool runs)
        {
            var entries = new List<Entry>();
            foreach (var e in Store.History)
                if (settings.HistoryKillFeed.Value || e.Feed == Feed.Chat) entries.Add(e);
            visibleCount = 0;
            if (entries.Count == 0) return "";

            float width = Mathf.Max(50f, chatArea != null && chatArea.rect.width > 1f ? chatArea.rect.width : settings.Width.Value - 12f);
            float room = settings.HistoryHeight.Value;
            string? footer = null;
            if (offset > 0)
            {
                footer = Style.Dim($"{offset} newer below (scroll down, or Page Down)");
                room -= Measure(footer, width);
            }
            var lines = new List<string>();
            float used = 0f;
            int top = -1;
            for (int i = entries.Count - 1 - offset; i >= 0; i--)
            {
                var e = entries[i];
                var text = e.Render(runs && e.RunsAfter(i > 0 ? entries[i - 1] : null), true);
                float h = Height(e, text, width);
                if (lines.Count > 0 && used + h > room) break;
                lines.Add(text);
                used += h;
                top = i;
            }
            visibleCount = lines.Count;
            // The top line has no line of its own player above it in the box: show the name.
            if (top >= 0 && lines.Count > 0) lines[lines.Count - 1] = entries[top].Render(false, true);
            lines.Reverse();
            if (footer != null) lines.Add(footer);
            return string.Join("\n", lines);
        }

        private static float Height(Entry e, string text, float width)
        {
            float font = chatText!.fontSize;
            if (e.MeasuredText != text || e.MeasuredWidth != width || e.MeasuredFont != font)
            {
                e.MeasuredText = text;
                e.MeasuredWidth = width;
                e.MeasuredFont = font;
                e.Height = Measure(text, width);
            }
            return e.Height;
        }

        private static float Measure(string text, float width) => chatText!.GetPreferredValues(text, width, 0f).y;
    }
}
