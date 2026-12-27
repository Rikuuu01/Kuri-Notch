<p align="center">
  <img src="docs/assets/kuri-banner.svg" alt="Kuri Notch Banner" width="100%">
</p>

<p align="center">
  <strong>The Elegant Dynamic Island & Interactive Pet Companion for Windows 10 & 11</strong>
</p>

<p align="center">
  <a href="https://github.com/Rikuuu01/Kuri-Notch/releases/latest"><img src="https://img.shields.io/badge/Release-v1.6-38BDF8?style=for-the-badge&logo=windows&logoColor=white" alt="Release v1.6"></a>
  <a href="https://dotnet.microsoft.com/download/dotnet/8.0"><img src="https://img.shields.io/badge/.NET-8.0%20WPF-818CF8?style=for-the-badge&logo=dotnet&logoColor=white" alt=".NET 8.0 WPF"></a>
  <a href="#"><img src="https://img.shields.io/badge/Platform-Windows%2010%20%7C%2011-34D399?style=for-the-badge&logo=windows11&logoColor=white" alt="Windows 10/11"></a>
  <a href="#"><img src="https://img.shields.io/badge/Arch-x64%20%7C%20x86-F472B6?style=for-the-badge" alt="x64 / x86"></a>
  <a href="LICENSE"><img src="https://img.shields.io/badge/License-MIT-FBBF24?style=for-the-badge" alt="MIT License"></a>
</p>

<p align="center">
  <a href="#-quick-download">⚡ Download</a> •
  <a href="#-mascot-companions">🐱 Mascots</a> •
  <a href="#-features">✨ Features</a> •
  <a href="#-installation-guide">📦 Installation</a> •
  <a href="#-hotkeys--shortcuts">⌨️ Hotkeys</a> •
  <a href="#-tech-stack">🛠️ Tech Stack</a>
</p>

---

## 🌟 Overview

**Kuri** brings the fluid, modern **Dynamic Island** experience to Windows with hardware-accelerated animations, intelligent utility hubs, and living, emotive desktop mascots. Designed natively with **.NET 8 WPF**, Kuri floats smoothly at the top edge of your screen, morphing dynamically based on what you are doing — from streaming music with synchronized syllable karaoke lyrics, to controlling quick device settings without leaving your active window.

---

## ⚡ Quick Download

| Package Type | Architecture | Download Link | Description |
| :--- | :---: | :--- | :--- |
| **Setup Installer** *(Recommended)* | **x64 (64-bit)** | [⬇️ **Kuri-Setup-v1.6-x64.exe**](https://github.com/Rikuuu01/Kuri-Notch/releases/download/v1.6.0/Kuri-Setup-v1.6-x64.exe) | Full wizard installer with autostart and Start Menu shortcuts |
| **Setup Installer** | **x86 (32-bit)** | [⬇️ **Kuri-Setup-v1.6-x86.exe**](https://github.com/Rikuuu01/Kuri-Notch/releases/download/v1.6.0/Kuri-Setup-v1.6-x86.exe) | For 32-bit Windows devices and lightweight tablets |
| **Portable ZIP** | **x64 (64-bit)** | [⬇️ **Kuri-v1.6-win-x64.zip**](https://github.com/Rikuuu01/Kuri-Notch/releases/download/v1.6.0/Kuri-v1.6-win-x64.zip) | Standalone portable executable. Extract and run `NotchWin.exe` |
| **Portable ZIP** | **x86 (32-bit)** | [⬇️ **Kuri-v1.6-win-x86.zip**](https://github.com/Rikuuu01/Kuri-Notch/releases/download/v1.6.0/Kuri-v1.6-win-x86.zip) | Standalone portable 32-bit executable |

---

## 🐱 Mascot Companions

Kuri features **interactive, reactive desktop pets** that live inside your notch. In **Idle Mode**, the mascot sits right at the **exact center of the notch island**, blinking, sleeping when you are inactive, and happily bobbing along to music.

<p align="center">
  <table>
    <tr>
      <td align="center" width="25%">
        <img src="docs/assets/pastel_mochi.png" width="96" alt="Pastel Mochi"><br>
        <strong>🥟 Pastel Mochi</strong><br>
        <em>Soft, bouncy, and cute. Puts on DJ headphones when music plays and squashes with joy.</em>
      </td>
      <td align="center" width="25%">
        <img src="docs/assets/astro_mascot.png" width="96" alt="Astro Mascot"><br>
        <strong>🚀 Astro Mascot</strong><br>
        <em>Futuristic cosmonaut with a glowing visor, reactive antenna, and cyber pulse glow.</em>
      </td>
      <td align="center" width="25%">
        <img src="docs/assets/egg_mascot.png" width="96" alt="Egg Mascot"><br>
        <strong>🥚 Egg Mascot</strong><br>
        <em>Minimalist shell character with gentle Zen expressions, serene winks, and calm idle states.</em>
      </td>
      <td align="center" width="25%">
        <img src="docs/assets/notch_eyes.png" width="96" alt="Notch Eyes"><br>
        <strong>👀 Notch Eyes</strong><br>
        <em>Embedded island cyber eyes. Glances at your cursor, blinks naturally, and flashes when taking screenshots.</em>
      </td>
    </tr>
  </table>
</p>

- **Centered Idle Alignment**: When no music or timer is active, your chosen mascot takes center stage between the date and clock.
- **Natural Life Cycles**: Mascots blink autonomously, glance around, listen to system audio, and fall into a peaceful sleep after 5 minutes of desktop inactivity.

---

## ✨ Features

### 🎛️ 1. Expanded Control Center
Access your PC essentials directly inside the Notch without opening the Windows Settings app:
- **In-Notch Wi-Fi Expander**: Scan, view, and connect to Wi-Fi networks in a fixed-height card with live connection badges.
- **In-Notch Bluetooth Expander**: Scan and pair nearby Bluetooth peripherals and audio gear.
- **Quick Action Toggles**: Airplane Mode (internal toggle without launching Windows Settings), Dark/Light Mode, Mic Mute, Instant Screen Capture, Screen Lock, and Task Manager launcher.
- **Sliders & Audio Output Switcher**: Precision sliders for Volume & Display Brightness with an inline drop-down-free sound output device switcher (Speakers, Headphones, FxSound, etc.).

### 🎵 2. Dynamic Media Player & Syllable-Sync Lyrics
- **Windows SMTC & Active Audio Lock**: Integrates automatically with Spotify, Apple Music, Tidal, Chrome, and desktop players while prioritizing sessions actively outputting WASAPI audio.
- **Syllable-by-Syllable Karaoke, Background Vocals & Interlude Dots**: Powered by **SpicyLyrics API**, **LyricsPlus (Apple Music)**, **TTML**, and **LRC-RED**. Features word-by-word highlighting, dimmer Apple-style background/echo sub-lines, and progressive `● ● ●` instrumental interlude dots across both Expanded and Collapsed modes.
- **2-Line Collapsed Mini Karaoke**: Displays the active line alongside the next lyric line or background vocal with an upward conveyor animation, expanding the notch cleanly downward only while lyrics are active.
- **Album Art Aura**: Dynamic background glow that adapts to the album art palette.
- **Isolated Startup Greeting**: Welcome mode preserves clean idle dimensions and seamlessly transitions into full active lyrics after greeting completes.

### 📱 3. Shelf & Zero-Cable Phone Share
- **Drag & Drop Shelf**: Temporary staging area for files, images, and documents across applications.
- **Wireless Phone Share**: Generates a high-speed local HTTP Wi-Fi server with an on-screen QR code. Scan with your phone's camera to instantly view and download files on your smartphone without cables, internet uploads, or third-party cloud services.
- **Precision Responsive Layout**: Center drop zone when closed, clean dual-column layout when the QR barcode is active.

### 🌿 4. Health & Daily Companion
- **Hydration Tracker**: Set daily water intake goals, log cups with single clicks, instant Undo support, and receive gentle water break reminders.
- **Sedentary & Posture Alerts**: Monitors continuous sitting duration and encourages short stand-and-stretch breaks.
- **Live BMKG Weather**: Real-time Indonesian meteorological data (temperature, rain forecast, weather conditions).
- **Automated Prayer Times (Jadwal Sholat)**: Accurate geographic prayer calculations with countdown timer highlighting upcoming prayer times and optional gentle adzan alerts.

### ⏱️ 5. Smart Productivity Suite
- **Clipboard History**: Pin, search, and copy recent text snippets and images.
- **Screen Time & App Tracker**: 24-hour histogram and top application usage tracking with live second-by-second updates.
- **Timers & Stopwatch**: Quick Pomodoro presets, custom countdowns, and precision stopwatch with lap times.
- **Quick Notes**: Lightweight markdown-friendly scratchpad with instant copy.
- **AI Translate Tab**: Dedicated translation tab with automatic source language detection, tone selection (`Natural`, `Formal`, `Casual`), resilient multi-endpoint fallback, and optional Gemini/OpenAI API key support.
- **Fullscreen Slim Bar**: Automatically morphs into an ultra-subtle, non-intrusive 6px slim bar when watching full-screen movies or playing games, with tight cursor hover bounds.

### 🔔 6. Two-Tiered Dropdown Island Notifications
- **Zero-Interrupt Dual Deck**: Windows toast notifications (WhatsApp, Telegram, Discord, Browsers, etc.) drop down smoothly below the notch into a dedicated secondary tier (`Row 1`) without interrupting active music playback, album art, or scrolling lyrics in `Row 0`!
- **Zero-UWP Native Hook**: Intercepts Windows native toast notifications using the built-in system SQLite database (`wpndatabase.db`) and `winsqlite3.dll` without requiring UWP/MSIX package registration.
- **Brand Squircle & Timestamps**: Clean app brand icon, bold sender title, preview message, and relative timestamp badges.
- **Stacked Banner Queue, DND & Privacy**: Clean animated notification stacking (up to 2 visible tiers + stack badge on 3+) with hover-to-open notch expansion, customizable display durations, and **Do Not Disturb** mode that still prioritizes Prayer, Timer, and Water alarms.

### 🎚️ 7. Real-Time HUD Indicators (Volume, Brightness, Caps & Num Lock)
- **Unified Island HUD**: Instant visual feedback in the collapsed notch when adjusting hardware keys or settings:
  - **Master Volume**: Speaker icon (with mute state indicator), capsule progress bar, and raw numeric level.
  - **Display Brightness**: Sun icon with radial rays, capsule progress bar, and level percentage.
  - **Caps Lock & Num Lock**: Native hardware lock watcher intercepting keyboard state in real-time, displaying crisp ISO icons and status badges ("On" / "Off" or "Aktif" / "Mati").
- **Automatic Auto-Dismiss**: Smoothly returns to active music lyrics or clock after 1.6 seconds.

---

## 📦 Installation Guide

### Option A: Setup Installer (Recommended)
1. Download **`Kuri-Setup-v1.6-x64.exe`** from [GitHub Releases](https://github.com/Rikuuu01/Kuri-Notch/releases/latest).
2. Run the installer wizard.
3. Choose whether to launch Kuri on Windows startup.
4. Enjoy! Kuri will appear gracefully at the top of your primary display.

### Option B: Portable Mode
1. Download **`Kuri-v1.6-win-x64.zip`** from [GitHub Releases](https://github.com/Rikuuu01/Kuri-Notch/releases/latest).
2. Extract the archive into any preferred folder (e.g. `C:\Program Files\Kuri` or `D:\Tools\Kuri`).
3. Double click **`NotchWin.exe`** to run.

---

## ⌨️ Hotkeys & Shortcuts

| Hotkey / Action | Function |
| :--- | :--- |
| **Hover Top Screen** | Automatically expands the notch smoothly |
| **`Win + Shift + N`** | Toggle expand / collapse notch from anywhere |
| **`Esc`** | Instantly collapse expanded notch |
| **Tab Numbers (`1` - `9`, `0`)** | Quick switch between notch cards (Home, Control, Media, Weather, Prayer, Water, Notes, Clipboard, Timer, Shelf, Screen Time) |
| **Middle Click on Pet** | Trigger pet affection animation (squash / wink) |
| **`Win + PrintScreen`** | Capture region and automatically dock into Shelf |

---

## 🛠️ Tech Stack & Architecture

- **Runtime & Framework**: `.NET 8.0` with Windows Presentation Foundation (`WPF`)
- **Graphics & Composition**: DirectComposition, GPU Hardware Acceleration, ClearType Subpixel Rendering
- **Audio & Media**: Windows SMTC API (`Windows.Media.Control`), NAudio core audio endpoints
- **Lyrics Providers**: SpicyLyrics REST API, Apple Music TTML Parser, LRC-RED Engine
- **Local File Server**: Lightweight asynchronous HTTP Listener with QR generator (`QRCoder`)
- **Packaging**: Inno Setup 6 for universal 64-bit and 32-bit self-contained installers

```
DynamicNotchWindows/
├── NotchWin/
│   ├── Assets/Characters/    # Mascot character graphics & avatars
│   ├── Controls/             # MochiPet, NotchEyes, Mascot controls
│   ├── Converters/           # Karaoke clipping, Visibility converters
│   ├── Services/             # BMKG, Wifi, Bluetooth, Lyrics, Volume, Battery
│   ├── ViewModels/           # Reactive MVVM Notch & Widget controllers
│   └── Views/                # NotchWindow (Main floating canvas)
├── docs/                     # Documentation & GitHub Pages web showcase
└── installer/                # Inno Setup build configurations
```

---

## 🗺️ Roadmap

- [x] Syllable-by-syllable karaoke lyrics engine (SpicyLyrics, TTML, lrc.red)
- [x] In-place lyrics version picker (no floating popups)
- [x] In-Notch Wi-Fi and Bluetooth network expanders
- [x] 4 Vector Mascots (Pastel Mochi, Astro Mascot, Egg Mascot, Notch Eyes) with Center Alignment on Idle
- [x] Phone Share QR code transfer (Zero-cable local Wi-Fi transfer)
- [x] Native Windows toast notification interceptor (Poni-style SQLite engine via `winsqlite3.dll`)
- [x] Two-Tiered Dropdown Island Notifications (Non-interruptive toast banners during active media)
- [x] Unified Hardware HUD Indicators (Volume, Screen Brightness, Caps Lock, Num Lock)
- [x] Screen Time (Waktu Layar) & real-time app activity tracker with idle exclusion
- [x] Download Monitor with collapsed notch alternation, real Chromium target names, and animated arrow glyphs
- [x] Over-The-Air (OTA) Auto-Updater via GitHub Releases
- [x] AI Translate tab with auto language detection and multi-endpoint fallback
- [x] Apple Music-style Background Vocals (`x-bg`, `isBackground`, parenthesized, and overlapping echo/ad-lib detection)
- [x] Notification Stacking, Do Not Disturb (DND), and Major v1.5 Performance Optimization (Lazy UI, 24 FPS caps, pooled HTTP, cache pruning)
- [x] Precision WASAPI-locked SMTC sync, 2-line upward-rolling Collapsed Lyrics, Interlude dots (`● ● ●`), and downward-only lyrics height expansion (v1.6)
- [ ] Multi-monitor independent notch placement
- [ ] Custom community pet avatar importer (.SVG / .Lottie)
- [ ] Spotify Canvas animated video background support

---

## 🤝 Contributing

Contributions are warmly welcomed! Feel free to:
1. Fork the Project (`git checkout -b feature/AmazingFeature`)
2. Commit your Changes (`git commit -m 'Add some AmazingFeature'`)
3. Push to the Branch (`git push origin feature/AmazingFeature`)
4. Open a Pull Request

---

## 📄 License

Distributed under the **MIT License**. See `LICENSE` for more information.

<p align="center">
  Crafted with ❤️ for Windows users who love clean aesthetics and dynamic fluidity.
</p>
