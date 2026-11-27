# WindowFix

A tiny, portable Windows utility: after a resolution or display-scaling change (for example a remote-desktop or fullscreen app temporarily switching to another video mode), it puts every window back where it belongs and snaps "almost fullscreen" windows to exactly fill the work area.

![WindowFix](gui-preview.png)

**English** · [简体中文](README.zh-CN.md)

---

## Download

Windows 10 / 11 (64-bit): get `WindowFix-v1.1.0-win64.zip` from [Releases](../../releases), unzip it and run `WindowFix.exe` — a single portable executable, no .NET installation required.

Prefer building it yourself? Run `build.ps1` (see the end of this page).

---

## Why windows get deformed after a resolution switch

Windows stores every window's geometry as **absolute pixels**, and that state lives in many places:

- Explorer: `HKCU\Software\Classes\Local Settings\Software\Microsoft\Windows\Shell\Bags` (size, position and view per folder window)
- `HKCU\Software\Microsoft\Windows\Shell\Bags` / `BagMRU`
- each application's own config (Chrome, VS Code, Office, chat clients, …)

Therefore:

- a window that filled 2560×1600 covers only part of a 1920×1080 screen;
- a window that filled 1920×1080 ends up a few pixels short on 2560×1600 — the edges become hard to click;
- programs that were **not open** during the switch reopen with their stale geometry, which is why windows you never opened can be wrong as well.

WindowFix does not edit those records. It corrects windows on the current screen as soon as they appear, so both already-open and later windows are covered.

---

## Quick start (3 steps)

1. Run `WindowFix.exe` (or the desktop shortcut). It keeps running in the tray.
2. With the windows arranged the way you like them, click **1) Save current layout** (once).
3. After every resolution switch, press **Ctrl + Alt + R** (or click **2)** / use the tray menu).

Just want to snap windows that are a hair short of fullscreen? Press **Ctrl + Alt + F** (or click **3)**).

---

## The three buttons

| Button | What it does |
| --- | --- |
| 1) Save current layout | Records process, title, position and size of every visible window (as a proportion of the work area) and remembers which windows count as "full" |
| 2) Restore layout | Restores the saved relative placement and scales it to the current resolution; windows saved as "full" fill the work area exactly |
| 3) Fit to screen | Moves windows that are off-screen or larger than the screen back into the work area, and snaps almost-fullscreen windows to fill it |

---

## Automatic mode (while the program is running)

- **Auto-fit after resolution change**: about 1.6 s after a display / resolution change (including virtual displays from remote-desktop tools) it fits once, then checks again 5 s later for programs that restore their windows late.
- **Auto-restore layout after change**: restores the saved layout instead (takes precedence over auto-fit).
- **Auto-correct new windows**: every new (or never-opened) window is checked; each new window is watched for 15 s. Windows that are being dragged or resized are never interrupted.

Closing the main window hides it to the tray. Right-click the tray icon to quit.

---

## Options

| Option | Description |
| --- | --- |
| File Explorer windows only | Apply to `explorer.exe` windows only |
| Snap almost-fullscreen windows | Windows covering at least the threshold of the work area are snapped to fill it |
| Remember almost-fullscreen as full | On save, mark near-full windows as "full", so restoring always gives an exact fit |
| Auto-fit / Auto-restore after change | See above |
| Auto-correct new windows | See above |
| Start with Windows | Adds `HKCU\Software\Microsoft\Windows\CurrentVersion\Run` entry; starts in the tray |
| Snap threshold | Default 88% — raise it to 95% to be more conservative, lower it to 80% to be more aggressive |
| Excluded processes | e.g. `game.exe;obs64.exe` — windows of these programs are ignored |
| Language | English (default), 中文, or follow the system; a restart is required |

Hotkeys: **Ctrl + Alt + R** restore layout, **Ctrl + Alt + F** fit to screen. If another program already owns a hotkey, the log says so.

---

## Files and log

- `settings.ini` — options, created when a setting changes
- `layouts\default.wfl` — the saved layout, plain text, viewable in Notepad
- `WindowFix.log` — every save / restore / fit / auto-correction (recreated after 4 MB)
- To forget the saved layout: close the program and delete the `layouts` folder

---

## FAQ

**Some windows do not move.**
That program runs as administrator, so a normal-privilege process cannot move its windows; the log shows "access denied". Restart WindowFix as administrator (or mark the shortcut "Run as administrator").

**Explorer keeps remembering odd sizes.**
That is Windows' own record (Bags). Back it up first, then clear it:

```
reg export "HKCU\Software\Classes\Local Settings\Software\Microsoft\Windows\Shell" shell-backup.reg
reg delete "HKCU\Software\Classes\Local Settings\Software\Microsoft\Windows\Shell\Bags" /f
```

Then restart Windows Explorer from Task Manager. Note that this also clears folder view/sort memories.

**"Windows protected your PC" on first run?**
The executable is not code-signed; click "More info → Run anyway". The program only enumerates windows and calls `SetWindowPos`; it does not use the network, inject code or modify system files.

**Multiple monitors?**
Each monitor's own work area is used. Windows deliberately spanning two monitors are only nudged back into a clickable position, never forced onto one monitor.

**Does it have to be running when the resolution changes?**
Hotkeys and automatic modes need the tray instance. For occasional use you can also start the exe and click a button.

---

## Build from source

```
powershell -ExecutionPolicy Bypass -File build.ps1
```

Uses the .NET Framework 4.x `csc.exe` that ships with Windows (no SDK required). The output is `WindowFix.exe`.

| File | Content |
| --- | --- |
| `src\Native.cs` | Win32 P/Invoke |
| `src\WindowScanner.cs` | monitor / window enumeration and filtering |
| `src\Ops.cs` | fit, restore and capture algorithms |
| `src\LayoutStore.cs` | layout file format |
| `src\AppConfig.cs` | settings |
| `src\Localization.cs` | English/Chinese strings |
| `src\MainForm.cs` | UI, tray, hotkeys, automatic logic |
| `src\Program.cs` | entry point, command line, self-test |

Self-test (only touches a window it creates itself; other windows are never modified):

```
WindowFix.exe selftest
```

The result is written to `selftest.log`.

Command line:

```
WindowFix.exe [gui]                 graphical interface
WindowFix.exe save [name]           save the layout
WindowFix.exe restore [name]        restore the layout
WindowFix.exe fit [--dry-run]       fit the current screen (--dry-run only prints the plan)
WindowFix.exe list                  list manageable windows
```

---

## License

[MIT](LICENSE)
