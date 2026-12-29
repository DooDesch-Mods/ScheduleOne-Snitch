using System;
using System.Collections.Generic;
using System.IO;
using System.Text.RegularExpressions;
using Snitch.Config;
using Snitch.Server;

namespace Snitch.Reporting
{
    /// <summary>
    /// Takes personal data out of a report a player hands to strangers. The report itself writes none, but section
    /// labels, counters and mod names come from other mods and can carry any text, so the finished text is cleaned:
    /// folders of a path, Steam ids, the Windows user, the PC name, player names and the dashboard tokens.
    /// </summary>
    internal static class Redactor
    {
        private const RegexOptions Flags = RegexOptions.IgnoreCase | RegexOptions.CultureInvariant;

        // The user folder first, because a user name can contain spaces, which end a path for the second rule.
        private static readonly Regex UserFolder = new Regex(@"(?:(?<![A-Z])[A-Z]:)?[\\/](?:Users|home)[\\/][^\\/|\r\n""':]+", Flags);
        // A drive letter stands alone, so the "s:/" of a web address is not one.
        private static readonly Regex Folders = new Regex(@"(?:(?<![A-Z])[A-Z]:|<user>)[\\/](?:[^\\/|\r\n""<>:*?]+[\\/])*", Flags);
        private static readonly Regex SteamId = new Regex(@"(?<!\d)7656119\d{10}(?!\d)", Flags);

        internal static string Clean(string text)
        {
            if (string.IsNullOrEmpty(text)) return "";
            text = UserFolder.Replace(text, "<user>");
            text = Folders.Replace(text, "<path>/");
            text = SteamId.Replace(text, "<steam id>");
            text = Word(text, Preferences.ServerToken, "<token>");
            text = Word(text, LanServer.Token, "<token>");
            text = Word(text, Environment.MachineName, "<pc>");
            text = Word(text, Environment.UserName, "<user>");
            text = Word(text, Path.GetFileName(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile)), "<user>");
            foreach (string player in PlayerNames()) text = Word(text, player, "<player>");
            return text;
        }

        /// <summary>Replaces a whole word. Names under three characters stay, they would hit ordinary text.</summary>
        private static string Word(string text, string word, string with)
        {
            if (word == null || word.Trim().Length < 3) return text;
            return Regex.Replace(text, @"(?<!\w)" + Regex.Escape(word.Trim()) + @"(?!\w)", with, Flags);
        }

        private static List<string> PlayerNames()
        {
            var names = new List<string>();
            try
            {
                var players = Player.PlayerList;
                for (int i = 0; players != null && i < players.Count; i++)
                    if (players[i] != null) names.Add(players[i].PlayerName);
            }
            catch (Exception e)
            {
                Core.Log?.Warning("[snitch] player names could not be read, so the report cannot be searched for them: " + e.Message);
            }
            return names;
        }
    }
}
