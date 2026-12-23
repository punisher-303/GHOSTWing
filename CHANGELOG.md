# 📜 GHOSTWing Changelog

All notable changes to the **GHOSTWing** project will be documented in this file.

---

## [1.2.0] - 2026-12-23 (Website & Firing Range Update)

### ✨ Added

- **New website**: A theme-matched site with light and dark modes, matte grain, feature cards and icons. It shows the version, download button and changelog from the latest GitHub release.
- **Interactive app preview**: Use the five app pages in the browser. Sliders, switches, presets, toasts and the crosshair overlay preview all work.
- **Live M416 firing range test**: First-person view of an M416 in a 3D room. Move the mouse to aim and hold Left Mouse to fire. Engine ON pulls the aim back to the center with your vertical pull, horizontal pull and cycle delay. Engine OFF shows the raw recoil and bullet hit pattern.
- **Release notes from the changelog**: The build workflow reads only the section of `CHANGELOG.md` for the version and uses it as the release description.
- **Version tag from the project file**: The tag and the release title are only the version number with a `v` prefix, for example `v1.2.0`. The app update check uses the same version.

### Changed

- New version 1.2.0 in the app, project file, build script, version file and Game Bar package.
- **Website deploy workflow**: Pushes to `main` that change `ghpage/` now publish the site to the `gh-pages` branch.
- **Range controls**: Left Click fires. No mode text or stats text covers the range. The aim point uses a small thin crosshair.
- **Range gun view**: A shaded first-person rifle with hands, a holographic sight and recoil kick replaces the flat 2D gun.
- **Security**: The IPC pipe now allows read access only for the current user and the Game Bar plugin. The update check only accepts a release link on this project's GitHub page. No keys or passwords are stored in the app.

### 🛠️ Fixed

- **Website range bug**: A missing value in the recoil path is fixed.
- **Range goal ring and crosshair**: The big overlay crosshair no longer covers the range target.
- **Secrets ignore list**: `.gitignore` now also blocks `.env.*`, `*.key`, `*.pem` and `secrets.json` files.

---

## [1.1.0] - 2026-12-21 (Clean UI Update)

### ✨ Added

- **Clean UI rebuild**: New light professional theme with top navigation, clean pages, standard flat buttons, sliders, switches, checkboxes, combo boxes and cards. No glow, no 3D, no neon.
- **FOV ring** for the crosshair overlay, with size control.
- **Preset export** to a JSON file.
- **Stats overlay upgrade**: Shows vertical pull, horizontal pull, delay and engine state.
- **Tray menu**: "Toggle Engine" item.
- **Game Bar plugin upgrade**: All crosshair shapes, outline, horizontal pull and engine state dot.
- **Auto release workflow**: GitHub Actions builds `GHOSTWing.exe` and makes a release. The tag is the version number. You can also start it by hand.

### Changed

- Removed the account, role, plan and device lock code.
- New version 1.1.0 in the app, build script and version file.
- **Server footer text** in the status bar is now centered.
- **Precise sliders**: Crosshair sliders snap in steps of 1. Calibration sliders snap in steps of 0.01.
- Removed the **Attachment Engine** toggle and the **Sprint Key** because they did nothing.

### 🛠️ Fixed

- **Recoil timing**: The recoil loop now sends each mouse move directly. The extra delay thread is gone, so each step fires at the correct time.
- **Engine stop**: A fractional move that is left over does not carry to the next start.
- **Sliders**: Dragging a slider now lands on exact values. It no longer stops between steps.
- **Build fix**: The app needed a missing git-ignored `Secrets` class. The entitlement code is gone, so the project builds with no extra files.
- **Hotkey auto-repeat**: Holding a hotkey no longer fires the action many times.
- **Preset shortcut**: Loading a preset by hotkey now keeps slider values inside their allowed range and syncs the preset list.
- **Settings race**: Settings now load before UI events start and save synchronously, so saved values are not overwritten on startup.
- **Run on Windows Startup** and **Process Priority** now apply immediately when changed.
- **Calibration switch**: The saved calibration state now restores correctly.
- **Cursor check**: Menu detection now masks the cursor flag correctly.
- **Engine restart**: A quick stop and start no longer runs two recoil loops.
- **Game Bar color map**: Crosshair colors now match the main app order.
- **Game Bar toast**: Toasts no longer show when the Game Bar overlay mode is off.

---

## [1.0.4] - 2026-05-02 (Adaptive Intelligence & Tactical Peek Update)

### 🚀 Added

- **Tactical Peek Engine**: Background loop that automates the crouch-fire rhythm.
- **Adaptive Intelligence V2.0**: Recoil engine with velocity mapping.
- **Enhanced Intelligence UI**: Two-column Intelligence tab.
- **Universal Security Architecture**: Tab-locking overlays (removed in 1.1.0).
- **Dynamic VIP Marketplace** (removed in 1.1.0).
- **Lifetime Access Support** (removed in 1.1.0).
- **ADS Hide Feature**: Hides the crosshair while holding Right Click.
- **Unique Device Identification (UUID)** (removed in 1.1.0).

### 🛠️ Fixed

- Resource conflict in XAML animation keys.
- Navigation from "Upgrade" to the VIP cart.
- Nullable reference warnings in the entitlement engine.
- XAML nesting error in the main dashboard.
- Sidebar badge and label branding.

---

## [1.0.1] - 2026-04-29 (Performance & Stability Update)

### 🚀 Optimized

- Background recoil loop lag when minimized.
- Process priority set to High for consistent mouse movement.
- Settings caching for better performance.
- Animated toast notifications instead of message boxes.

## [1.0.0] - 2026-04-28 (The Stealth Update)

### 🚀 Added

- **Unified Streamer Mode** with content exclusion via `SetWindowDisplayAffinity`.
- **Taskbar Stealth**.
- **Advanced System Status**.
- **Improved UI Layout**.

### 🛠️ Fixed

- Windows 11 detection.
- XAML syntax errors.

---

## Initial Release

### 🚀 Added

- **Core Recoil Engine** with sub-pixel movement.
- **Dynamic Presets** with save, update and delete.
- **Global Hotkey System**.
- **JSON Import/Export**.
- **System Tray Support**.
- **Auto-Update Check**.

---

*“Precision is the difference between a hit and a miss.”*
