# Stream Deck and CLI

Start the beta normally first. Run `New-StreamDeckShortcuts.ps1 -ExePath 'C:\Apps\AlienNap\AlienNap.exe'`, then add **System → Open** actions pointing to the generated `.lnk` files. Use the exact path of the running beta. The script creates shortcuts that reference the EXE's embedded icon. Stream Deck's button artwork depends on its action settings.

A console command is `AlienNap.exe --control <operation>`. The client forwards requests locally without opening the panel. Supported operations:

| Operation | Effect |
|---|---|
| `sleep` | Sends DDC Off after the existing safety conditions pass. Success means the monitor accepted the DDC command. |
| `wake` | Confirms DDC power On; brightness can still be pending. Suppresses automatic sleep until the current screen saver ends and the wake grace period passes. |
| `refresh` | Refreshes connection, power and brightness using reads only. |
| `brightness 30` | Sets 0–100 percent, with HDR protection and readback. |
| `powernap on` · `off` · `toggle` | Saves the preference. The safety conditions still govern when sleep can run. |
| `screensaver` | Launches the Windows 3D Text screen saver in full-screen mode. |

The direct 3D Text shortcut can also work if it opens the Windows system screen saver full screen. Configuration and embedded previews are ignored. If an external DDC wake does not trigger a Windows display event, add **Refresh** after that action or use **Wake**. Screen-sharing behavior can depend on the driver and application.

Exit codes are **0** complete, **1** bad arguments, **2** unavailable before acceptance, **3** still pending, **4** rejected by safety or deadline, **5** operation failed, and **6** outcome unknown.

The CLI waits up to 35 seconds for the result after acceptance. If it returns **6**, the resident app may still complete an accepted operation. Check History before retrying, especially for `powernap toggle`. The app uses a separate 15-second deadline from acceptance to start an operation and checks it again before DDC Off and brightness writes. Pending wake recovery can continue independently.

On beta.2, `wake` can be accepted while an earlier CLI `sleep` is awaiting its reply. Wake cancels an Off request that has not reached the final guard. If the driver has started the write, recovery follows it using the same DDC lock. Repeated requests can still receive **2** while a wake is in flight.

CLI `sleep` requires the same verified configuration and current safety conditions as the panel's **Sleep** button. After switching an AV receiver or another display, wait for detection to settle before sending a new command. See [Verified display configurations](operation.md#save-and-reuse-a-display-configuration).
