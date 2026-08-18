# headless-display-fix

**Fixes the "remote desktop is a ~1 fps slideshow on my headless Windows box" problem — permanently, with a signed driver, in one command.**

You connect to a headless Windows machine (no monitor attached, ever) with Chrome Remote Desktop / Parsec / RustDesk / etc. The client is set to 60 fps, your network is fast, GPU/CPU are idle — yet the stream crawls at ~1 frame per second.

It's not the network. It's not the codec. **Your host is not rendering anything to a display pipeline at all.**

## What's happening (measured, not guessed)

With no monitor plugged in, Windows keeps a phantom "Default Monitor" so that a desktop exists — but nothing is ever scanned out to an output:

| Probe | Live display | Headless (broken) |
|---|---|---|
| `WaitForVBlank` timing | ~16.7 ms (60 Hz refresh clock) | **~0.0–0.2 ms** (no refresh happening) |
| `DwmGetCompositionTimingInfo` | presentation timing available | `DWM_E_COMPOSITIONDISABLED` |
| DXGI Desktop Duplication frames | ~60/s | **0 frames — ever** |
| Remote-host NIC output during fullscreen video | MB/s | **~5 KB/s** (cursor/GDI trickle) |

With zero frames coming out of Desktop Duplication, capture-based remote-desktop hosts fall back to a cursor/GDI trickle of a few KB/s — which the client renders as ~1 fps. No client-side setting can fix this: the host never captures frames in the first place.

**The fix:** install a virtual display driver so Windows has a real output to scan out to. This repo packages the diagnosis toolkit, a one-command installer for the signed [VirtualDrivers "VDD by MTT"](https://github.com/VirtualDrivers/Virtual-Display-Driver) IddCx driver, and a full uninstaller.

## Quick install

From an elevated PowerShell (`Win+X` → *Terminal (Admin)*):

```powershell
Set-ExecutionPolicy -Scope Process Bypass -Force
irm https://raw.githubusercontent.com/justinjohnson25600/headless-display-fix/main/install-vdd.ps1 | iex
```

**One UAC prompt appears → click Yes.** The script downloads the pinned, SHA256-verified driver, installs it, restarts the CRD host service, and verifies the capture pipeline. Expect the final line `SUCCESS: ~60 fps duplication (was 0)`. Reconnect your client — done.

The one-liner uses default settings (`2560x1600@60` primary; 1080p and 4K fallbacks are included). For other resolutions, offline installs, or to keep a local copy, use the clone path:

```powershell
git clone https://github.com/justinjohnson25600/headless-display-fix.git
cd headless-display-fix
Set-ExecutionPolicy -Scope Process Bypass -Force
.\build-tools.ps1        # compile tools with the in-box .NET compiler (no SDK needed)
.\install-vdd.ps1        # add -Resolution 1920x1080 to change the primary mode
```

### What the installer does, step by step

1. Measures the before-state — Desktop Duplication at 0 fps confirms the diagnosis (skippable with `-SkipDiagnosis`)
2. Downloads `Signed-Driver-v24.12.24-x64.zip` (upstream release 25.5.2), **SHA256-pinned and verified** — no supply-chain surprises
3. Stages to `C:\VirtualDisplayDriver` and writes `vdd_settings.xml` (your mode @60 primary + fallbacks)
4. `pnputil /add-driver /install` → driver store
5. Creates the `Root\MttVDD` device node — via devcon if installed, else via **`tools/vdd_device.cs`**, a ~180-line SetupAPI equivalent of `devcon install` compiled on the spot (nothing extra to download)
6. Restarts the CRD host service (`chromoting`) so it re-selects its capture path
7. Re-measures — expect ~60 fps duplication

Safe to re-run (idempotent). If a Windows feature update ever drops the virtual display — a known failure mode — run it again to repair. Full rollback: `.\uninstall-vdd.ps1`.

## Is this my problem? (30-second check, no admin)

```powershell
Set-ExecutionPolicy -Scope Process Bypass -Force
irm https://raw.githubusercontent.com/justinjohnson25600/headless-display-fix/main/check-display.ps1 | iex
```

Runs the whole probe suite without elevation: live monitors, virtual-display node, Desktop Duplication fps, VBlank timing. **No live monitor + 0 fps duplication = this is your problem — run the installer.**

## Tools

| Tool | What it does |
|---|---|
| `tools/frame_counter.cs` | **The litmus test.** Frames/sec actually delivered by DXGI Desktop Duplication. 0 = no display scanout (this repo's problem); ~60 = capture path healthy. |
| `tools/vblank_probe.cs` | `WaitForVBlank` duration per output: ~0 ms = dead output, ~16.7 ms = live @60 Hz. |
| `tools/dda_probe.cs` | Per-adapter `DuplicateOutput` HRESULTs + display path topology (which adapter owns the desktop). |
| `tools/res_tool.cs` | List/set display modes without Control Panel (`res_tool.exe list`, `res_tool.exe 2560x1600`). |
| `tools/vdd_device.cs` | devcon-equivalent root-device create/remove via raw SetupAPI (`create Root\MttVDD` / `remove ROOT\DISPLAY\0001`). |
| `check-display.ps1` | All probes, one shot, no elevation. |
| `install-vdd.ps1` / `uninstall-vdd.ps1` | Install / full rollback. |
| `fullscreen_anim.ps1` | Renders a provable ~61 fps fullscreen animation (write-file proof) — use it to validate any "fps" counter before trusting it. |

Build everything: `.\build-tools.ps1` (uses the in-box .NET Framework `csc.exe`; no SDK required).

## Troubleshooting

- **No monitor appears after install** → `pnputil /scan-devices`, wait 5 s. Still nothing: `Get-PnpDevice -Class Monitor` — error codes 10/28 mean the driver didn't bind; re-run the installer.
- **Windows update dropped the display** (stream suddenly slideshow again) → re-run `install-vdd.ps1`; it re-creates the device node.
- **Wrong resolution** → `.\\install-vdd.ps1 -Resolution 1920x1080` (rewrites `vdd_settings.xml`; modes apply after the monitor re-enumerates).
- **CRD still 1 fps despite 60 fps duplication** → fully disconnect the client (close the tab) and reconnect; CRD caches its capture path per session.
- **Verify any time:** `.\check-display.ps1` — expect a live monitor + ~60 fps duplication.

## Why not …?

- **A HDMI dummy plug?** Works, but it's hardware; virtual is free, scriptable, and lets you pick any resolution.
- **ParsecVDD?** The standalone driver installs a device node but never creates a monitor unless the Parsec app is installed *and logged in* — wrong tool for a CRD-only box. (Verified the hard way — see the case study.)
- **Test-signing + the unsigned IddSampleDriver?** Test mode permanently weakens driver-signing enforcement for the whole OS. VDD by MTT is properly signed — no test mode needed.
- **Just use RDP?** RDP creates its own session display, so it doesn't hit this bug — but CRD/Parsec/RustDesk (capture-based) do. This fix keeps your capture-based stack working.

## Credits & license

- The signed IddCx driver is [VirtualDrivers/Virtual-Display-Driver](https://github.com/VirtualDrivers/Virtual-Display-Driver) ("VDD by MTT", by MikeTheTall) — all credit for the driver to its authors, under their license.
- Everything else in this repo (probes, installer, uninstaller, docs) is MIT — see [LICENSE](LICENSE).

---
*Built while fixing exactly this problem on a headless Tianbei GEM12 mini-PC streamed via Chrome Remote Desktop. Full investigation log: [`docs/case-study.md`](docs/case-study.md).*
