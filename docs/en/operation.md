# Operation guide

[日本語](../ja/operation.md)

## Additional delay in beta.3

In Settings / Connections, enter a whole number from 0 to 86400 seconds, then leave the field to commit it. Zero means no extra wait. Display checks and helper startup still take time. A blank or invalid entry shows an error and restores the previous value. Editing pauses new automatic sleep requests. Resizing the window or saving other preferences cannot commit a draft.

Wall-clock changes do not affect elapsed time. A stopped or unreadable saver, session lock or disconnect, accepted suspend or resume, or a suspected resume following a long timer gap resets the countdown. Counting restarts on the next running sample. An unknown state cannot clear an existing hold after wake.

## Save and reuse a display configuration

For a previously verified beta.2 configuration, check for reuse first. Follow these steps for a new configuration.

1. Verify that the panel shows the AW3426DW and that you can reach its physical power button. Let Windows finish detecting all displays after a connection change.
2. Run **Safety check**. Confirm that only the AW3426DW turns off and returns and that the other displays and window layout stay intact. Answer **Yes** only after observing all of these. The app saves the verified configuration once the test succeeds.
3. Repeat the test for each configuration you use, such as an AV receiver on and off. Switching between those configurations leaves both records in place. AlienNap waits for the display state to settle, then reuses the record only when the live configuration matches.
4. Enable **PowerNap** for screen-saver-linked sleep, or use **Sleep** for manual sleep. Use **Wake** to turn the recorded monitor back on. See the [Stream Deck and CLI guide](stream-deck.md).

## Manage saved configurations

Open **Verified display configurations**. Select a row to see its target monitor, number of connected displays and verification time. The list shows whether a record matches the current setup. A matching row describes the display configuration. Session state, power readback and any pending wake record still determine whether sleep is available.

- Enter a name and choose **Save name** to label the selected configuration.
- **Delete selected configuration** removes one record. **Delete all** asks for confirmation before removing every record. Deleted configurations need a new safety check before they can be used for sleep.
- The limit is 20 records. Remove an unused record before saving a new configuration when the list is full.
- Proof formats older than v2 are imported for reference, with their saved names and dates where available. Run a new safety check to make an imported configuration usable. Older records lack the current verification details.

### If a restored setup does not match

1. Allow the display to settle. Following a change, AlienNap takes up to four closely spaced samples to check consistency. If Windows reports conflicting information, it pauses sleep and retries at longer intervals.
2. A match still requires DDC confirmation. If the mismatch persists, select a saved row. Compare display count, desktop size, coordinates, color state, rounded Hz, rotation, scaling and connection route. Portrait desktop dimensions can be swapped relative to the source.
3. Source and signal sizes and the fractional refresh and vertical sync rates are diagnostics. Missing details are left blank until a verified exact match allows a later snapshot, labeled with its origin and time. Diagnostics cannot authorize sleep. Use **Redetect / Refresh values** if needed. Inspect differences before deleting or retesting.

## Verification and known limitations

### Beta.3 status

- Earlier development builds passed five resolution round trips, rapid changes, PC resume and manual and automatic sleep/wake checks on hardware. The previous persistent mismatch did not recur. Its cause remains unknown.
- On the earlier 531-check build, enabling Smart HDR on the monitor changed its EDID even in SDR. The comparison showed removal and addition on the same route and PowerNap paused. Windows HDR blocked brightness controls. SDR restored the controls and restoring Smart HDR to its original setting allowed reuse of the saved result. The DDC bus was not monitored directly. Receiver power cycling did not establish an actual display route change and restoration. That case remains unverified.
- If the app exits, the independent helper retries transient pending-record reads a limited number of times. It cannot send a wake request without confirming the request. A Suspend arriving after an official Resume but before wake processing can leave recovery queued until another resume signal or timer gap.
- If saver detection fails during automatic sleep, AlienNap prioritizes wake and holds off further sleep until it confirms the saver stopped. A stop or failed query during preparation restarts the delay. A timer gap of at least 15 seconds cancels pending automatic sleep and resets the delay. An unbound manual Wake expires after 15 seconds or when display detection is invalidated. If rejected or expired, retry once the target is available. Recorded recovery is independent of this limit.
- An unreadable startup record blocks sleep. AlienNap retries on up to three eligible timer ticks. Resolve file contention and select Wake to retry. If the record disappears during retries, check the monitor physically and restart the app. If necessary, use the monitor power button. Clearing a damaged record also removes saved safety results.
- The 531-check build was observed for 24 hours, about 12 h 32 min awake. The 574-check build was tested for cancellation before sleep and HDR brightness blocking. The 645-check build passed targeted hardware checks for saved configuration reuse, SDR brightness, manual wake during resolution changes, PC resume during the delay, automatic sleep/wake and helper recovery after forced app exit. Restart cleared the pending record. Timer reentry, record replacement and stale unbound requests were tested in software. The long run was not repeated.

### Confirmed on beta.2 hardware

The maintainer reported the following results on their AW3426DW setup.

- About two days of ordinary use without issues. The safety check completed successfully, and PowerNap cancellation and wake worked.
- Terminating the main app triggered independent recovery. The helper exited afterward, and AlienNap restarted normally.
- Terminating only the helper triggered automatic recovery by the main app. The monitor stayed on for about four minutes while the same screen saver remained active.
- Turning the AV receiver on and off switched between saved configurations. The configurations survived a PC restart.
- Switching the receiver after automatic Off left the monitor off while the screen saver continued. Automatic Off was logged at 13:19:02, mouse input ended the screen saver at 13:20:17, power On was verified at 13:20:18, and brightness readback reached 30% at 13:20:20. This follows the intended behavior after completed Off. Display-change notifications are not individually logged, so this record cannot establish whether a notification was received.
- An ordinary Windows lock lasted about 90 seconds with no new Off. The log recorded both `SessionLock` and `SessionUnlock`.
- Windows lock during an outstanding Off request was also confirmed. On December 2, 2026, Sleep was accepted at 13:34:51.652, `SessionLock` was logged at 13:34:51.780, and `Rejected sleep` for the same request ID followed at 13:34:51.884. The maintainer reported exit code 4.
- In the receiver-switching trial during an outstanding request, Sleep acceptance at 13:36:52.399 was followed by cancellation before Off at 13:36:57.439, `wake verified` at 13:36:57.765, 30% brightness at 13:36:58.194, and `Rejected sleep` for the same request ID at 13:36:58.200. The maintainer reported exit code 4 and that the AW3426DW stayed on. The 13:36:52.421 switching cue was recorded by PowerShell. The exact display-change notification receipt time, notification latency and the precise check stage at the topology change remain unverified.
- CLI Wake was accepted before the Sleep result. The log recorded `Rejected sleep`, `wake verified`, final `Completed wake`, and successful brightness readback at 30%.

All 366 self-tests passed on a byte-identical executable. The fixtures exercise simulated display and DDC scenarios and perform no monitor writes. Both UI languages, Stream Deck integration, and automatic off and wake also have separate beta.1 hardware results.

### Beta.2 hardware scenarios still unverified

- The precise display-change notification receipt time and topology changes immediately around the final DDC guard. The recorded receiver trial confirmed cancellation before Off during the request. See the [trial results and repeat procedure](https://github.com/pinshooo/AlienNap/blob/main/docs/en/hardware-race-tests.md).
- Disconnecting from the physical console and switching Windows users or sessions. Beta verification covers one standard user in a local console session. These transitions remain unverified.
- Expired CLI sleep, dedicated external wake notification tests, mixed DPI, Windows notification rendering, screen sharing, DDPM/AWCC coexistence, other adapter and driver combinations, and dedicated extended stress testing.

Limits that may affect ordinary use:

- Incomplete or ambiguous active display routes keep sleep paused. An adapter, AV receiver or driver can change the device or route Windows reports. If the configuration has genuinely changed, run a safety check for it. Reconnection and detection can take longer than the initial approximately 2.5-second settling period.
- A display can become visibly lit before D6 readback stabilizes. The safety check retries temporary failures after wake for up to approximately 10 seconds and can still ask you to repeat the test.
- The final Windows display enumeration and the DDC driver call are separate operations. A change in between can race with Off. If Off has started when cancellation arrives, AlienNap attempts recovery after the driver call. A power loss or simultaneous loss of the main app and helper can require the physical power button or recovery from the pending record on restart.
- Brightness writes require SDR, and screen-sharing compatibility is unverified. The beta runs unsigned and supports a standard user in the active physical console session.
- Wake behavior during user/session switching or physical-console disconnect is unverified. If you need such a transition, first confirm the display is on and the pending record is cleared, then quit AlienNap before switching.

If you need to clear an unconfirmed wake record manually, first verify the physical display. The confirmation dialog for that action explains that it cancels independent recovery for the sleep request and clears all verified configurations. See [Troubleshooting](troubleshooting.md).
