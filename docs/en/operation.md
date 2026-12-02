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

- The precise display-change notification receipt time and topology changes immediately around the final DDC guard. The recorded receiver trial confirmed cancellation before Off during the request. See the [trial results and repeat procedure](hardware-race-tests.md).
- Disconnecting from the physical console and switching Windows users or sessions. Beta verification covers one standard user in a local console session. These transitions remain unverified.
- Expired CLI sleep, dedicated external wake notification tests, mixed DPI, Windows notification rendering, screen sharing, DDPM/AWCC coexistence, other adapter and driver combinations, and dedicated extended stress testing.

Limits that may affect ordinary use:

- Incomplete or ambiguous active display routes keep sleep paused. An adapter, AV receiver or driver can change the device or route Windows reports. If the configuration has genuinely changed, run a safety check for it. Reconnection and detection can take longer than the initial approximately 2.5-second settling period.
- A display can become visibly lit before D6 readback stabilizes. The safety check retries temporary failures after wake for up to approximately 10 seconds and can still ask you to repeat the test.
- The final Windows display enumeration and the DDC driver call are separate operations. A change in between can race with Off. If Off has started when cancellation arrives, AlienNap attempts recovery after the driver call. A power loss or simultaneous loss of the main app and helper can require the physical power button or recovery from the pending record on restart.
- Brightness writes require SDR, and screen-sharing compatibility is unverified. The beta runs unsigned and supports a standard user in the active physical console session.
- Wake behavior during user/session switching or physical-console disconnect is unverified. If you need such a transition, first confirm the display is on and the pending record is cleared, then quit AlienNap before switching.

If you need to clear an unconfirmed wake record manually, first verify the physical display. The confirmation dialog for that action explains that it cancels independent recovery for the sleep request and clears all verified configurations. See [Troubleshooting](troubleshooting.md).
