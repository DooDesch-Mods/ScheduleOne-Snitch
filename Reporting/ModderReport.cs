using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;
using Il2CppScheduleOne.GameTime;
using MelonLoader;
using Snitch.Compat;
using Snitch.Config;
using Snitch.Engine;
using Snitch.UI;

namespace Snitch.Reporting
{
    /// <summary>
    /// The "Create report" button: one text file with everything a modder needs to place a lag report, ready to paste
    /// into a chat. With less than <see cref="NeedSeconds"/> of measurement it starts sampling, lets the player play on
    /// with a countdown in the compact card, and writes the file when the time is up.
    /// </summary>
    internal static class ModderReport
    {
        private const double NeedSeconds = 30.0;
        // The first seconds after a start hold the installation of the timing wrappers, which is Snitch's own cost.
        private const double WarmUpSeconds = 5.0;
        private const double LongestWindow = 120.0;
        private const float MessageSeconds = 60f;
        private const int TopSections = 5;

        private static readonly CultureInfo Inv = CultureInfo.InvariantCulture;

        private static bool _waiting;
        private static bool _startedSampling;
        private static string _message = "";
        private static float _messageUntil;

        /// <summary>The line the overlay shows: the countdown, then the outcome for a minute; else empty.</summary>
        internal static string Message
        {
            get
            {
                if (_waiting)
                    return "Keep playing, the report is ready in " + Math.Ceiling(Math.Max(1.0, NeedSeconds - SnitchCore.MeasuredSeconds)).ToString("0", Inv) + " s.";
                return Time.realtimeSinceStartup < _messageUntil ? _message : "";
            }
        }

        /// <summary>Starts a report. Returns true when it now waits for measurements, false when it is finished.</summary>
        internal static bool Request()
        {
            if (!Preferences.Enabled)
            {
                Core.Log?.Warning("[snitch] no report: Snitch is switched off in its settings.");
                Say("Snitch is switched off in its settings.");
                return false;
            }
            if (_waiting)
            {
                Core.Log?.Msg("[snitch] a report is already being measured.");
                return true;
            }
            if (SnitchCore.Active && SnitchCore.MeasuredSeconds >= NeedSeconds)
            {
                Finish();
                return false;
            }
            _startedSampling = !SnitchCore.Active;
            if (_startedSampling) SnitchCore.Start();
            _waiting = true;
            Core.Log?.Msg("[snitch] report requested, measuring until " + NeedSeconds.ToString("0", Inv) + " s are full.");
            return true;
        }

        /// <summary>Pumped once per profiled frame after the sampler.</summary>
        internal static void Tick()
        {
            if (!_waiting) return;
            if (!SnitchCore.Active)
            {
                _waiting = false;
                Core.Log?.Warning("[snitch] report cancelled, sampling was stopped before " + NeedSeconds.ToString("0", Inv) + " s were measured.");
                Say("Report cancelled, the measurement was stopped.");
                return;
            }
            if (SnitchCore.MeasuredSeconds < NeedSeconds) return;
            _waiting = false;
            Finish();
            if (_startedSampling) SnitchCore.Stop();
        }

        private static void Finish()
        {
            string path;
            try
            {
                string dir = Path.Combine(Directory.GetCurrentDirectory(), "Mods", "Snitch", "reports");
                Directory.CreateDirectory(dir);
                path = Path.Combine(dir, "snitch-report_" + DateTime.Now.ToString("yyyyMMdd_HHmmss", Inv) + ".txt");
                File.WriteAllText(path, Redactor.Clean(Build()), Encoding.UTF8);
                Core.Log?.Msg("[snitch] report written: " + path);
            }
            catch (Exception e)
            {
                Core.Log?.Error("[snitch] the report could not be written: " + e);
                Say("The report could not be written, see the MelonLoader log.");
                return;
            }

            bool copied = FileClipboard.Copy(path);
            if (copied) Core.Log?.Msg("[snitch] report file is on the clipboard.");
            bool opened = ShowInFolder(path);
            Say(copied ? "Report copied. Paste it in Discord with Ctrl+V."
              : opened ? "The report file is in the open folder. Drag it into Discord."
              : "The report is in Mods/Snitch/reports in the game folder.");
        }

        private static bool ShowInFolder(string path)
        {
            // One Explorer call with the argument in a local: mod scanners rate a start inside a catch block or a
            // shell-executed path as suspicious.
            try
            {
                string select = "/select,\"" + path + "\"";
                System.Diagnostics.Process.Start("explorer.exe", select);
                Core.Log?.Msg("[snitch] report folder opened.");
                return true;
            }
            catch (Exception e)
            {
                Core.Log?.Error("[snitch] the report folder could not be opened: " + e.Message);
                return false;
            }
        }

        private static void Say(string text)
        {
            _message = text;
            _messageUntil = Time.realtimeSinceStartup + MessageSeconds;
        }

        // ----- content -----

        private static string Build()
        {
            double window = Math.Min(LongestWindow, Math.Max(1.0, SnitchCore.MeasuredSeconds - WarmUpSeconds));
            FrameWindow frame = Standings.Frame(window);
            List<Rider> riders = Standings.Rank(window);

            var sb = new StringBuilder(16384);
            sb.AppendLine("# Snitch report for modders");
            sb.AppendLine();
            sb.AppendLine("Snitch " + DooDesch.ModVersion.Current + ", " + DateTime.Now.ToString("yyyy-MM-dd HH:mm", Inv)
                        + ", measured over the last " + window.ToString("0", Inv) + " s in the "
                        + (SnitchCore.LastScene == "Main" ? "world" : "main menu") + ".");
            sb.AppendLine();
            AppendSummary(sb, frame, riders, window);
            AppendPc(sb);
            AppendGame(sb);
            AppendMods(sb);
            ModSections.Append(sb);
            AppendSections(sb, riders);
            ReportWriter.AppendMeasurements(sb, false, ModSections.Lists);
            return sb.ToString();
        }

        private static void AppendSummary(StringBuilder sb, FrameWindow frame, List<Rider> riders, double window)
        {
            sb.AppendLine("## Summary");
            sb.AppendLine();
            sb.AppendLine("- Frame rate: " + (frame.MeanMs > 0 ? 1000.0 / frame.MeanMs : 0).ToString("0", Inv) + " fps on average ("
                        + Ms(frame.MeanMs) + " per frame), " + frame.MinFps.ToString("0", Inv) + " fps in the worst frame");

            var top = new List<string>();
            foreach (Rider r in riders)
            {
                if (r.Dnf || Identity.IsUnattributed(r.Group) || top.Count >= TopSections) continue;
                top.Add(r.Label + " " + Ms(r.Ms) + " (" + r.Share.ToString("0.#", Inv) + " %)");
            }
            sb.AppendLine("- Slowest mod code: " + (top.Count == 0 ? "none measured" : string.Join(", ", top)));

            foreach (Rider r in riders)
                if (!r.Dnf && Identity.IsUnattributed(r.Group))
                    sb.AppendLine("- Outside of timed mod code (the game, rendering, waiting): " + Ms(r.Ms) + " per frame");
            foreach (EngineLoop.CategoryStat c in EngineLoop.CategoryStats())
                if (c.Category == EngineCategories.WaitGpu)
                    sb.AppendLine("- Of that, waiting for the graphics card or the frame cap: " + Ms(c.Mean) + " per frame");

            List<KeyValuePair<string, int>> causes = EngineLoop.StutterCounts((float)window);
            int stutters = 0;
            var named = new List<string>();
            foreach (KeyValuePair<string, int> c in causes)
            {
                stutters += c.Value;
                if (named.Count < 3) named.Add(c.Key + " " + c.Value + "x");
            }
            sb.AppendLine("- Stutters in that time: " + stutters + (named.Count > 0 ? ", most from " + string.Join(", ", named) : ""));
            sb.AppendLine();
        }

        private static void AppendPc(StringBuilder sb)
        {
            sb.AppendLine("## PC");
            sb.AppendLine();
            Line(sb, "System", () => SystemInfo.operatingSystem);
            Line(sb, "Processor", () => SystemInfo.processorType + ", " + SystemInfo.processorCount + " threads");
            Line(sb, "Memory", () => Gb(SystemInfo.systemMemorySize));
            Line(sb, "Graphics card", () => SystemInfo.graphicsDeviceName + ", " + Gb(SystemInfo.graphicsMemorySize)
                                          + ", " + SystemInfo.graphicsDeviceVersion);
            sb.AppendLine();
            sb.AppendLine("## Graphics settings");
            sb.AppendLine();
            Line(sb, "Resolution", () => Screen.width + " x " + Screen.height + ", " + Screen.fullScreenMode);
            Line(sb, "Frame cap", () => (QualitySettings.vSyncCount > 0 ? "VSync on" : "VSync off") + ", target "
                                      + (Application.targetFrameRate > 0 ? Application.targetFrameRate + " fps" : "unlimited"));
            Line(sb, "Quality", () => PersistentSingleton<Settings>.Instance.GraphicsSettings.GraphicsQuality.ToString());
            Line(sb, "Anti-aliasing", () => PersistentSingleton<Settings>.Instance.GraphicsSettings.AntiAliasingMode.ToString());
            Line(sb, "SSAO", () => OnOff(PersistentSingleton<Settings>.Instance.GraphicsSettings.SSAO));
            Line(sb, "God rays", () => OnOff(PersistentSingleton<Settings>.Instance.GraphicsSettings.GodRays));
            Line(sb, "Field of view", () => PersistentSingleton<Settings>.Instance.GraphicsSettings.FOV.ToString("0", Inv));
            sb.AppendLine();
        }

        private static void AppendGame(StringBuilder sb)
        {
            sb.AppendLine("## Game");
            sb.AppendLine();
            Line(sb, "Schedule I", () => Application.version);
            Line(sb, "MelonLoader", () => MelonLoader.Properties.BuildInfo.Version);
            if (SnitchCore.LastScene == "Main")
            {
                Line(sb, "Mode", () => !Net.IsMultiplayer() ? "solo"
                    : "co-op, " + (Net.IsAuthoritative() ? "host" : "guest") + ", " + Player.PlayerList.Count + " players");
                Line(sb, "In-game day", () => (NetworkSingleton<TimeManager>.Instance.ElapsedDays + 1).ToString(Inv));
                Line(sb, "NPCs", () => NPCManager.NPCRegistry.Count.ToString(Inv));
            }
            sb.AppendLine();
        }

        private static void AppendMods(StringBuilder sb)
        {
            var mods = new List<string>();
            foreach (MelonBase melon in MelonBase.RegisteredMelons)
            {
                if (melon == null) continue;
                try
                {
                    string file = Path.GetFileName(melon.MelonAssembly?.Location ?? "");
                    mods.Add("| " + Cell(melon.Info?.Name) + " | " + Cell(melon.Info?.Version) + " | "
                           + (melon is MelonPlugin ? "plugin" : "mod") + " | " + Cell(file) + " |");
                }
                catch (Exception e)
                {
                    Core.Log?.Warning("[snitch] a mod could not be listed in the report: " + e.Message);
                    mods.Add("| (unreadable) | | | |");
                }
            }
            mods.Sort(StringComparer.OrdinalIgnoreCase);
            sb.AppendLine("## Mods (" + mods.Count + ")");
            sb.AppendLine();
            sb.AppendLine("| name | version | type | file |");
            sb.AppendLine("|---|---|---|---|");
            foreach (string mod in mods) sb.AppendLine(mod);
            sb.AppendLine();
        }

        private static void AppendSections(StringBuilder sb, List<Rider> riders)
        {
            sb.AppendLine("## Timed code, slowest first");
            sb.AppendLine();
            sb.AppendLine("A row can contain other rows of the same mod, so the rows do not add up.");
            sb.AppendLine();
            sb.AppendLine("| code | mod | ms per frame | % of frame | calls per frame | worst ms |");
            sb.AppendLine("|---|---|---|---|---|---|");
            foreach (Rider r in riders)
            {
                if (r.Dnf || Identity.IsUnattributed(r.Group)) continue;
                sb.AppendLine("| " + Cell(r.Label) + " | " + Cell(r.Group) + " | " + Num(r.Ms) + " | " + Num(r.Share) + " | "
                            + Num(r.Calls) + " | " + Num(r.MaxMs) + " |");
            }
            sb.AppendLine();
        }

        /// <summary>One "- name: value" line. A value the game does not give is written as unknown and logged.</summary>
        private static void Line(StringBuilder sb, string name, Func<string> read)
        {
            string value;
            try { value = read(); }
            catch (Exception e)
            {
                Core.Log?.Warning("[snitch] report line '" + name + "' could not be read: " + e.Message);
                value = "unknown";
            }
            sb.AppendLine("- " + name + ": " + value);
        }

        private static string Cell(string s) => (s ?? "").Replace('|', '/').Replace('\n', ' ').Replace("\r", "");
        private static string OnOff(bool on) => on ? "on" : "off";
        private static string Gb(int mb) => (mb / 1024.0).ToString("0.#", Inv) + " GB";
        private static string Ms(double v) => v.ToString("0.0#", Inv) + " ms";
        private static string Num(double v) => v.ToString("0.###", Inv);
    }
}
