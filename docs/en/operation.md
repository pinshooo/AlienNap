# Operation guide

[日本語](../ja/operation.md)

## Save and reuse a display configuration

1. Verify that the panel shows the AW3426DW and that you can reach its physical power button. Let Windows finish detecting all displays after a connection change.
2. Run **Safety check**. Confirm that only the AW3426DW turns off and returns and that the other displays and window layout stay intact. Answer **Yes** only after observing all of these. The app saves the verified configuration once the test succeeds.
3. Repeat the test for each configuration you use, such as an AV receiver on and off. Switching between those configurations leaves both records in place. AlienNap waits for the display state to settle, then reuses the record only when the live configuration matches.
4. Enable **PowerNap** for screen-saver-linked sleep, or use **Sleep** for manual sleep. Use **Wake** to turn the recorded monitor back on. See the [Stream Deck and CLI guide](stream-deck.md).

## Manage saved configurations

Open **Verified display configurations**. Select a row to see its target monitor, number of connected displays and verification time. The list shows whether a record matches the current setup. A matching row describes the display configuration. Session state, power readback and any pending wake record still determine whether sleep is available.

- Enter a name and choose **Save name** to label the selected configuration.
- **Delete selected configuration** removes one record. **Delete all** asks for confirmation before removing every record. Deleted configurations need a new safety check before they can be used for sleep.
- The limit is 20 records. Remove an unused record before saving a new configuration when the list is full.
- Older proof formats are imported for reference, with their saved names and dates where available. Run a new safety check to make an imported configuration usable. Older records lack the current verification details.

## Verification and known limitations

The maintainer reported ordinary use of beta.2 on the tested AW3426DW setup without issues. The 366 self-tests passed on a byte-identical executable. They exercise simulated display and DDC scenarios and perform no monitor writes. Beta.1 checks of both UI languages, Stream Deck, and automatic off and wake apply to beta.1.

The following targeted beta.2 hardware checks have no separate PASS recorded:

- AV receiver on → off → on across saved configurations, identity stability after reboot, and a topology change while Off is pending or the monitor is already off.
- Independent recovery after unexpected app or helper exit, Wake during an outstanding Sleep, expired CLI sleep, prevention of immediate re-sleep in the same screen saver, and Windows lock or console/session switching.
- External wake notifications, mixed DPI, Windows notification rendering, screen sharing, DDPM/AWCC coexistence, other adapter or driver combinations, and extended soak testing.

Limits that may affect ordinary use:

- Incomplete or ambiguous active display routes keep sleep paused. An adapter, AV receiver or driver can change the device or route Windows reports. If the configuration has genuinely changed, run a safety check for it. Reconnection and detection can take longer than the initial approximately 2.5-second settling period.
- A display can become visibly lit before D6 readback stabilizes. The safety check retries temporary failures after wake for up to approximately 10 seconds and can still ask you to repeat the test.
- The final Windows display enumeration and the DDC driver call are separate operations. A change in between can race with Off. If Off has started when cancellation arrives, AlienNap attempts recovery after the driver call. A power loss or simultaneous loss of the main app and helper can require the physical power button or recovery from the pending record on restart.
- Brightness writes require SDR, and screen-sharing compatibility is unverified. The beta runs unsigned and supports a standard user in the active physical console session.

If you need to clear an unconfirmed wake record manually, first verify the physical display. The confirmation dialog for that action explains that it cancels independent recovery for the sleep request and clears all verified configurations. See [Troubleshooting](troubleshooting.md).
