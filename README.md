# AlienNap 1.4.0-beta.1

<img src="assets/AlienNap.png" width="96" height="96" alt="AlienNap icon">

[日本語 README](README.ja.md)

AlienNap is a free, portable utility for the **Alienware AW3426DW on Windows 11 x64**. It adjusts hardware brightness, can turn off this monitor while a screen saver is active, and supports Stream Deck commands. It is an unofficial tool with no affiliation with Dell or Alienware.

![English main panel and settings with synthetic sample data](docs/images/panel-en-410.png)

## Download and set up

Download the Windows 11 x64 ZIP and its `.zip.sha256` file from the [v1.4.0-beta.1 release](https://github.com/pinshooo/AlienNap/releases/tag/v1.4.0-beta.1). Before extracting the ZIP, compare the hash from PowerShell with the first field in the checksum file.

```powershell
Get-FileHash -Algorithm SHA256 .\AlienNap-1.4.0-beta.1-Windows11-x64.zip
```

Keep `AlienNap.exe` and `AlienNap.exe.config` together and run the EXE from a directory you trust.

- Use the AW3426DW with DDC/CI available over the current connection. Display adapters, docks, KVMs or drivers may affect it. Other monitor models, including the AW3423DWF, are outside the supported scope.
- Normal operation uses a standard Windows user token in the active physical console session. The beta rejects elevated launches and remote sessions. Run a single version of AlienNap at a time.
- Use the executable's full path from its extracted folder for startup and shortcuts. See [SECURITY.md](SECURITY.md) for path alias and shared-PC limitations.
- The beta EXE is unsigned. Windows may warn about the download. SHA-256 checks the received file against a trusted reference. Keep Windows security protections enabled.
- In Settings / Connections, select the Windows display language, Japanese, or English. The selection applies on the next launch. Old settings remain readable.

## Safety check and PowerNap

1. Read the connection information and confirm the intended monitor. Keep another way to regain visibility ready, such as the monitor's physical power button.
2. Select **Safety check**. It tests DDC sleep and independent wake recovery on the AW3426DW. Confirm that only the target went dark and that it returned without changing the other displays or window layout.
3. Enable **PowerNap**. The delay in Settings applies after the screen saver starts. If the monitor or display configuration changes, AlienNap pauses and rechecks the saved safety conditions.
4. Use **Wake** for manual recovery. If recovery remains unconfirmed, keep the pending record until the monitor returns. Turning off a monitor via DDC can affect driver or screen-sharing behavior.

PowerNap changes the monitor's reported power state. It does not guarantee prevention of OLED burn-in or replace the monitor's own maintenance features.

## Stream Deck and CLI

Use [the Stream Deck and CLI guide](docs/en/stream-deck.md) for commands, exit codes, and shortcuts. The portable package includes `New-StreamDeckShortcuts.ps1`.

## Troubleshooting and uninstall

- Upgrading from 1.3.0? Follow the [upgrade and rollback guide](docs/en/upgrade-rollback.md) before starting this beta.
- If brightness is unavailable, confirm the monitor is awake, DDC/CI is available, and Windows is in SDR. Select **Redetect / Refresh values**. The app disables brightness writes in HDR or an unknown color state.
- For pending wake or a failed safety check, see [troubleshooting and removal](docs/en/troubleshooting.md).
- To uninstall, confirm monitor wake, disable **Start in the tray at Windows sign-in** if enabled, and quit from the tray. Remove the extracted folder. You may keep or remove the per-user data separately after checking for an unresolved wake record.

## Privacy and verification

AlienNap has no telemetry, update checker, or external network features. CLI traffic stays on a local Windows pipe restricted to the same user and interactive session. Settings and logs stay in `%LOCALAPPDATA%\AlienNap`. Logs are minimized in this beta. Older logs and settings can contain local paths and device identities. See [SECURITY.md](SECURITY.md) before sharing diagnostics.

- **Reported on hardware:** The maintainer verified the Japanese and English UI, Stream Deck integration, and automatic display off and wake on an AW3426DW with 1.4.0-beta.1.
- **Checked in this candidate:** 241 self-test checks, including isolated pipe, process, and lock tests, plus Japanese/English offscreen UI with sample data. See [SECURITY.md](SECURITY.md) for the test scope.
- **Pending hardware validation:** independent wake after an interrupted UI, connection changes and adapter combinations, external wake notifications, mixed DPI, Windows notification rendering, screen sharing, and account or session switching. See the [hardware checks](docs/en/upgrade-rollback.md#hardware-checks).

## Build and license

Run `scripts/build.ps1` on Windows 11 x64 with .NET Framework 4.8 or later. Run `AlienNap.exe --selftest` from the built folder, then read `selftest.txt`. Run `scripts/package.ps1` after the tests pass to create the ZIP and its checksum in `artifacts/release`. See the [MIT License](LICENSE).
