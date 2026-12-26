# Upgrade and rollback

## Between beta.2 and beta.3

Confirm the monitor is on, wait for the pending record to clear, quit AlienNap and back up the shared data folder before switching. Keep the previous EXE and configuration together in a separate folder. Start one version at a time. Beta.3 keeps beta.2's v2 safety records and matching rules. Check the saved result before running a new test. A mismatch pauses sleep.

### Startup and Stream Deck in either direction

1. Before quitting the old version, note the startup setting and existing action paths. If startup was enabled, turn it off in the old app. Exit and back up as above.
2. Start only the intended EXE. Verify the version and process path. If you used startup, enable it in that copy. A check mark only indicates that an entry exists. If already checked, turn it off and on again. Leave it off if unused. Verify the running path after the next sign-in.
3. Update direct Stream Deck actions to the new EXE and working directory, preserving arguments. For shortcuts, run the included `New-StreamDeckShortcuts.ps1` with `-ExePath` pointing to the intended EXE and `-OutputDirectory` pointing to a new folder. Preserve custom brightness options. Retarget each Open action to its new shortcut. Verify targets and arguments before use. Repeat with the old paths on rollback.

Beta.3 stores optional comparison details separately in `display-details.xml`. Beta.2 ignores that file. Preserve it in your backup and keep it private. If reverting to beta.2, verify the selected configuration again in the panel. Never restore a stale pending wake record. The older migration steps below concern beta.2 and earlier versions.

[日本語](../ja/upgrade-rollback.md)

Both versions share settings, logs, and the pending wake record in `%LOCALAPPDATA%\AlienNap`, as well as the current user's start-at-sign-in entry. Use the same Windows account and run one version at a time. Make sure you can reach the monitor's physical power button before starting.

## Upgrade from 1.3.0 or beta.1

1. Note the previous executable location, whether PowerNap and start-at-sign-in are enabled, and which shortcuts Stream Deck uses. Wait for any safety check or panel maintenance to finish. Use **Wake** if needed, and verify that the AW3426DW is on and the pending wake record has cleared. If wake is unconfirmed, stop the upgrade and keep the record.
2. Disable PowerNap and **Start in the tray at Windows sign-in** in the previous version, then quit from the tray. After it exits, back up `%LOCALAPPDATA%\AlienNap` outside the public release folder. Keep the previous program folder and shortcuts. The backup can contain device identifiers.
3. Verify the ZIP's SHA-256 and extract it into a separate folder. Keep the EXE and its `.exe.config` together and start the beta manually as a standard user at the physical console. Confirm that the target is the AW3426DW and PowerNap is off. Use **Redetect / Refresh values** to verify readback.
4. Before resuming normal use, run **Safety check** for each configuration you use. Imported safety records require re-confirmation. Then re-enable PowerNap and start-at-sign-in as needed. Point Stream Deck to shortcuts generated for the beta executable and verify **Refresh** first. See the [operation guide](operation.md).

## Hardware checks

1. Keep the upgrade backup and the monitor's physical power button accessible. Start with PowerNap disabled. Check SDR brightness readback, blocked brightness writes in HDR, both UI languages, and the icon in the title bar, tray, notifications, and Stream Deck shortcuts. Check mixed DPI if available.
2. Check the safety test and manual sleep and wake. Verify independent recovery after an interrupted UI and expired CLI sleep commands in a test environment with physical access to the target. Check that other displays, window positions, and display settings are preserved.
3. Check the screen saver and PowerNap, connection changes, external wake notifications, and screen sharing with the connection setup you will use. Beta hardware scope covers one local-console user. Account/session switching and console disconnect remain unverified limitations. See the [operation guide](operation.md#verification-and-known-limitations).
4. Stop if wake cannot be confirmed. Keep the wake record, use the physical power button, and wait for the record to clear before further tests or rollback.

## Roll back to 1.3.0 or beta.1

Beta.2 reads pending wake records from beta.1. When rolling back from beta.2 to beta.1 or earlier, verify power On and wait for the pending record to clear before switching versions. Older versions cannot use request-ID wake records or the beta.2 configuration list. Restore the previous settings backup.

1. Confirm the AW3426DW is on and the pending wake record has cleared. If wake remains unconfirmed, keep the record and follow [Troubleshooting](troubleshooting.md).
2. Disable PowerNap and start-at-sign-in in the beta, then quit from the tray. If you need the beta's settings or logs, make a separate backup of the shared folder after the beta exits.
3. Restore `settings.xml` in `%LOCALAPPDATA%\AlienNap` from the pre-upgrade backup. If there was no settings file before the upgrade, move the beta's settings file outside the shared folder. You can keep the existing logs. Leave any old wake record in the backup.
4. Start the previous executable from its original location and confirm the version and connection. Repeat its safety check if the display configuration changed. Restore your recorded PowerNap and start-at-sign-in preferences as needed, then point Stream Deck back to its original shortcuts.
