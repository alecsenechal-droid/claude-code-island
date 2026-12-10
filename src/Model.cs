using System;
using System.Collections.Generic;
using System.IO;

namespace ClaudeIsland
{
    /// <summary>What a card is about. Drives the icon, color and default lifetime.</summary>
    internal enum CardKind
    {
        Permission, // Claude wants to run a tool
        Question,   // Claude asked you something (AskUserQuestion, MCP elicitation...)
        Plan,       // Claude has a plan to approve
        Waiting,    // Claude finished earlier and is waiting for your next message
        Done,       // Claude finished
        Error,      // The turn stopped with an error
        Info        // Anything else
    }

    internal static class KindInfo
    {
        /// <summary>Cards that need the user to act stay until resolved; the others fade on their own.</summary>
        public static bool NeedsYou(CardKind k)
        {
            return k == CardKind.Permission || k == CardKind.Question || k == CardKind.Plan;
        }
    }

    /// <summary>Everything needed to draw one card.</summary>
    internal sealed class CardModel
    {
        public string Key;            // same key = replace the existing card
        public string SessionId;
        public CardKind Kind;
        public string Project;        // working-folder name
        public string Branch;         // git branch, if any
        public string SessionLine;    // session title or first prompt, if known
        public string Headline;       // "Needs your permission"
        public string DetailLabel;    // "Bash"
        public string Detail;         // the command / question / summary
        public string[] Buttons;      // labels, e.g. Allow / Deny (empty = display only)
        public string[] ButtonResults;// result sent back for each button
        public string Hint;           // e.g. keyboard shortcut hint
        public int TtlMs;             // 0 = stays until resolved
        public string ToolName;       // e.g. Bash, AskUserQuestion
        public string ToolSignature;  // tool name + input, used to match the PostToolUse that resolves it
        public string Transcript;     // transcript file, used to notice progress
        public long TranscriptLength;
        public DateTime Created = DateTime.UtcNow;
        public string Cwd;
    }

    /// <summary>Where a session stands, as far as its hook events tell.</summary>
    internal enum SessionState { Idle, Working, NeedsYou, Waiting, Done, Error }

    /// <summary>One row of the pastille.</summary>
    internal sealed class PillItem
    {
        public string SessionId, Project, Branch, Cwd;
        public SessionState State;
        public DateTime Since;      // UTC
    }

    /// <summary>What the daemon remembers about each Claude Code session.</summary>
    internal sealed class SessionInfo
    {
        public SessionState State = SessionState.Idle;
        public DateTime StateSince = DateTime.UtcNow;
        public string Id;
        public string Cwd;
        public string Project;
        public string Branch;
        public string Title;        // custom session title (SessionStart.session_title)
        public string FirstPrompt;  // fallback label
        public string Transcript;
        public DateTime LastSeen = DateTime.UtcNow;

        public string Label { get { return !string.IsNullOrEmpty(Title) ? Title : FirstPrompt; } }
    }

    /// <summary>User settings from ~/.claude-code-island/config.json. Every key is optional.</summary>
    internal sealed class Config
    {
        public string Anchor = "top-center";     // top-center | top-right
        public bool Interactive = false;         // Allow / Deny buttons on permission cards (experimental)
        public int InteractiveTimeoutSec = 20;   // then fall back to the normal prompt
        public int MaxVisible = 5;
        public int TtlDoneSec = 8;
        public int TtlWaitingSec = 15;
        public int TtlInfoSec = 6;
        public int TtlErrorSec = 20;
        public bool DismissOnProgress = true;    // drop permission cards once the transcript moves on
        public bool Hotkeys = true;              // Ctrl+Alt+Y / N / X
        public string Theme = "auto";            // auto | light | dark
        public bool LogEvents = false;           // also log event content (commands, messages) locally; off = metadata only
        public string Language = "auto";         // auto | en | fr
        public bool Logo = true;                 // show the Claude icon from the installed Claude app (falls back to an initial)
        public bool Pill = true;                 // always-on pastille listing every session and its state

        // Phone / watch channel (ntfy). Off unless ntfyTopic is set.
        public string NtfyTopic = null;          // e.g. cci-abc... (create one with `cci notify-setup`)
        public string NtfyServer = "https://ntfy.sh";
        public string NtfyToken = null;          // only for a private/self-hosted server with access control
        public int NtfyDelaySec = 10;            // a card that needs you and is still unanswered after this long is pushed
        public int NtfyIdleSec = 60;             // away = no keyboard/mouse for this long: then everything is pushed at once
        public bool NtfyAlways = false;          // push every card immediately, even when you are at the PC
        public bool NtfyContent = false;         // include command / question / summary text (default: titles only)

        public static string Dir
        {
            get
            {
                string over = Environment.GetEnvironmentVariable("CCI_HOME");   // tests use a private folder
                if (!string.IsNullOrEmpty(over)) return over;
                return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), ".claude-code-island");
            }
        }
        public static string FilePath { get { return Path.Combine(Dir, "config.json"); } }
        public static string LogPath { get { return Path.Combine(Dir, "events.log"); } }

        /// <summary>Sets one key in config.json and keeps every other key. Refuses to touch a file that is not valid JSON.</summary>
        public static bool SetKey(string key, object value, out string error)
        {
            error = null;
            try
            {
                Dictionary<string, object> d = null;
                if (File.Exists(FilePath)) d = Json.ParseObject(File.ReadAllText(FilePath));
                if (d == null)
                {
                    if (File.Exists(FilePath)) { error = FilePath + " is not valid JSON; fix or delete it first."; return false; }
                    d = new Dictionary<string, object>();
                }
                d[key] = value;
                Directory.CreateDirectory(Dir);
                File.WriteAllText(FilePath, Json.Pretty(d), new System.Text.UTF8Encoding(false));
                return true;
            }
            catch (Exception ex) { error = ex.Message; return false; }
        }

        public static Config Load()
        {
            Config c = new Config();
            try
            {
                if (!File.Exists(FilePath)) return c;
                Dictionary<string, object> d = Json.ParseObject(File.ReadAllText(FilePath));
                if (d == null) return c;
                c.Anchor = Json.Str(d, "anchor") ?? c.Anchor;
                c.Interactive = Json.Bool(d, "interactive", c.Interactive);
                c.InteractiveTimeoutSec = Math.Max(3, Math.Min(120, Json.Int(d, "interactiveTimeoutSec", c.InteractiveTimeoutSec)));
                c.MaxVisible = Math.Max(1, Math.Min(10, Json.Int(d, "maxVisible", c.MaxVisible)));
                c.TtlDoneSec = Json.Int(d, "ttlDoneSec", c.TtlDoneSec);
                c.TtlWaitingSec = Json.Int(d, "ttlWaitingSec", c.TtlWaitingSec);
                c.TtlInfoSec = Json.Int(d, "ttlInfoSec", c.TtlInfoSec);
                c.TtlErrorSec = Json.Int(d, "ttlErrorSec", c.TtlErrorSec);
                c.DismissOnProgress = Json.Bool(d, "dismissOnProgress", c.DismissOnProgress);
                c.Hotkeys = Json.Bool(d, "hotkeys", c.Hotkeys);
                c.Theme = Json.Str(d, "theme") ?? c.Theme;
                c.LogEvents = Json.Bool(d, "logEvents", c.LogEvents);
                c.Language = Json.Str(d, "language") ?? c.Language;
                c.Logo = Json.Bool(d, "logo", c.Logo);
                c.Pill = Json.Bool(d, "pill", c.Pill);
                c.NtfyTopic = Json.Str(d, "ntfyTopic") ?? c.NtfyTopic;
                c.NtfyServer = Json.Str(d, "ntfyServer") ?? c.NtfyServer;
                c.NtfyToken = Json.Str(d, "ntfyToken") ?? c.NtfyToken;
                c.NtfyDelaySec = Math.Max(0, Math.Min(600, Json.Int(d, "ntfyDelaySec", c.NtfyDelaySec)));
                c.NtfyIdleSec = Math.Max(5, Math.Min(86400, Json.Int(d, "ntfyIdleSec", c.NtfyIdleSec)));
                c.NtfyAlways = Json.Bool(d, "ntfyAlways", c.NtfyAlways);
                c.NtfyContent = Json.Bool(d, "ntfyContent", c.NtfyContent);
            }
            catch { /* a broken config file must never break the island: use defaults */ }
            return c;
        }

        public int TtlFor(CardKind k)
        {
            switch (k)
            {
                case CardKind.Done: return TtlDoneSec * 1000;
                case CardKind.Waiting: return TtlWaitingSec * 1000;
                case CardKind.Error: return TtlErrorSec * 1000;
                case CardKind.Info: return TtlInfoSec * 1000;
                default: return 0;
            }
        }
    }
}
