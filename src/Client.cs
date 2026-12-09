using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.IO.Pipes;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;

namespace ClaudeIsland
{
    /// <summary>
    /// The hook side: Claude Code runs <c>cci.exe hook</c> with the event JSON on stdin.
    /// It forwards the event to the island daemon (starting it if needed) and, for permission requests
    /// in interactive mode, prints the user's decision back to Claude Code.
    /// </summary>
    internal static class Client
    {
        static readonly Regex EventName = new Regex("\"hook_event_name\"\\s*:\\s*\"([^\"]+)\"", RegexOptions.Compiled);

        public static int RunHook()
        {
            string input;
            using (StreamReader r = new StreamReader(Console.OpenStandardInput(), new UTF8Encoding(false)))
                input = r.ReadToEnd();
            input = (input ?? "").Trim();
            if (input.Length == 0 || input[0] != '{') return 0;

            Match m = EventName.Match(input);
            string ev = m.Success ? m.Groups[1].Value : "";
            bool wait = ev == "PermissionRequest";

            string line = Send(input, wait, false, 125000);
            if (wait && line != null)
            {
                Dictionary<string, object> r = Json.ParseObject(line);
                string decision = Json.Str(r, "decision");
                string output = DecisionJson(decision);
                if (output != null)
                {
                    byte[] b = new UTF8Encoding(false).GetBytes(output);
                    using (Stream stdout = Console.OpenStandardOutput()) { stdout.Write(b, 0, b.Length); stdout.Flush(); }
                }
            }
            return 0;
        }

        /// <summary>The JSON Claude Code expects from a PermissionRequest hook, or null to let the normal prompt decide.</summary>
        internal static string DecisionJson(string decision)
        {
            if (decision == "allow")
                return "{\"hookSpecificOutput\":{\"hookEventName\":\"PermissionRequest\",\"decision\":{\"behavior\":\"allow\"}}}";
            if (decision == "deny")
                return "{\"hookSpecificOutput\":{\"hookEventName\":\"PermissionRequest\",\"decision\":{\"behavior\":\"deny\",\"message\":\"Denied from claude-code-island\",\"interrupt\":false}}}";
            return null;
        }

        /// <summary>Send one event and return the daemon's reply line (null if it did not answer). waitForReply allows a long wait for a click.</summary>
        internal static string Send(string payloadJson, bool waitForReply, bool forceInteractive, int replyTimeoutMs)
        {
            string flat = payloadJson.Replace("\r", " ").Replace("\n", " ");
            string request = "{\"op\":\"event\",\"wait\":" + (waitForReply ? "true" : "false")
                + (forceInteractive ? ",\"force\":true" : "") + ",\"payload\":" + flat + "}";
            NamedPipeClientStream pipe = Connect(true);
            if (pipe == null) return null;
            using (pipe)
            {
                WriteLine(pipe, request);
                // Always wait for the daemon's reply: it is sent after the event has been handled, which keeps
                // events of one session in order and tells us the daemon is alive.
                Task<string> read = Task.Factory.StartNew<string>(delegate () { return ReadLine(pipe); });
                int limit = waitForReply ? replyTimeoutMs : 3000;
                return read.Wait(limit) ? read.Result : null;
            }
        }

        /// <summary>Connect to the daemon; start it first if it is not running.</summary>
        internal static NamedPipeClientStream Connect(bool startIfMissing)
        {
            NamedPipeClientStream p = TryConnect(120);
            if (p != null || !startIfMissing) return p;
            StartDaemon();
            DateTime until = DateTime.UtcNow.AddSeconds(6);
            while (DateTime.UtcNow < until)
            {
                p = TryConnect(250);
                if (p != null) return p;
                Thread.Sleep(80);
            }
            return null;
        }

        static NamedPipeClientStream TryConnect(int timeoutMs)
        {
            NamedPipeClientStream p = new NamedPipeClientStream(".", Program.PipeName, PipeDirection.InOut);
            try { p.Connect(timeoutMs); return p; }
            catch (Exception) { p.Dispose(); return null; }
        }

        /// <summary>
        /// Start the daemon detached. ShellExecute is used on purpose: unlike CreateProcess it does not pass our
        /// stdin/stdout pipes down to the child, so Claude Code is never left waiting for the daemon to exit.
        /// </summary>
        internal static void StartDaemon()
        {
            try
            {
                ProcessStartInfo psi = new ProcessStartInfo(Program.DaemonExe, "daemon");
                psi.UseShellExecute = true;
                psi.WindowStyle = ProcessWindowStyle.Hidden;
                Process.Start(psi);
            }
            catch (Exception) { }
        }

        internal static void WriteLine(Stream s, string text)
        {
            byte[] b = new UTF8Encoding(false).GetBytes(text + "\n");
            s.Write(b, 0, b.Length);
            s.Flush();
        }

        internal static string ReadLine(Stream s)
        {
            MemoryStream ms = new MemoryStream();
            byte[] one = new byte[1];
            while (ms.Length < 1024 * 1024)
            {
                int n;
                try { n = s.Read(one, 0, 1); } catch (Exception) { break; }
                if (n <= 0 || one[0] == (byte)'\n') break;
                ms.WriteByte(one[0]);
            }
            return Encoding.UTF8.GetString(ms.ToArray());
        }

        public static string Ping()
        {
            NamedPipeClientStream p = Connect(false);
            if (p == null) return null;
            using (p)
            {
                WriteLine(p, "{\"op\":\"ping\"}");
                Task<string> read = Task.Factory.StartNew<string>(delegate () { return ReadLine(p); });
                return read.Wait(2000) ? read.Result : null;
            }
        }

        public static bool Quit()
        {
            NamedPipeClientStream p = Connect(false);
            if (p == null) return false;
            using (p)
            {
                WriteLine(p, "{\"op\":\"quit\"}");
                Task<string> read = Task.Factory.StartNew<string>(delegate () { return ReadLine(p); });
                read.Wait(2000);
            }
            return true;
        }
    }
}
