using System;
using System.Collections.Generic;
using System.IO;
using System.Text;

namespace ClaudeIsland
{
    /// <summary>
    /// Adds and removes the island's hooks in a Claude Code settings.json.
    /// Only entries that run our own cci.exe are ever touched; everything else in the file is preserved,
    /// and a timestamped backup is written before any change.
    /// </summary>
    internal static class HookSetup
    {
        // event -> blocking? (only PermissionRequest may answer; everything else is fire-and-forget)
        static readonly string[] Events = new string[]
        {
            "Notification", "PermissionRequest", "Stop", "StopFailure", "SessionStart", "SessionEnd",
            "UserPromptSubmit", "PostToolUse", "PostToolUseFailure", "Elicitation", "ElicitationResult"
        };

        public static string DefaultSettingsPath()
        {
            return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), ".claude", "settings.json");
        }

        static bool IsOurs(object handler)
        {
            Dictionary<string, object> h = handler as Dictionary<string, object>;
            if (h == null) return false;
            string cmd = Json.Str(h, "command");
            if (string.IsNullOrEmpty(cmd)) return false;
            string file = cmd.Replace('/', '\\');
            int slash = file.LastIndexOf('\\');
            if (slash >= 0) file = file.Substring(slash + 1);
            if (!string.Equals(file.Trim('"'), "cci.exe", StringComparison.OrdinalIgnoreCase)) return false;
            List<object> args = Json.Arr(h, "args");
            if (args.Count > 0) return Convert.ToString(args[0]) == "hook";
            return cmd.IndexOf(" hook", StringComparison.OrdinalIgnoreCase) >= 0;   // shell-form: "...cci.exe" hook
        }

        static Dictionary<string, object> Load(string path, out string error)
        {
            error = null;
            if (!File.Exists(path)) return new Dictionary<string, object>();
            string text = File.ReadAllText(path, Encoding.UTF8);
            if (text.Trim().Length == 0) return new Dictionary<string, object>();
            Dictionary<string, object> d = Json.ParseObject(text);
            if (d == null) error = "could not parse " + path + " as JSON (comments or a trailing comma?). Nothing was changed.";
            return d;
        }

        static void Save(string path, Dictionary<string, object> settings)
        {
            Directory.CreateDirectory(Path.GetDirectoryName(path));
            if (File.Exists(path))
                File.Copy(path, path + ".cci-backup-" + DateTime.Now.ToString("yyyyMMdd-HHmmss"), true);
            File.WriteAllText(path, Json.Pretty(settings), new UTF8Encoding(false));
        }

        /// <summary>Removes our entries from the hooks section; returns how many handlers were removed.</summary>
        static int StripOurs(Dictionary<string, object> settings)
        {
            int removed = 0;
            Dictionary<string, object> hooks = Json.Obj(settings, "hooks");
            if (hooks == null) return 0;
            foreach (string ev in new List<string>(hooks.Keys))
            {
                List<object> groups = Json.Arr(hooks, ev);
                List<object> keep = new List<object>();
                foreach (object g in groups)
                {
                    Dictionary<string, object> group = g as Dictionary<string, object>;
                    if (group == null) { keep.Add(g); continue; }
                    List<object> handlers = Json.Arr(group, "hooks");
                    List<object> rest = new List<object>();
                    foreach (object h in handlers) { if (IsOurs(h)) removed++; else rest.Add(h); }
                    if (rest.Count == 0 && handlers.Count > 0) continue;       // group only held our handler
                    group["hooks"] = rest;
                    keep.Add(group);
                }
                if (keep.Count == 0) hooks.Remove(ev); else hooks[ev] = keep;
            }
            if (hooks.Count == 0) settings.Remove("hooks");
            return removed;
        }

        public static int Install(string settingsPath, string exePath, TextWriter o)
        {
            string err;
            Dictionary<string, object> settings = Load(settingsPath, out err);
            if (settings == null) { o.WriteLine("Error: " + err); return 1; }

            StripOurs(settings);                       // idempotent: re-running upgrades in place
            Dictionary<string, object> hooks = Json.Obj(settings, "hooks");
            if (hooks == null) { hooks = new Dictionary<string, object>(); settings["hooks"] = hooks; }

            foreach (string ev in Events)
            {
                Dictionary<string, object> handler = new Dictionary<string, object>();
                handler["type"] = "command";
                handler["command"] = exePath;
                handler["args"] = new List<object> { "hook" };
                if (ev == "PermissionRequest") handler["timeout"] = 130;   // seconds; only waits when interactive mode is on
                else handler["async"] = true;                               // never slow Claude Code down

                Dictionary<string, object> group = new Dictionary<string, object>();
                group["hooks"] = new List<object> { handler };

                List<object> groups = Json.Arr(hooks, ev);
                groups.Add(group);
                hooks[ev] = groups;
            }
            Save(settingsPath, settings);
            o.WriteLine("Hooks installed in " + settingsPath + " (" + Events.Length + " events).");
            o.WriteLine("Claude Code reloads hook changes from settings.json by itself; if a session ignores them, run /hooks once or restart it.");
            return 0;
        }

        public static int Uninstall(string settingsPath, TextWriter o)
        {
            string err;
            Dictionary<string, object> settings = Load(settingsPath, out err);
            if (settings == null) { o.WriteLine("Error: " + err); return 1; }
            int n = StripOurs(settings);
            if (n == 0) { o.WriteLine("No claude-code-island hooks found in " + settingsPath + "."); return 0; }
            Save(settingsPath, settings);
            o.WriteLine("Removed " + n + " hook handlers from " + settingsPath + ".");
            return 0;
        }

        /// <summary>How many of our events are registered in the file (0 when the file is missing or unreadable).</summary>
        public static int CountInstalled(string settingsPath)
        {
            string err;
            Dictionary<string, object> settings = Load(settingsPath, out err);
            if (settings == null) return 0;
            Dictionary<string, object> hooks = Json.Obj(settings, "hooks");
            if (hooks == null) return 0;
            int n = 0;
            foreach (string ev in Events)
            {
                bool found = false;
                foreach (object g in Json.Arr(hooks, ev))
                    foreach (object h in Json.Arr(g as Dictionary<string, object>, "hooks"))
                        if (IsOurs(h)) found = true;
                if (found) n++;
            }
            return n;
        }

        public static int EventCount { get { return Events.Length; } }
    }
}
