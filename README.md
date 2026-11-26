# Windowbox

*Decorate your Windows.*

Restyles the real Windows 11 taskbar and Start menu: transparent, solid color, or acrylic
blur. The taskbar's top line and the Start menu's outline can be hidden, and the Start
menu's corner roundness can be changed. Changes apply instantly, and a live preview shows
them over your own wallpaper. Runs from the system tray.

![Windowbox's home page](docs/screenshots/home.jpg)

| Taskbar | Start menu | Settings |
|---|---|---|
| ![Taskbar page](docs/screenshots/taskbar.jpg) | ![Start menu page](docs/screenshots/start-menu.jpg) | ![Settings page](docs/screenshots/settings.jpg) |

## How it works

- `app/` — C# app built with WinUI 3 (Windows App SDK, unpackaged, runtime bundled): a
  Mica window with Home, Taskbar, Start menu and Settings pages, plus a Win32 tray icon.
  Closing the window keeps it running in the tray; Quit puts Windows back to normal.
  Settings are saved to `HKCU\Software\TaskbarStyler`.
- `hook/` — C++ DLL that the tray app loads with `InitializeXamlDiagnosticsEx` (the same API
  TranslucentTB uses) into:
  - `explorer.exe`: `Taskbar.TaskbarBackground` → `Rectangle#BackgroundFill` / `#BackgroundStroke`
  - `StartMenuExperienceHost.exe`: `StartMenu.StartBlendedFlexFrame` → `Border#AcrylicBorder`
    (surface, outline, corners), `#AcrylicOverlay` (extra tint), `#StartDropShadow` and
    `#MainMenuHighContrastBorder` (follow the corners)

  The targets are listed in `kTargets` in `TaskbarHook.cpp`. The hook re-applies whenever
  the settings key changes. "Windows default" and Exit clear our values, which brings the
  theme's own look back.
- The Start menu is a sandboxed app, so the tray app gives "ALL APPLICATION PACKAGES" read
  access to the hook DLL and the settings key, and write access only to the logs folder.
- When Explorer or the Start menu host restarts, the tray app reconnects automatically.
- The hook logs to `%LOCALAPPDATA%\TaskbarStyler\logs\hook.log`. The tray menu's
  "Capture layout snapshot (debug)" option writes the full XAML tree there, which is how
  the element names above were found. Use it when a Windows update moves things around.

## Troubleshooting

- **Blur looks like a flat solid color:** Windows' Settings → Personalization → Colors →
  *Transparency effects* is off (or Energy Saver turned it off). Windows then draws every blur,
  its own included, as a solid color. Settings shows a warning with a link when this happens.
- **Is it applied at all?** Each element the hook finds is checked 4 seconds later, and the log
  shows what it's really drawing (`Check taskbar BackgroundFill: ... shown=...`). Settings
  changes appear as `Applying: ...` lines.
- If Windows resets a property the hook changed, the hook puts its value back and logs
  `Windows reset ...`. When styling is paused or the app exits, Windows' own latest value is
  restored.
- **After updating the app:** Explorer and the Start menu keep the helper they already loaded
  (two helpers in one process would fight). The new one takes over when Explorer or the Start
  menu host restarts, or after signing out and back in.

## Build

Needs the .NET 10 SDK and Visual Studio Build Tools with the C++ workload.

```powershell
.\build.ps1
```

Output: `out\Windowbox.exe` (with `TaskbarHook.dll` next to it).

## Note on running from Claude

The Claude desktop app is a packaged (MSIX) app, so programs it starts get their AppData
and HKCU writes redirected into its private storage, where Explorer can't see them. Start
`Windowbox.exe` from File Explorer (or `explorer.exe path\to\Windowbox.exe`)
instead.
