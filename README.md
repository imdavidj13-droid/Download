# Lumen — Architecture v1.0

Status: foundation started; not a runnable release. Working product name: Lumen. Repository and internal namespaces remain Download.

## Product requirements
Native compact resizable Windows 10/11 application, approved dark/light purple-accent visual direction, dense sortable download table and optional card view, categories, toolbar, search, collapsible details/preview panel, browser status and transfer status. Separate add-download and progress windows, completion notification, extension popup, scheduler/queues, settings and system tray. Browser video detection and download interception are first-class functionality. No mandatory account, subscription or hosted compute. Local processing. Windows x64 first; ARM64 later after validation. Standalone EXE installer.

## Technical architecture
C#/.NET 10 LTS, WinUI 3 / Windows App SDK (stable release to be pinned during scaffolding), MVVM, SQLite for persisted metadata, HttpClient for HTTP(S), FFmpeg for authorized non-DRM stream assembly, TypeScript WebExtensions, native messaging, per-user IPC, Inno Setup and GitHub Actions Windows CI. Windows 10 22H2 compatibility target and Windows 11; actual support to be tested. Initial app uses one per-user process, with background lifetime managed independently of the window. A headless host can be separated later without changing contracts. No Windows service required.

## Layer boundaries
- src/Download.Core: domain models, state transitions, interfaces, no UI dependencies.
- src/Download.Engine: HTTP transfer, ranges, resume, retries, rate limiting, integrity and atomic finalization.
- src/Download.Storage: SQLite migrations and persistent state.
- src/Download.Media: media detection metadata and authorized non-DRM stream processing.
- src/Download.BrowserHost: native messaging and authenticated local IPC.
- src/Download.Desktop: shell, views, view models, dialogs, tray, theme manager.
- browser/: WebExtensions for Chromium and Firefox, isolated content scripts.
- themes/: declarative theme manifests and bundled examples.
- tests/: unit, integration and Windows UI tests.
- installer/: per-user installation, native messaging registration, uninstall cleanup.
- .github/workflows/: reproducible builds, tests, and versioned release artifacts.

## Application shell
Title bar, compact toolbar, navigation pane, workspace, collapsible inspector and status bar are stable shell regions. Layout adapts to small windows, DPI, keyboard navigation and accessibility settings. Views bind to shared commands and view models. Closing the window can hide it to tray; explicit Exit handles running transfers safely. No transfer logic inside the shell. Themes apply to all app-owned windows, dialogs, controls and notifications. Browser popup uses a separately exported safe subset of tokens.

## Theme system
All visual styles consume semantic tokens, not inline colours. Built-in dark, light, system-following and high-contrast options. Custom theme packs are versioned, declarative JSON with a validated set of palette, typography, density, corner and layout options. Theme manager validates manifests, merges with a built-in base, applies resource dictionaries and restores default on failure. Preview, live apply, reset and persistence. No arbitrary XAML, JavaScript, DLLs or executable themes. Future icon packs use validated local assets; no network fetch or arbitrary paths. Themes cannot change download state, permissions or behavior. Contrast, focus, reduced motion and DPI remain accessible. Theme format v1 starts with palette, metrics and shell visibility; further tokens can be introduced versionedly.

## Engine and browser guardrails
Persist transfer checkpoints; validate range support and representation identity before resuming; fall back to single stream if needed; use temporary files and atomic rename. Restrict native messaging origins to installed extension IDs, validate size and schema, restrict IPC to current user and require authenticated requests. No automatic execution of downloaded files. Never bypass DRM or access controls; only download content the user is authorized to save. Avoid retaining cookies or secret headers in logs. Site-specific detection is tested and may break as sites change.

## Delivery
D0 architecture and theme contract. D1 runnable shell, mock data, theme preview and Windows CI. D2 real download engine and persistence. D3 tray/lifecycle, queues and scheduling. D4 browser interception and video popup. D5 media assembly. D6 installer, security review, end-to-end tests and release. No claim of feature completion until tested on Windows. 
