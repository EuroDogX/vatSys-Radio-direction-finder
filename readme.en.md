# Radio direction finder (vatSys RDF display / RX List)

[![中文](https://img.shields.io/badge/lang-中文-red)](readme.md)

Draws a circle on the aircraft that is talking, and collects those frequencies into an `RX List` window:
**white for a single station, red for all of them when several transmit at once**, so it is obvious at a
glance who is speaking.

* Target framework: .NET Framework 4.7.2 (the same as vatSys 0.4.9305, x86)
* Dependency: `lib\0Harmony.dll`, referenced at build time and shipped next to the plug-in
* No NuGet and no .NET Framework targeting pack needed: the build is fully offline
* Writes **no** configuration file and **no** log; the only switch is `RDF` in the Tools menu
* Output: `dist\Radio direction finder.dll`

## Display rules on the radar screen

| Situation | Display |
|---|---|
| One station transmits | a **white** circle on its position, 20 px radius, 1 px stroke |
| Several stations transmit at once | every transmitting station gets a **red** circle |
| The station stops transmitting | the circle disappears immediately |
| Flight plan prediction only, no surveillance track | nothing is drawn |

The circle is recomputed from the **live position** on every frame, so it follows the aircraft. A new
transmission is never drawn where a previous one was keyed.

## The RX List window

`Windows ▸ RX List`. Fixed 220 px wide, its height grows and shrinks with the content.

```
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
| Hovering the callsign | **only the characters after `SELECTED:`** show the pilot's name (the VATSIM RealName, e.g. `JIADING ZBAA`), following the mouse; the `SELECTED:` caption and the empty space to its right do not |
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

## Menu

```
Tools   ▸ RDF        master drawing switch (applies to this session)
Windows ▸ RX List    opens the frequency window
```

Neither menu item carries a tooltip.

## Optional `!` label item

The plug-in also implements `ILabelPlugin` and offers a custom label item of type `RDF`: a white `!` on the
stations that have transmitted recently. vatSys does not show it on its own — it appears only when the
active label definition contains an item of type `RDF`. Ignore it if you do not want it.

## Where the data comes from (from the real source)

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

## How the drawing works

The vatSys plugin API has no drawing interface, so a Harmony postfix is attached to
`vatsys.ASDControlDX.PaintASDTracks` and `PaintTracksLabels`. Both run inside the `BeginDraw`/`EndDraw` pair
of `Render()`, after the tracks and their labels have been painted. The postfix takes the Direct2D
`DeviceContext1`, sets the transform to the radar screen centre translation, draws with `DrawEllipse` and
restores the previous transform and anti-aliasing mode. Coordinates come from the control's own
`ConvertLLToScreen`, so zoom, pan, rotation and multiple radar screens all work.

Every internal member is resolved by name; a failed lookup only disables that piece of functionality and
never affects vatSys itself.

## About the window dropping behind the main window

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

## Building and testing

```powershell
# build (output goes to dist\)
powershell -NoProfile -ExecutionPolicy Bypass -File .\build.ps1 -VatSysExe "<vatSys>\bin\vatSys.exe"

# self test: 97 checks (build + assertions + behaviour tests)
powershell -NoProfile -ExecutionPolicy Bypass -File .\selftest\run.ps1 -VatSysExe "<vatSys>\bin\vatSys.exe"

# plus a real window construction: 102 checks
powershell -NoProfile -ExecutionPolicy Bypass -File .\selftest\run.ps1 -SkipBuild -Form -VatSysExe "<vatSys>\bin\vatSys.exe"
```

`build.ps1` parameters:

| Parameter | Meaning |
|---|---|
| `-VatSysExe` | required, the `vatSys.exe` to build against |
| `-Configuration` | `Release` (default) or `Debug` |
| `-CompilerPath` | explicit `csc.exe`; by default it is located automatically (first `vswhere`, then a scan of the Visual Studio folders on each drive, then the compiler shipped with the .NET Framework) |
| `-Clean` | empty `dist\` before building |

`selftest\run.ps1` parameters: `-SkipBuild` (test the existing `dist\`), `-Form` (also construct the window
for real), `-Diagnose` (print the VSCS state this process sees), `-KeepArtifacts` (keep the test executable
in the temp folder).

`/langversion:7.3` and `/pathmap` are used only with Roslyn and skipped automatically when the build falls
back to the .NET Framework compiler. No API documentation `.xml` is generated.

## Installing

Copy the whole `dist\` folder into a profile's plug-in directory; `Radio direction finder.dll` and
`0Harmony.dll` must sit in the same folder:

```
%USERPROFILE%\Documents\vatSys Files\Profiles\<profile>\Plugins\Radio direction finder\
├── Radio direction finder.dll
├── Radio direction finder.pdb   (optional)
└── 0Harmony.dll
```

The DLL is locked while vatSys runs: close vatSys first, or rename the old files to `.old` before copying.

## Known behaviour (not defects)

* Circles are drawn only on tracks with a **surveillance position**; a callsign that only has a flight plan
  prediction is not drawn;
* The window is a fixed 220 px wide and its height follows the content, so **dragging the edge does not
  resize it**;
* No scroll bar flashes while a frequency is added: the panel has `AutoScroll` off, the layout runs inside
  `SuspendLayout`/`ResumeLayout`, and the window is sized before the entries are placed;
* The plug-in is loaded early during vatSys start up, when the VSCS frequencies may not be there yet (AFV
  fetches them asynchronously). The window re-reads every 100 ms, so they appear as soon as they are
  available, without reopening the window;
* **After a VATSIM disconnect the window goes to its empty state**, and that is vatSys' own behaviour: when
  AFV disconnects and the network has no connection, vatSys calls `Audio.UnloadFrequencies()`
  (`Audio.cs:408-413`), which empties the VSCS frequency list. The frequency rows therefore disappear
  together with the callsigns latched on them, `SELECTED:` is cleared as well, and the window shows
  `VSCS NO FREQ`. After reconnecting AFV fetches the list again and everything comes back on its own.

## Layout

| Path | Contents |
|---|---|
| `src\` | the 15 source files (see below) |
| `lib\` | `0Harmony.dll`, referenced at build time and shipped with the plug-in |
| `selftest\` | `run.ps1` + `SelfTest.cs` side by side; the test executable is built in the system temp folder, nothing is written into the repository |
| `dist\` | build output, i.e. the distributable |
| `build.ps1` | offline build script |

What each file in `src\` does:

| File | Responsibility |
|---|---|
| `RdfPlugin.cs` | MEF entry point, `IPlugin` / `ILabelPlugin`, master switch and opening the window |
| `RdfRenderer.cs` | Harmony postfix and Direct2D circle drawing |
| `TransmissionTracker.cs` | polls VSCS every 100 ms and produces immutable transmission snapshots |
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
