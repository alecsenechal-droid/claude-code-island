using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Threading;
using System.Windows.Forms;

namespace ClaudeIsland
{
    /// <summary>
    /// Built-in tests: pure functions first, then the real island (in this process, on a private pipe)
    /// fed with realistic hook payloads. Cards are really created, so they flash on screen for a moment.
    /// </summary>
    internal static class Selftest
    {
        static int failures, checks;
        static Host host;
        static Config cfgRef;
        static int fakePort;
        static readonly List<string> pushes = new List<string>();

        // ---- a tiny fake ntfy server: records POST bodies and answers 200 ----

        static void StartFakeNtfy()
        {
            System.Net.Sockets.TcpListener l = new System.Net.Sockets.TcpListener(System.Net.IPAddress.Loopback, 0);
            l.Start();
            fakePort = ((System.Net.IPEndPoint)l.LocalEndpoint).Port;
            Thread t = new Thread(delegate ()
            {
                while (true)
                {
                    System.Net.Sockets.TcpClient c;
                    try { c = l.AcceptTcpClient(); } catch (Exception) { return; }
                    ThreadPool.QueueUserWorkItem(delegate { HandleFake(c); });
                }
            });
            t.IsBackground = true;
            t.Start();
        }

        static void HandleFake(System.Net.Sockets.TcpClient c)
        {
            try
            {
                using (c)
                {
                    System.Net.Sockets.NetworkStream s = c.GetStream();
                    s.ReadTimeout = 5000;
                    System.IO.MemoryStream ms = new System.IO.MemoryStream();
                    byte[] buf = new byte[4096];
                    int headerEnd = -1, need = -1;
                    while (true)
                    {
                        int n = s.Read(buf, 0, buf.Length);
                        if (n <= 0) break;
                        ms.Write(buf, 0, n);
                        byte[] all = ms.ToArray();
                        string text = System.Text.Encoding.UTF8.GetString(all);
                        if (headerEnd < 0)
                        {
                            headerEnd = text.IndexOf("\r\n\r\n", StringComparison.Ordinal);
                            if (headerEnd >= 0)
                            {
                                System.Text.RegularExpressions.Match m = System.Text.RegularExpressions.Regex.Match(text, "Content-Length:\\s*(\\d+)", System.Text.RegularExpressions.RegexOptions.IgnoreCase);
                                need = m.Success ? int.Parse(m.Groups[1].Value) : 0;
                            }
                        }
                        if (headerEnd >= 0 && System.Text.Encoding.UTF8.GetByteCount(text.Substring(headerEnd + 4)) >= need)
                        {
                            lock (pushes) pushes.Add(text.Substring(headerEnd + 4));
                            break;
                        }
                    }
                    byte[] resp = System.Text.Encoding.ASCII.GetBytes("HTTP/1.1 200 OK\r\nContent-Type: application/json\r\nContent-Length: 2\r\nConnection: close\r\n\r\n{}");
                    s.Write(resp, 0, resp.Length);
                }
            }
            catch (Exception) { }
        }

        static void ClearPushes() { lock (pushes) pushes.Clear(); }
        static int PushCount() { lock (pushes) return pushes.Count; }
        static string WaitPush(Func<string, bool> pred, int ms)
        {
            DateTime until = DateTime.UtcNow.AddMilliseconds(ms);
            while (DateTime.UtcNow < until)
            {
                lock (pushes) foreach (string b in pushes) if (pred == null || pred(b)) return b;
                Thread.Sleep(40);
            }
            return null;
        }

        static void Check(bool ok, string what)
        {
            checks++;
            if (!ok) failures++;
            Console.WriteLine((ok ? "  ok    " : "  FAIL  ") + what);
        }

        static Dictionary<string, object> Ev(string name, string session, string cwd, params object[] kv)
        {
            Dictionary<string, object> d = new Dictionary<string, object>();
            d["hook_event_name"] = name; d["session_id"] = session; d["cwd"] = cwd;
            for (int i = 0; i + 1 < kv.Length; i += 2) d[(string)kv[i]] = kv[i + 1];
            return d;
        }

        static Dictionary<string, object> Dict(params object[] kv)
        {
            Dictionary<string, object> d = new Dictionary<string, object>();
            for (int i = 0; i + 1 < kv.Length; i += 2) d[(string)kv[i]] = kv[i + 1];
            return d;
        }

        static void Send(Dictionary<string, object> e) { Client.Send(Json.Write(e), false, false, 0); }

        static T OnUi<T>(Func<T> f) { return (T)host.Invoke(f); }

        static bool WaitFor(Func<bool> cond, int ms)
        {
            DateTime until = DateTime.UtcNow.AddMilliseconds(ms);
            while (DateTime.UtcNow < until)
            {
                bool ok = false;
                try { ok = OnUi<bool>(cond); } catch (Exception) { }
                if (ok) return true;
                Thread.Sleep(30);
            }
            return false;
        }

        static int Live() { return OnUi<int>(delegate { int n = 0; foreach (CardWindow c in host.Cards) if (!c.Leaving) n++; return n; }); }
        static CardModel First() { return OnUi<CardModel>(delegate { foreach (CardWindow c in host.Cards) if (!c.Leaving) return c.Model; return null; }); }
        static bool Settles(int live) { return WaitFor(delegate { int n = 0; foreach (CardWindow c in host.Cards) if (!c.Leaving) n++; return n == live; }, 1500); }

        public static int Run()
        {
            Environment.SetEnvironmentVariable("CCI_PIPE", "cci-selftest-" + Process.Id());
            string home = Path.Combine(Path.GetTempPath(), "cci-selftest-home-" + Process.Id());
            Environment.SetEnvironmentVariable("CCI_HOME", home);                 // keep the real log and config untouched
            Native.SetProcessDPIAware();
            Strings.Init("en");
            Console.WriteLine("claude-code-island " + Program.Version + " selftest");

            Console.WriteLine("Pure functions");
            UnitTests();

            Console.WriteLine("Renderer");
            RenderTests();

            Console.WriteLine("Island (live)");
            Config cfg = new Config();
            cfg.Hotkeys = false; cfg.Interactive = true; cfg.TtlDoneSec = 1; cfg.DismissOnProgress = false;
            cfgRef = cfg;
            StartFakeNtfy();
            ManualResetEvent ready = new ManualResetEvent(false);
            Thread ui = new Thread(delegate ()
            {
                Application.EnableVisualStyles();
                host = new Host(cfg);
                host.StartPipeServer();
                ready.Set();
                Application.Run(host);
            });
            ui.SetApartmentState(ApartmentState.STA);
            ui.IsBackground = true;
            ui.Start();
            ready.WaitOne();
            DateTime until = DateTime.UtcNow.AddSeconds(5);
            while (Client.Ping() == null && DateTime.UtcNow < until) Thread.Sleep(50);
            Check(Client.Ping() != null, "daemon answers ping");

            try { LiveTests(); }
            catch (Exception ex) { Check(false, "live tests threw: " + ex); }

            Client.Quit();
            ui.Join(3000);
            Console.WriteLine();
            Console.WriteLine(failures == 0 ? "All " + checks + " checks passed." : failures + " of " + checks + " checks FAILED.");
            return failures == 0 ? 0 : 1;
        }

        static class Process { public static int Id() { return System.Diagnostics.Process.GetCurrentProcess().Id; } }

        // ------------------------------------------------------------------

        static void UnitTests()
        {
            Check(Client.DecisionJson("allow").Contains("\"behavior\":\"allow\""), "allow decision JSON");
            string deny = Client.DecisionJson("deny");
            Check(deny.Contains("\"behavior\":\"deny\"") && deny.Contains("\"message\""), "deny decision JSON carries a message");
            Check(Client.DecisionJson("ask") == null && Client.DecisionJson("none") == null, "no decision JSON when the island does not answer");
            Check(CardRenderer.Clean("a\r\nb\tc\u0007", 50) == "a\nb  c", "Clean strips control characters and keeps newlines");
            Check(CardRenderer.Clean(new string('x', 900), 100).Length == 101, "Clean caps the length");
            string topic = Push.NewTopic();
            Check(Push.ValidTopic(topic) && topic.Length >= 20 && topic != Push.NewTopic(), "generated ntfy topics are valid, long and random");
            Check(!Push.ValidTopic("has space") && !Push.ValidTopic("") && !Push.ValidTopic("a/b") && Push.ValidTopic("ok_topic-1"), "topic validation");
            Dictionary<string, object> pj = Json.ParseObject(Push.BuildJson("t", "Titre \u00e9", "msg", 4, new string[] { "lock" }));
            Check(Json.Str(pj, "title") == "Titre \u00e9" && Json.Int(pj, "priority", 0) == 4 && Json.Arr(pj, "tags").Count == 1, "push JSON keeps accents, priority and tags");

            Dictionary<string, object> parsed = Json.ParseObject("{\"a\":{\"b\":[1,2,3]},\"s\":\"\\u00e9\"}");
            Check(parsed != null && Json.Arr(Json.Obj(parsed, "a"), "b").Count == 3 && Json.Str(parsed, "s") == "\u00e9", "JSON parse");

            string dir = Path.Combine(Path.GetTempPath(), "cci-test-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(dir);
            try
            {
                string settings = Path.Combine(dir, "settings.json");
                File.WriteAllText(settings,
                    "{\"model\":\"opus\",\"hooks\":{\"Stop\":[{\"hooks\":[{\"type\":\"command\",\"command\":\"echo mine\"}]}],\"PreToolUse\":[{\"matcher\":\"Bash\",\"hooks\":[{\"type\":\"command\",\"command\":\"check.sh\"}]}]}}");
                string exe = @"C:\Users\Someone Else\.claude-code-island\cci.exe";
                StringWriter o = new StringWriter();
                Check(HookSetup.Install(settings, exe, o) == 0, "install-hooks succeeds");
                Check(HookSetup.CountInstalled(settings) == HookSetup.EventCount, "all events registered");
                Dictionary<string, object> after = Json.ParseObject(File.ReadAllText(settings));
                Check(Json.Str(after, "model") == "opus", "unrelated settings preserved");
                Dictionary<string, object> hooks = Json.Obj(after, "hooks");
                Check(Json.Arr(hooks, "PreToolUse").Count == 1, "foreign PreToolUse hook preserved");
                Check(Json.Arr(hooks, "Stop").Count == 2, "foreign Stop hook preserved next to ours");
                HookSetup.Install(settings, exe, o);
                Check(Json.Arr(Json.Obj(Json.ParseObject(File.ReadAllText(settings)), "hooks"), "Stop").Count == 2, "install is idempotent");
                Check(Directory.GetFiles(dir, "settings.json.cci-backup-*").Length >= 1, "backup written before editing");
                Check(HookSetup.Uninstall(settings, o) == 0 && HookSetup.CountInstalled(settings) == 0, "uninstall-hooks removes ours");
                Dictionary<string, object> gone = Json.Obj(Json.ParseObject(File.ReadAllText(settings)), "hooks");
                Check(Json.Arr(gone, "Stop").Count == 1 && Json.Arr(gone, "PreToolUse").Count == 1 && !gone.ContainsKey("PermissionRequest"),
                    "uninstall leaves foreign hooks and drops empty events");

                string broken = Path.Combine(dir, "broken.json");
                File.WriteAllText(broken, "{ not json");
                Check(HookSetup.Install(broken, exe, new StringWriter()) == 1 && File.ReadAllText(broken) == "{ not json", "unparseable settings are never overwritten");
            }
            finally { try { Directory.Delete(dir, true); } catch (Exception) { } }

            string repo = Path.Combine(Path.GetTempPath(), "cci-git-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(Path.Combine(repo, ".git"));
            Directory.CreateDirectory(Path.Combine(repo, "sub"));
            try
            {
                File.WriteAllText(Path.Combine(repo, ".git", "HEAD"), "ref: refs/heads/feat/x\n");
                Check(Git.Branch(Path.Combine(repo, "sub")) == "feat/x", "branch read from .git/HEAD (from a subfolder)");
                File.WriteAllText(Path.Combine(repo, ".git", "HEAD"), "0123456789abcdef0123456789abcdef01234567\n");
                Check(Git.Branch(repo) == "0123456", "detached HEAD shows a short hash");
            }
            finally { try { Directory.Delete(repo, true); } catch (Exception) { } }
        }

        static void RenderTests()
        {
            foreach (string theme in new string[] { "dark", "light" })
            foreach (float k in new float[] { 1f, 1.5f, 2f })
            {
                Palette p = Palette.Resolve(theme);
                bool ok = true;
                foreach (CardModel m in Samples.All())
                {
                    CardLayout lay;
                    using (Bitmap b = CardRenderer.Render(m, p, k, CardRenderer.HoverNone, out lay))
                    {
                        if (!new Rectangle(Point.Empty, b.Size).Contains(lay.Surface)) ok = false;
                        foreach (Rectangle r in lay.Buttons) if (!lay.Surface.Contains(r)) ok = false;
                        if (m.Buttons != null && lay.Buttons.Length != m.Buttons.Length) ok = false;
                        if (b.GetPixel(0, 0).A != 0) ok = false;                    // transparent corner outside the shadow
                    }
                }
                Check(ok, "all sample cards render inside their bitmap (" + theme + ", x" + k + ")");
            }
            foreach (string theme in new string[] { "dark", "light" })
            foreach (bool open in new bool[] { false, true })
            {
                PillLayout pl;
                List<PillItem> items = Preview.PillSamples();
                using (Bitmap pb = PillRenderer.Render(items, Palette.Resolve(theme), 1.25f, open, -1, out pl))
                {
                    bool ok = new Rectangle(Point.Empty, pb.Size).Contains(pl.Surface) && pb.GetPixel(0, 0).A == 0;
                    if (open) ok = ok && pl.Rows.Length == items.Count && pl.Close.Width > 0 && pl.Surface.Contains(pl.Close);
                    Check(ok, "pastille renders " + (open ? "open" : "collapsed") + " (" + theme + ")");
                }
            }
            CardModel evil = Samples.Make(CardKind.Permission, new string('W', 300), new string('B', 300), new string('S', 800),
                "Needs your permission", new string('L', 300), new string('x', 5000) + "\n\n\n\n\n\n\n");
            CardLayout l2;
            using (Bitmap b2 = CardRenderer.Render(evil, Palette.Resolve("dark"), 1.25f, CardRenderer.HoverNone, out l2))
                Check(b2.Height < 700 && b2.Width < 700, "absurdly long text stays bounded (" + b2.Width + "x" + b2.Height + ")");
        }

        // ------------------------------------------------------------------

        static void LiveTests()
        {
            string cwd = Path.Combine(Path.GetTempPath(), "proj-a");
            string s1 = "aaaa1111-0000", s2 = "bbbb2222-0000";

            // A bare Notification, then the richer PermissionRequest for the same prompt replaces it (no duplicate).
            Send(Ev("Notification", s1, cwd, "notification_type", "permission_prompt", "message", "Claude needs your permission to use Bash"));
            Check(WaitFor(delegate { return host.CardCount == 1; }, 3000), "permission_prompt notification shows a card");
            Check(First() != null && First().Kind == CardKind.Permission && First().Project == "proj-a", "card is a permission card labeled with the project folder");
            Dictionary<string, object> echo = Dict("command", "echo hi");
            Send(Ev("PermissionRequest", s1, cwd, "tool_name", "Bash", "tool_input", echo));
            Check(WaitFor(delegate { return host.Cards.Count > 0 && host.Cards[0].Model.Detail == "echo hi"; }, 2000), "PermissionRequest enriches the same card with the command");
            Check(Live() == 1, "no duplicate card for the same prompt");
            Check(First().ToolName == "Bash" && First().DetailLabel == "Bash", "card shows the tool name");

            // PostToolUse resolves it, but only for the same tool call.
            Send(Ev("PostToolUse", s1, cwd, "tool_name", "Bash", "tool_input", Dict("command", "echo other")));
            Thread.Sleep(300);
            Check(Live() == 1, "a different tool call does not dismiss the card");
            Send(Ev("PostToolUse", s1, cwd, "tool_name", "Bash", "tool_input", echo));
            Check(Settles(0), "PostToolUse of the same call dismisses the card");

            // Questions.
            Dictionary<string, object> q = Dict("header", "Auth", "question", "Which method?",
                "options", new List<object> { Dict("label", "OAuth"), Dict("label", "API key") });
            Send(Ev("PermissionRequest", s1, cwd, "tool_name", "AskUserQuestion", "tool_input", Dict("questions", new List<object> { q })));
            Check(WaitFor(delegate { return Live() == 1 && First().Kind == CardKind.Question; }, 3000), "AskUserQuestion shows a question card");
            Check(First().Detail.Contains("Which method?") && First().Detail.Contains("OAuth") && First().Detail.Contains("API key"), "question card lists the options");
            Send(Ev("UserPromptSubmit", s1, cwd, "prompt", "OAuth please"));
            Check(Settles(0), "answering in the terminal (next prompt) dismisses the card");

            // Plan.
            Send(Ev("PermissionRequest", s1, cwd, "tool_name", "ExitPlanMode", "tool_input", Dict("plan", "# Plan\n- one\n- two")));
            Check(WaitFor(delegate { return Live() == 1 && First().Kind == CardKind.Plan; }, 3000), "ExitPlanMode shows a plan card");
            Send(Ev("PostToolUse", s1, cwd, "tool_name", "ExitPlanMode", "tool_input", Dict("plan", "# Plan")));
            Check(Settles(0), "plan card goes away once the plan is decided");

            // Done fades by itself; SessionEnd clears everything.
            Send(Ev("Stop", s1, cwd, "last_assistant_message", "All **done**."));
            Check(WaitFor(delegate { return Live() == 1 && First().Kind == CardKind.Done; }, 3000), "Stop shows a Done card");
            Check(Settles(0), "Done card fades on its own (1 s TTL in the test)");
            Send(Ev("Stop", s1, cwd));
            Check(WaitFor(delegate { return Live() == 1; }, 3000), "another Done card");
            Send(Ev("SessionEnd", s1, cwd));
            Check(Settles(0), "SessionEnd clears the session's cards");

            // Two sessions in one folder get told apart.
            Send(Ev("UserPromptSubmit", s1, cwd, "prompt", "first"));
            Send(Ev("UserPromptSubmit", s2, cwd, "prompt", "second"));
            Send(Ev("Notification", s2, cwd, "notification_type", "idle_prompt", "message", "waiting"));
            Check(WaitFor(delegate { return Live() == 1 && First().Project.StartsWith("proj-a #"); }, 3000), "two sessions in one folder are told apart by a short id");
            Check(First().SessionLine == "second", "card shows the session's first prompt");
            Send(Ev("SessionEnd", s2, cwd));
            Send(Ev("SessionEnd", s1, cwd));
            Check(Settles(0), "clean slate");

            // The pastille follows each session's state.
            Send(Ev("UserPromptSubmit", s1, cwd, "prompt", "first task"));
            Check(WaitFor(delegate { return host.PillShown && host.PillItems.Count == 1; }, 3000), "pastille appears with the first session");
            Check(OnUi<SessionState>(delegate { return host.PillItems[0].State; }) == SessionState.Working, "prompt submitted: session is Working");
            Send(Ev("UserPromptSubmit", s2, cwd, "prompt", "second task"));
            Send(Ev("PermissionRequest", s2, cwd, "tool_name", "Bash", "tool_input", Dict("command", "echo pill")));
            Check(WaitFor(delegate { return host.PillItems.Count == 2 && host.PillItems[0].State == SessionState.NeedsYou; }, 3000), "a session waiting on you sorts first as NeedsYou");
            Send(Ev("PostToolUse", s2, cwd, "tool_name", "Bash", "tool_input", Dict("command", "echo pill")));
            Check(WaitFor(delegate { return host.PillItems.Count == 2 && host.PillItems[0].State == SessionState.Working; }, 3000), "tool finished: back to Working");
            Send(Ev("Stop", s1, cwd, "last_assistant_message", "ok"));
            Check(WaitFor(delegate { return host.PillItems.Exists(delegate (PillItem it) { return it.State == SessionState.Done; }); }, 3000), "Stop marks the session Done");
            Send(Ev("Notification", s2, cwd, "notification_type", "idle_prompt", "message", "waiting"));
            Check(WaitFor(delegate { return host.PillItems.Exists(delegate (PillItem it) { return it.State == SessionState.Waiting; }); }, 3000), "idle_prompt marks the session Waiting");
            Send(Ev("SessionEnd", s1, cwd));
            Send(Ev("SessionEnd", s2, cwd));
            Check(WaitFor(delegate { return !host.PillShown; }, 3000), "pastille goes away when no session is left");
            Settles(0);

            // The Hide button turns the pastille off and remembers it in config.json.
            Send(Ev("UserPromptSubmit", s1, cwd, "prompt", "hide me"));
            Check(WaitFor(delegate { return host.PillShown; }, 3000), "pastille is back for the hide test");
            OnUi<bool>(delegate { host.HidePill(); return true; });
            Check(WaitFor(delegate { return !host.PillShown; }, 3000), "Hide turns the pastille off");
            Dictionary<string, object> saved = Json.ParseObject(File.ReadAllText(Config.FilePath));
            Check(saved != null && !Json.Bool(saved, "pill", true), "Hide is saved as pill=false in config.json");
            Send(Ev("PostToolUse", s1, cwd, "tool_name", "Bash", "tool_input", Dict("command", "echo x")));
            Thread.Sleep(300);
            Check(!host.PillShown, "a hidden pastille stays hidden on new events");
            cfgRef.Pill = true;
            Send(Ev("SessionEnd", s1, cwd));
            Settles(0);

            // Phone / watch channel against a local fake ntfy server.
            cfgRef.NtfyTopic = "selftest-topic";
            cfgRef.NtfyServer = "http://127.0.0.1:" + fakePort;
            cfgRef.NtfyAlways = true; cfgRef.NtfyContent = false; cfgRef.NtfyDelaySec = 1; cfgRef.NtfyIdleSec = 100000;
            ClearPushes();
            Send(Ev("Stop", s1, cwd, "last_assistant_message", "Everything finished"));
            string body = WaitPush(null, 4000);
            Check(body != null, "a finished card is pushed to the phone");
            Dictionary<string, object> pj = Json.ParseObject(body);
            Check(pj != null && Json.Str(pj, "topic") == "selftest-topic" && Json.Str(pj, "title") == "Task finished", "push carries the topic and a plain-language title");
            Check(Json.Str(pj, "message").StartsWith("proj-a") && Json.Str(pj, "message").Contains("ready on your computer") && !body.Contains("Everything finished"), "message names the project; the assistant's text is not sent by default");
            Check(Json.Int(pj, "priority", 0) == 3, "finished is normal priority");
            Send(Ev("SessionEnd", s1, cwd)); Settles(0);

            ClearPushes();
            Send(Ev("PermissionRequest", s1, cwd, "tool_name", "Bash", "tool_input", Dict("command", "echo super-secret-command")));
            body = WaitPush(null, 4000);
            Check(body != null && !body.Contains("super-secret-command"), "a command never leaves the machine by default");
            Check(body != null && Json.Int(Json.ParseObject(body), "priority", 0) == 4, "a permission request is high priority");
            Send(Ev("SessionEnd", s1, cwd)); Settles(0);

            cfgRef.NtfyContent = true; ClearPushes();
            Send(Ev("PermissionRequest", s1, cwd, "tool_name", "Bash", "tool_input", Dict("command", "echo opted-in")));
            body = WaitPush(null, 4000);
            Check(body != null && body.Contains("echo opted-in"), "with ntfyContent the command is included");
            cfgRef.NtfyContent = false;
            Send(Ev("SessionEnd", s1, cwd)); Settles(0);

            cfgRef.NtfyAlways = false; ClearPushes();      // you are "at the PC": only unanswered cards are pushed, after the delay
            Dictionary<string, object> quick = Dict("command", "echo quick");
            Send(Ev("PermissionRequest", s1, cwd, "tool_name", "Bash", "tool_input", quick));
            Thread.Sleep(250);
            Send(Ev("PostToolUse", s1, cwd, "tool_name", "Bash", "tool_input", quick));
            Thread.Sleep(2600);
            Check(PushCount() == 0, "answered within the delay: nothing is pushed");
            Send(Ev("PermissionRequest", s1, cwd, "tool_name", "Bash", "tool_input", Dict("command", "echo slow")));
            Check(WaitPush(null, 4500) != null, "still unanswered after the delay: pushed");
            Send(Ev("SessionEnd", s1, cwd)); Settles(0);
            ClearPushes();
            Send(Ev("Stop", s1, cwd, "last_assistant_message", "done while you watch"));
            Thread.Sleep(1800);
            Check(PushCount() == 0, "finished while you are at the PC: not pushed");
            Send(Ev("SessionEnd", s1, cwd)); Settles(0);
            cfgRef.NtfyTopic = null;

            // Interactive permission: Allow, then Deny, then not interactive when no one waits.
            string reply = null;
            Thread t = new Thread(delegate () { reply = Client.Send(Json.Write(Ev("PermissionRequest", s1, cwd, "tool_name", "Bash", "tool_input", Dict("command", "rm -rf build"))), true, false, 15000); });
            t.Start();
            Check(WaitFor(delegate { return Live() == 1 && First().Buttons != null && First().Buttons.Length == 2; }, 3000), "interactive mode adds Allow / Deny buttons");
            Check(OnUi<bool>(delegate { return host.ResolveFirstPending("allow"); }), "Allow resolves the waiting card");
            t.Join(5000);
            Check(reply != null && reply.Contains("allow"), "hook receives the allow decision");
            Check(Settles(0), "card leaves after the click");

            reply = null;
            t = new Thread(delegate () { reply = Client.Send(Json.Write(Ev("PermissionRequest", s1, cwd, "tool_name", "Bash", "tool_input", Dict("command", "ls"))), true, false, 15000); });
            t.Start();
            Check(WaitFor(delegate { return Live() == 1 && First().Buttons != null; }, 3000), "second interactive card");
            OnUi<bool>(delegate { return host.ResolveFirstPending("deny"); });
            t.Join(5000);
            Check(reply != null && reply.Contains("deny"), "hook receives the deny decision");
            Settles(0);

            reply = Client.Send(Json.Write(Ev("PermissionRequest", s1, cwd, "tool_name", "Bash", "tool_input", Dict("command", "pwd"))), false, false, 0);
            Check(WaitFor(delegate { return Live() == 1 && First().Buttons == null; }, 3000), "without waiting, the card is display-only");
            Send(Ev("SessionEnd", s1, cwd));
            Settles(0);

            // Overflow keeps the stack bounded and drops the oldest passive card.
            for (int i = 0; i < 9; i++) Send(Ev("Stop", "sess-" + i, @"C:\work\p" + i, "last_assistant_message", "done " + i));
            Thread.Sleep(600);
            Check(Live() <= 5, "stack is capped (MaxVisible = 5), got " + Live());

            // Garbage must not hurt.
            Client.Send("not json at all", false, false, 0);
            Client.Send("{}", false, false, 0);
            Check(Client.Ping() != null, "daemon survives malformed input");
        }
    }
}
