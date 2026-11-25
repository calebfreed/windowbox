# Taskbar Styler

Restyles the real Windows 11 taskbar and Start menu: transparent, solid color, or acrylic
blur. The taskbar's top line and the Start menu's outline can be hidden, and the Start
menu's corner roundness can be changed. Runs from the system tray.

## How it works

- `app/` — C# tray app (WinForms). Saves settings to `HKCU\Software\TaskbarStyler`.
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

## Build

Needs the .NET 10 SDK and Visual Studio Build Tools with the C++ workload.

```powershell
.\build.ps1
```

Output: `out\TaskbarStyler.exe` (with `TaskbarHook.dll` next to it).

## Note on running from Claude

The Claude desktop app is a packaged (MSIX) app, so programs it starts get their AppData
and HKCU writes redirected into its private storage, where Explorer can't see them. Start
`TaskbarStyler.exe` from File Explorer (or `explorer.exe path\to\TaskbarStyler.exe`)
instead.
