using System;
using System.Collections.Generic;
using System.IO;
using System.Net;
using System.Security.Cryptography;
using System.Text;
using System.Threading;

namespace ClaudeIsland
{
    /// <summary>
    /// Optional phone / watch channel through ntfy (https://ntfy.sh). The ntfy iPhone app shows the push and the
    /// Apple Watch mirrors it like any other iPhone notification. Off unless a topic is configured.
    /// By default only titles go out (project, branch, "Needs your permission"), never commands or messages.
    /// </summary>
    internal static class Push
    {
        public static bool ValidTopic(string topic)
        {
            if (string.IsNullOrEmpty(topic) || topic.Length > 64) return false;
            foreach (char c in topic)
                if (!(char.IsLetterOrDigit(c) && c < 128) && c != '_' && c != '-') return false;
            return true;
        }

        public static bool Enabled(Config c) { return ValidTopic(c.NtfyTopic); }

        /// <summary>A long random topic: on the public server, the topic name is the only secret.</summary>
        public static string NewTopic()
        {
            byte[] b = new byte[16];
            using (RNGCryptoServiceProvider rng = new RNGCryptoServiceProvider()) rng.GetBytes(b);
            const string alphabet = "abcdefghijklmnopqrstuvwxyz234567";
            StringBuilder sb = new StringBuilder("cci-");
            foreach (byte x in b) sb.Append(alphabet[x % 32]);
            return sb.ToString();
        }

        public static string BuildJson(string topic, string title, string message, int priority, string[] tags)
        {
            Dictionary<string, object> d = new Dictionary<string, object>();
            d["topic"] = topic;
            d["title"] = title;
            d["message"] = message;
            d["priority"] = priority;
            d["tags"] = new List<object>(tags);
            return Json.Write(d);
        }

        /// <summary>Fire and forget: never blocks the island and never throws.</summary>
        public static void SendAsync(Config cfg, string title, string message, int priority, string[] tags)
        {
            string server = cfg.NtfyServer, token = cfg.NtfyToken, topic = cfg.NtfyTopic;
            ThreadPool.QueueUserWorkItem(delegate
            {
                string err;
                if (!Post(server, token, BuildJson(topic, title, message, priority, tags), out err)) LogFailure(err);
            });
        }

        public static bool SendSync(Config cfg, string title, string message, int priority, string[] tags, out string error)
        {
            return Post(cfg.NtfyServer, cfg.NtfyToken, BuildJson(cfg.NtfyTopic, title, message, priority, tags), out error);
        }

        static bool Post(string server, string token, string json, out string error)
        {
            error = null;
            try
            {
                ServicePointManager.SecurityProtocol |= (SecurityProtocolType)3072;     // TLS 1.2
                Uri uri = new Uri(server.TrimEnd('/'));
                HttpWebRequest req = (HttpWebRequest)WebRequest.Create(uri);
                req.Method = "POST";
                req.ContentType = "application/json";
                req.UserAgent = "claude-code-island/" + Program.Version;
                req.Timeout = 8000;
                req.ReadWriteTimeout = 8000;
                if (uri.IsLoopback) req.Proxy = null;
                if (!string.IsNullOrEmpty(token)) req.Headers["Authorization"] = "Bearer " + token;
                byte[] body = new UTF8Encoding(false).GetBytes(json);
                req.ContentLength = body.Length;
                using (Stream s = req.GetRequestStream()) s.Write(body, 0, body.Length);
                using (HttpWebResponse resp = (HttpWebResponse)req.GetResponse())
                {
                    int code = (int)resp.StatusCode;
                    if (code >= 200 && code < 300) return true;
                    error = "HTTP " + code;
                    return false;
                }
            }
            catch (WebException ex)
            {
                HttpWebResponse r = ex.Response as HttpWebResponse;
                error = r != null ? "HTTP " + (int)r.StatusCode + " " + r.StatusDescription : ex.Message;
                return false;
            }
            catch (Exception ex) { error = ex.Message; return false; }
        }

        static void LogFailure(string err)
        {
            try
            {
                Directory.CreateDirectory(Config.Dir);
                File.AppendAllText(Config.LogPath, DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss") + "  ntfy push failed: " + err + "\r\n", Encoding.UTF8);
            }
            catch (Exception) { }
        }

        /// <summary>Title, body, priority and tags for a card, following the privacy default.</summary>
        public static void Describe(Config cfg, CardModel m, out string title, out string message, out int priority, out string[] tags)
        {
            // Plain-language sentence as the title (it is what the watch shows in bold), project and hint below.
            string key, hint = null;
            switch (m.Kind)
            {
                case CardKind.Permission: key = "p_permission"; hint = "p_hint_needs"; break;
                case CardKind.Question: key = "p_question"; hint = "p_hint_needs"; break;
                case CardKind.Plan: key = "p_plan"; hint = "p_hint_needs"; break;
                case CardKind.Waiting: key = "p_waiting"; hint = "p_hint_needs"; break;
                case CardKind.Done: key = "p_done"; hint = "p_hint_done"; break;
                case CardKind.Error: key = "p_error"; hint = "p_hint_error"; break;
                default: key = "p_info"; break;
            }
            title = Strings.T(key);
            message = string.IsNullOrEmpty(m.Project) ? "Claude Code" : m.Project;
            if (!string.IsNullOrEmpty(m.Branch)) message += " \u00b7 " + m.Branch;
            if (cfg.NtfyContent)
            {
                if (!string.IsNullOrEmpty(m.SessionLine)) message += "\n" + CardRenderer.Clean(m.SessionLine, 120);
                if (!string.IsNullOrEmpty(m.Detail)) message += "\n" + CardRenderer.Clean(m.Detail, 240);
            }
            else if (hint != null) message += "\n" + Strings.T(hint);
            priority = KindInfo.NeedsYou(m.Kind) || m.Kind == CardKind.Error ? 4 : 3;
            switch (m.Kind)
            {
                case CardKind.Permission: tags = new string[] { "lock" }; break;
                case CardKind.Question: tags = new string[] { "question" }; break;
                case CardKind.Plan: tags = new string[] { "memo" }; break;
                case CardKind.Done: tags = new string[] { "white_check_mark" }; break;
                case CardKind.Error: tags = new string[] { "x" }; break;
                case CardKind.Waiting: tags = new string[] { "hourglass" }; break;
                default: tags = new string[] { "bell" }; break;
            }
        }
    }
}
