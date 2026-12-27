<p align="center">
  <img src="SolixTaskbar/Resources/Icons/solix-logo.png" alt="Solix Taskbar Logo" width="96" />
</p>

<h1 align="center">Solix Taskbar</h1>

<p align="center">
  A lightweight, modern custom floating taskbar, Start menu, and application manager for <strong>Windows 10 / 11 (x64)</strong> — built with <strong>.NET 10 LTS</strong>, <strong>WPF</strong>, <strong>MVVM</strong>, and native Windows APIs.
</p>

[![Platform](https://img.shields.io/badge/Platform-Windows%2010%20%2F%2011%20(x64)-0078D6?style=flat-square&logo=windows)](https://github.com/tharindu-thilakarathne-01)
[![Framework](https://img.shields.io/badge/.NET-10%20LTS%20(WPF)-512BD4?style=flat-square&logo=dotnet)](https://dotnet.microsoft.com/download/dotnet/10.0)
[![Version](https://img.shields.io/badge/Release-v0.1.0-22C55E?style=flat-square)](https://github.com/tharindu-thilakarathne-01)

---

## Features

### Floating Modern Taskbar Dock
- Translucent dark rounded dock with centered app icons and live clock/date.
- **Single-icon hover magnification & lift animation** (automatically bypassed in Low-Resource mode).
- **Real native icon extraction** (`.exe`, `.lnk`, folders, custom `.ico`/`.png`) with a bounded LRU cache and zero GDI handle leaks.
- **Dynamic unpinned running apps**: Any unpinned app you open appears automatically on the dock (lifted with a blue indicator pill) and disappears immediately when closed.
- **Real-time event-driven updates**: Uses native Win32 `SetWinEventHook` (`FOREGROUND`, `MINIMIZE`, `DESTROY/SHOW/HIDE`) with 80ms debouncing — instant open/close/minimize updates with minimal idle CPU.
- **Windows-style click behavior**: Single-click minimizes/restores/focuses running apps; double-click launches a new instance.
- **Modern dark right-click menus**:
  - **App Icon**: `Open`, `Run as Administrator`, `Open File Location`, `Close Window`, `Pin / Unpin`.
  - **Taskbar**: `Solix Control Center`, `Task Manager`, `Show Desktop`, `Windows Taskbar Settings`, `Hide / Show Windows Taskbar`, `Restore Windows Taskbar`, `Exit`.

### Custom Solix Flyouts
- **Start Menu**: Instant background-cached search across pinned apps, Windows Start Menu shortcuts, and user files (`Desktop`, `Documents`, `Downloads`); main installed `.exe` apps grid; Quick Access icon tiles (`Explorer`, `Settings`, `Solix`, `Win Menu`); and Power controls (`Lock`, `Restart`, `Shut Down` with confirmation).
- **Wi-Fi Flyout**: On-demand `netsh wlan` network scanning, saved network connect/disconnect, Hotspot, Airplane Mode, and Network Settings shortcuts (never stores passwords).
- **Volume Flyout**: Native Core Audio COM master volume slider (0–100%), mute toggle, Volume Mixer, and Sound Settings.
- **Notifications Flyout**: Live system status summary (network, volume, battery on laptops), Focus Assist, Notification Settings, and one-click Windows Action Center (`Win + A`).
- **Background Apps (`^`)**: Safe process-based detection for tray-only apps (e.g., `Discord`, `NetMod`, `Solix` apps — **no `explorer.exe` memory injection**) with `Open / Show`, `Open File Location`, `Pin to Taskbar`, and `Close App`.

### Solix Control Center
- **Applications**: Search (`Ctrl+K`), add (`.exe` / `.lnk`), and remove with confirmation (never deletes original apps or files).
- **Appearance**: Live sliders for Taskbar Height, Icon Size, Corner Radius, and Opacity with live numeric values and **Reset Defaults**.
- **Performance**: On-demand CPU/memory/thread snapshot and **Low-Resource Mode**.
- **Safety & Recovery**: Optional reversible hiding of the original Windows taskbar (primary & secondary monitors), automatic restore on exit/crash, and one-click **Restore Windows Taskbar**.
- **General**: Toggle taskbar visibility and optional hiding of the native Windows taskbar.
- **About & Updates**: Integrity-verified About metadata (`SHA-256` + XOR-encoded identity fields), developer **GitHub** link, system/build details, **Open Data/Logs Folder** shortcuts, and on-demand **GitHub Releases** update checker.

---

## Downloads (Installers)

Choose either installer from the **GitHub Releases** page:

| Installer | Size | Requirements |
|---|---|---|
| **`SolixTaskbar-Setup-0.1.0-x64.exe`** *(Recommended)* | ~44.8 MB | **Standalone** — `.NET 10` runtime included. Works on any Windows 10/11 x64 PC out of the box. |
| **`SolixTaskbar-Setup-0.1.0-x64-Lite.exe`** | ~2.5 MB | **Lite** — requires `.NET 10 Desktop Runtime (x64)` installed separately. |

- **No admin rights required** (installs to `%LocalAppData%\Programs\Solix Taskbar`).
- **Clean Uninstaller included** via **Start Menu → Uninstall Solix Taskbar** or **Windows Apps & Features**. Automatically stops any running instance, restores the native Windows taskbar on all monitors, and optionally removes saved settings/logs.

---

## Windows Safety & Limitations

- Never modifies critical Windows system files or permanently replaces `explorer.exe`.
- Exiting, crashing, or uninstalling Solix Taskbar automatically restores the native Windows taskbar.
- **Notification Area (System Tray)**: Windows 10 does not provide a public API for third-party docks to hijack Explorer's protected tray icons safely without memory injection. Solix Taskbar uses safe process-based detection in the `^` Background Apps popup instead.
- **Toast Notifications**: Reading other apps' toast notifications on Windows 10 requires MSIX package identity; the Notifications flyout provides a live status summary and one-click access to Windows Action Center (`Win + A`).

---

## Requirements (For Developers)

- **Windows 10 / 11 (x64)** — Build 19041 or newer
- **.NET 10 SDK (x64)**
- **Inno Setup 6** (optional, for building the Setup `.exe`)

---

## Project Structure

```text
Solix Task Bar/
├── SolixTaskbar.sln
├── SolixTaskbar/
│   ├── Core/               # ObservableObject, RelayCommand, logger, constants, ProtectedMetadata
│   ├── Models/             # AppSettings, TaskbarAppItem, RunningWindowItem, BackgroundAppItem, WifiNetworkItem
│   ├── Services/           # Launcher, IconCache, WindowManager (WinEventHook), SystemTray, Wifi, BackgroundApps, Update, Settings, Performance
│   ├── ViewModels/         # MainTaskbarViewModel, SettingsViewModel
│   ├── Views/              # SettingsWindow, StartMenuWindow, Wifi/Volume/Notifications/BackgroundApps flyouts
│   ├── Resources/Themes/   # DarkTheme.xaml
│   └── Configuration/      # default-settings.json
├── Installer/
│   └── SolixTaskbar.iss    # Inno Setup 6 installer & clean uninstaller script
├── Build-And-Run.bat
├── Build-Installer.ps1
└── Setup-DevEnv.ps1
```

---

## Build From Source

### 1. Setup & Run
```powershell
powershell -ExecutionPolicy Bypass -File ".\Setup-DevEnv.ps1"
```
Then double-click `Build-And-Run.bat` (or open `SolixTaskbar.sln` in Visual Studio).

### 2. Build Installers
```powershell
# Standalone (self-contained, recommended for public release)
powershell -ExecutionPolicy Bypass -File ".\Build-Installer.ps1" -SelfContained

# Lite (framework-dependent)
powershell -ExecutionPolicy Bypass -File ".\Build-Installer.ps1"
```
Output is written to `dist\`.

---

## Connecting GitHub Auto-Updates

1. Publish a GitHub Release tagged higher than `AppConstants.AppVersion` (e.g., `v0.2.0`).
2. Attach `SolixTaskbar-Setup-0.2.0-x64.exe` as a release asset.
3. Set `UpdateReleaseApiUrl` in `SolixTaskbar/Core/AppConstants.cs`:
   ```csharp
   public const string UpdateReleaseApiUrl = "https://api.github.com/repos/tharindu-thilakarathne-01/<repo-name>/releases/latest";
   ```

---

## Author

Developed by **Solix** — [github.com/tharindu-thilakarathne-01](https://github.com/tharindu-thilakarathne-01)
