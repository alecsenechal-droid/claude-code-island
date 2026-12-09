using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.IO;
using System.Threading;

namespace ClaudeIsland
{
    /// <summary>Example cards, used by the previews, the demo and the tests.</summary>
    internal static class Samples
    {
        public static CardModel Make(CardKind kind, string project, string branch, string session, string headline, string label, string detail)
        {
            CardModel m = new CardModel();
            m.Key = project + ":" + kind;
            m.SessionId = project;
            m.Kind = kind; m.Project = project; m.Branch = branch; m.SessionLine = session;
            m.Headline = headline; m.DetailLabel = label; m.Detail = detail;
            return m;
        }

        public static List<CardModel> All()
        {
            List<CardModel> l = new List<CardModel>();
            CardModel perm = Make(CardKind.Permission, "web-app", "feat/login-form", "Refactor the login form and add tests",
                Strings.T("permission"), "Bash", "npm test -- --coverage");
            perm.Buttons = new string[] { Strings.T("allow"), Strings.T("deny") };
            perm.Hint = Strings.T("hint");
            l.Add(perm);
            l.Add(Make(CardKind.Question, "api-server", "main", "Add rate limiting to the public endpoints",
                Strings.T("question"), "Auth method", "Which authentication method should we use?\n\u2022 OAuth\n\u2022 API key\n\u2022 Session cookies"));
            l.Add(Make(CardKind.Plan, "docs-site", "main", null,
                Strings.T("plan"), Strings.T("plan_label"), "Migrate the docs to the new theme\nUpdate navigation and redirects\nRun the link checker"));
            l.Add(Make(CardKind.Done, "web-app", "feat/login-form", "Refactor the login form and add tests",
                Strings.T("done"), null, "Added validation to the login form and 12 tests. All of them pass."));
            l.Add(Make(CardKind.Error, "api-server", "main", null,
                Strings.T("error"), null, "API Error: 529 overloaded_error"));
            return l;
        }
    }

    internal static class Preview
    {
        public static List<PillItem> PillSamples()
        {
            List<PillItem> l = new List<PillItem>();
            l.Add(new PillItem { SessionId = "a", Project = "api-server", Branch = "main", State = SessionState.NeedsYou, Since = DateTime.UtcNow.AddSeconds(-20) });
            l.Add(new PillItem { SessionId = "b", Project = "web-app", Branch = "feat/login-form", State = SessionState.Done, Since = DateTime.UtcNow.AddMinutes(-2) });
            l.Add(new PillItem { SessionId = "c", Project = "docs-site", Branch = "main", State = SessionState.Working, Since = DateTime.UtcNow.AddMinutes(-6) });
            l.Add(new PillItem { SessionId = "d", Project = "infra", Branch = "fix/ci", State = SessionState.Error, Since = DateTime.UtcNow.AddMinutes(-9) });
            l.Add(new PillItem { SessionId = "e", Project = "notes", Branch = null, State = SessionState.Waiting, Since = DateTime.UtcNow.AddMinutes(-14) });
            return l;
        }

        /// <summary>The pastille, collapsed and open, on a backdrop.</summary>
        static void DumpPill(string dir, string theme, string suffix, Palette pal, float k)
        {
            List<PillItem> items = PillSamples();
            PillLayout l1, l2;
            using (Bitmap collapsed = PillRenderer.Render(items, pal, k, false, -1, out l1))
            using (Bitmap open = PillRenderer.Render(items, pal, k, true, 1, out l2))
            {
                int margin = (int)(40 * k), gap = (int)(28 * k);
                int w = Math.Max(collapsed.Width, open.Width) + 2 * margin - 2 * Math.Min(l1.Pad, l2.Pad);
                int h = 2 * margin + l1.Surface.Height + gap + l2.Surface.Height;
                using (Bitmap canvas = new Bitmap(w, h, PixelFormat.Format32bppArgb))
                using (Graphics g = Graphics.FromImage(canvas))
                {
                    Color a = theme == "dark" ? Color.FromArgb(255, 20, 24, 40) : Color.FromArgb(255, 196, 214, 240);
                    Color b = theme == "dark" ? Color.FromArgb(255, 54, 38, 82) : Color.FromArgb(255, 238, 226, 244);
                    using (LinearGradientBrush bg = new LinearGradientBrush(new Rectangle(0, 0, w, h), a, b, 60f))
                        g.FillRectangle(bg, 0, 0, w, h);
                    int cx = w / 2;
                    g.DrawImage(collapsed, cx - collapsed.Width / 2, margin - l1.Pad);
                    int y2 = margin + l1.Surface.Height + gap;
                    g.DrawImage(open, cx - open.Width / 2, y2 - l2.Pad);
                    string path = Path.Combine(dir, "preview-pill-" + theme + suffix + ".png");
                    canvas.Save(path, ImageFormat.Png);
                    Console.WriteLine(path);
                }
            }
        }

        /// <summary>Renders the sample cards on a desktop-like backdrop, once per theme. Nothing is shown on screen.</summary>
        public static int Dump(string dir, string lang, bool withLogo)
        {
            Native.SetProcessDPIAware();
            Strings.Init(lang);
            AppIcon.Enabled = withLogo;      // off by default: the logo is never written into repository files
            Directory.CreateDirectory(dir);
            string suffix = lang == "fr" ? "-fr" : "";
            foreach (string theme in new string[] { "dark", "light" })
            {
                Palette pal = Palette.Resolve(theme);
                float k = 1.5f;
                List<CardModel> models = Samples.All();
                List<Bitmap> bmps = new List<Bitmap>();
                List<CardLayout> lays = new List<CardLayout>();
                foreach (CardModel m in models)
                {
                    CardLayout lay;
                    bmps.Add(CardRenderer.Render(m, pal, k, CardRenderer.HoverNone, out lay));
                    lays.Add(lay);
                }
                int margin = (int)(48 * k), gap = (int)(8 * k);
                int w = bmps[0].Width + 2 * margin - 2 * lays[0].Pad;
                int h = margin * 2;
                for (int i = 0; i < bmps.Count; i++) h += lays[i].Surface.Height + gap;
                using (Bitmap canvas = new Bitmap(w, h, PixelFormat.Format32bppArgb))
                using (Graphics g = Graphics.FromImage(canvas))
                {
                    g.SmoothingMode = SmoothingMode.AntiAlias;
                    Color a = theme == "dark" ? Color.FromArgb(255, 20, 24, 40) : Color.FromArgb(255, 196, 214, 240);
                    Color b = theme == "dark" ? Color.FromArgb(255, 54, 38, 82) : Color.FromArgb(255, 238, 226, 244);
                    using (LinearGradientBrush bg = new LinearGradientBrush(new Rectangle(0, 0, w, h), a, b, 60f))
                        g.FillRectangle(bg, 0, 0, w, h);
                    int y = margin;
                    for (int i = 0; i < bmps.Count; i++)
                    {
                        g.DrawImage(bmps[i], margin - lays[i].Pad, y - lays[i].Pad, bmps[i].Width, bmps[i].Height);
                        y += lays[i].Surface.Height + gap;
                        bmps[i].Dispose();
                    }
                    string path = Path.Combine(dir, "preview-" + theme + suffix + ".png");
                    canvas.Save(path, ImageFormat.Png);
                    Console.WriteLine(path);
                }
                DumpPill(dir, theme, suffix, pal, k);
            }
            return 0;
        }
    }

    /// <summary>cci demo: plays a short, realistic scenario through the real daemon.</summary>
    internal static class Demo
    {
        static Dictionary<string, object> Ev(string name, string session, string cwd)
        {
            Dictionary<string, object> d = new Dictionary<string, object>();
            d["hook_event_name"] = name; d["session_id"] = session; d["cwd"] = cwd;
            return d;
        }

        static void Send(Dictionary<string, object> e)
        {
            Client.Send(Json.Write(e), false, false, 0);
        }

        public static int Run(bool interactive)
        {
            string a = "11111111-aaaa", b = "22222222-bbbb";
            string cwdA = Directory.GetCurrentDirectory(), cwdB = @"C:\work\api-server";
            Console.WriteLine("Playing the demo... (cards appear at the top of your screen)");

            Dictionary<string, object> e = Ev("UserPromptSubmit", a, cwdA); e["prompt"] = "Refactor the login form and add tests";
            Send(e);
            e = Ev("UserPromptSubmit", b, cwdB); e["prompt"] = "Add rate limiting to the public endpoints";
            Send(e);
            Thread.Sleep(700);

            e = Ev("PermissionRequest", a, cwdA);
            e["tool_name"] = "Bash";
            e["tool_input"] = new Dictionary<string, object> { { "command", "npm test -- --coverage" } };
            if (interactive)
            {
                Console.WriteLine("Interactive card: click Allow or Deny (or press Ctrl+Alt+Y / Ctrl+Alt+N)...");
                string reply = Client.Send(Json.Write(e), true, true, 30000);
                Console.WriteLine("Answer: " + (reply ?? "(no answer)"));
            }
            else Send(e);
            Thread.Sleep(2200);

            e = Ev("PermissionRequest", b, cwdB);
            e["tool_name"] = "AskUserQuestion";
            Dictionary<string, object> q = new Dictionary<string, object>();
            q["header"] = "Auth method";
            q["question"] = "Which authentication method should we use?";
            q["options"] = new List<object> {
                new Dictionary<string, object> { { "label", "OAuth" } },
                new Dictionary<string, object> { { "label", "API key" } },
                new Dictionary<string, object> { { "label", "Session cookies" } } };
            e["tool_input"] = new Dictionary<string, object> { { "questions", new List<object> { q } } };
            Send(e);
            Thread.Sleep(2800);

            e = Ev("Stop", a, cwdA); e["last_assistant_message"] = "Added validation to the login form and 12 tests. All of them pass.";
            Send(e);
            Thread.Sleep(1500);
            Send(Ev("Notification", b, cwdB).With("notification_type", "idle_prompt").With("message", "Claude is waiting for your input"));
            Console.WriteLine("Done. Cards fade by themselves; the ones that need you stay until answered.");
            return 0;
        }

        static Dictionary<string, object> With(this Dictionary<string, object> d, string k, object v) { d[k] = v; return d; }
    }
}
