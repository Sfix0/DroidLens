# DroidLens — PC Client

Turn an Android phone into a wireless / USB webcam for your PC, with a virtual
camera output that any DirectShow-aware app (OBS, Discord, Zoom, browsers, ...)
can pick up as a regular webcam.

> A matching Android app streams the camera over the local network or USB; this
> repository is the Windows client that receives the stream, decodes it, and
> feeds it to consumers.

---

## Highlights

- **Two transports, one UI** — auto-discover phones on the local Wi-Fi subnet
  or plug in over USB; the same device list shows both, and the same connection
  flow works for either.
- **MJPEG and H.264** video pipelines, switchable at runtime. H.264 goes through
  FFmpeg with **D3D11VA hardware decoding** and a transparent software
  fallback, plus a small bounded queue that keeps end-to-end latency low even
  when decode briefly falls behind.
- **Virtual DirectShow camera** — once the bundled `softcam.dll` is registered
  (one-time UAC prompt), the phone's stream appears as `DirectShow Softcam` in
  every camera list on the system.
- **Sub-second health monitoring** — bidirectional TCP command channel with a
  `ping`/`pong` heartbeat, three-state health reporting (`Live` / `Stale` /
  `Disconnected`), and a watchdog that force-drops silent sockets.
- **Auto-reconnect** per remembered device, with proper guarding against
  re-connecting right after a manual `Disconnect` click.
- **Live diagnostics** — connection health, RTT, decode latency, throughput,
  live resolution, all averaged over 1 s windows so the UI doesn't jitter.
- **Localized UI** (English / Ukrainian out of the box; drop another JSON file
  into `Assets/Locales/` to add a language — no rebuild needed).
- **Dark / light theme** with a real design-token system in `App.axaml` rather
  than ad-hoc colors.
- **Custom chrome window** — no OS title bar, draggable header, animated
  state transitions.
- **Stream blur (privacy mode)** — toggle real-time frame blur with one click
  from the preview toolbar; applies to both the local preview and the DirectShow
  virtual camera output.

---

## Requirements

- Windows 10 / 11 x64
- [.NET 10 SDK](https://dotnet.microsoft.com/download/dotnet/10.0) (project
  targets `net10.0-windows`)

> ℹ️ The project previously targeted .NET 8; bumping to .NET 10 was driven by
> the `Sdcb.FFmpeg.runtime.windows-x64` 7.1.0 package, which requires a recent
> runtime. If you need .NET 8 support, older `Sdcb.FFmpeg` versions still work —
> see the [Build / dependency notes](#build--dependency-notes) section.

---

## Run from source

```bash
cd DroidLens.Client
dotnet run
```

The first launch will not have the virtual camera registered yet — see the
[Virtual camera](#virtual-camera) section below.

---

## Build a release binary

```bash
dotnet publish -c Release -r win-x64 --self-contained true
```

Output:
`bin/Release/net10.0-windows/win-x64/publish/DroidLens.exe`

The publish is intentionally **not** a single-file bundle. `softcam.dll` and
`adb.exe` need to live as physical files next to the exe (one is a COM filter
that the registry points at, the other is a real process launched by
`AdvancedSharpAdbClient`), and system DLLs as separate files are more reliable
than packing everything into a single executable.

---

## Virtual camera

The virtual camera is powered by [`softcam`](https://github.com/tshino/softcam)
(bundled in `VirtualCamera/softcam.dll`, MIT-licensed, see
[`THIRD_PARTY_LICENSES`](./THIRD_PARTY_LICENSES)).

**First-time setup** (admin, one UAC prompt):

```bat
:: Either let the app do it the first time you toggle the virtual camera on,
:: or run from an elevated shell:
regsvr32 /s "%CD%\softcam.dll"
```

After that, every DirectShow-aware application on the system sees a new camera
called `DirectShow Softcam` and reads frames from it.

**Why a `softcam.dll` at all?** The app's own P/Invoke calls load the DLL
straight from the folder next to the exe, but OBS, Discord, Zoom, and browsers
all resolve the camera through the Windows registry — so the CLSID must be
registered system-wide for those consumers to see it.

The app also detects a **stale registration** (CLSID points at a path that no
longer matches the current build) and re-registers automatically in `DEBUG`
builds; release builds expect installation to handle this once.

---

## Project layout

```
DroidLens.Client/
├── Program.cs                              # Entry point — Avalonia app builder
├── App.axaml / App.axaml.cs                # Application shell, themes, design tokens
├── DroidLens.Client.csproj                 # Project file, NuGet refs, content includes
│
├── Models/
│   └── DeviceState.cs                      # DTOs: DeviceInfo, BatteryInfo,
│                                           #          StreamStatus, NetworkStatus
│
├── Network/
│   ├── CommandClient.cs                    # Bidirectional JSON over TCP/7879
│   │                                       #   + ping/pong heartbeat + watchdog
│   ├── MjpegClient.cs                      # HTTP multipart MJPEG over TCP/7878
│   ├── H264Client.cs                       # Length-prefixed H.264 NAL over TCP/7880
│   ├── H264Decoder.cs                      # FFmpeg D3D11VA / CPU H.264 → BGRA
│   └── VideoRouter.cs                      # Owns both clients, hot-swaps codec,
│                                           #   samples throughput
│
├── Services/
│   ├── SettingsService.cs                  # Persists to %AppData%\DroidLens\settings.json
│   ├── LocalizationService.cs              # Key-value JSON i18n, falls back to English
│   ├── UsbDiscovery.cs                     # adb-driven USB device discovery + port forward
│   └── (MdnsDiscovery merged into UsbDiscovery — see below)
│
├── VirtualCamera/
│   ├── VirtualCameraService.cs             # P/Invoke into softcam.dll
│   └── VirtualCameraInstaller.cs           # regsvr32 wrapper, stale-registration check
│
├── ViewModels/
│   └── MainViewModel.cs                    # All app state + INotifyPropertyChanged
│
├── Views/
│   ├── MainWindow.axaml(.cs)               # Primary window, video preview, controls
│   ├── SettingsWindow.axaml(.cs)           # Modal settings (language, theme, behavior)
│   ├── UiConverters.cs                     # XAML value converters
│   └── Controls/
│       └── AppBackgroundTexture.axaml(.cs) # Animated corner-glow + grain layer
│
├── Styles/                                 # Shared XAML design system
│   ├── Typography.axaml
│   ├── Cards.axaml
│   ├── Buttons.axaml
│   ├── Controls.axaml
│   └── Animations.axaml
│
├── Assets/
│   ├── Locales/                            # en.json, uk.json (drop new {lang}.json
│   │                                       #   here to add a language)
│   └── Textures/                           # Background grain texture (avares://)
│
├── Tools/                                  # Bundled adb.exe + platform-tools DLLs
└── VirtualCamera/softcam.dll               # MIT, see THIRD_PARTY_LICENSES
```

---

## How a connection works

1. **Discovery** — `MdnsDiscovery` runs a `/24` subnet scan on TCP port 7879
   (50 parallel probes at a time, 200 ms connect timeout). Any device that
   answers gets probed for a `device_info` JSON line to read its model name.
   USB is handled by `UsbDiscovery`, which polls `adb devices` every 2 s and
   forwards the app's three ports (7878 / 7879 / 7880) through the active
   device, so the rest of the app can talk to it over `127.0.0.1`.
2. **Command channel** — the user picks a device (or auto-reconnect fires for a
   remembered one). `CommandClient` opens a TCP socket on port 7879 and starts
   exchanging newline-delimited JSON. The PC sends commands (`flip_camera`,
   `set_quality`, `start`, `stop`, ...); the phone pushes state (`device_info`,
   `battery`, `stream_status`, `net`).
3. **Heartbeat** — once the command channel is up, a `ping`/`pong` loop runs at
   1 Hz. A watchdog downgrades health to `Stale` after 4 s of silence and
   force-closes the socket after 10 s. RTT is computed from the echoed
   timestamp and exponentially smoothed in the UI.
4. **Video** — `VideoRouter` owns both `MjpegClient` (port 7878) and
   `H264Client` (port 7880) and starts whichever one matches the requested
   codec. H.264 NAL units are pushed into `H264Decoder`, a long-running
   background task that decodes with FFmpeg (D3D11VA on Windows when available,
   CPU otherwise), scales to BGRA, and raises a `BgraFrameReceived` event with
   a reusable buffer. The view copies that buffer into a `WriteableBitmap` on
   the UI thread.
5. **Virtual camera** — the same BGRA buffer is forwarded to
   `VirtualCameraService`, which converts to BGR24 and pushes it into the
   `softcam.dll` DirectShow filter, so external apps can read it like any
   other webcam.

### The three ports

| Port | Transport | Direction | Purpose                          |
|------|-----------|-----------|----------------------------------|
| 7878 | HTTP      | phone → PC | MJPEG multipart video stream     |
| 7879 | TCP + JSON | bidirectional | Commands + state                |
| 7880 | TCP raw   | phone → PC | H.264 Annex-B, length-prefixed   |

### H.264 wire format

```
[4 bytes big-endian uint32 = NAL unit size][NAL unit bytes (Annex-B)]
```

The client waits for the first NAL unit containing an SPS
(`00 00 00 01 67 ...`) before emitting frames, so a decoder always starts
with a clean keyframe.

### Commands (PC → phone)

```json
{"type":"cmd","action":"flip_camera"}
{"type":"cmd","action":"set_quality","value":"HIGH"}
{"type":"cmd","action":"set_codec","value":"H264"}
{"type":"cmd","action":"black_screen"}
{"type":"cmd","action":"flashlight"}
{"type":"cmd","action":"rotate"}
{"type":"cmd","action":"start"}
{"type":"cmd","action":"stop"}
```

### Messages (phone → PC)

```json
{"type":"device_info","model":"Pixel 7","manufacturer":"Google","android":"14","sdk":34}
{"type":"battery","level":85,"charging":true,"temp":31.5}
{"type":"net","sig":-58,"ip":"192.168.1.42"}
{"type":"stream_status","active":true,"landscape":false,"codec":"H264","quality":"MEDIUM","front_camera":false,"flashlight":false,"black_screen":false,"rotation":0}
```

---

## Settings

Settings are stored at `%AppData%\DroidLens\settings.json` and round-trip
through `System.Text.Json` (so adding new fields to `AppSettings` is just
"add a property" — old files load with defaults).

- Last host, codec, quality
- Language, theme
- Stop-stream-on-manual-disconnect (default: on)
- Stop-stream-on-app-close (default: on)
- Auto-connect devices, keyed by the device's model name as reported by the
  phone over `device_info` (e.g. `"Pixel 7"`). Two phones of the same model
  on the same network will be treated as one entry — acceptable for the
  common single-personal-device case.

---

## Adding a language

Drop a new JSON file into `Assets/Locales/` using the BCP-47 / ISO-639-1
code as the filename. The list of available languages is built by scanning
that directory at startup, so no rebuild is needed; the new entry shows up
in **Settings → Language** automatically. Missing keys fall back to English,
then to the key itself, so partial translations are safe.

Use `en.json` as the canonical key list.

---

## Build / dependency notes

- **.NET 10** is required because `Sdcb.FFmpeg.runtime.windows-x64` 7.1.0
  depends on it. If you need to stay on .NET 8, pin an older `Sdcb.FFmpeg`
  version and change `<TargetFramework>` accordingly.
- `System.Drawing.Common` 10.0.0 is used by `VirtualCameraService` for the
  JPEG → BGRA path; Microsoft considers this package Windows-only since
  v6, and the project is already Windows-only via `net10.0-windows`, so
  the limitation is not a regression.
- `AdvancedSharpAdbClient` ships its own adb protocol client. We still
  bundle `adb.exe` + `AdbWinApi.dll` + `AdbWinUsbApi.dll` in `Tools/` and
  point the client at the bundled binary, so the app works without any
  system-wide adb install.
- `softcam.dll` is a precompiled x64 binary from
  [tshino/softcam](https://github.com/tshino/softcam) (MIT). See
  [`THIRD_PARTY_LICENSES`](./THIRD_PARTY_LICENSES) for the full attributions.

---

## Roadmap

- ☐ Real mDNS / Bonjour discovery (currently a /24 subnet TCP scan — works
  on typical home networks, doesn't scale to /16s)
- ☐ Reconnect-without-rediscovery for dropped connections (right now the
  user has to press the device again or wait for auto-reconnect to fire
  from a fresh scan)
- ☐ Audio (the Android app side doesn't send any yet)
- ☐ Recording / snapshot

---

## License

This project is released under the **MIT License** — see [`LICENSE`](./LICENSE).

Third-party components and their licenses are listed in
[`THIRD_PARTY_LICENSES`](./THIRD_PARTY_LICENSES).
