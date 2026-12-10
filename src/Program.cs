using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Text;
using System.Threading;
using System.Windows.Forms;

namespace ClaudeIsland
{
    internal static class Program
    {
        public const string Version = "0.2.0";

        /// <summary>Pipe name; tests override it with CCI_PIPE so they never touch a real daemon.</summary>
        public static string PipeName
        {
            get
            {
                string p = Environment.GetEnvironmentVariable("CCI_PIPE");
                return string.IsNullOrEmpty(p) ? "claude-code-island" : p;
            }
        }

        public static string ExePath
        {
            get { return Process.GetCurrentProcess().MainModule.FileName; }
        }

        /// <summary>The windowless twin of cci.exe (same code, GUI subsystem) used to host the island without a console.</summary>
        public static string DaemonExe
        {
            get
            {
                string twin = Path.Combine(Path.GetDirectoryName(ExePath), "cci-island.exe");
                return File.Exists(twin) ? twin : ExePath;
            }
        }

        [STAThread]
        static int Main(string[] args)
        {
            string mode = args.Length > 0 ? args[0].ToLowerInvariant() : "";
            if (mode.Length == 0 && Path.GetFileName(ExePath).StartsWith("cci-island", StringComparison.OrdinalIgnoreCase)) mode = "daemon";
            try
            {
                switch (mode)
                {
                    case "hook": return Client.RunHook();
                    case "daemon": return RunDaemon();
                    case "quit": return Quit();
                    case "demo": return Demo.Run(HasFlag(args, "--interactive"));
                    case "dump": return Preview.Dump(Opt(args, "--out", "."), Opt(args, "--lang", "en"), HasFlag(args, "--logo"));
                    case "doctor": return Doctor();
                    case "install-hooks": return HookSetup.Install(Opt(args, "--settings", HookSetup.DefaultSettingsPath()), ExePath, Console.Out);
                    case "uninstall-hooks": return HookSetup.Uninstall(Opt(args, "--settings", HookSetup.DefaultSettingsPath()), Console.Out);
                    case "notify-setup": return NotifySetup(args);
                    case "notify-test": return NotifyTest();
                    case "pill": return PillCmd(args);
                    case "selftest": return Selftest.Run();
                    case "version": case "--version": case "-v": Console.WriteLine("claude-code-island " + Version); return 0;
                    default: Usage(); return mode.Length == 0 || mode == "help" || mode == "--help" || mode == "-h" ? 0 : 2;
                }
            }
            catch (Exception ex)
            {
                if (mode == "hook") return 0;                  // a hook must never break Claude Code
                Console.Error.WriteLine("Error: " + ex.Message);
                return 1;
            }
        }

        static void Usage()
        {
            Console.WriteLine("claude-code-island " + Version + " - a Windows 11 style notification island for Claude Code");
            Console.WriteLine();
            Console.WriteLine("  cci install-hooks [--settings <file>]   register the hooks in ~/.claude/settings.json (backup first)");
            Console.WriteLine("  cci uninstall-hooks [--settings <file>] remove them again");
            Console.WriteLine("  cci demo [--interactive]                play a few example notifications");
            Console.WriteLine("  cci notify-setup [--topic <t>] [--server <url>]  send alerts to your phone and watch through ntfy");
            Console.WriteLine("  cci notify-test                         send a test alert now");
            Console.WriteLine("  cci pill on|off                         show or hide the always-on pastille (also: Hide button in its list)");
            Console.WriteLine("  cci doctor                              print a diagnostic report (attach it to bug reports)");
            Console.WriteLine("  cci quit                                stop the background island");
            Console.WriteLine("  cci dump --out <dir> [--lang en|fr] [--logo]  render preview PNGs (logo only with --logo)");
            Console.WriteLine("  cci selftest                            run the built-in tests (briefly shows cards on screen)");
            Console.WriteLine("  cci hook                                (used by Claude Code) read an event on stdin");
        }

        static bool HasFlag(string[] a, string flag)
        {
            foreach (string s in a) if (string.Equals(s, flag, StringComparison.OrdinalIgnoreCase)) return true;
            return false;
        }

        static string Opt(string[] a, string name, string fallback)
        {
            for (int i = 0; i < a.Length - 1; i++)
                if (string.Equals(a[i], name, StringComparison.OrdinalIgnoreCase)) return a[i + 1];
            return fallback;
        }

        static int RunDaemon()
        {
            bool created;
            using (Mutex single = new Mutex(true, "Local\\" + PipeName + "-daemon", out created))
            {
                if (!created) return 0;                         // already running
                Native.SetProcessDPIAware();
                Application.EnableVisualStyles();
                Config cfg = Config.Load();
                Strings.Init(cfg.Language);
                AppIcon.Enabled = cfg.Logo;
                Host host = new Host(cfg);
                host.StartPipeServer();
                Application.Run(host);
                GC.KeepAlive(single);
            }
            return 0;
        }

        static int Quit()
        {
            Console.WriteLine(Client.Quit() ? "The island was asked to stop." : "The island is not running.");
            return 0;
        }

        static bool French()
        {
            return System.Globalization.CultureInfo.CurrentUICulture.TwoLetterISOLanguageName.ToLowerInvariant() == "fr";
        }

        /// <summary>Writes ntfyTopic (and optionally ntfyServer) into config.json, keeping every other key.</summary>
        static int NotifySetup(string[] args)
        {
            Dictionary<string, object> d = null;
            try { if (File.Exists(Config.FilePath)) d = Json.ParseObject(File.ReadAllText(Config.FilePath)); } catch (Exception) { }
            if (d == null)
            {
                if (File.Exists(Config.FilePath)) { Console.Error.WriteLine("Error: " + Config.FilePath + " is not valid JSON; fix or delete it first. Nothing was changed."); return 1; }
                d = new Dictionary<string, object>();
            }
            string topic = Opt(args, "--topic", null) ?? Json.Str(d, "ntfyTopic") ?? Push.NewTopic();
            if (!Push.ValidTopic(topic)) { Console.Error.WriteLine("Error: a topic may only contain letters, digits, - and _ (64 characters max)."); return 1; }
            d["ntfyTopic"] = topic;
            string server = Opt(args, "--server", null);
            if (server != null) d["ntfyServer"] = server;
            Directory.CreateDirectory(Config.Dir);
            File.WriteAllText(Config.FilePath, Json.Pretty(d), new UTF8Encoding(false));
            Client.Quit();                                   // the island re-reads the config when it restarts on the next event

            bool fr = French();
            Console.WriteLine(fr ? "Alertes t\u00e9l\u00e9phone / montre activ\u00e9es." : "Phone / watch alerts are on.");
            Console.WriteLine("  topic:  " + topic);
            Console.WriteLine("  server: " + (Json.Str(d, "ntfyServer") ?? "https://ntfy.sh"));
            Console.WriteLine();
            if (fr)
            {
                Console.WriteLine("\u00c0 faire sur votre iPhone :");
                Console.WriteLine("  1. Installez l'app \"ntfy\" (App Store), autorisez ses notifications.");
                Console.WriteLine("  2. Dans ntfy : + > Subscribe to topic > entrez le topic ci-dessus (laissez le serveur ntfy.sh).");
                Console.WriteLine("  3. Sur l'app Watch de l'iPhone : Notifications > ntfy > Dupliquer l'iPhone (par d\u00e9faut).");
                Console.WriteLine("     La montre re\u00e7oit les alertes quand l'iPhone est verrouill\u00e9.");
                Console.WriteLine("  4. Testez : cci notify-test");
                Console.WriteLine();
                Console.WriteLine("Le nom du topic est le seul secret sur le serveur public : ne le partagez pas.");
                Console.WriteLine("Par d\u00e9faut seuls le projet, la branche et le type d'alerte sont envoy\u00e9s, jamais les commandes.");
            }
            else
            {
                Console.WriteLine("On your iPhone:");
                Console.WriteLine("  1. Install the \"ntfy\" app (App Store) and allow its notifications.");
                Console.WriteLine("  2. In ntfy: + > Subscribe to topic > enter the topic above (keep the ntfy.sh server).");
                Console.WriteLine("  3. In the iPhone Watch app: Notifications > ntfy > Mirror iPhone Alerts (the default).");
                Console.WriteLine("     The watch gets alerts while the iPhone is locked.");
                Console.WriteLine("  4. Test it: cci notify-test");
                Console.WriteLine();
                Console.WriteLine("On the public server the topic name is the only secret: do not share it.");
                Console.WriteLine("By default only project, branch and alert type are sent, never commands.");
            }
            return 0;
        }

        /// <summary>cci pill on|off: writes "pill" into config.json and restarts the island so it takes effect.</summary>
        static int PillCmd(string[] args)
        {
            string v = args.Length > 1 ? args[1].ToLowerInvariant() : "";
            if (v != "on" && v != "off") { Console.WriteLine("Usage: cci pill on|off"); return 2; }
            string err;
            if (!Config.SetKey("pill", v == "on", out err)) { Console.Error.WriteLine("Error: " + err); return 1; }
            Client.Quit();                                   // the island re-reads the config when it restarts on the next event
            bool fr = French();
            if (v == "on") Console.WriteLine(fr ? "Pastille activ\u00e9e : elle r\u00e9appara\u00eet au prochain \u00e9v\u00e9nement de Claude Code." : "Pastille on: it comes back with the next Claude Code event.");
            else Console.WriteLine(fr ? "Pastille masqu\u00e9e. Pour la r\u00e9activer : cci pill on" : "Pastille hidden. To bring it back: cci pill on");
            return 0;
        }

        static int NotifyTest()
        {
            Config c = Config.Load();
            if (!Push.Enabled(c)) { Console.WriteLine("No topic configured. Run: cci notify-setup"); return 1; }
            string err;
            Strings.Init(c.Language);
            bool ok = Push.SendSync(c, Strings.T("p_test"), Strings.T("p_test_body"), 3, new string[] { "white_check_mark" }, out err);
            Console.WriteLine(ok ? "Sent to " + c.NtfyServer + ". Check your phone and watch." : "Failed: " + err);
            return ok ? 0 : 1;
        }

        /// <summary>Environment.OSVersion lies without a manifest; the registry does not.</summary>
        static string WindowsVersion()
        {
            try
            {
                string key = @"HKEY_LOCAL_MACHINE\SOFTWARE\Microsoft\Windows NT\CurrentVersion";
                object name = Microsoft.Win32.Registry.GetValue(key, "ProductName", null);
                object build = Microsoft.Win32.Registry.GetValue(key, "CurrentBuildNumber", null);
                object disp = Microsoft.Win32.Registry.GetValue(key, "DisplayVersion", null);
                return name + " " + disp + " (build " + build + ")";
            }
            catch (Exception) { return Environment.OSVersion.VersionString; }
        }

        static int Doctor()
        {
            Console.WriteLine("claude-code-island " + Version);
            Console.WriteLine("exe:        " + ExePath);
            Console.WriteLine("windows:    " + WindowsVersion() + (Environment.Is64BitOperatingSystem ? " x64" : " x86"));
            Console.WriteLine("clr:        " + Environment.Version);
            string pong = Client.Ping();
            Console.WriteLine("island:     " + (pong != null ? "running " + pong : "not running (it starts by itself on the first Claude Code event)"));
            string settings = HookSetup.DefaultSettingsPath();
            int n = HookSetup.CountInstalled(settings);
            Console.WriteLine("hooks:      " + n + "/" + HookSetup.EventCount + " events registered in " + settings);
            Console.WriteLine("config:     " + Config.FilePath + (File.Exists(Config.FilePath) ? "" : " (not created: defaults in use)"));
            Config c = Config.Load();
            Console.WriteLine("settings:   anchor=" + c.Anchor + " interactive=" + c.Interactive + " theme=" + c.Theme + " language=" + c.Language + " hotkeys=" + c.Hotkeys);
            Console.WriteLine("phone/watch: " + (Push.Enabled(c) ? "ntfy on (" + c.NtfyServer + ", topic " + c.NtfyTopic.Substring(0, Math.Min(6, c.NtfyTopic.Length)) + "..., "
                + (c.NtfyAlways ? "always" : "when away or unanswered") + (c.NtfyContent ? ", with content" : ", titles only") + ")" : "off (cci notify-setup to enable)"));
            Console.WriteLine("pill:       " + (c.Pill ? "on" : "off"));
            Console.WriteLine("events log: " + Config.LogPath);
            try
            {
                if (File.Exists(Config.LogPath))
                {
                    string[] lines = File.ReadAllLines(Config.LogPath);
                    Console.WriteLine("last events:");
                    for (int i = Math.Max(0, lines.Length - 8); i < lines.Length; i++) Console.WriteLine("  " + lines[i]);
                }
                else Console.WriteLine("last events: none yet");
            }
            catch (Exception) { }
            if (n == 0) Console.WriteLine("\nNext step: cci install-hooks");
            return 0;
        }
    }
}
