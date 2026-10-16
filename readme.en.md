# Radio direction finder (vatSys RDF display / RX List)

[![中文](https://img.shields.io/badge/lang-中文-red)](readme.md)

Draws a circle on the aircraft that is talking, and collects those frequencies into an `RX List` window:
**a white circle for one station, red for all of them when several transmit at once**, so it is obvious at a
glance who is speaking.

* Target framework: .NET Framework 4.7.2 (the same as vatSys 0.4.9305, x86)
* Dependency: `lib\0Harmony.dll`, referenced at build time and shipped next to the plug-in
* No NuGet and no .NET Framework targeting pack needed: the build is fully offline
* The plug-in has exactly one switch (the `RDF` entry in the Tools menu) and writes **no** configuration file
  and **no** log

## Display rules

| Situation | Display |
|---|---|
| One station transmits | a **white** circle on its position, 20 px radius, 1 px stroke |
| Several stations transmit at once | every transmitting station gets a **red** circle |
| The station stops transmitting | the circle disappears immediately |
| Flight plan prediction only, no radar track | nothing is drawn |

The circle is drawn on the **live position** of the aircraft on every frame, so it follows the aircraft. A new
transmission is never drawn where a previous one was keyed.

## The RX List window

`Windows ▸ RX List`. The window is a fixed 220 px wide; its height follows the content.

```
                    RX List  —  ✕
────────────────────────────────
Selected: CCA174              T
─────────────────────────────
EGLL_DEL:   --
EGLL_3_GND: BAW12 ,  DLH766
EGLL_N_TWR: CCA174 ,  CES123
            EZY100
```

| Element | Behaviour |
|---|---|
| Frequency list | one row per frequency that is switched on for **RX or TX** in VSCS, in VSCS order |
| Callsigns | the stations **last** heard on that frequency; the first follows the colon, the rest wrap onto the next line only when they no longer fit, separated by `,` when they share a line |
| Yellow callsign | that station is transmitting **right now**; when it stops only the colour changes and the callsign stays on the row |
| `--` | nothing was ever heard on that frequency |
| Hover | a floating frequency readout that **follows the mouse** |
| `Selected:` | the callsign selected on the radar screen, or `--` when nothing is selected |
| `T` button | toggles "keep above the vatSys windows", **off** by default; the state is shown by colour only |
| Title bar | minimise and close buttons; the window cannot be resized by dragging |

Placeholders for the empty states (same font size as the entries, one line high):

| Situation | Text |
|---|---|
| no frequency in VSCS | `NO FREQ IN VSCS` |
| frequencies present but none switched on | `NO RX/TX SWITCHED` |
| the read failed | `VSCS READ FAILED: <reason>` |

## Menu

```
Tools   ▸ RDF          master drawing switch (applies to this session)
Windows ▸ RX List      opens the frequency window
```

## Where the data comes from (from the real source)

* **Voice data**: the built-in AFV client writes "which callsigns this transceiver receives" into
  `VSCSFrequency.ReceivingCallsigns` (`AFV.cs:503-517`). vatSys raises **no event** when those lists change, so
  polling is the only option; the plug-in polls every 100 ms.
* **`AFV.cs:508-516` overwrites `ReceivingCallsigns` with an empty array** when a transmission ends: vatSys keeps
  no history of who just spoke. Keeping the callsign on the row after the transmission is therefore done in the
  plug-in (latched in `FrequencyBoard.Row`); only the colour follows `VSCSFrequency.Receiving`.
* **Selected aircraft**: `MMI.SelectedTrack` is public static (`MMI.cs:850`), and `Track.GetFDR(bool)` and
  `Track.GetLocation()` are public too, so this needs **no reflection**.
* **Window font**: `MMI.eurofont_winsml` (`MMI.cs:311`) = `Terminus (TTF) 16px Bold`. `BaseForm` already sets the
  background, border, title and button colours in its constructor, so the plug-in adds none of its own.
* **Window type**: derives from `vatsys.BaseForm` and is shown with `Show(main)` + `MMI.EnsureWindowVisible`,
  exactly like vatSys' own tool windows.

## How the drawing works

The vatSys plugin API has no drawing interface, so a Harmony postfix is attached to
`vatsys.ASDControlDX.PaintASDTracks` and `PaintTracksLabels`. Both run inside the `BeginDraw`/`EndDraw` pair of
`Render()`, after the tracks and their labels have been painted. The postfix takes the Direct2D `DeviceContext1`,
sets the transform to the radar screen centre translation, draws with `DrawEllipse` and restores the previous
transform and anti-aliasing mode. Coordinates come from the control's own `ConvertLLToScreen`, so zoom, pan,
rotation and multiple radar screens all work.

Every internal member is resolved by name; a failed lookup only disables that piece of functionality, it never
affects vatSys itself.

## About the window dropping behind the main window

vatSys windows are all WinForms top level windows and the z-order alone decides. Three lessons (from the practice
of comparable plug-ins):

* **Set no `Owner`**: an owned window is bound into the owner's window chain, so every time vatSys brings its own
  windows forward the owned window ends up below the main window **and its children**;
* Without an owner, "raising" actually works — `SetWindowPos(HWND_TOP)` can only lift a window inside the band it
  already belongs to;
* `TopMost` is not used either: it would float the window above every other application on the desktop, not just
  above vatSys.

So the window stays an ordinary top level window, and a 200 ms poll walks up the z-order: as soon as a window of
this **same process** is found above it, the window is put back at the top of the ordinary band
(`SWP_NOMOVE | SWP_NOSIZE | SWP_NOACTIVATE`, so it is not activated and does not steal focus). The `T` button
switches that poll on and off.

## Building and installing

```powershell
powershell -NoProfile -ExecutionPolicy Bypass -File .\build.ps1 -VatSysExe "<vatSys>\bin\vatSys.exe"

# self test: 97 checks by default
powershell -NoProfile -ExecutionPolicy Bypass -File .\selftest\run.ps1 -VatSysExe "<vatSys>\bin\vatSys.exe"
# plus a real window construction (102 checks)
powershell -NoProfile -ExecutionPolicy Bypass -File .\selftest\run.ps1 -SkipBuild -Form -VatSysExe "<vatSys>\bin\vatSys.exe"
```

The output is `dist\`, which is the whole distributable plug-in folder: `Radio direction finder.dll`, `.pdb` and
`0Harmony.dll`.

`build.ps1` parameters:

| Parameter | Meaning |
|---|---|
| `-VatSysExe` | required, the `vatSys.exe` to build against |
| `-Configuration` | `Release` (default) or `Debug` |
| `-CompilerPath` | explicit `csc.exe`; by default it is located automatically (first `vswhere`, then a scan of the Visual Studio folders on each drive, then the compiler shipped with the .NET Framework) |
| `-Clean` | delete `dist\` before building |

`/langversion:7.3` and `/pathmap` are used only with Roslyn and skipped automatically when the build falls back to
the .NET Framework compiler.

## Known behaviour (not defects)

* Circles are drawn only on tracks with a **surveillance position**; a callsign that only has a flight plan
  prediction is not drawn;
* The RX List height follows the content and its width is fixed at 220 px, so **dragging the window edge does not
  resize it** (nor does the Windows border);
* No scroll bar flashes while a frequency is added: the panel has `AutoScroll` off, the layout runs inside
  `SuspendLayout`/`ResumeLayout`, and the window is sized before the entries are placed;
* The plug-in is loaded early during vatSys start up, when `Audio.VSCSFrequencies` can still be empty (the
  frequencies are fetched asynchronously by AFV). The window re-reads every 100 ms, so they appear as soon as they
  are there, without reopening the window.

## Layout

| Path | Contents |
|---|---|
| `src\` | sources: `RdfPlugin.cs`, `RdfRenderer.cs`, `RdfWindow.cs`, `RowView.cs`, `LineLabel.cs`, `FrequencyBoard.cs`, `FrequencyFormat.cs`, `VscsBridge.cs`, `VatSysBridge.cs`, `TransmissionTracker.cs`, `MainWindow.cs`, `MenuIntegration.cs`, `PluginInfo.cs`, `AssemblyResolver.cs`, `AssemblyInfo.cs` |
| `lib\` | `0Harmony.dll` (not committed) |
| `selftest\` | self test: `run.ps1` and `SelfTest.cs` side by side; the test executable is built in the system temp folder, nothing is written into the repository |
| `dist\` | build output (not committed) |
| `build.ps1` | offline build script |
