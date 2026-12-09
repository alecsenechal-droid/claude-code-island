using System;
using System.Collections.Generic;
using System.Globalization;

namespace ClaudeIsland
{
    /// <summary>User-facing text (English and French). Source files stay ASCII, so accents are escaped.</summary>
    internal static class Strings
    {
        static string lang = "en";

        static readonly Dictionary<string, string> En = new Dictionary<string, string>
        {
            { "permission", "Needs your permission" },
            { "question", "Has a question for you" },
            { "plan", "Plan ready for your review" },
            { "waiting", "Waiting for your reply" },
            { "done", "Finished" },
            { "error", "Stopped on an error" },
            { "mcp", "A tool server needs your input" },
            { "signedin", "Signed in" },
            { "signinfail", "Signed in, but credentials were not saved" },
            { "allow", "Allow" },
            { "deny", "Deny" },
            { "hint", "Ctrl+Alt+Y / N" },
            { "more", "more" },
            { "info", "Notice" },
            { "plan_label", "Plan" },
            { "question_label", "Question" }
        };

        static readonly Dictionary<string, string> Fr = new Dictionary<string, string>
        {
            { "permission", "Autorisation requise" },
            { "question", "Une question pour vous" },
            { "plan", "Plan \u00e0 approuver" },
            { "waiting", "En attente de votre r\u00e9ponse" },
            { "done", "Termin\u00e9" },
            { "error", "Arr\u00eat\u00e9 sur une erreur" },
            { "mcp", "Un serveur d'outils attend une r\u00e9ponse" },
            { "signedin", "Connexion r\u00e9ussie" },
            { "signinfail", "Connect\u00e9, mais les acc\u00e8s n'ont pas \u00e9t\u00e9 enregistr\u00e9s" },
            { "allow", "Autoriser" },
            { "deny", "Refuser" },
            { "hint", "Ctrl+Alt+Y / N" },
            { "more", "autres" },
            { "info", "Avis" },
            { "plan_label", "Plan" },
            { "question_label", "Question" }
        };

        public static void Init(string setting)
        {
            string s = (setting ?? "auto").ToLowerInvariant();
            if (s == "auto") s = CultureInfo.CurrentUICulture.TwoLetterISOLanguageName.ToLowerInvariant();
            lang = s == "fr" ? "fr" : "en";
        }

        public static string T(string key)
        {
            string v;
            Dictionary<string, string> table = lang == "fr" ? Fr : En;
            if (table.TryGetValue(key, out v)) return v;
            return En.TryGetValue(key, out v) ? v : key;
        }
    }
}
