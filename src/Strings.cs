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
            { "question_label", "Question" },
            { "st_working", "Working" },
            { "st_needs", "Needs you" },
            { "st_done", "Done" },
            { "st_waiting", "Waiting" },
            { "st_error", "Error" },
            { "st_idle", "Idle" },
            { "t_now", "now" },
            { "t_min", "min" },
            { "t_h", "h" },
            { "pill_more", "more" }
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
            { "question_label", "Question" },
            { "st_working", "Au travail" },
            { "st_needs", "Vous attend" },
            { "st_done", "Termin\u00e9" },
            { "st_waiting", "En attente" },
            { "st_error", "Erreur" },
            { "st_idle", "Inactif" },
            { "t_now", "maintenant" },
            { "t_min", "min" },
            { "t_h", "h" },
            { "pill_more", "autres" }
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
