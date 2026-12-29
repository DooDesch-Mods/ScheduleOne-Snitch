# Snitch

**A performance profiler for Schedule I** - find out what's actually slow.

> 🛟 **Need help or found a bug?** Get support at [support.doodesch.de/snitch](https://support.doodesch.de/snitch).

> ⚠️ **A required mod is missing on Thunderstore?** Thunderstore sometimes takes one of my library mods off its listing, and then r2modman and Gale can't install it. Get it from Nexus Mods or GitHub instead and put the DLL into the `Mods` folder of your profile. Stuck? Ask in the [Discord](https://mods.doodesch.de).
>
> - **Sideload:** [Nexus Mods](https://www.nexusmods.com/schedule1/mods/2360) · [GitHub](https://github.com/DooDesch-Mods/ScheduleOne-Sideload/releases/latest)

> 🕕 **Updates on Thunderstore:** To avoid flooding Thunderstore with small releases, I upload there at most once a day, so it can be a bit behind. If you want the newest version right away, get it from [Nexus Mods](https://www.nexusmods.com/schedule1/mods/2222) or [GitHub](https://github.com/DooDesch-Mods/ScheduleOne-Snitch/releases/latest).

📖 **API documentation:** [docs.doodesch.de/mods/snitch/api/](https://docs.doodesch.de/mods/snitch/api/)

Snitch measures the **cost** and **state** of NPCs, trash, quests, and - through a tiny no-op API - any other
mod's systems. Its in-game overlay is a race-standings table (compact, expandable to each mod's panel), alongside a
combined log timeline and a live **web dashboard** so you can see frame times, section costs, and entity-state
distributions in real time, and make your mod (or vanilla gameplay) faster.

![Version](https://img.shields.io/badge/version-2.4.0-blue)
![Game](https://img.shields.io/badge/game-Schedule%20I-orange)
![MelonLoader](https://img.shields.io/badge/MelonLoader-0.7.x-green)
[![Discord](https://mods.doodesch.de/img/badge.svg)](https://mods.doodesch.de) [![Polyfill](https://polyfill.doomods.com/badge/snitch.svg)](https://polyfill.doomods.com/mod/snitch)

[![MLVScan Snitch.dll](https://mlvscan.com/attestations/att_RmJH3afknv59y45u4ZvRrUU6/badge.svg)](https://mlvscan.com/attestations/att_RmJH3afknv59y45u4ZvRrUU6)

![Snitch - find what lags](https://raw.githubusercontent.com/DooDesch-Mods/ScheduleOne-Snitch/main/docs/img/header.jpg)

**[Live dashboard](https://snitch.doodesch.de)** · **[Documentation](https://docs.doodesch.de/mods/snitch/)** · **[Modder example](https://github.com/DooDesch-Mods/ScheduleOne-SnitchExample)** · **[Support](https://support.doodesch.de/snitch)**

## Features

- **Main menu and world** - sampling, the F6 overlay and the dashboard work in the main menu too, so a stutter in a menu mod is measured as well.
- **Frame time** distribution + fps + GC pressure - the load-bearing, build-independent truth.
- **Section costs** - time named code sections (yours, or vanilla hot paths like `NPCMovement.Update`).
- **Unattributed time** - an `(unattributed)` row for the part of a frame that ran inside no section at all, and how much of your worst frames it cannot explain.
- **Harmony patch timing** - every other mod's prefixes, postfixes and finalizers are timed under the mod that owns them (`TimeModPatches`, on by default).
- **Report for modders** - one click on Create report measures for 30 s and puts a text file on your clipboard: frame rate, slowest mods, stutters, PC, settings, mod list and what each mod reports about itself, without names or Steam ids. With [Polyfill](https://www.nexusmods.com/schedule1/mods/2452) 1.1.0 or newer installed, the errors of this and the last session are in it too. Paste it in Discord with Ctrl+V.
- **State distributions** - NPCs by movement/visibility, trash by physics state, quests by state, + your own.
- **Per-mod panels** - each mod that reports data gets its own toggleable, movable, resizable panel (counters, state, text, buttons, toggles).
- **Log timeline** - a combined, chronological view of every mod's log output, filterable per mod.
- **Ablation A/B** - toggle a subsystem off and measure the real frame-time delta (causal "total cost").
- **[Live web dashboard](https://snitch.doodesch.de)** - opens straight to your local game over WebSocket; telemetry never leaves your PC.
- **Phone remote** - scan a QR (dashboard or in-game panel) to drive the profiler from your phone: FPS, Start/Stop/Reset, and every mod's actions and toggles. Same Wi-Fi or across networks, end-to-end encrypted.
- **Honest** - every number self-certifies; Snitch even reports its own overhead.
- **Modder API** - a zero-overhead no-op when Snitch isn't installed; no hard dependency.

## Screenshots

![Compact overlay](https://raw.githubusercontent.com/DooDesch-Mods/ScheduleOne-Snitch/main/docs/img/overlay-compact.jpg)
![Expanded overlay](https://raw.githubusercontent.com/DooDesch-Mods/ScheduleOne-Snitch/main/docs/img/overlay-expanded.jpg)
![Web dashboard](https://raw.githubusercontent.com/DooDesch-Mods/ScheduleOne-Snitch/main/docs/img/web-dashboard.jpg)

## Requirements

| Requirement | Notes |
|---|---|
| MelonLoader | 0.7.5 Open-Beta (IL2CPP) |
| Sideload 1.38.5+ | Draws the in-game overlay (auto-installed as a dependency). |

## Use it

Press **F6** (preference `OverlayKey`) to step the overlay through hidden, compact standings and expanded. Expanded is a set
of windows - Standings, States and one per mod - that you drag by the title bar, resize from the bottom-right grip and
close or reopen from the Windows strip; the layout is remembered and `snitch layout reset` restores it. Hold Alt and drag
the header to move the compact card. Then `snitch start` (or the Start button). Or open the web
dashboard at **[snitch.doodesch.de](https://snitch.doodesch.de)** - it auto-connects and shows everything live.
Console verbs: `layout reset, start, stop, status, frame, top, sections, states, counters, unattributed,
patches on|off|list, panels, act, toggle, log, vanilla on|off, ablate <lever>, levers, report`.
Reports go to `Mods/Snitch/runs/`.

![Create report button](https://raw.githubusercontent.com/DooDesch-Mods/ScheduleOne-Snitch/main/docs/img/create-report.jpg)

## For modders

Your mod's `OnUpdate` etc. are auto-timed with zero code (`<YourMod>.OnUpdate`). For more, drop in `Snitch.cs`
(or reference `Snitch.Api.dll`) - a no-op when Snitch isn't installed:

```csharp
using Snitch.Api;   // Profiler, Panel, StateSnapshot
Panel p = Profiler.RegisterPanel("MyMod", "My Mod");             // your own panel in the overlay + dashboard
p.Counter("Queue", () => _q.Count, "items");                     // a gauge
p.Action("Flush", () => Flush());                                // a button (replaces a debug hotkey)
p.Toggle("Verbose", () => _v, x => _v = x);                      // an on/off control
using (Profiler.Sample("MyMod.Work")) { ... }                    // hand-time a sub-section
```

Or just name a class `SnitchProbe` with a static `Register()` - Snitch discovers and calls it automatically.
Full example: **[ScheduleOne-SnitchExample](https://github.com/DooDesch-Mods/ScheduleOne-SnitchExample)**.

## Notes

ProfilerRecorder engine counters are inert in Schedule I's IL2CPP build, so Snitch relies on frame-time + GC
and self-measured section timing. Profiling is local and safe in multiplayer; state-mutating features run
host-only. Everything is idle until you click Start or Create report, or run `snitch start`.

## Community

[![DooDesch Mods on Discord](https://mods.doodesch.de/img/card.svg)](https://mods.doodesch.de)

Join the DooDesch Mods Discord: update pings, polls on what comes next, and playtests of new mods.

## Credits

Built by DooDesch on [MelonLoader](https://github.com/LavaGang/MelonLoader).

## License

DooDesch API License - build on the API, do not copy the code. See [LICENSE.md](https://github.com/DooDesch-Mods/ScheduleOne-Snitch/blob/main/LICENSE.md).

This mod is written with help from generative AI tools (Anthropic Claude, OpenAI Codex).

If you have fun with it, a like on the [Thunderstore page](https://thunderstore.io/c/schedule-i/p/DooDesch/Snitch/) really helps other people find it (thumbs up next to Download, you need to be logged in) - ty either way, and lemme know if anything breaks or you've got ideas
