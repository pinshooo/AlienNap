# AlienNap 1.4.0-beta.3

Use the filename of your actual download. Before switching folders, [update Windows startup and Stream Deck](docs/en/upgrade-rollback.md). Beta.3 waits for consistent Windows display information before rechecking saved configurations.

<img src="assets/AlienNap.png" width="96" height="96" alt="AlienNap icon">

[日本語 README](README.ja.md)

AlienNap is a free, portable utility for the **Alienware AW3426DW on Windows 11 x64**. It adjusts hardware brightness, can turn off this monitor while a screen saver is active, and supports Stream Deck commands. It is an unofficial tool with no affiliation with Dell or Alienware.

![Beta.1 English panel and settings example with synthetic data](docs/images/panel-en-410.png)

## Download and set up

Find the Windows 11 x64 ZIP and its `.zip.sha256` file on the [Releases page](https://github.com/pinshooo/AlienNap/releases). Compare the SHA-256 from PowerShell with the first field of the checksum file before extracting.

```powershell
Get-FileHash -Algorithm SHA256 .\AlienNap-1.4.0-beta.3-Windows11-x64.zip
```

Keep `AlienNap.exe` and `AlienNap.exe.config` together and run the EXE from a directory you trust.

- Use the AW3426DW with DDC/CI available over the current connection. Display adapters, docks, KVMs or drivers may affect it. Other monitor models, including the AW3423DWF, are outside the supported scope.
- Normal operation uses a standard Windows user token in the active physical console session. The beta rejects elevated launches and remote sessions. Run a single version of AlienNap at a time.
- Hardware validation covers one user at the local console. User/session switching and physical-console disconnect remain unverified. Confirm wake and quit AlienNap before making those transitions.
- Use the executable's full path from its extracted folder for startup and shortcuts. See [SECURITY.md](SECURITY.md) for path alias and shared-PC limitations.
- The beta EXE is unsigned. Windows may warn about the download. SHA-256 checks the received file against a trusted reference. Keep Windows security protections enabled.
- In Settings / Connections, select the Windows display language, Japanese, or English. The selection applies on the next launch. Old settings remain readable.

## Safety check and PowerNap

1. Read the connection information and confirm the intended monitor. Keep another way to regain visibility ready, such as the monitor's physical power button.
2. Select **Safety check**. It runs a timed test (about 10 seconds off) using an independent wake helper on the AW3426DW. Confirm that only the target went dark and that it returned without changing the other displays or window layout.
3. Enable **PowerNap**. The delay in Settings applies after the screen saver starts. An independent helper waits during normal manual and PowerNap sleep. If the main process exits with wake unconfirmed, the helper makes a bounded recovery attempt for that sleep request. If the helper exits first, the main process prioritizes wake. If the connection changes, AlienNap pauses and rechecks the saved safety conditions.
4. New sleep requests pause while Windows is locked or disconnected from the console. AlienNap rechecks the current configuration when the console becomes available again.
5. Use **Wake** for manual recovery. If both AlienNap and its helper stop, or power is lost, restart AlienNap or use the monitor's physical power button; keep the pending record until the monitor is confirmed on. Turning off a monitor via DDC can affect driver or screen-sharing behavior.

PowerNap changes the monitor's reported power state. It does not guarantee prevention of OLED burn-in or replace the monitor's own maintenance features.

## Verified display configurations

AlienNap saves up to 20 verified configurations. For example, run a safety check once with an AV receiver on and once with it off. When either saved configuration returns, AlienNap waits for the connection to settle and checks that the monitor identities, EDID, display routes, layout, rotation and scaling match. An unregistered configuration requires a safety check. Unknown or incomplete display information keeps sleep paused.

Matching beta.2 configurations remain usable without a new safety check. If a restored resolution still shows a mismatch, compare the saved and current values before deleting or retesting. New sleep requests pause when Windows display reports conflict or are incomplete.

Open **Verified display configurations** to view names, the target monitor, display count, verification dates and match status. You can rename or delete individual entries, or delete all entries after confirmation. Incomplete configurations imported from beta.1 or earlier require a new safety check because the old records lack the current layout or route information. See the [operation guide](docs/en/operation.md).

## Stream Deck and CLI

Use [the Stream Deck and CLI guide](docs/en/stream-deck.md) for commands, exit codes, and shortcuts. The portable package includes `New-StreamDeckShortcuts.ps1`.

## Troubleshooting and uninstall

- Upgrading from 1.3.0, beta.1 or beta.2? Follow the [upgrade and rollback guide](docs/en/upgrade-rollback.md).
- If brightness is unavailable, confirm the monitor is awake, DDC/CI is available, and Windows is in SDR. Select **Redetect / Refresh values**. The app disables brightness writes in HDR or an unknown color state.
- For pending wake or a failed safety check, see [troubleshooting and removal](docs/en/troubleshooting.md).
- To uninstall, confirm monitor wake, disable **Start in the tray at Windows sign-in** if enabled, and quit from the tray. Remove the extracted folder. You may keep or remove the per-user data separately after checking for an unresolved wake record.

## Privacy and verification

AlienNap has no telemetry, update checker, or external network features. CLI traffic stays on a local Windows pipe restricted to the same user and interactive session. Settings and logs stay in `%LOCALAPPDATA%\AlienNap`. Logs are minimized in this beta. Older logs and settings can contain local paths and device identities. See [SECURITY.md](SECURITY.md) before sharing diagnostics.

- **Beta.3** passed 645 self-test checks without monitor writes. The guide separates candidate hardware retests from long-run results on the earlier 531-check build. The optional delay accepts 0–86400 seconds and is independent of wall-clock adjustments. Invalid edits are discarded. Keep `display-details.xml` private because it contains persistent device digests. See [verification and limitations](docs/en/operation.md#verification-and-known-limitations).
- **Beta.2 hardware:** The maintainer reported about two days of ordinary use without issues. The safety check, recovery after ending the app or the helper, saved receiver configurations after switching and restart, and CLI Sleep/Wake overlap passed. Ordinary lock caused no new Off, and lock during an outstanding Sleep rejected the request. A receiver-switching trial during Sleep canceled Off before sending and confirmed wake. The precise topology notification receipt time remains unverified. See the [hardware results](docs/en/operation.md#verification-and-known-limitations).
- **Beta.2 receiver switching after Off:** The monitor stayed off until the screen saver ended, then power On and 30% brightness were confirmed, following the intended behavior.
- **Beta.1 hardware:** The maintainer verified both UI languages, Stream Deck integration, and automatic off and wake.
- **Beta.2 self-tests:** 366 checks passed on the same executable as the hardware-used build. The fixtures perform no monitor writes. See the [operation guide](docs/en/operation.md#verification-and-known-limitations) for remaining hardware checks and limitations.

## Build and license

On Windows 11 x64 with .NET Framework 4.8 or later, run `./scripts/build.ps1 -OutputDirectory <fresh-folder>`. Keep the outputs with `BUILD-INPUTS.sha256`. Run `AlienNap.exe --selftest` as a standard user and check the exit code and fresh `selftest.txt`. When packaging, follow the [release checklist](docs/en/release-checklist.md) and supply the EXE digest recorded separately during hardware validation. See the [MIT License](LICENSE).
