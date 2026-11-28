# Troubleshooting and removal

- **No monitor or brightness:** Confirm the AW3426DW is awake, DDC/CI is usable on the current connection, and Windows is in SDR. Select **Redetect / Refresh values**. Disconnect tests should only be done with all affected displays safely awake.
- **Wake unconfirmed:** Use **Wake** or the physical monitor power button. Check the direct connection. AlienNap keeps the pending record while recovery is uncertain. Clear it manually only after identifying the state and deciding to run a new safety check.
- **CLI unavailable:** Start this beta as a standard user at the physical console. Check the path in the Stream Deck shortcut and exit other copies normally after confirming wake.
- **Remove the app:** Confirm wake and clear pending operations, disable start at sign-in if enabled, quit the tray process, and delete the extracted folder. Keep a backup if you choose to remove `%LOCALAPPDATA%\AlienNap`. The files may be shared with an older version.
- **Report a reproducible issue:** Include the app version, connection type, and steps. Remove personal information from any log excerpt or screenshots using [the reporting guide](../../SECURITY.md).
