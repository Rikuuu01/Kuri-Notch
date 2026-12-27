# Changelog

All notable changes to **Kuri (DynamicNotchWindows)** are documented in this file.

---

## [v1.6.0] — 2026-12-27

### ✨ New Features & Lyrics Overhaul
- **2-Line Collapsed Lyrics & Upward Conveyor Animation**:
  - Collapsed notch now displays **2 lyric lines**: the active sung line on Row 1 and either its synchronized **background vocal** or the **next upcoming lyric line** (skipping instrumental breaks) on Row 2.
  - Built an independent 3-lane upward conveyor (`Slot A` active + `Sub A` next/background + ghost `Slot B` outgoing) with scale-depth transitions, staggered cascade timing, directional forward/backward seek support, and transition generation tokens so Row 2 glides cleanly into Row 1 without vanishing.
- **Apple Music-Style Instrumental Interlude Dots (`● ● ●`)**:
  - Automatically detects long instrumental pauses ($\ge 3.8\text{ s}$ with timed endings / $\ge 4.5\text{ s}$ on standard LRC) and intro gaps when providers omit explicit break lines.
  - Renders 3 progressively animated countdown dots synchronized with playback progress in both **Expanded** and **Collapsed** modes (with next-line lyric preview in collapsed mode).
- **Downward Vertical Lyrics Expansion (Standard Width Preserved)**:
  - Preserves classic horizontal notch widths (`480px` max collapsed lyrics cap, `620px` expanded width, `340px` expanded lyrics pane) and expands the notch **downward only when lyrics are active**:
    - **Collapsed**: `32px → 42px` vertical height (`CollapsedLyricsContainer` `Height="36"`) while Media collapsed lyrics are displayed.
    - **Expanded Media**: `248px → 316px` vertical height (`LyricsCanvas Height="182"`, centered 5-line viewport) while expanded lyrics are enabled.

### 🛠️ Accuracy, Sync & Stability Fixes
- **Precision SMTC Playback & Active Audio Lock**:
  - Added WASAPI active audio session priority resolution via `MMDeviceEnumerator` when multiple media apps report `Playing`, preventing silent/remote sessions from desynchronizing lyric timestamps.
  - Serialized SMTC refresh gates, added torn-transition defer protection, artwork thumbnail caching across ticks, paused-to-playing anchor guard, `PlaybackRate` stopwatch scaling, adaptive `1.8s` background resync (idle-disabled when paused), tighter `50–180ms` convergence deadband, and an `800ms` post-seek echo guard.

---

## [v1.5.0] — 2026-12-25

### ✨ New Features
- **AI Translate Tab**:
  - Added a dedicated **Translate** tab with automatic source language detection, tone controls (`Natural`, `Formal`, `Casual`), and optional Gemini / OpenAI API key refinement.
  - Built resilient multi-endpoint translation fallbacks (`dict-chrome-ex`, `clients5`, `client=at`, `MyMemory`) with rate-limit cooldowns, POST support for long text, and romanization/pronunciation extraction.
- **Apple Music-Style Background Vocals**:
  - Added **LyricsPlus (Apple Music `isBackground`)** and multi-line `<p ttm:role="x-bg">` support alongside parenthesized `(...)` splitting and automatic **overlapping echo/ad-lib detection** across all lyrics providers (Expanded & Collapsed modes).
- **Notification Stacking & Do Not Disturb (DND)**:
  - Smooth animated notification stacking (extends up to 2 cards and stacks older items below 3+), hover-to-open notch expansion while notifications are active, and a **DND** toggle that still prioritizes Prayer, Timer, and Water alarms.

### ⚡ Performance Optimization & Stability
- **Lazy Visual Tree & Mascots**: Replaced 4 eager mascot instances per `MochiPetControl` slot with a single on-demand `ActivePetHost`, deferred inflation for secondary tabs (*Prayer*, *Water*, *Clipboard*, *Timer*, *Translate*), closed & trimmed `SettingsWindow` memory on exit, and kept only the active language dictionary loaded.
- **GPU & Frame Rate Tuning**: Capped repeating animations (visualizer, download arrows, mascots, and weather particles) at `24 FPS`, removed remaining `DropShadowEffect` passes, switched small thumbnail scaling to `LowQuality`, and gated `33ms` karaoke ticks + $O(1)$ cursor-hint lyrics search when hidden.
- **Lower OS Polling & Cleaner Caches**: Relaxed fallback WMI (`120s`), Bluetooth (`45s`), Privacy (`OpenProcess` zero-allocation PID check), Prayer, Water, and `FullscreenDetector` (`EVENT_SYSTEM_FOREGROUND` + `7.5s` fallback) polling; pruned `935` legacy non-`v9` `LyricsCache` files automatically with LRU/size caps; lazy-loaded WAV & adzan audio; offloaded clipboard image blobs to disk; unified 7 `HttpClient`s via `SharedHttpClient`; and enabled buffered logging.
- **UX Fixes**: Fixed Slim Bar hover hit-test precision, cleared stale media state when players close, removed accidental `Esc` app termination, removed seconds from Screen Time display, and eliminated expanded background-lyric row clipping.

---

## [v1.3.0] — 2026-11-25

### ✨ New Features
- **Native Windows Notification Sync (`wpndatabase` SQLite Engine)**:
  - Real-time 400ms notification listener intercepting Windows Action Center / toast notifications with app metadata and body text.
  - Multi-message notification queue (`(Id, ArrivalTime)` tracking) for rapid consecutive notifications.
  - Two-tiered dropdown notification banner (`NotificationPopupCard`) that pops smoothly beneath the notch without interrupting active collapsed widgets.
  - Notifications also pop out automatically when **Manual Hide (Slim Bar)** mode is active on the desktop (while staying silent in fullscreen).
- **Unified System HUD**:
  - Live notch HUD indicators for **Volume**, **Brightness**, **Caps Lock**, and **Num Lock** state changes.
- **OTA Auto-Updater**:
  - Added GitHub release update checking, in-notch update prompt, and dedicated **Updates** panel in Settings (including local test manifest detection and simulation mode).
- **Liquid Glass (Acrylic) Material**:
  - Transformed the `Acrylic` background material into an iOS/macOS-inspired **Liquid Glass** aesthetic featuring ~80% frosted crystal translucency, bright specular rim (`NotchStrokeBrush`), dynamic diagonal glare sheen (`NotchLiquidGlassSheenPath`), and translucent frosted Bento cards (`NotchCardBackgroundBrush` / `NotchCardBorderBrush`).
- **Manual Hide-to-Slim-Bar Toggle**:
  - Added an **Eye / Hide** button beside the **Pin** button in the expanded notch header, allowing users to tuck the notch into a subtle slim bar on the desktop with instant hover-peek (while preserving the 3-second hold-to-peek safety delay in fullscreen).

### 🛠️ Improvements & Bug Fixes
- **Theme & Material Synchronization**:
  - Fixed `ThemeManager` ignoring glass transparency and hiding `NotchStrokeBrush` when `IsAccentColorEnabled` was `false`, which previously caused `OLED`, `Tinted Glass`, and `Acrylic` to look virtually identical.
  - Synchronized `IsAccentColorEnabled`, `CustomAccentColorHex`, and `NotchMaterial` on startup (`App.xaml.cs`) and inside `NotchViewModel.ApplySettings`.
- **Screen Time & Posture Monitor Overhaul**:
  - Fixed 24-hour histogram bar scaling (`BarHeight` proportional up to `42` DIPs instead of clamping percentage values at `32px`) and aligned `00`, `06`, `12`, `18`, `23` hour labels directly beneath their 24 `UniformGrid` columns.
  - Fixed left alignment of application names in **Most Used Apps** (`HorizontalAlignment="Left"`) and replaced the fixed-width bar with a full-column proportional `ProgressBar` and localized category tooltips.
  - Renamed duplicate `"SCREEN TIME"` header on the bottom card to `"POSTURE MONITOR"` (`"MONITOR POSTUR"` in Indonesian), localized `"Stand"`, `"Snooze 2m"`, `"Next break"`, and dynamic target interval (`Water.StandardIntervalText`).
  - Fixed broken button bindings on **Stand** (`Water.ResetSittingCommand`) and **Snooze 2m** (`Water.SnoozeCommand`).
  - Kept passive sitting/posture tracking active even when Water Reminder popup alerts are turned off.
  - Added thread-safe `CloneDayData` snapshots in `ScreenTimeService` and `IsUiActive` UI throttling in `ScreenTimeViewModel`.
  - Increased `ExpandedScreenTimeHeight` (`374.0`) so **Daily Activity Stats** never clips at the bottom edge.
- **Notch Core, Hover, Privacy & Display Stability**:
  - Fixed expanded notch hover/collapse glitches using exact geometry hit-testing (`NotchBackgroundPath.Data.FillContains`) + expanded hover watchdog, keeping the notch open on unpin until the cursor leaves.
  - Fixed single-monitor opening glitch, bottom menu clipping, and false-positive microphone privacy indicator detection (`PrivacyService`).
  - Synced companion pet mascot alerts smoothly across collapsed, alert, and expanded notch states.

---

## [v1.2.0] — 2026-11-09

- Initial v1.2 release with expanded bento widgets, Screen Time tracker, Weather & Prayer schedules, Lyrics Karaoke sync, Drop Shelf & Phone Share, and Universal/x64/x86 installers.
