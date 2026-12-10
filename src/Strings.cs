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
            { "p_permission", "Claude needs your permission" },
            { "p_question", "Claude has a question" },
            { "p_plan", "Claude has a plan for you" },
            { "p_waiting", "Claude is waiting for you" },
            { "p_done", "Task finished" },
            { "p_error", "Claude hit an error" },
            { "p_info", "Message from Claude" },
            { "p_hint_needs", "Open the session on your computer to answer." },
            { "p_hint_done", "The result is ready on your computer." },
            { "p_hint_error", "Check what happened on your computer." },
            { "p_test", "Test: it works!" },
            { "p_test_body", "If you read this on your phone or watch, alerts are set up." },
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
            { "pill_more", "more" },
            { "pill_hide", "Hide" }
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
            { "p_permission", "Claude demande la permission" },
            { "p_question", "Claude a une question" },
            { "p_plan", "Claude propose un plan" },
            { "p_waiting", "Claude attend la suite" },
            { "p_done", "T\u00e2che termin\u00e9e" },
            { "p_error", "Claude a rencontr\u00e9 une erreur" },
            { "p_info", "Message de Claude" },
            { "p_hint_needs", "R\u00e9pondez depuis l'ordinateur." },
            { "p_hint_done", "Le r\u00e9sultat vous attend sur l'ordinateur." },
            { "p_hint_error", "Allez voir ce qui s'est pass\u00e9 sur l'ordinateur." },
            { "p_test", "Test r\u00e9ussi !" },
            { "p_test_body", "Si vous lisez ceci sur votre t\u00e9l\u00e9phone ou votre montre, les alertes fonctionnent." },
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
            { "pill_more", "autres" },
            { "pill_hide", "Masquer" }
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
