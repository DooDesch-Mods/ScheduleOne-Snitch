using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;
using Snitch.Engine;
using Snitch.Logging;
using Snitch.Panels;
using Snitch.Registries;

namespace Snitch.Reporting
{
    /// <summary>
    /// The part of the report the mods write themselves: one section per panel with everything the panel shows, then
    /// the text mods registered for the report only. Nothing here knows a particular mod, except that a report without
    /// errors says which mod would add them.
    /// </summary>
    internal static class ModSections
    {
        private const int LogLines = 30;
        // Polyfill reports the errors under this id.
        private const string ErrorSource = "Polyfill";

        private static readonly CultureInfo Inv = CultureInfo.InvariantCulture;

        internal static void Append(StringBuilder sb)
        {
            foreach (PanelModel p in PanelRegistry.All) AppendPanel(sb, p);

            foreach (ReportItem item in ReportRegistry.All)
            {
                string text = Read(item.Id, item.Read);
                if (text.Length == 0) continue;
                sb.AppendLine("## " + OneLine(item.Title));
                sb.AppendLine();
                sb.AppendLine(text);
                sb.AppendLine();
            }

            if (ReportRegistry.Has(ErrorSource)) return;
            sb.AppendLine("## Errors");
            sb.AppendLine();
            sb.AppendLine("Not in this report. With Polyfill 1.1.0 or newer installed, Snitch adds the errors of this and the last session: "
                        + "https://www.nexusmods.com/schedule1/mods/2452");
            sb.AppendLine("Without it, please also send the file MelonLoader/Latest.log from the game folder.");
            sb.AppendLine();
        }

        /// <summary>True for a counter or state that stands in the section of a panel.</summary>
        internal static bool Lists(string id)
        {
            foreach (PanelModel p in PanelRegistry.All) if (Belongs(id, p.Id)) return true;
            return false;
        }

        private static bool Belongs(string id, string panel)
            => id != null && (id == panel || id.StartsWith(panel + ".", StringComparison.Ordinal));

        private static void AppendPanel(StringBuilder sb, PanelModel p)
        {
            var body = new StringBuilder();
            foreach (Func<string> read in p.Texts)
            {
                string text = Read(p.Id, read);
                if (text.Length > 0) Fenced(body, text);
            }
            foreach (ToggleItem t in p.Toggles)
                Line(body, p.Id, t.Label, () => t.Get() ? "on" : "off");
            foreach (SliderItem s in p.Sliders)
                Line(body, p.Id, s.Label, () => Num(s.Get()) + Unit(s.Unit) + " (" + Num(s.Min) + " to " + Num(s.Max) + ")");
            if (SnitchCore.LatestCounters != null)
                foreach (CounterRow c in SnitchCore.LatestCounters)
                    if (Belongs(c.Id, p.Id))
                        body.AppendLine("- " + OneLine(c.Id == p.Id ? c.Id : c.Id.Substring(p.Id.Length + 1)) + ": " + Num(c.Value) + Unit(c.Unit));
            if (SnitchCore.LatestStates != null)
                foreach (StateSnapshot s in SnitchCore.LatestStates)
                    if (Belongs(s.Id, p.Id)) ReportWriter.AppendState(body, s);

            List<LogEntry> log = LogHub.Channel(p.Id, LogLines);
            if (log.Count > 0)
            {
                var lines = new StringBuilder();
                foreach (LogEntry e in log)
                    lines.Append(e.Time).Append(e.Lvl == 2 ? " ERROR " : e.Lvl == 1 ? " WARNING " : " ").Append(e.Msg).Append('\n');
                body.AppendLine().AppendLine("Last log lines:");
                Fenced(body, lines.ToString().TrimEnd());
            }

            if (body.Length == 0) return;
            sb.AppendLine("## From " + OneLine(p.Title));
            sb.AppendLine();
            sb.Append(body);
            sb.AppendLine();
        }

        /// <summary>A mod's text can hold anything, so it is set apart from the report's own Markdown.</summary>
        private static void Fenced(StringBuilder sb, string text)
        {
            sb.AppendLine("```");
            sb.AppendLine(text.Replace("```", "'''"));
            sb.AppendLine("```");
        }

        private static void Line(StringBuilder sb, string mod, string name, Func<string> read)
            => sb.AppendLine("- " + OneLine(name) + ": " + Read(mod, read));

        /// <summary>Another mod's code: when it throws, the rest of the report must still be written.</summary>
        private static string Read(string mod, Func<string> read)
        {
            try { return (read() ?? "").Trim(); }
            catch (Exception e)
            {
                Core.Log?.Warning("[snitch] what " + mod + " adds to the report could not be read: " + e);
                return "could not be read: " + e.GetType().Name + ": " + e.Message;
            }
        }

        private static string OneLine(string s) => (s ?? "").Replace('\n', ' ').Replace("\r", "");
        private static string Unit(string unit) => string.IsNullOrEmpty(unit) ? "" : " " + unit;
        private static string Num(double v) => double.IsNaN(v) || double.IsInfinity(v) ? "unknown" : v.ToString("0.###", Inv);
    }
}
