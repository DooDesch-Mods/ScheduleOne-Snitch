using System;
using System.Reflection;

namespace Snitch.Bridge
{
    /// <summary>
    /// The ONE stable contract between the Snitch host and the modder shim (Snitch.Api). The shim locates this
    /// type by full name via reflection and binds these standard-BCL delegates - so the two assemblies share no
    /// custom type and stay version-independent. NEVER rename this type, its namespace, or these fields without
    /// bumping <see cref="AbiVersion"/>; only ADD fields (additive ABI). Filled by <see cref="BridgeHost"/>.
    /// </summary>
    public static class SnitchBridge
    {
        public const int AbiVersion = 1;

        public static Func<bool> IsEnabled;
        public static Func<string, int> BeginScope;     // label -> token (0 = dropped / not sampling)
        public static Action<int> EndScope;             // token
        public static Action<string> BeginLabel;        // manual begin
        public static Action<string> EndLabel;          // manual end
        public static Action<string, Func<double>, string> RegisterCounter;   // id, read, unit
        public static Action<string> UnregisterCounter;
        public static Action<string, Func<object[]>> RegisterStateProvider;    // id, poll -> [title, string[] names, int[] counts, int total]
        public static Action<string> UnregisterStateProvider;
        public static Action<string> Mark;
        public static Action<string, Action, Action> RegisterAblationLever;    // name, apply(off), restore(on)

        // ----- per-mod panels (added; additive ABI, AbiVersion unchanged) -----
        public static Action<string, string> RegisterPanel;                                 // panelId, title
        public static Action<string, string, string, Action> RegisterAction;                // panelId, actionId, label, run
        public static Action<string, string, string, Func<bool>, Action<bool>> RegisterToggle; // panelId, toggleId, label, get, set
        public static Action<string, Func<string>> RegisterText;                            // panelId, multi-line readout provider
        public static Action<string> BindPanelLog;                                          // panelId -> show its log channel in the panel
        public static Action<string, int, string> Log;                                      // channel, level(0=info,1=warn,2=error), message

        // A continuous value with a draggable track. Flat parameter list rather than a settings object so the
        // contract stays standard-BCL-only, like every other field here.
        public static Action<string, string, string, double, double, double, string, Func<double>, Action<double>> RegisterSlider;
        // panelId, sliderId, label, min, max, step (0 = continuous), unit, get, set

        public static Action<string, string, Func<string>> RegisterReport;   // id, title, text for the "Create report" file

        public static Func<Assembly, string, string, int> BeginScopeFor;     // owner assembly, owner name (used when the assembly is null), section -> token
    }
}
