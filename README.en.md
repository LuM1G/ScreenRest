# ScreenRest

[简体中文](README.md) | English

**Fake screen-off in one keystroke** — press the hotkey and every display goes pitch black with the cursor hidden, looking like the monitor is off; the system stays fully awake, so downloads, builds and background jobs keep running with no auto screen-off, sleep or lock. Press again to get back.

Handy for overnight jobs, or for stepping away without showing your screen.

## Features

- All displays go black and the cursor hides; a single low-key tray icon
- Truly dark: the hardware backlight drops to zero while covered (DDC/CI for external displays, WMI for the laptop panel) and is restored afterwards
- The system stays awake — no auto screen-off, sleep or lock
- Instant hotkey toggle; one cover per display, and hot-plugging is handled
- Accident-proof: the cover takes focus, swallows Alt+F4 and stays out of Alt+Tab and the taskbar
- Turns RGB LEDs off too when [OpenRGB](https://openrgb.org) is installed

If you find it handy, a **Star ⭐** is appreciated. Bug reports and ideas go to [Issues](../../issues).

## Getting started

1. Download `ScreenRest.exe` (~30 KB, no installation) from [GitHub Releases](../../releases) or [Gitee Releases](https://gitee.com/LuM1G/ScreenRest/releases)
2. Double-click to run — a small icon appears in the tray
3. Press `Ctrl+Alt+M` to blackout, press again to restore
4. To exit: right-click the tray icon → Exit

## Settings

Right-click the tray icon:

- **Hotkey** — `Ctrl+Alt+M` / `Ctrl+Alt+B` / `Ctrl+Shift+M` / `Ctrl+Alt+F12` / `Win+Alt+M`; applies immediately, and if it is taken you get a warning and keep the old one
- **Dim backlight while covered** — drive the hardware backlight to zero (on by default)
- **Kill RGB LEDs** — turn LEDs off when OpenRGB is installed (on by default)
- **Any key restores** — restore on any key press (off by default)

## FAQ

**Antivirus flags it?** Unsigned exes occasionally trigger false positives; add it to your whitelist.

**Pressing Win while covered?** The blackout is only visual — system keys still show system UI, so lock sensitive content before leaving.

**Forgot the hotkey / app misbehaves?** Press `Ctrl+Alt+Del`, open Task Manager and end the process. If the backlight is stuck at zero, run `ScreenRest.exe` again to restore it.

**Will it mess up my brightness?** No. The current value is read and saved before anything changes, and written back on restore, on exit and on the next launch. Only a force-kill with no restart leaves the screen at minimum. A faint glow at zero is a panel limit; if an external monitor does not dim at all, check that DDC/CI is enabled in its OSD.

**How do I turn the RGB LEDs back on?** The OpenRGB CLI cannot restore your previous lighting — save a profile in the OpenRGB GUI and load it when needed.

## Building from source

Double-click `build.cmd`. It uses the `csc.exe` that ships with Windows, so no tools need installing. The output is a single `ScreenRest.exe`.

## How it works

- One borderless, topmost black window per display (`WS_EX_TOOLWINDOW`), with the cursor hidden
- Brightness is read and saved over DDC/CI (WMI as fallback), then set to zero; the saved values live in `%LOCALAPPDATA%\ScreenRest\brightness.state` and are restored on the next launch after a force-kill
- A process-wide `PowerCreateRequest` keeps the display on and blocks sleep and lock (visible in `powercfg /requests`)
- The hotkey is registered with `RegisterHotKey` plus `MOD_NOREPEAT`; DPI awareness is declared in `app.manifest`

## License

[MIT](LICENSE)
