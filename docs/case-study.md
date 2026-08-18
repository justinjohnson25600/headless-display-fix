# Case study: hunting a 1 fps Chrome Remote Desktop stream on a headless Windows box

*August 18, 2026 — Tianbei GEM12 (Ryzen 7 8845HS, AMD 780M iGPU + RTX 3070 dGPU), Windows 11 Pro build 26200, headless by design, CRD-only access.*

## Symptom

CRD stream runs at ~1 fps despite the client being set to 60 fps. Mouse cursor moves (cursor channel is separate), everything else is a slideshow. UAC prompts over a 1 fps stream are… an experience.

## Red herrings (all measured, all innocent)

| Suspect | Measured | Verdict |
|---|---|---|
| GPU overload / encoder saturation | GPU ~0–7%, NVENC idle | innocent |
| CPU saturation | <10% overall | innocent |
| Network | NIC ~5 KB/s out (nothing to send), ping fine | innocent — a *symptom*, not a cause |
| Client settings | 60 fps configured | irrelevant |
| CRD host process health | running, normal | innocent |

## The signal

Three independent probes agreed the desktop was never presented to a display pipeline:

1. **`IDXGIOutput::WaitForVBlank` returned in 0.0–0.2 ms** on every output — a live 60 Hz output blocks ~16.7 ms. Nothing was scanning out.
2. **`DwmGetCompositionTimingInfo` → `DWM_E_COMPOSITIONDISABLED`** — no composition timing existed.
3. **DXGI Desktop Duplication initialized successfully but delivered 0 frames** — while a fullscreen animation provably rendered 61 fps *to the desktop* (876 frames rendered, 0 delivered — see the "prove your repro" note below).

With no frames to capture, the CRD host fell back to a cursor/GDI trickle (~5 KB/s host NIC output) — which the client displays as ~1 fps.

Root cause: **no monitor had ever been attached, so Windows kept only a phantom "Default Monitor" path with no scanout target.**

## Fix attempts

1. ~~ParsecVDD (standalone silent install)~~ — installed a device node but never created a monitor: it requires the Parsec app *logged in* to activate. Wrong tool for a CRD-only box. (Also removed Parsec app afterwards.)
2. **VirtualDrivers "VDD by MTT" signed IddCx driver** (release 25.5.2, `Signed-Driver-v24.12.24-x64.zip`, Authenticode verified):
   - `pnputil /add-driver MttVDD.inf /install` → driver store `oem48.inf`
   - Device node creation: `pnputil` on this build has **no `/add-device` switch** (confirmed against its help text) → used `devcon install MttVDD.inf Root\MttVDD`. Note `devcon install ... Root\MttVDD\MttVDD` (the two-component form) *failed*; the one-component `Root\MttVDD` form worked. The node lands as `ROOT\DISPLAY\0000`.
   - `Restart-Service chromoting` → client reconnected at full framerate.

## Verification (before → after)

| Metric | Before | After |
|---|---|---|
| `frame_counter` (Desktop Duplication) | 0.0 fps, 55 timeouts | **60.0 fps, 0 timeouts** |
| CRD host NIC output during fullscreen animation | ~5 KB/s | **~0.5–0.7 MB/s** |
| Live monitors (`Get-PnpDevice -Class Monitor -Status OK`) | none | **Generic Monitor (VDD by MTT) 2560x1600@60** |
| `WaitForVBlank` | 0.0–0.2 ms | ~16.7 ms |

## Pitfalls learned (the expensive way)

- **Prove your repro actually renders.** Our first "animation" was silently clamped; `fullscreen_anim.ps1` writes a proof file (frame count rendered) — validate the validator before trusting host-side counters.
- **Verify COM interface GUIDs against real headers** (e.g. Wine's `dxgi.idl`) — two mis-typed IIDs produced a convincing fake "system-wide DXGI regression" that cost an hour.
- **`Screen.Bounds` is DPI-scaled** in non-DPI-aware processes: 2560x1600 @80% scaling reports 2048x1280. Trust `EnumDisplaySettings(ENUM_CURRENT_SETTINGS)`.
- **Per-process I/O counters exclude socket writes** ("IO Other"), and SYSTEM-owned processes read as 0 unelevated — NIC-level counters are the ground truth for "is the host actually sending video".
- **`Get-Counter` NIC instance names mutate** (`I226-V` → `I226-V _2` after re-enumeration) — match instances loosely.
- **Killing a foreground `winget install` kills its pending UAC consent** — always launch installs detached, with generous timeouts.
- **Bundle elevated work into one script.** At 1 fps, every UAC click is precious: write one self-logging PowerShell bundle, trigger it once, read the log.
- **Driver-store INF names shift** (`MttVDD.inf` → `oem48.inf`) — map via `pnputil /enum-drivers` when uninstalling.

## Repo relationship

This repo's `install-vdd.ps1` automates the working fix; `tools/vdd_device.cs` replaces devcon (not freely redistributable) with in-box SetupAPI calls, so nothing outside this repo + the pinned signed driver is needed.
