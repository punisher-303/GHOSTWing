# 🦅 GHOSTWing – Anti-Recoil Controller

![Version](https://img.shields.io/github/v/release/punisher-303/GHOSTWing?style=for-the-badge&color=red)
![Platform](https://img.shields.io/badge/platform-Windows-blue?style=for-the-badge)
![Framework](https://img.shields.io/badge/.NET-10.0-purple?style=for-the-badge)

<p align="center">
  <img src="Screenshots1.png" alt="GHOSTWing UI 1" width="400">
  <img src="Screenshots2.png" alt="GHOSTWing UI 2" width="400">
</p>

**GHOSTWing** is a low-latency anti-recoil utility for Windows. It uses sub-pixel movement control to counter weapon recoil in games. Version 1.2.0 has a clean light professional UI and a live firing range test on the website.

## 🎮 Supported Games

GHOSTWing works with any game that supports raw or standard mouse input, including:

- **PUBG PC** (Highly Optimized)
- **Call of Duty** (Warzone, MW3)
- **Valorant**
- **Fortnite**
- **Apex Legends**
- **All First-Person / Third-Person Shooters**

## 🛑 Important Disclaimer

- **Pure Automation**: It does not inject code, modify game files, or read game memory. It simulates mouse movement with standard Windows APIs.
- **Stealth First**: Streamer Mode hides the app from screen capture software. Using any input automation may violate the **Terms of Service (ToS)** of some games.
- **Use Responsibly**: This software is provided "as is". The developers are not responsible for account actions or damages from its use.

## ✨ Features

### 🎯 High-Precision Engine

- **Sub-pixel Movement**: Fractional accumulation handles small recoil steps (for example `0.01`) without jitter.
- **Micro-Delay Control**: Cycle delay from **1ms to 50ms**.
- **Dual Activation Modes**: **Right + Left Mouse** or **Left Mouse Only**.
- **Adaptive Recoil Ramp**: Pull starts at a set percent and ramps to 100% over a set time. This matches real recoil build-up.
- **Tactical Peek Engine**: Holds your crouch key while firing, then releases it.
- **Live Telemetry**: The Intelligence page shows engine state, activation mode, ramp stage, live multiplier, stance and base pull.

### 🕵️ Stealth Features

- **Streamer Mode**: Hides the app and overlays from **OBS, Discord, and Windows Game Bar** with `SetWindowDisplayAffinity`.
- **Taskbar Stealth**: Removes the app from the Windows taskbar.
- **System Tray**: Tray icon with Open, Toggle Engine and Exit.

### 🎯 Crosshair & Overlays

- **5 Crosshair Shapes**: Cross, Circle, Dot, Cross + Circle, Cross + Dot.
- **5 Colors**, size, stroke width, center gap, opacity, center dot and outline.
- **Hide on ADS**: Hides the crosshair while holding Right Click.
- **FOV Ring**: Thin ring around the crosshair with size control.
- **Stats Overlay**: Shows vertical pull, horizontal pull, delay and engine state with color, size and position controls.
- **Game Bar Plugin (Beta)**: Overlay widget for Windows Game Bar with all crosshair shapes and live stats.

### 📂 Preset & Profile Management

- **Named Profiles**: Save configurations for different weapons.
- **Global Hotkeys**: Switch weapon profiles in game with keyboard or mouse shortcuts.
- **Export / Import**: Share presets as JSON files.
- **Calibration**: Stance detection (crouch multiplier), attachment engine, quick vertical -/+ hotkeys with a step size, and a global multiplier.

### 🛠️ System

- **Auto-Update Check**: Checks the latest version on startup.
- **Run on Windows Startup**, **Minimize to Tray**, **Start Minimized**, **Pause Recoil on Menus**.
- **Process Priority** and **Application Opacity** controls.
- **Zero Installation**: Portable executable. Settings are stored in `%APPDATA%\GHOSTWing`.

## 🚀 Getting Started

### Installation

1. Download the latest release.
2. Extract the files to a folder of your choice.
3. Run `GHOSTWing.exe` (as administrator).

### Basic Usage

1. **Neutralize Recoil**: Move the **Vertical** and **Horizontal** sliders until your recoil pattern is countered.
2. **Set the Fire Rate**: Adjust the **Cycle Delay** slider (5ms–7ms is common for modern shooters).
3. **Create a Preset**: Enter a weapon name, set a shortcut, and click **Save / Update**.
4. **Tune Intelligence**: Set the ramp time and start strength on the Intelligence page. Optionally enable Tactical Peek.
5. **Enable Stealth**: Turn on **Stealth Mode** to hide the app from recordings and the taskbar.
6. **Activate**: Use your global **Toggle Key**, or the engine switch, to start and stop the controller.

## 💻 Developer Information

### Tech Stack

- **Language**: C# 13 / .NET 10.0
- **Framework**: Windows Presentation Foundation (WPF)
- **APIs**: Low-level Win32 hooks (`user32.dll`), `SendInput`, `SetWindowDisplayAffinity`

### Build Instructions

```powershell
dotnet publish GHOSTWing/GHOSTWing.csproj -r win-x64 -c Release -p:PublishSingleFile=true -p:SelfContained=false -p:IncludeNativeLibrariesForSelfExtract=true
```

Or run `build.bat`. Output goes to `publish\GHOSTWing.exe`.

## 📂 Configuration Storage

Settings and presets are stored in `%APPDATA%\GHOSTWing\`:

- `settings.json`: Global preferences, calibration and overlay states.
- `presets.json`: Weapon presets.

**Produced by GHOST-404**
*Empowering precision through code.*
