# ScreenRest

[简体中文](README.md) | English

**A one-keystroke fake screen-off tool** — press the hotkey and every display goes pitch black with the mouse hidden, looking exactly like the monitor was turned off. The system, however, stays fully awake: downloads keep running, builds keep compiling, background jobs keep going — no auto screen-off, no sleep, no lock. Press the hotkey again and you are back instantly.

## 🎬 When would you use this

- 🌙 **Overnight jobs** — leave an AI task running after hours and head home: the screen sits dark like the PC is off, while the job keeps churning in the dark. Collect the results tomorrow morning.
- 🚶 **Step away safely** — grabbing coffee, in a meeting, or chatting by the water cooler? One hotkey blacks out everything on screen while your computer keeps working; come back and toggle it right back on.

## ✨ Why you'll like it

- ⚡ **Fast** — instant blackout, instant restore, no animation, no waiting
- 🪶 **Tiny** — a single ~30 KB exe, fully portable, no installation
- 🎈 **Simple** — double-click to start, one hotkey to toggle; no UI, no settings, nothing to learn
- 💤 **Light** — idles at ~25–30 MB of RAM, pretty slim for a GUI app
- 🖥️ **Multi-monitor** — one black window per display
- 🤫 **Low-profile** — a plain dark-gray tray icon with no tooltip

If you find it handy, a **Star ⭐** would make the author's day!
Ideas, suggestions and bug reports are always welcome in [Issues](../../issues) — every one of them gets read. (=^･ω･^=)

## Features

- All displays go pitch black with the mouse cursor hidden — looks like the monitor is off
- Truly dark: the physical backlight is driven to zero while covered (DDC/CI for external displays, WMI for the internal laptop panel) and restored afterwards; the tray menu can disable this on its own
- Cover hardening: on Windows 11 the cover windows use square corners and no system border, so no desktop peeks through at the edges
- The system stays awake: no auto screen-off, no sleep, no lock while covered
- Instant hotkey toggle: `Ctrl+Alt+M` to blackout, press again to restore
- Accident-proof: the cover takes focus and swallows Alt+F4 so it cannot be closed by accident; it never shows up in Alt+Tab or the taskbar (system keys such as Win and other apps' global hotkeys still work)
- Multi-monitor support: one black window per display
- RGB blackout: if [OpenRGB](https://openrgb.org) is installed, all LEDs are turned off together with the screen; skipped silently otherwise (toggle in the tray menu). Works only with devices in OpenRGB's supported list (Razer/Logitech/Corsair/ASUS and mainstream motherboard lighting); niche/white-brand peripherals may not be detected — no effect, no side effects
- Low-profile tray: a plain dark-gray icon with no tooltip; right-click menu to toggle or exit

## Getting started

1. Download `ScreenRest.exe` (about 30 KB, no installation needed)
2. Double-click to run — a dark-gray square appears in the tray
3. Press `Ctrl+Alt+M` to fake screen-off, press again to restore
4. To exit: right-click the tray icon → Exit

## Custom hotkey

The default hotkey is `Ctrl+Alt+M`. Right-click the tray icon → **Hotkey** and pick one of the presets; it takes effect immediately, no restart and no rebuild. Presets: `Ctrl+Alt+M`, `Ctrl+Alt+B`, `Ctrl+Shift+M`, `Ctrl+Alt+F12`, `Win+Alt+M`. If the chosen combination is already taken, you get a warning and the previous hotkey stays active.

## Tray options

- **Dim backlight while covered** — drive the physical backlight to zero (on by default)
- **Kill RGB LEDs (OpenRGB)** — turn the LEDs off too when OpenRGB is installed (on by default)
- **Any key restores** — restore on any key press (off by default; modifier-only presses never trigger it)

## Building from source

Double-click `build.cmd`. It uses the C# compiler (`csc.exe`) that ships with Windows (.NET Framework), so no development tools need to be installed. The output is a single `ScreenRest.exe` — copy that one file to any other PC and it just works.

## How it works

- A borderless, topmost, pure-black window (`WS_EX_TOOLWINDOW`, hidden from Alt+Tab) is created for each display, and the cursor is hidden; covers are added and removed automatically when displays are plugged in or unplugged
- While covered, each display's brightness is read and saved over DDC/CI first; if any display cannot be read that way, one WMI fallback pass is used (it affects every WMI brightness device), then the physical backlight is set to zero; the saved value is written back on restore
- The original values live in `%LOCALAPPDATA%\ScreenRest\brightness.state` and the file is deleted after a normal restore; if the process was force-killed, the next launch restores them automatically
- On Windows 11, DWM is asked for square corners and no system border on the cover windows
- A process-wide display/system power request (`PowerCreateRequest` / `PowerSetRequest`) keeps Windows from turning the display off, sleeping or locking; it shows up in `powercfg /requests`, and falls back to `SetThreadExecutionState` where unavailable
- A system-wide hotkey is registered via `RegisterHotKey` with `MOD_NOREPEAT`, so holding it does not toggle back and forth, and it keeps working while the screen is covered
- DPI awareness is declared in `app.manifest` (Per-Monitor V2), applied by the loader before any window exists

## FAQ

**Antivirus flags the exe?**
Unsigned executables occasionally trigger false positives. Add it to the whitelist or rename it and rebuild.

**What happens if someone presses the Win key while covered?**
The blackout is only a visual cover — system-level keys (like Win) still pop up system UI. Use your own judgment about the situation, and lock sensitive content before leaving your desk.

**Forgot the hotkey / the app misbehaves?**
Press `Ctrl+Alt+Del`, open Task Manager and kill the ScreenRest process. If the backlight stays at zero, run `ScreenRest.exe` once — it restores the brightness on startup.

**Still a faint glow at brightness zero?**
On many LCD panels the lowest brightness setting does not mean a fully off backlight — that is a physical panel limit. If an external monitor does not dim at all, check whether DDC/CI is enabled in its OSD menu.

**Will it mess up my brightness settings?**
No. The current value is read before anything is changed and written back on restore, on exit, and on the next launch. If a display cannot be reached at that moment (unplugged, DDC/CI turned off), its entry is kept and retried on the next launch. The screen only stays at minimum brightness if the process is force-killed and never started again.

**The screen stayed dark after a crash or taskkill?**
Run `ScreenRest.exe` again — it checks `%LOCALAPPDATA%\ScreenRest\brightness.state` at startup and restores the saved values. If that still fails, set the brightness back with the monitor's physical buttons.

**How do I turn the RGB LEDs back on?**
The OpenRGB CLI is stateless — it cannot faithfully restore your previous lighting (mode parameters are often unreadable, and vendor RGB software may overwrite settings anyway). Recommended: save your favorite lighting as a profile in the OpenRGB GUI and load it when needed, or use your motherboard/vendor utility. If LED kill doesn't work, run OpenRGB once as administrator so it can detect your devices.

## License

[MIT](LICENSE)
