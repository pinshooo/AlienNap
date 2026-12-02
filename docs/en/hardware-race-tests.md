# Off race-test results and procedure

[日本語](../ja/hardware-race-tests.md)

The maintainer ran both trials on December 2, 2026. The following results were checked against the local `app.log`. The procedure below is retained for repeat trials.

## Recorded results

| Trial | Sleep accepted | Condition or cancellation | Result |
|---|---|---|---|
| Windows lock | 13:34:51.652 | 13:34:51.780 SessionLock | 13:34:51.884 Rejected sleep |
| AV receiver switch | 13:36:52.399 | 13:36:57.439 canceled before Off | 13:36:57.765 wake verified, 13:36:58.194 brightness 30%, 13:36:58.200 Rejected sleep |

Acceptance and result had the same request ID in each trial. The maintainer reported exit code 4 for both and that the AW3426DW stayed on in the receiver trial. Lock was recorded between acceptance and result. The receiver cue at 13:36:52.421 came from PowerShell. The app does not log each topology notification, so its precise receipt time and whether the trial reached the immediate final-DDC-guard window remain unverified. The receiver outcome is recorded as an observed pre-write cancellation.

## Preparation and command

Use a standard-user PowerShell in the same local console as AlienNap. The AW3426DW must be on, its configuration verified, and the panel's Sleep button available. Finish any pending wake or communication first, stop the screen saver, and avoid other CLI requests. For the receiver test, verify both configurations in advance, keep the remote ready, and keep the monitor's physical power button accessible.

Use the [PowerShell block in the Japanese procedure](../ja/hardware-race-tests.md#実行するコード). Set `$exe` to the running executable's path. Choose `$mode = 'lock'` for automatic Windows lock immediately after detecting Sleep acceptance, or `$mode = 'receiver'` for an audible cue to switch the receiver immediately. Run one test at a time.

The block waits up to three seconds for the new acceptance log and acts while Sleep is still awaiting its result. Logging, scheduling and Windows notification delays can cause the race window to be missed. Restore the awake, stable setup before retrying a single attempt.

## Lock during Sleep

1. Run lock mode. Stay locked for about ten seconds, then sign in and inspect the log.
2. Confirm that `SessionLock` falls between `CLI受付 … sleep` and `CLI結果 … sleep` for the same request ID. This establishes that the app observed lock during that request.
3. A pass requires `Rejected sleep` and either remaining on or recovering after cancellation. Later paths may log `消灯要求を送信前に取り消し` (canceled before write) or `消灯送信後に取り消し条件を検出: 復帰を優先` (canceled after write), followed by `wake verified` when recovery was required. Early cancellation may need neither a dedicated cancellation log nor a wake transaction.
4. Check `SessionUnlock` as well. If lock was recorded after the Sleep result, record a missed race. The previous ordinary-lock result remains a separate test.

## Topology change during Sleep

1. Run receiver mode and switch the receiver once, immediately on the cue. Record the cue time, the target's visible state, and whether Windows actually added or removed the secondary display.
2. A candidate pass is `Rejected sleep` with the target remaining on or recovering with `wake verified`. Both approved configurations must still cancel a request for a configuration that changed during the request.
3. The current app does not log individual topology notifications. The cue alone cannot establish that Windows applied the topology change before Sleep completed. `Completed sleep`, or `sleep manual` preceding the change, does not establish an overlap. A change after completed Off belongs to the already confirmed post-Off scenario.
4. Rejection caused by an unmet initial safety condition does not count as a race pass. Assess the initially verified configuration, the actual display addition/removal, and the cancellation or recovery evidence together. Leave the result unverified if the ordering cannot be established.

## Record and recover

For each attempt, record mode, initial configuration, acceptance, lock or cue, result and wake timestamps, Sleep exit code, observed display behavior, and whether the overlap was established, missed or indeterminate.

Exit codes 2, 5 and 6 mean unavailable, failed and unknown. Do not count them as a pass. Check code 4 against logs and the display as well. If the target stays off, stop testing and use the panel's Wake, or the physical power button if needed. Preserve the pending record until power On is verified. Any manual recovery must be recorded separately from automatic recovery during the test.
