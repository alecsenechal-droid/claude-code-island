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
        public const string Version = "0.1.0";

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
