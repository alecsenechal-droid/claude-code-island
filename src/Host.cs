using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.IO.Pipes;
using System.Security.AccessControl;
using System.Security.Principal;
using System.Text;
using System.Threading;
using System.Windows.Forms;

namespace ClaudeIsland
{
    /// <summary>A permission card that is waiting for the user's click (interactive mode).</summary>
    internal sealed class Pending
    {
        public readonly ManualResetEvent Signal = new ManualResetEvent(false);
        public string Result;          // allow | deny | ask | timeout | gone
        public CardWindow Card;
        public int TimeoutMs;
    }

    /// <summary>
    /// The island daemon. One hidden window owns the UI thread; a pipe server receives hook events
    /// from <c>cci.exe hook</c>, turns them into cards, and animates a stack of them near the top of the screen.
    /// </summary>
    internal sealed class Host : Form
    {
        const int HotkeyAllow = 1, HotkeyDeny = 2, HotkeyDismiss = 3;

        readonly Config cfg;
        readonly float k;
        readonly Stopwatch clock = Stopwatch.StartNew();
        readonly List<CardWindow> cards = new List<CardWindow>();
        readonly Dictionary<string, SessionInfo> sessions = new Dictionary<string, SessionInfo>();
        readonly Dictionary<CardWindow, Pending> pendings = new Dictionary<CardWindow, Pending>();
        readonly System.Windows.Forms.Timer frame = new System.Windows.Forms.Timer();
        readonly System.Windows.Forms.Timer slow = new System.Windows.Forms.Timer();
        Screen screen;
        PillWindow pill;
        bool pillLeaving;
        volatile bool stopping;

        public Host(Config config)
        {
            cfg = config;
            using (Graphics g = Graphics.FromHwnd(IntPtr.Zero)) { k = g.DpiX / 96f; }
            FormBorderStyle = FormBorderStyle.None;
            ShowInTaskbar = false;
            Opacity = 0;
            StartPosition = FormStartPosition.Manual;
            Location = new Point(-32000, -32000);
            Size = new Size(1, 1);
            IntPtr unused = Handle;

            frame.Interval = 10; frame.Tick += delegate { Tick(); };
            slow.Interval = 1000; slow.Tick += delegate { SlowTick(); };
            slow.Start();
            if (cfg.Hotkeys)
            {
                int mods = Native.MOD_CONTROL | Native.MOD_ALT | Native.MOD_NOREPEAT;
                Native.RegisterHotKey(Handle, HotkeyAllow, mods, (int)Keys.Y);
                Native.RegisterHotKey(Handle, HotkeyDeny, mods, (int)Keys.N);
                Native.RegisterHotKey(Handle, HotkeyDismiss, mods, (int)Keys.X);
            }
        }

        protected override void SetVisibleCore(bool value) { base.SetVisibleCore(false); }

        double Now { get { return clock.Elapsed.TotalMilliseconds; } }

        /// <summary>Movement duration; zero when Windows "Animation effects" are off (cards then just appear, with a short fade).</summary>
        static double Motion(double ms) { return SystemInformation.UIEffectsEnabled ? ms : 0; }

        // =====================================================================
        //  Pipe server (background threads) -> UI thread
        // =====================================================================

        public void StartPipeServer()
        {
            Thread t = new Thread(PipeLoop);
            t.IsBackground = true;
            t.Name = "island-pipe";
            t.Start();
        }

        void PipeLoop()
        {
            PipeSecurity security = new PipeSecurity();
            // Only the current user can talk to the island.
            security.AddAccessRule(new PipeAccessRule(WindowsIdentity.GetCurrent().User, PipeAccessRights.FullControl, AccessControlType.Allow));
            while (!stopping)
            {
                NamedPipeServerStream pipe = null;
                try
                {
                    pipe = new NamedPipeServerStream(Program.PipeName, PipeDirection.InOut, NamedPipeServerStream.MaxAllowedServerInstances,
                        PipeTransmissionMode.Byte, PipeOptions.Asynchronous, 65536, 65536, security);
                    pipe.WaitForConnection();
                    NamedPipeServerStream conn = pipe;
                    pipe = null;
                    Thread h = new Thread(delegate () { HandleConnection(conn); });
                    h.IsBackground = true;
                    h.Start();
                }
                catch (Exception) { if (pipe != null) pipe.Dispose(); Thread.Sleep(200); }
            }
        }

        static string ReadLine(Stream s)
        {
            MemoryStream ms = new MemoryStream();
            byte[] one = new byte[1];
            while (ms.Length < 4 * 1024 * 1024)
            {
                int n = s.Read(one, 0, 1);
                if (n <= 0 || one[0] == (byte)'\n') break;
                ms.WriteByte(one[0]);
            }
            return Encoding.UTF8.GetString(ms.ToArray());
        }

        static void WriteLine(Stream s, string text)
        {
            byte[] b = Encoding.UTF8.GetBytes(text + "\n");
            s.Write(b, 0, b.Length);
            s.Flush();
        }

        void HandleConnection(NamedPipeServerStream pipe)
        {
            try
            {
                Dictionary<string, object> req = Json.ParseObject(ReadLine(pipe));
                string op = Json.Str(req, "op");
                if (op == "ping")
                {
                    WriteLine(pipe, "{\"ok\":true,\"version\":\"" + Program.Version + "\"}");
                }
                else if (op == "quit")
                {
                    BeginInvoke(new Action(delegate { Shutdown(); }));
                    try { WriteLine(pipe, "{\"ok\":true}"); } catch (Exception) { }
                }
                else if (op == "event")
                {
                    Dictionary<string, object> payload = Json.Obj(req, "payload");
                    bool wait = Json.Bool(req, "wait", false);
                    bool force = Json.Bool(req, "force", false);
                    Pending pend = null;
                    Invoke(new Action(delegate { pend = OnEvent(payload, wait, force); }));
                    if (pend == null) { WriteLine(pipe, "{\"decision\":\"none\"}"); return; }

                    byte[] buf = new byte[1];
                    IAsyncResult gone = pipe.BeginRead(buf, 0, 1, null, null); // completes when the hook process exits
                    int idx = WaitHandle.WaitAny(new WaitHandle[] { pend.Signal, gone.AsyncWaitHandle }, pend.TimeoutMs);
                    if (idx == 0)
                    {
                        WriteLine(pipe, "{\"decision\":\"" + pend.Result + "\"}");
                    }
                    else
                    {
                        string why = idx == 1 ? "gone" : "timeout";
                        BeginInvoke(new Action(delegate { Resolve(pend.Card, why); }));
                        if (idx != 1) WriteLine(pipe, "{\"decision\":\"ask\"}");
                    }
                }
                else
                {
                    WriteLine(pipe, "{\"ok\":false}");
                }
            }
            catch (Exception) { /* a broken client must never hurt the island */ }
            finally { try { pipe.Dispose(); } catch (Exception) { } }
        }

        void Shutdown()
        {
            stopping = true;
            Native.UnregisterHotKey(Handle, HotkeyAllow);
            Native.UnregisterHotKey(Handle, HotkeyDeny);
            Native.UnregisterHotKey(Handle, HotkeyDismiss);
            foreach (Pending p in new List<Pending>(pendings.Values)) { p.Result = "ask"; p.Signal.Set(); }
            Application.ExitThread();
        }

        // =====================================================================
        //  Hook events -> cards
        // =====================================================================

        /// <summary>Handles one hook payload (UI thread). Returns a Pending only for a card waiting on a click.</summary>
        public Pending OnEvent(Dictionary<string, object> e, bool wait, bool force)
        {
            try { return OnEventCore(e, wait, force); }
            finally { RefreshPill(); }
        }

        /// <summary>Maps a hook event to the session's state, which the pastille displays.</summary>
        void UpdateState(string ev, SessionInfo s, Dictionary<string, object> e)
        {
            switch (ev)
            {
                case "SessionStart": SetState(s, SessionState.Idle); break;
                case "UserPromptSubmit":
                case "PostToolUse":
                case "PostToolUseFailure":
                case "ElicitationResult": SetState(s, SessionState.Working); break;
                case "PermissionRequest":
                case "Elicitation": SetState(s, SessionState.NeedsYou); break;
                case "Stop": SetState(s, SessionState.Done); break;
                case "StopFailure": SetState(s, SessionState.Error); break;
                case "Notification":
                    switch (Json.Str(e, "notification_type"))
                    {
                        case "permission_prompt":
                        case "elicitation_dialog":
                        case "elicitation_url_dialog":
                        case "agent_needs_input": SetState(s, SessionState.NeedsYou); break;
                        case "idle_prompt": if (s.State != SessionState.NeedsYou) SetState(s, SessionState.Waiting); break;
                    }
                    break;
            }
        }

        static void SetState(SessionInfo s, SessionState st)
        {
            if (s.State == st) return;
            s.State = st;
            s.StateSince = DateTime.UtcNow;
        }

        Pending OnEventCore(Dictionary<string, object> e, bool wait, bool force)
        {
            if (e == null) return null;
            string ev = Json.Str(e, "hook_event_name") ?? "";
            SessionInfo s = Touch(e);
            LogEvent(ev, s, e);
            UpdateState(ev, s, e);

            switch (ev)
            {
                case "SessionStart":
                    {
                        string title = Json.Str(e, "session_title");
                        if (!string.IsNullOrEmpty(title)) s.Title = title;
                        return null;
                    }
                case "UserPromptSubmit":
                    {
                        string prompt = Json.Str(e, "prompt");
                        if (string.IsNullOrEmpty(s.FirstPrompt) && !string.IsNullOrEmpty(prompt)) s.FirstPrompt = FirstLine(prompt, 100);
                        DismissForSession(s.Id, true);
                        return null;
                    }
                case "SessionEnd":
                    DismissForSession(s.Id, false);
                    sessions.Remove(s.Id);
                    return null;
                case "PostToolUse":
                case "PostToolUseFailure":
                    ResolveByTool(s.Id, Json.Str(e, "tool_name"), e);
                    return null;
                case "ElicitationResult":
                    DismissKey(s.Id + ":attn");
                    return null;
                case "PermissionRequest":
                    return OnPermissionRequest(s, e, wait && (cfg.Interactive || force));
                case "Notification":
                    OnNotification(s, e);
                    return null;
                case "Elicitation":
                    {
                        CardModel m = NewCard(s, CardKind.Question, "attn", Strings.T("mcp"));
                        m.DetailLabel = Json.Str(e, "mcp_server_name");
                        m.Detail = Json.Str(e, "message");
                        Show(m, null);
                        return null;
                    }
                case "Stop":
                    {
                        DismissForSession(s.Id, true);
                        CardModel m = NewCard(s, CardKind.Done, "done", Strings.T("done"));
                        m.Detail = Summarize(Json.Str(e, "last_assistant_message"));
                        Show(m, null);
                        return null;
                    }
                case "StopFailure":
                    {
                        DismissForSession(s.Id, true);
                        CardModel m = NewCard(s, CardKind.Error, "err", Strings.T("error"));
                        m.Detail = Json.Str(e, "error") ?? Json.Str(e, "message") ?? Json.Str(e, "reason");
                        Show(m, null);
                        return null;
                    }
            }
            return null;
        }

        Pending OnPermissionRequest(SessionInfo s, Dictionary<string, object> e, bool interactiveAllowed)
        {
            string tool = Json.Str(e, "tool_name") ?? "tool";
            Dictionary<string, object> input = Json.Obj(e, "tool_input");
            CardModel m;

            if (tool == "AskUserQuestion")
            {
                m = NewCard(s, CardKind.Question, "attn", Strings.T("question"));
                List<object> qs = Json.Arr(input, "questions");
                Dictionary<string, object> q = qs.Count > 0 ? qs[0] as Dictionary<string, object> : null;
                m.DetailLabel = Json.Str(q, "header") ?? Strings.T("question_label");
                StringBuilder sb = new StringBuilder(Json.Str(q, "question") ?? "");
                foreach (object o in Json.Arr(q, "options"))
                {
                    string label = Json.Str(o as Dictionary<string, object>, "label");
                    if (!string.IsNullOrEmpty(label)) sb.Append("\n\u2022 ").Append(label);
                }
                if (qs.Count > 1) sb.Append("\n+").Append(qs.Count - 1).Append(' ').Append(Strings.T("more"));
                m.Detail = sb.ToString();
            }
            else if (tool == "ExitPlanMode")
            {
                m = NewCard(s, CardKind.Plan, "attn", Strings.T("plan"));
                m.DetailLabel = Strings.T("plan_label");
                m.Detail = Summarize(Json.Str(input, "plan"));
            }
            else
            {
                m = NewCard(s, CardKind.Permission, "attn", Strings.T("permission"));
                m.DetailLabel = ToolLabel(tool);
                m.Detail = ToolDetail(tool, input);
            }
            m.ToolName = tool;
            m.ToolSignature = tool + "|" + Json.Write(input ?? new Dictionary<string, object>());

            bool interactive = interactiveAllowed && m.Kind == CardKind.Permission;
            Pending pend = null;
            if (interactive)
            {
                m.Buttons = new string[] { Strings.T("allow"), Strings.T("deny") };
                m.ButtonResults = new string[] { "allow", "deny" };
                m.Hint = cfg.Hotkeys ? Strings.T("hint") : null;
                pend = new Pending();
                pend.TimeoutMs = cfg.InteractiveTimeoutSec * 1000;
            }
            CardWindow w = Show(m, pend);
            if (pend != null) pend.Card = w;
            return pend;
        }

        void OnNotification(SessionInfo s, Dictionary<string, object> e)
        {
            string type = Json.Str(e, "notification_type") ?? "";
            string message = Json.Str(e, "message");
            string title = Json.Str(e, "title");
            CardModel m;
            switch (type)
            {
                case "permission_prompt":
                    // PermissionRequest already shows a richer card (tool + command): don't duplicate it.
                    if (FindCard(s.Id + ":attn") != null) return;
                    m = NewCard(s, CardKind.Permission, "attn", Strings.T("permission"));
                    m.Detail = message;
                    break;
                case "idle_prompt":
                    if (FindCard(s.Id + ":attn") != null) return;
                    m = NewCard(s, CardKind.Waiting, "wait", Strings.T("waiting"));
                    m.Detail = message;
                    break;
                case "elicitation_dialog":
                case "elicitation_url_dialog":
                case "agent_needs_input":
                    if (FindCard(s.Id + ":attn") != null) return;
                    m = NewCard(s, CardKind.Question, "attn", Strings.T("mcp"));
                    m.Detail = message;
                    break;
                case "agent_completed":
                    m = NewCard(s, CardKind.Done, "done", Strings.T("done"));
                    m.Detail = message;
                    break;
                case "auth_success":
                    m = NewCard(s, CardKind.Info, "info", Strings.T("signedin"));
                    break;
                case "auth_storage_failure":
                    m = NewCard(s, CardKind.Error, "err", Strings.T("signinfail"));
                    m.Detail = message;
                    break;
                case "elicitation_complete":
                case "elicitation_response":
                    DismissKey(s.Id + ":attn");
                    return;
                default:
                    m = NewCard(s, CardKind.Info, "info:" + type, title ?? Strings.T("info"));
                    m.Detail = message;
                    break;
            }
            Show(m, null);
        }

        // ---------- helpers: sessions ----------

        SessionInfo Touch(Dictionary<string, object> e)
        {
            string id = Json.Str(e, "session_id") ?? "unknown";
            SessionInfo s;
            if (!sessions.TryGetValue(id, out s)) { s = new SessionInfo(); s.Id = id; sessions[id] = s; }
            s.LastSeen = DateTime.UtcNow;
            string cwd = Json.Str(e, "cwd");
            if (!string.IsNullOrEmpty(cwd) && cwd != s.Cwd)
            {
                s.Cwd = cwd;
                s.Project = ProjectName(cwd);
                s.Branch = Git.Branch(cwd);
            }
            else if (s.Branch == null && !string.IsNullOrEmpty(s.Cwd)) s.Branch = Git.Branch(s.Cwd);
            string tr = Json.Str(e, "transcript_path");
            if (!string.IsNullOrEmpty(tr)) s.Transcript = tr;
            // Forget sessions we have not heard from in a day.
            if (sessions.Count > 40)
            {
                List<string> old = new List<string>();
                foreach (KeyValuePair<string, SessionInfo> kv in sessions)
                    if ((DateTime.UtcNow - kv.Value.LastSeen).TotalHours > 24) old.Add(kv.Key);
                foreach (string o in old) sessions.Remove(o);
            }
            return s;
        }

        static string ProjectName(string cwd)
        {
            string t = cwd.TrimEnd('\\', '/');
            string name = Path.GetFileName(t);
            return string.IsNullOrEmpty(name) ? t : name;
        }

        /// <summary>Project name, with a short session id appended when two live sessions share a folder.</summary>
        string DisplayName(SessionInfo s)
        {
            string name = s.Project ?? "Claude Code";
            foreach (SessionInfo o in sessions.Values)
                if (o != s && o.Project == s.Project && (DateTime.UtcNow - o.LastSeen).TotalHours < 12)
                    return name + " #" + ShortId(s.Id);
            return name;
        }

        static string ShortId(string id) { return id.Length >= 4 ? id.Substring(0, 4) : id; }

        CardModel NewCard(SessionInfo s, CardKind kind, string key, string headline)
        {
            CardModel m = new CardModel();
            m.Key = s.Id + ":" + key;
            m.SessionId = s.Id;
            m.Kind = kind;
            m.Project = DisplayName(s);
            m.Branch = s.Branch;
            m.SessionLine = s.Label;
            m.Headline = headline;
            m.TtlMs = cfg.TtlFor(kind);
            m.Transcript = s.Transcript;
            m.TranscriptLength = FileLength(s.Transcript);
            m.Cwd = s.Cwd;
            return m;
        }

        static long FileLength(string path)
        {
            try { return string.IsNullOrEmpty(path) ? 0 : new FileInfo(path).Length; } catch (Exception) { return 0; }
        }

        static string FirstLine(string s, int max)
        {
            string t = CardRenderer.Clean(s, 400);
            int nl = t.IndexOf('\n');
            if (nl >= 0) t = t.Substring(0, nl);
            return t.Length > max ? t.Substring(0, max) + "\u2026" : t;
        }

        /// <summary>First few lines of a long message, with Markdown noise removed.</summary>
        static string Summarize(string text)
        {
            if (string.IsNullOrEmpty(text)) return null;
            string t = text.Replace("**", "").Replace("`", "").Replace("\r", "");
            string[] lines = t.Split('\n');
            StringBuilder sb = new StringBuilder();
            int taken = 0;
            foreach (string raw in lines)
            {
                string line = raw.Trim().TrimStart('#', ' ');
                if (line.Length == 0) continue;
                if (sb.Length > 0) sb.Append('\n');
                sb.Append(line);
                if (++taken >= 3 || sb.Length > 240) break;
            }
            return sb.ToString();
        }

        // ---------- helpers: tool text ----------

        static string ToolLabel(string tool)
        {
            if (tool.StartsWith("mcp__", StringComparison.Ordinal))
            {
                string[] parts = tool.Split(new string[] { "__" }, StringSplitOptions.RemoveEmptyEntries);
                if (parts.Length >= 3) return parts[1] + " \u00b7 " + parts[2];
            }
            return tool;
        }

        static string ToolDetail(string tool, Dictionary<string, object> input)
        {
            if (input == null) return null;
            string v;
            switch (tool)
            {
                case "Bash":
                case "PowerShell":
                    v = Json.Str(input, "command"); break;
                case "Write":
                case "Edit":
                case "MultiEdit":
                case "Read":
                case "NotebookEdit":
                    v = Json.Str(input, "file_path") ?? Json.Str(input, "notebook_path"); break;
                case "Glob":
                case "Grep":
                    v = Json.Str(input, "pattern"); break;
                case "WebFetch":
                    v = Json.Str(input, "url"); break;
                case "WebSearch":
                    v = Json.Str(input, "query"); break;
                case "Task":
                case "Agent":
                    v = Json.Str(input, "description") ?? Json.Str(input, "prompt"); break;
                default:
                    v = null; break;
            }
            return !string.IsNullOrEmpty(v) ? v : Json.Write(input);
        }

        // ---------- logging ----------

        void LogEvent(string ev, SessionInfo s, Dictionary<string, object> e)
        {
            try
            {
                Directory.CreateDirectory(Config.Dir);
                string path = Config.LogPath;
                FileInfo fi = new FileInfo(path);
                if (fi.Exists && fi.Length > 512 * 1024) File.Delete(path);
                StringBuilder sb = new StringBuilder();
                sb.Append(DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss")).Append("  ").Append(ev).Append("  session=").Append(ShortId(s.Id));
                string tool = Json.Str(e, "tool_name"), type = Json.Str(e, "notification_type");
                if (tool != null) sb.Append("  tool=").Append(tool);
                if (type != null) sb.Append("  type=").Append(type);
                if (cfg.LogEvents)
                {
                    string raw = Json.Write(e);
                    sb.Append("  ").Append(raw.Length > 600 ? raw.Substring(0, 600) : raw);
                }
                File.AppendAllText(path, sb.ToString() + "\r\n", Encoding.UTF8);
            }
            catch (Exception) { }
        }

        // =====================================================================
        //  Cards: create / replace / dismiss / layout / animate
        // =====================================================================

        CardWindow FindCard(string key)
        {
            foreach (CardWindow c in cards) if (!c.Leaving && c.Model.Key == key) return c;
            return null;
        }

        /// <summary>Shows a card, replacing any live card with the same key.</summary>
        public CardWindow Show(CardModel m, Pending pend)
        {
            double now = Now;
            Palette pal = Palette.Resolve(cfg.Theme);
            CardWindow w = FindCard(m.Key);
            if (w != null)
            {
                Pending old;
                if (pendings.TryGetValue(w, out old)) { old.Result = "ask"; old.Signal.Set(); pendings.Remove(w); }
                w.SetModel(m);
                w.DismissAt = m.TtlMs > 0 ? now + m.TtlMs : 0;
                if (pend != null) pendings[w] = pend;
                SetupCallbacks(w);
                Restack(false);
                w.Present();
                SchedulePush(w);
                return w;
            }

            if (screen == null || (cards.Count == 0 && !PillVisible)) screen = Screen.FromPoint(Cursor.Position);
            w = new CardWindow(m, pal, k);
            SetupCallbacks(w);
            w.DismissAt = m.TtlMs > 0 ? now + m.TtlMs : 0;
            if (pend != null) pendings[w] = pend;

            // Make room: drop the oldest card that does not need the user.
            if (cards.Count >= cfg.MaxVisible)
            {
                CardWindow victim = null;
                foreach (CardWindow c in cards)
                    if (!c.Leaving && !KindInfo.NeedsYou(c.Model.Kind) && (victim == null || c.Model.Created < victim.Model.Created)) victim = c;
                if (victim != null) Retire(victim);
            }

            Rectangle wa = screen.WorkingArea;
            w.X = PlaceX(wa, w);
            w.Y = wa.Top - w.BitmapHeight;           // start fully above the screen
            w.Alpha = 0;
            w.AAnim = new Anim(0, 255, now, 83, Curve.Linear);  // Fluent "Bare Minimum" fade
            cards.Add(w);
            Restack(true);
            w.Present();
            w.ShowNoActivate();
            if (!frame.Enabled) frame.Start();
            SchedulePush(w);
            return w;
        }

        // ---------- phone / watch (ntfy) ----------

        /// <summary>Decide when a card also goes to the phone: at once when you are away or ntfyAlways is on,
        /// after ntfyDelaySec when it needs you and is still unanswered, otherwise not at all.</summary>
        void SchedulePush(CardWindow w)
        {
            if (!Push.Enabled(cfg) || w.Pushed || w.Leaving) return;
            CardKind kind = w.Model.Kind;
            if (kind == CardKind.Info) return;
            bool away = Native.IdleSeconds() >= cfg.NtfyIdleSec;
            if (cfg.NtfyAlways || away) w.PushDue = DateTime.UtcNow;
            else if (KindInfo.NeedsYou(kind)) w.PushDue = DateTime.UtcNow.AddSeconds(cfg.NtfyDelaySec);
            else w.PushDue = DateTime.MinValue;
            if (w.PushDue != DateTime.MinValue && w.PushDue <= DateTime.UtcNow) DoPush(w);
        }

        void DoPush(CardWindow w)
        {
            w.PushDue = DateTime.MinValue;
            if (w.Pushed) return;
            w.Pushed = true;
            string title, message; int priority; string[] tags;
            Push.Describe(cfg, w.Model, out title, out message, out priority, out tags);
            Push.SendAsync(cfg, title, message, priority, tags);
        }

        void SetupCallbacks(CardWindow w)
        {
            w.ButtonClicked = delegate (CardWindow c, int i)
            {
                string[] r = c.Model.ButtonResults;
                Resolve(c, r != null && i < r.Length ? r[i] : "ask");
            };
            w.CloseClicked = delegate (CardWindow c) { Resolve(c, "ask"); };
            w.BodyClicked = delegate (CardWindow c)
            {
                JumpToSession(c.Model);
                if (!pendings.ContainsKey(c) && !KindInfo.NeedsYou(c.Model.Kind)) Retire(c);
            };
        }

        int PlaceX(Rectangle wa, CardWindow w)
        {
            int margin = (int)Math.Round(16 * k);
            if (string.Equals(cfg.Anchor, "top-right", StringComparison.OrdinalIgnoreCase))
                return wa.Right - margin - w.Lay.Surface.Width - w.Pad;
            return wa.Left + (wa.Width - w.Lay.BitmapSize.Width) / 2;
        }

        /// <summary>Stack the live cards from the top: cards that need you first, then newest first.</summary>
        void Restack(bool entering)
        {
            if (screen == null) return;
            double now = Now;
            Rectangle wa = screen.WorkingArea;
            List<CardWindow> order = new List<CardWindow>();
            foreach (CardWindow c in cards) if (!c.Leaving) order.Add(c);
            order.Sort(delegate (CardWindow a, CardWindow b)
            {
                int na = KindInfo.NeedsYou(a.Model.Kind) ? 0 : 1, nb = KindInfo.NeedsYou(b.Model.Kind) ? 0 : 1;
                if (na != nb) return na.CompareTo(nb);
                return b.Model.Created.CompareTo(a.Model.Created);
            });
            // The pastille, when shown, takes the very top; cards stack below it.
            int y = wa.Top + (int)Math.Round((PillVisible ? 8 + PillRenderer.CollapsedH + 10 : 12) * k);
            int gap = (int)Math.Round(8 * k);
            foreach (CardWindow c in order)
            {
                int target = y - c.Pad;
                c.X = PlaceX(wa, c);
                if (c.TargetY != target)
                {
                    bool fresh = c.TargetY == int.MinValue;
                    c.TargetY = target;
                    c.YAnim = fresh
                        ? new Anim(c.Y, target, now, Motion(333), Curve.Enter)      // Fluent "Direct Entrance"
                        : new Anim(c.Y, target, now, Motion(250), Curve.Move);      // Fluent "Point to Point"
                }
                y += c.SurfaceHeight + gap;
            }
        }

        void Retire(CardWindow c)
        {
            if (c.Leaving) return;
            double now = Now;
            c.Leaving = true;
            c.PushDue = DateTime.MinValue;                                                  // answered in time: no phone push
            c.AAnim = new Anim(c.Alpha, 0, now, 167, Curve.Linear);                         // always fade out
            c.YAnim = new Anim(c.Y, c.Y - 14 * k, now, Motion(167), Curve.Exit);            // Fluent "Soft Out"
            Pending p;
            if (pendings.TryGetValue(c, out p)) { p.Result = p.Result ?? "ask"; p.Signal.Set(); pendings.Remove(c); }
            Restack(false);
            if (!frame.Enabled) frame.Start();
        }

        /// <summary>Resolve a waiting card (button click, hotkey, timeout, or the hook process disappearing).</summary>
        void Resolve(CardWindow c, string result)
        {
            if (c == null) return;
            Pending p;
            if (pendings.TryGetValue(c, out p))
            {
                p.Result = result;
                p.Signal.Set();
                pendings.Remove(c);
            }
            SessionInfo si;
            if ((result == "allow" || result == "deny") && sessions.TryGetValue(c.Model.SessionId ?? "", out si) && si.State == SessionState.NeedsYou)
            {
                SetState(si, SessionState.Working);
                RefreshPill();
            }
            Retire(c);
        }

        void DismissKey(string key)
        {
            CardWindow c = FindCard(key);
            if (c != null) Resolve(c, "ask");
        }

        /// <summary>Remove a session's cards. With needsYouOnly, informational cards (Done...) stay.</summary>
        void DismissForSession(string sessionId, bool needsYouOnly)
        {
            foreach (CardWindow c in new List<CardWindow>(cards))
            {
                if (c.Leaving || c.Model.SessionId != sessionId) continue;
                if (needsYouOnly && !(KindInfo.NeedsYou(c.Model.Kind) || c.Model.Kind == CardKind.Waiting)) continue;
                Resolve(c, "ask");
            }
        }

        /// <summary>A tool finished: the permission or question that was waiting on it is over.</summary>
        void ResolveByTool(string sessionId, string tool, Dictionary<string, object> e)
        {
            string sig = null;
            foreach (CardWindow c in new List<CardWindow>(cards))
            {
                if (c.Leaving || c.Model.SessionId != sessionId || !KindInfo.NeedsYou(c.Model.Kind)) continue;
                CardModel m = c.Model;
                if (m.ToolSignature == null) { Resolve(c, "ask"); continue; }       // card came from a bare Notification
                if (m.ToolName == "AskUserQuestion" || m.ToolName == "ExitPlanMode")
                {
                    if (m.ToolName == tool) Resolve(c, "ask");
                    continue;
                }
                if (sig == null)
                {
                    Dictionary<string, object> input = Json.Obj(e, "tool_input");
                    sig = tool + "|" + Json.Write(input ?? new Dictionary<string, object>());
                }
                if (m.ToolSignature == sig) Resolve(c, "ask");
            }
        }

        // ---------- animation / timers ----------

        void Tick()
        {
            double now = Now;
            bool any = false;
            foreach (CardWindow c in new List<CardWindow>(cards))
            {
                if (c.YAnim != null) { c.Y = (int)Math.Round(c.YAnim.At(now)); if (c.YAnim.Done(now)) c.YAnim = null; }
                if (c.AAnim != null) { c.Alpha = c.AAnim.At(now); if (c.AAnim.Done(now)) { c.Alpha = c.AAnim.To; c.AAnim = null; } }
                c.Present();

                if (c.Leaving)
                {
                    if (c.AAnim == null)
                    {
                        cards.Remove(c);
                        c.HideWindow();
                        c.Dispose();
                        continue;
                    }
                }
                else if (c.DismissAt > 0)
                {
                    if (c.Hovered) c.DismissAt += 10;          // reading it: pause the countdown
                    else if (now >= c.DismissAt) Retire(c);
                }
                any = true;
            }
            if (pill != null)
            {
                bool animating = false;
                if (pill.YAnim != null) { pill.Y = (int)Math.Round(pill.YAnim.At(now)); if (pill.YAnim.Done(now)) pill.YAnim = null; else animating = true; }
                if (pill.AAnim != null) { pill.Alpha = pill.AAnim.At(now); if (pill.AAnim.Done(now)) { pill.Alpha = pill.AAnim.To; pill.AAnim = null; } else animating = true; }
                pill.Present();
                if (pillLeaving && pill.AAnim == null)
                {
                    pill.HideWindow(); pill.Dispose(); pill = null; pillLeaving = false;
                }
                else if (animating) any = true;
            }
            if (!any && cards.Count == 0 && pill == null) { frame.Stop(); screen = null; }
            else if (!any && cards.Count == 0 && !pillLeaving) frame.Stop();
        }

        /// <summary>Once a second: send overdue phone pushes, refresh the open list, and notice that a session
        /// moved on without telling us (answered in the terminal).</summary>
        void SlowTick()
        {
            DateTime utc = DateTime.UtcNow;
            foreach (CardWindow c in new List<CardWindow>(cards))
                if (!c.Leaving && !c.Pushed && c.PushDue != DateTime.MinValue && utc >= c.PushDue) DoPush(c);
            if (pill != null && pill.Expanded && !pillLeaving) RefreshPill();

            if (!cfg.DismissOnProgress) return;
            foreach (CardWindow c in new List<CardWindow>(cards))
            {
                CardModel m = c.Model;
                if (c.Leaving || m.Kind != CardKind.Permission || string.IsNullOrEmpty(m.Transcript)) continue;
                if ((DateTime.UtcNow - m.Created).TotalSeconds < 10) continue;
                if (FileLength(m.Transcript) > m.TranscriptLength) Resolve(c, "ask");
            }
        }

        // ---------- hotkeys / jump ----------

        protected override void WndProc(ref Message m)
        {
            if (m.Msg == Native.WM_HOTKEY)
            {
                int id = (int)m.WParam;
                if (id == HotkeyAllow || id == HotkeyDeny)
                {
                    ResolveFirstPending(id == HotkeyAllow ? "allow" : "deny");
                }
                else if (id == HotkeyDismiss)
                {
                    foreach (CardWindow c in new List<CardWindow>(cards)) if (!c.Leaving) Resolve(c, "ask");
                }
                return;
            }
            base.WndProc(ref m);
        }

        /// <summary>Best effort: bring forward a window whose title mentions the project folder.</summary>
        void JumpToSession(CardModel m) { JumpToProject(m.Project); }

        void JumpToProject(string project)
        {
            try
            {
                string name = project;
                int hash = name == null ? -1 : name.LastIndexOf(" #", StringComparison.Ordinal);
                if (hash > 0) name = name.Substring(0, hash);
                IntPtr self = Handle;
                foreach (IntPtr h in Native.FindWindows(name, self))
                {
                    bool ours = false;
                    foreach (CardWindow c in cards) if (c.Handle == h) ours = true;
                    if (ours) continue;
                    if (Native.IsIconic(h)) Native.ShowWindow(h, Native.SW_RESTORE);
                    Native.SetForegroundWindow(h);
                    return;
                }
            }
            catch (Exception) { }
        }

        // =====================================================================
        //  The pastille
        // =====================================================================

        bool PillVisible { get { return pill != null && !pillLeaving; } }

        static int Rank(SessionState s)
        {
            switch (s)
            {
                case SessionState.NeedsYou: return 0;
                case SessionState.Error: return 1;
                case SessionState.Waiting: return 2;
                case SessionState.Working: return 3;
                case SessionState.Done: return 4;
                default: return 5;
            }
        }

        /// <summary>Sessions to list, most urgent first. A "working" session silent for 30 minutes is shown idle.</summary>
        public List<PillItem> BuildItems()
        {
            List<PillItem> list = new List<PillItem>();
            DateTime now = DateTime.UtcNow;
            foreach (SessionInfo s in sessions.Values)
            {
                if ((now - s.LastSeen).TotalHours > 6) continue;
                PillItem it = new PillItem();
                it.SessionId = s.Id; it.Project = DisplayName(s); it.Branch = s.Branch; it.Cwd = s.Cwd;
                it.State = s.State; it.Since = s.StateSince;
                if (it.State == SessionState.Working && (now - s.LastSeen).TotalMinutes > 30) { it.State = SessionState.Idle; it.Since = s.LastSeen; }
                list.Add(it);
            }
            list.Sort(delegate (PillItem a, PillItem b)
            {
                int r = Rank(a.State).CompareTo(Rank(b.State));
                return r != 0 ? r : b.Since.CompareTo(a.Since);
            });
            return list;
        }

        int PillX(PillWindow p)
        {
            Rectangle wa = screen.WorkingArea;
            int margin = (int)Math.Round(16 * k);
            if (string.Equals(cfg.Anchor, "top-right", StringComparison.OrdinalIgnoreCase))
                return wa.Right - margin - p.SurfaceWidth - p.Pad;
            return wa.Left + (wa.Width - p.BitmapSize.Width) / 2;
        }

        int PillTargetY() { return screen.WorkingArea.Top + (int)Math.Round(8 * k) - pill.Pad; }

        /// <summary>Create, update or retire the pastille so it matches the sessions we know.</summary>
        void RefreshPill()
        {
            if (stopping) return;
            List<PillItem> items = BuildItems();
            bool want = cfg.Pill && items.Count > 0;
            if (!want)
            {
                if (pill != null && !pillLeaving) RetirePill();
                return;
            }
            if (pill == null || pillLeaving)
            {
                if (pill != null) { pill.HideWindow(); pill.Dispose(); pill = null; }
                pillLeaving = false;
                if (screen == null || cards.Count == 0) screen = Screen.FromPoint(Cursor.Position);
                pill = new PillWindow(Palette.Resolve(cfg.Theme), k);
                pill.RowClicked = delegate (PillItem it) { JumpToProject(it.Project); };
                pill.HideClicked = delegate { HidePill(); };
                pill.Changed = delegate
                {
                    if (pill == null) return;
                    pill.X = PillX(pill);
                    pill.Y = pill.TargetY;
                    pill.Present();
                };
                pill.SetItems(items);
                double now = Now;
                pill.TargetY = PillTargetY();
                pill.X = PillX(pill);
                pill.Y = screen.WorkingArea.Top - pill.BitmapSize.Height;     // start above the screen
                pill.Alpha = 0;
                pill.AAnim = new Anim(0, 255, now, 83, Curve.Linear);
                pill.YAnim = new Anim(pill.Y, pill.TargetY, now, Motion(333), Curve.Enter);
                pill.Present();
                pill.ShowNoActivate();
                if (!frame.Enabled) frame.Start();
                Restack(false);                                                // cards move down to make room
                return;
            }
            pill.SetItems(items);
            pill.X = PillX(pill);
            if (pill.YAnim == null) pill.Y = pill.TargetY;
            pill.Present();
        }

        /// <summary>The "Hide" button: turn the pastille off for good ("pill": false in config.json). `cci pill on` brings it back.</summary>
        public void HidePill()
        {
            cfg.Pill = false;
            string err;
            Config.SetKey("pill", false, out err);          // if saving fails the pastille is only hidden until the island restarts
            RefreshPill();
        }

        void RetirePill()
        {
            if (pill == null || pillLeaving) return;
            double now = Now;
            pillLeaving = true;
            pill.AAnim = new Anim(pill.Alpha, 0, now, 167, Curve.Linear);
            pill.YAnim = new Anim(pill.Y, pill.Y - 10 * k, now, Motion(167), Curve.Exit);
            Restack(false);                                                    // cards slide back up
            if (!frame.Enabled) frame.Start();
        }

        // ---------- test hooks ----------

        public bool PillShown { get { return PillVisible; } }
        public List<PillItem> PillItems { get { return pill == null ? new List<PillItem>() : pill.Items; } }

        /// <summary>Answers the card at the top of the stack that is waiting for a click (hotkeys and tests).</summary>
        public bool ResolveFirstPending(string result)
        {
            List<CardWindow> order = new List<CardWindow>(cards);
            order.Sort(delegate (CardWindow a, CardWindow b) { return b.Model.Created.CompareTo(a.Model.Created); });
            foreach (CardWindow c in order)
                if (!c.Leaving && pendings.ContainsKey(c)) { Resolve(c, result); return true; }
            return false;
        }

        public int CardCount { get { return cards.Count; } }
        public List<CardWindow> Cards { get { return cards; } }
    }

    /// <summary>Reads the current branch from .git/HEAD without running git.</summary>
    internal static class Git
    {
        public static string Branch(string cwd)
        {
            try
            {
                DirectoryInfo d = new DirectoryInfo(cwd);
                while (d != null)
                {
                    string g = Path.Combine(d.FullName, ".git");
                    if (Directory.Exists(g)) return ReadHead(Path.Combine(g, "HEAD"));
                    if (File.Exists(g))
                    {
                        string t = File.ReadAllText(g).Trim();
                        if (t.StartsWith("gitdir:", StringComparison.Ordinal))
                        {
                            string gd = t.Substring(7).Trim();
                            if (!Path.IsPathRooted(gd)) gd = Path.GetFullPath(Path.Combine(d.FullName, gd));
                            return ReadHead(Path.Combine(gd, "HEAD"));
                        }
                    }
                    d = d.Parent;
                }
            }
            catch (Exception) { }
            return null;
        }

        static string ReadHead(string headFile)
        {
            if (!File.Exists(headFile)) return null;
            string t = File.ReadAllText(headFile).Trim();
            const string prefix = "ref: refs/heads/";
            if (t.StartsWith(prefix, StringComparison.Ordinal)) return t.Substring(prefix.Length);
            return t.Length >= 7 ? t.Substring(0, 7) : t;
        }
    }
}
