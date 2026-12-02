# Troubleshooting and removal

- **Safety check required after a display change:** Let Windows finish detecting displays, then check the match status in **Verified display configurations**. Run the safety check for a new or imported configuration. An unavailable or ambiguous display route keeps sleep paused. See the [operation guide](operation.md).
- **The display is lit and the safety check is still waiting:** DDC/CI readback may take longer than the visible wake. AlienNap retries it within a roughly 10-second window. If wake cannot be confirmed, keep the pending record and follow the wake guidance below.

- **No monitor or brightness:** Confirm the AW3426DW is awake, DDC/CI is usable on the current connection, and Windows is in SDR. Select **Redetect / Refresh values**. Disconnect tests should only be done with all affected displays safely awake.
- **Wake unconfirmed / unexpected exit:** During normal manual or PowerNap sleep, an independent helper attempts bounded wake recovery if only the UI process terminates unexpectedly. If both processes exit or power is lost, restart AlienNap or use the monitor's physical power button. Keep the pending record until power-on is confirmed. Clear it manually only after identifying the state and deciding to run a new safety check.
- **Paused while locked or disconnected:** Starting in `1.4.0-beta.2`, new sleep requests pause while Windows is locked or disconnected from the console. Saved safety checks are kept and re-verified on return.
- **Other DDC tools (DDPM / AWCC):** AlienNap's locks only coordinate AlienNap processes. If another monitor utility runs automatic brightness or power actions at the same time, pause conflicting automation or pause PowerNap while diagnosing.
- **CLI unavailable:** Start this beta as a standard user at the physical console. Check the path in the Stream Deck shortcut and exit other copies normally after confirming wake.
- **Remove the app:** Confirm wake and clear pending operations, disable start at sign-in if enabled, quit the tray process, and delete the extracted folder. Keep a backup if you choose to remove `%LOCALAPPDATA%\AlienNap`. The files may be shared with an older version.
- **Report a reproducible issue:** Include the app version, connection type, and steps. Remove personal information from any log excerpt or screenshots using [the reporting guide](../../SECURITY.md).
