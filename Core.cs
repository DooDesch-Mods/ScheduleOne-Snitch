using Hash.Api;
using System;
using MelonLoader;
using Snitch.Config;
using Snitch.Engine;
using Snitch.Logging;
using Snitch.Server;

[assembly: MelonInfo(typeof(Snitch.Core), "Snitch", DooDesch.ModVersion.Current, "DooDesch", "https://github.com/DooDesch-Mods/ScheduleOne-Snitch")]
[assembly: MelonGame("TVGS", "Schedule I")]

namespace Snitch
{
    /// <summary>
    /// MelonLoader entry point for the Snitch profiler. It installs the modder API bridge, the console bridge
    /// ("snitch ..."), and the local data server, then drives the sampling engine each frame
    /// in the main menu and in the world.
    /// Everything stays idle (near-zero cost) until explicitly armed with "snitch start".
    /// </summary>
    public sealed class Core : MelonMod
    {
        public static Core Instance { get; private set; }
        public static MelonLogger.Instance Log { get; private set; }
        internal static HarmonyLib.Harmony HarmonyInst { get; private set; }

        // True in the main menu and in the world, so a stutter in a menu mod is measured as well; loading scenes
        // stay out. _scene is the scene that turned it on, so an additive scene unloading does not switch it off.
        private bool _profiled;
        private string _scene = "";

        private static bool Profiled(string sceneName) => sceneName == "Main" || sceneName == "Menu";

        public override void OnInitializeMelon()
        {
            Instance = this;
            Log = LoggerInstance;
            HarmonyInst = HarmonyInstance;

            Preferences.Initialize();

            // Capture log output (Unity threaded callback -> "Unity" channel; mods feed their own channels via the API).
            LogHub.Install();

            // Publish the modder API bridge as early as possible so other mods' Snitch.Api calls bind.
            Snitch.Bridge.BridgeHost.Install();

            // Nothing registers `snitch` with the game - the prefix below answers it - so no command list, help
            // overlay or autocomplete can learn the word exists. One call puts it in the game's own list.
            HashCommands.Add("snitch", "profiler: start, stop, top, unattributed, patches, states, report", "snitch start");

            // The console bridge (Console.SubmitCommand prefixes) is the product's control surface. PatchAll
            // only patches the console classes; vanilla cost probes are patched on demand so a probe failure
            // can never break the console.
            try { HarmonyInstance.PatchAll(); }
            catch (Exception e) { Log.Warning("Harmony patch failed: " + e.Message); }

            // Local data server for the SnitchWeb dashboard (loopback only; idle data until sampling is armed).
            if (Preferences.Enabled && Preferences.ServerEnabled)
                SnitchServer.Start(Preferences.ServerPort, Preferences.ServerToken, Preferences.AllowedOrigins);

            // Optional phone remote (OFF by default, token-gated): a LAN endpoint for same-Wi-Fi phones plus a relay
            // session so a phone on any network can reach the game. Toggle live with 'snitch lan on|off'.
            if (Preferences.Enabled && Preferences.ServerEnabled && Preferences.LanAccess)
            {
                LanServer.Start(Preferences.LanPort);
                RelayHost.Start(System.Guid.NewGuid().ToString("N").Substring(0, 12));
            }

            Log.Msg("Snitch v" + (MelonAssembly?.Assembly?.GetName()?.Version?.ToString(3) ?? "?")
                    + " - profiler. Console: 'snitch start' to begin, 'snitch help' for commands.");
        }

        // Every melon is registered by now, so Sideload is visible to the version check.
        public override void OnLateInitializeMelon()
        {
            Snitch.UI.Overlay.CheckSideloadVersion();
        }

        public override void OnSceneWasLoaded(int buildIndex, string sceneName)
        {
            _profiled = Profiled(sceneName);
            if (_profiled)
            {
                _scene = sceneName;
                SnitchCore.ResetMeasured();   // menu and world numbers are not mixed in one report
            }
            SnitchCore.LastScene = sceneName;
            if (_profiled && Preferences.Enabled)
            {
                SnitchCore.RegisterBuiltins();
                // Discover each mod's SnitchProbe now (not just on 'snitch start') so per-mod panels, counters and
                // log channels exist as soon as the main menu is up - the overlay is usable without arming sampling.
                // AutoStart begins a fresh window per scene, so menu and world numbers are not mixed.
                Snitch.Vanilla.AutoInstrument.DiscoverProbes();
                if (Preferences.AutoStart) SnitchCore.Start();
            }
        }

        public override void OnSceneWasUnloaded(int buildIndex, string sceneName)
        {
            if (sceneName == _scene) _profiled = false;
            Snitch.UI.Overlay.SceneChanged();
        }

        public override void OnUpdate()
        {
            SnitchServer.Pump();   // drain dashboard control actions onto the main thread (cheap when idle)
            if (!_profiled) return;
            Snitch.UI.Overlay.ApplyPending();
            Snitch.UI.Overlay.Tick();
            if (Preferences.Enabled) SnitchCore.Tick();
            Snitch.Reporting.ModderReport.Tick();
        }

        /// <summary>
        /// Opens the dashboard in the player's browser, from the panel button or 'snitch dashboard'.
        ///
        /// Local first: when a dashboard is bundled beside the DLL (Mods/Snitch/wwwroot) and the loopback server is
        /// up, that copy is served on the same port as the data - so it works with no internet at all and needs no
        /// CORS. Otherwise the hosted build, which connects back to the same loopback socket.
        ///
        /// If the local server is off entirely there is nothing to connect to and no point opening either, so that
        /// case says so instead of launching a browser at a page that will sit there failing to connect.
        /// </summary>
        internal static string DashboardUrl()
        {
            if (SnitchServer.Running && Server.WebAssets.HasBundledDashboard())
                return "http://127.0.0.1:" + SnitchServer.Port + "/";
            return "https://snitch.doodesch.de";
        }

        internal static void OpenDashboard()
        {
            if (!SnitchServer.Running)
            {
                Log.Warning("[snitch] the local data server is off - a dashboard would have nothing to connect to. "
                          + "Set ServerEnabled in MelonPreferences and restart.");
                return;
            }

            string url = DashboardUrl();
            try
            {
                UnityEngine.Application.OpenURL(url);
                Log.Msg("[snitch] opened " + url
                      + (url.StartsWith("http://127") ? " (bundled dashboard)" : " (hosted dashboard, connects back to loopback)"));
            }
            catch (Exception e)
            {
                // Opening a browser is the game's business and it can refuse. The URL is still useful by hand.
                Log.Warning("[snitch] could not open a browser (" + e.Message + "). Open this yourself: " + url);
            }
        }

        /// <summary>Turn the phone remote on/off from the overlay toggle. On = start the LAN endpoint AND a relay
        /// session (so the QR works both on the same Wi-Fi and across networks) and set the preference; off = stop
        /// both. The relay E2E and the LAN shortcut share the LAN server's token, so one QR drives both.
        /// The preference is only set, never saved here: MelonPreferences.Save() fires every mod's preference
        /// listeners on this thread, and from a page callback that has killed the game. MelonLoader writes the
        /// value on shutdown.</summary>
        internal static void SetLanRemote(bool on)
        {
            Preferences.LanAccess = on;
            Log.Msg("[snitch] phone remote " + (on ? "on" : "off") + " (preference set, written on shutdown)");
            if (on)
            {
                if (!LanServer.Running) LanServer.Start(Preferences.LanPort);
                if (!RelayHost.Running) RelayHost.Start(System.Guid.NewGuid().ToString("N").Substring(0, 12));
            }
            else { RelayHost.Stop(); LanServer.Stop(); }
        }

        public override void OnApplicationQuit()
        {
            SnitchServer.Stop();
            RelayHost.Stop();
            LanServer.Stop();
            LogHub.Uninstall();
        }

        public override void OnDeinitializeMelon()
        {
            SnitchServer.Stop();
            RelayHost.Stop();
            LanServer.Stop();
            LogHub.Uninstall();
        }
    }
}
