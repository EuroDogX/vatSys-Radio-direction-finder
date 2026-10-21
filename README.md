# Radio direction finder

Draws a circle on the aircraft that is talking, and collects those frequencies into an `RX List` window: **white for a single station, red for all of them when several transmit at once**, so it is obvious at a glance who is speaking.

English | [中文](README_ZH.md)

![license](https://img.shields.io/badge/license-GPL--3.0-blue)
![platform](https://img.shields.io/badge/platform-vatSys-informational)
![.NET](https://img.shields.io/badge/.NET_Framework-4.7.2-informational)

RDF is a vatSys plugin for controllers working voice frequencies. It reads what the built-in AFV client
reports for the VSCS frequencies and draws its indication inside the radar screen's own paint pass, so it
needs no plugin drawing API. It writes no configuration file and no log, does not draw on tracks that have
only a flight plan prediction, and does not provide direction finding on HF when the squelch is off.

## Features

- **White circle** on a single transmitting station, **red circles** when several transmit at once — 20 px
  radius, 1 px stroke, recomputed from the live position on every frame.
- **`RX List` window** — one row per VSCS frequency switched on for RX or TX, with the callsigns last heard
  and a yellow highlight on whoever is transmitting now.
- **Hover readouts** — the frequency value over an ATC name, the VATSIM RealName over the selected
  callsign.
- **Optional `!` label item** — a white `!` on stations that have transmitted recently, for label
  definitions that contain an item of type `RDF`.
- **Two menu entries** — `Tools ▸ RDF` for the drawing switch and `Windows ▸ RX List` for the window.
- **No configuration** — no settings file, no settings window, no log.

## Requirements

| Item | Requirement |
|---|---|
| Target framework | .NET Framework 4.7.2 (the same as vatSys 0.4.9305, x86) |
| vatSys | 0.4.9305, x86; `VatSysBridge.cs` names `0.4.9305.35667` as the supported build |
| Dependency | `lib\0Harmony.dll` (Harmony 2.3.x), referenced at build time and shipped next to the plug-in |
| Build | No NuGet and no .NET Framework targeting pack needed; the build is fully offline |

## Installation

Copy the whole `dist\` folder into a profile's plug-in directory; `Radio direction finder.dll` and
`0Harmony.dll` must sit in the same folder:

```text
%USERPROFILE%\Documents\vatSys Files\Profiles\<profile>\Plugins\Radio direction finder\
├── Radio direction finder.dll
├── Radio direction finder.pdb   (optional)
└── 0Harmony.dll
```

The DLL is locked while vatSys runs: close vatSys first, or rename the old files to `.old` before copying.

## Usage

### Radar screen

A station that transmits on a frequency switched on for RX in VSCS gets a circle on the radar screen:

| Situation | Display |
|---|---|
| One station transmits | a **white** circle on its position, 20 px radius, 1 px stroke |
| Several stations transmit at once | every transmitting station gets a **red** circle |
| The station stops transmitting | the circle disappears immediately |
| Flight plan prediction only, no surveillance track | nothing is drawn |

The circle is recomputed from the **live position** on every frame, so it follows the aircraft. A new
transmission is never drawn where a previous one was keyed.

### The RX List window

`Windows ▸ RX List`. Fixed 220 px wide, its height grows and shrinks with the content.

```text
                    RX List  —  ✕
────────────────────────────────
SELECTED: CCA174              T
─────────────────────────────
EGLL_DEL:   --
EGLL_3_GND: BAW12 ,  DLH766
EGLL_N_TWR: CCA174 ,  CES123
            EZY100
```

| Element | Behaviour |
|---|---|
| Frequency list | one row per frequency switched on for **RX or TX** in VSCS, in VSCS order; switched off frequencies are hidden |
| Callsigns | the stations **most recently** heard on that frequency. The first follows the colon with no space; the rest wrap onto the next line only when they no longer fit, separated by `,` when they share a line |
| Yellow callsign | that station is transmitting **right now**. When it stops only the highlight goes away, the callsign stays on the row |
| `--` | nothing was ever heard on that frequency |
| Hovering the ATC name | **only the characters to the left of the colon** show that frequency's value, following the mouse; the colon and the callsigns do not |
| `SELECTED:` | the callsign selected on the radar screen, or `--`. **Cleared as soon as the VATSIM connection drops** |
| Hovering the callsign | **only the characters after `SELECTED:`** show the pilot's name (the VATSIM RealName), following the mouse; the `SELECTED:` caption and the empty space to its right do not |
| `T` button | toggles "keep above the vatSys windows", **off** by default; the state is shown by colour only |
| Title bar | minimise and close buttons; the size cannot be changed by dragging |

Both readouts decide their hit area from the **measured width of the text** (`TextRenderer`, no padding), not
from the reserved column, so a short name does not leave a dead trigger area to its right.

Placeholders for the empty states (same font size as the entries, one line, centred):

| Situation | Text |
|---|---|
| no frequency in VSCS at all | `VSCS NO FREQ` |
| frequencies present but none switched on | `NO RX/TX SWITCHED` |
| the VSCS list cannot be read | `VSCS NO DATA` |

### Menu

```text
Tools   ▸ RDF        master drawing switch (applies to this session)
Windows ▸ RX List    opens the frequency window
```

Neither menu item carries a tooltip.

### The `!` label item

The plug-in also implements `ILabelPlugin` and offers a custom label item of type `RDF`: a white `!` on the
stations that have transmitted recently. vatSys does not show it on its own — it appears only when the
active label definition contains an item of type `RDF`. Ignore it if you do not want it.

The `!` is held for 1500 ms after the last transmission, so it does not flicker with every PTT press.

### Plugin API (for other plugins)

The last 10 stations heard — and the frequency each of them was last heard on — are published through
a read-only static API, so another vatSys plugin can read them without a compile-time reference. The
assembly is `Radio direction finder`; the type is `RDF.VatSys.Plugin.RdfApi` (API version 1).

| Member | Result |
|---|---|
| `GetRecentTransmissions()` | `TransmissionRecord[]`, one per station, most recent first, at most 10 |
| `GetRecentTransmissions(int count)` | the newest `count` records |
| `GetRecentCallsigns()` | the callsigns of those records, most recent first |
| `ClearRecentTransmissions()` | forgets the history |
| `HistoryCapacity` (const) | `10` |
| `ApiVersion` (const) | `1` |

`TransmissionRecord` exposes `Callsign`, `FrequencyName`, `Frequency` (Hz), `FrequencyText`
(`"121.650"`), `StartedUtc` and a readable `ToString()` (`"CCA174 on EGLL_N_TWR"`).

Reading it by reflection, the way another plug-in has to:

```csharp
var assembly = Array.Find(AppDomain.CurrentDomain.GetAssemblies(),
    a => a.GetName().Name == "Radio direction finder");
var api = assembly == null ? null : assembly.GetType("RDF.VatSys.Plugin.RdfApi");
var get = api == null ? null : api.GetMethod("GetRecentTransmissions", Type.EmptyTypes);
var records = get == null ? null : (Array)get.Invoke(null, null);
```

Behaviour:

* the list holds **stations, not transmissions**: a callsign appears once. With `ZBAA_TWR`, CCA1 then
  CCA2 then CCA1 again reads `CCA1, CCA2` — talking again moves the station to the front instead of
  adding a second entry;
* the entry is refreshed every time: it carries the frequency of that station's **latest**
  transmission, and a long transmission of one station stays a single entry;
* a station drops off the end of the list after 9 others have been heard more recently;
* the list is newest first and capped at 10 — when it fills, the oldest entry is dropped;
* every member is thread-safe and returns an empty array (never null), also before anything has been
  heard and while VATSIM is disconnected.
## How it works

### Where the data comes from

* **Voice data**: the built-in AFV client writes "which callsigns this transceiver receives" into
  `VSCSFrequency.ReceivingCallsigns` (`AFV.cs:503-518`). vatSys raises **no managed event** towards plugins
  when those lists change, so polling is the only option; the plug-in polls every 100 ms.
* **vatSys keeps no history**: `AFV.cs:508` **overwrites** `ReceivingCallsigns` with the AFV's current list,
  which becomes empty when the transmission ends, and `AFV.cs:513-516` sets `Receiving` to false at the same
  time. So "keep the callsign on the row after the transmission" is done in the plug-in (latched in
  `FrequencyBoard.Row`); only the **highlight** follows `VSCSFrequency.Receiving`.
* **Selected aircraft**: `MMI.SelectedTrack` is public static (`MMI.cs:850`), and `Track.GetFDR(bool)` and
  `Track.GetLocation()` are public too — this needs **no reflection**.
* **Pilot name**: the name in the readout comes from `Track.GetPilot().RealName` (`Track.cs:315`,
  `NetworkPilot.RealName`, both public). vatSys shows it the same way in its own Supervisor Help window:
  `pilot.Callsign + " - " + pilot.RealName` (`RequestHelpWindow.cs:181`). Without an online pilot (a flight
  plan only, for example) the readout falls back to the callsign.
* **Connection state**: `Network.IsConnected` (`Network.cs:327`) tells whether VATSIM is connected. After a
  disconnect vatSys keeps its track list and `SelectedTrack`, so the plug-in has to clear `SELECTED:`
  itself, otherwise an aircraft that has already left stays on screen. vatSys also empties the VSCS
  frequency list on disconnect (`Audio.cs:408-413`), which takes the frequency rows with it.
* **Window font**: `MMI.eurofont_winsml` (`MMI.cs:311`) = `Terminus (TTF) 16px Bold`. The `BaseForm`
  constructor already sets the background, border, title and button colours, so the plug-in adds none of its
  own.
* **Window type**: derives from `vatsys.BaseForm` and is shown with `Show(main)` + `MMI.EnsureWindowVisible`,
  exactly like vatSys' own tool windows (native title bar, minimise button).

### When a circle is drawn

A callsign on a frequency is treated as transmitting — and therefore gets a circle — only when **all** of
this holds:

```csharp
// TransmissionTracker.Read()
if (!frequency.Receive || !frequency.Receiving)  // (1) listening, and vatSys says somebody is heard now
    continue;
var receiving = frequency.ReceivingCallsigns;    // (2) the callsign list is not empty
```

Both flags have to be checked, because each one stops a different kind of stale data:

| Symptom | Cause | Stopped by |
|---|---|---|
| Circle stays on screen after RX is switched off while somebody is talking on 121.65 | `ReceivingCallsigns` is written in exactly one place, the AFV callback (`AFV.cs:508`). Once RX is off the transceiver stops reporting, the callback stops, and the list **freezes** at that moment | `Receive == false` |
| After switching RX back on, a circle is drawn although nobody is talking | Switching RX off only clears the `Receiving` flag (`VSCSFrequency.cs:82-85`); the **list is untouched**. With RX back on `Receive` is true again, so the frozen list looks like a fresh transmission | `Receiving == false` |

`Receiving` and the list are maintained together by the same callback (`AFV.cs:509-516`: true when the
reported list is non-empty, false when it is empty), so it is the authoritative "vatSys considers somebody
audible right now". Polling runs every 100 ms, so a circle disappears within 100 ms of the frequency being
closed or the transmission ending.

### Drawing on the radar screen

The vatSys plugin API has no drawing interface, so a Harmony postfix is attached to
`vatsys.ASDControlDX.PaintASDTracks` and `PaintTracksLabels`. Both run inside the `BeginDraw`/`EndDraw` pair
of `Render()`, after the tracks and their labels have been painted. The postfix takes the Direct2D
`DeviceContext1`, sets the transform to the radar screen centre translation, draws with `DrawEllipse` and
restores the previous transform and anti-aliasing mode. Coordinates come from the control's own
`ConvertLLToScreen`, so zoom, pan, rotation and multiple radar screens all work.

The red colour is chosen from the number of circles actually drawn, not from the number of transmissions: a
second station that has no surveillance position does not turn the only drawn circle red.

Every internal member is resolved by name; a failed lookup only disables that piece of functionality and
never affects vatSys itself.

### Keeping the window above vatSys

vatSys windows are all WinForms top level windows and the z-order alone decides. Three lessons (from the
practice of comparable plug-ins):

* **Set no `Owner`**: an owned window is bound into the owner's window chain, so every time vatSys brings
  its own windows forward the owned window ends up below the main window **and its children**;
* Without an owner, "raising" actually works — `SetWindowPos(HWND_TOP)` can only lift a window inside the
  band it already belongs to;
* `TopMost` is not used either: it would float the window above every other application on the desktop, not
  just above vatSys.

So the window stays an ordinary top level window, and a 200 ms poll walks up the z-order: as soon as a
window of this **same process** is found above it, the window is put back at the top of the ordinary band
(`SWP_NOMOVE | SWP_NOSIZE | SWP_NOACTIVATE`, so it is not activated and does not steal focus). The `T`
button switches that poll on and off; it is off by default.

## Configuration

There is no configuration file, no settings window and no log. The two switches below are session state:
`RDF` starts ticked, the keep-above poll starts off, and both return to those defaults when vatSys restarts.

| Switch | Where | Default | Effect |
|---|---|---|---|
| `RDF` | `Tools` menu | ticked | master drawing switch; takes effect immediately |
| `T` | `RX List` header | off | keeps the window above the vatSys windows; the state is shown by colour only |

## Known limitations

These are deliberate behaviours, not defects.

* Circles are drawn only on tracks with a **surveillance position**; a callsign that only has a flight plan
  prediction is not drawn;
* The window is fixed at 220 px wide and its height follows the content, so **dragging the edge does not
  resize it**;
* No scroll bar flashes while a frequency is added: the panel has `AutoScroll` off, the layout runs inside
  `SuspendLayout`/`ResumeLayout`, and the window is sized in the same pass;
* The plug-in is loaded early during vatSys start up, when the VSCS frequencies may not be there yet (AFV
  fetches them asynchronously). The window re-reads every 100 ms, so they appear as soon as they are
  available, without reopening the window;
* **After a VATSIM disconnect the window goes to its empty state**, and that is vatSys' own behaviour: when
  AFV disconnects and the network has no connection, vatSys calls `Audio.UnloadFrequencies()`
  (`Audio.cs:408-413`), which empties the VSCS frequency list. The frequency rows therefore disappear
  together with the callsigns latched on them, `SELECTED:` is cleared as well, and the window shows
  `VSCS NO FREQ`. After reconnecting AFV fetches the list again and everything comes back on its own.
* **HF frequencies with squelch off never get a circle**, and in one transition case a circle can stay
  behind — see below.

### HF frequencies with squelch off

This is the one combination the transmission rule in How it works cannot cover, and it **only affects HF
frequencies, i.e. below 30 MHz**. VHF (121.65, for example) is unaffected.

For `IsHF && !UseHfSquelch`, vatSys does three special things:

| Location | Behaviour |
|---|---|
| `AFV.cs:506` | the **callsign callback is skipped entirely**, so `ReceivingCallsigns` is never updated and stays at its default empty list (`VSCSFrequency.cs:132`) |
| `AFV.cs:346` | a client restart does not reset `Receiving` either |
| `VSCSFrequency.cs:86-89` | switching RX on **forces** `receiving = true` (no squelch means the channel is always open, hence always "audible") |

The third row is the important one: for such a frequency `Receiving` degrades from "somebody is
transmitting" into "the channel is open", and is no longer an event-driven, momentary value.

| Situation | List | Rule | Result |
|---|---|---|---|
| HF, no squelch, normal use | always empty | passes | empty list → **no circle** |
| HF, squelch on, somebody talks | updated normally | passes | circle drawn normally |
| HF with squelch on, somebody talks, then squelch is switched **off** mid-transmission | frozen, non-empty | passes | ⚠️ the circle stays until squelch goes back on and that station keys up again, or the frequency is closed/removed |

The third row is the actual boundary: the frozen list and a permanently true `Receiving` hold at the same
time, so all three readable states look "live" and the plug-in has no local information that could tell it
otherwise. `IsHF` (`VSCSFrequency.cs:69`) and the squelch setting (`AFV.UseHfSquelch`, `AFV.cs:116-126`,
persisted in `Settings.Default.HfSquelch` and exposed in the vatSys audio settings) are both readable, but
the plug-in **deliberately does nothing extra**: on VHF the two flags are already complete, and on HF only
the transition above is affected.

If HF direction finding is ever needed, one line in `Read()` would do it, either way:

* `if (frequency.IsHF) continue;` — never draw on HF, the most predictable option;
* skip HF only while its squelch is off — keeps HF working with squelch on, but `AudioConfig` is not part
  of vatSys' public surface, so it would need reflection. That is a dependency on an internal
  implementation and could silently degrade into "nothing on HF at all" after a vatSys update.

## Repository layout

| Path | Contents |
|---|---|
| `src\` | the 16 source files (see below) |
| `lib\` | `0Harmony.dll`, referenced at build time and shipped with the plug-in |
| `selftest\` | `run.ps1` + `SelfTest.cs` side by side; the test executable is built in the system temp folder, nothing is written into the repository |
| `dist\` | build output, i.e. the distributable; created by `build.ps1` |
| `build.ps1` | offline build script |
| `README.md` | this file (English) |
| `README_ZH.md` | Chinese documentation |
| `LICENSE` | GNU GPL v3 text |

What each file in `src\` does:

| File | Responsibility |
|---|---|
| `RdfPlugin.cs` | MEF entry point, `IPlugin` / `ILabelPlugin`, master switch and opening the window |
| `RdfRenderer.cs` | Harmony postfix and Direct2D circle drawing |
| `TransmissionTracker.cs` | polls VSCS every 100 ms, produces immutable snapshots and feeds the transmission history |
| `TransmissionHistory.cs` | the last 10 stations heard, deduplicated by callsign, and the public `RdfApi` other plugins read them through |
| `FrequencyBoard.cs` | the RX List model: which frequencies show, latched callsigns, who is highlighted |
| `RdfWindow.cs` | the `BaseForm` window: header, wrapping layout, self-sizing height, two timers |
| `RowView.cs` | self-painted control for one frequency row (`TextRenderer`, no extra padding) |
| `LineLabel.cs` | single line of text on the same drawing baseline as `RowView` (the `SELECTED:` line and the placeholders) |
| `FollowTooltip.cs` | the mouse-following readout (shared by the frequency rows and `SELECTED:`) |
| `VscsBridge.cs` | reads the VSCS frequency list by reflection, guarded member by member |
| `VatSysBridge.cs` | reflection access to the radar screen control, the track list and the menu bar |
| `MainWindow.cs` | finds the vatSys main window, shows the window the vatSys way, raises it in the z-order |
| `MenuIntegration.cs` | registers the Tools / Windows menu entries |
| `FrequencyFormat.cs` | Hz to `121.700` formatting |
| `AssemblyResolver.cs` | resolves `0Harmony.dll` from the plug-in folder |
| `AssemblyInfo.cs` | assembly metadata |

## Building

```powershell
# build (output goes to dist\)
powershell -NoProfile -ExecutionPolicy Bypass -File .\build.ps1 -VatSysExe "<vatSys>\bin\vatSys.exe"
```

The output is `dist\Radio direction finder.dll`. `build.ps1` parameters:

| Parameter | Meaning |
|---|---|
| `-VatSysExe` | required, the `vatSys.exe` to build against |
| `-Configuration` | `Release` (default) or `Debug` |
| `-CompilerPath` | explicit `csc.exe`; by default it is located automatically (first `vswhere`, then a scan of the Visual Studio folders on each drive, then the compiler shipped with the .NET Framework) |
| `-Clean` | empty `dist\` before building |

`/langversion:7.3` and `/pathmap` are used only with Roslyn and skipped automatically when the build falls
back to the .NET Framework compiler. No API documentation `.xml` is generated.

### Self test

```powershell
# self test: 97 checks (build + assertions + behaviour tests)
powershell -NoProfile -ExecutionPolicy Bypass -File .\selftest\run.ps1 -VatSysExe "<vatSys>\bin\vatSys.exe"

# plus a real window construction: 102 checks
powershell -NoProfile -ExecutionPolicy Bypass -File .\selftest\run.ps1 -SkipBuild -Form -VatSysExe "<vatSys>\bin\vatSys.exe"
```

`selftest\run.ps1` parameters: `-SkipBuild` (test the existing `dist\`), `-Form` (also construct the window
for real), `-Diagnose` (print the VSCS state this process sees), `-KeepArtifacts` (keep the test executable
in the temp folder).

## Troubleshooting

| Symptom | What to check |
|---|---|
| No circle on a station that is talking | `Tools ▸ RDF` is ticked; the frequency is switched on for RX in VSCS; the aircraft has a surveillance position, not only a flight plan prediction. |
| A circle stays after the transmission ended | It should go within 100 ms. If the frequency is HF with the squelch off, see HF frequencies with squelch off under Known limitations. |
| The window shows `VSCS NO FREQ` | VSCS holds no frequency. After a VATSIM disconnect this is expected; it recovers on reconnect. |
| The window shows `NO RX/TX SWITCHED` | Frequencies are in VSCS but none is switched on for RX or TX. |
| The window shows `VSCS NO DATA` | The VSCS list could not be read; the plug-in's guarded access failed for this vatSys build. |
| The RX List falls behind the main window | Press `T` in the window header; the keep-above poll is off by default. |
| Copying the DLL fails | vatSys locks it while running: close vatSys, or rename the old files to `.old` first. |
| Nothing is drawn after a vatSys update | `VatSysBridge.cs` names 0.4.9305.35667; internal members are resolved by name, and a failed lookup only disables that piece. |

## Licence

This project is licensed under the **GNU General Public License v3.0**. See [LICENSE](LICENSE) for the full text.

Copyright (C) 2026 FXSY-0002
