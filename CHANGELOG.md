# Changelog

## 1.4.0-beta.2 — prerelease

- Extended the independent wake helper to normal manual and PowerNap sleep so unexpected UI termination still attempts bounded wake recovery for the same verified monitor.
- Applied post-wake re-sleep suppression to startup recovery from an existing pending wake record.
- Added per-request sleep cancellation checked right before DDC Off, prioritizing wake recovery if a cancel arrives after DDC Off was already sent.
- Paused new sleep requests while Windows is locked (`SessionLock`) or disconnected from the physical console (`ConsoleDisconnect`), re-verifying the saved connection on return without revoking saved proof.
- Matched pending records under the DDC lock by monitor and request ID. Added a helper liveness check at the last Off guard and resident recovery when a running helper exits unexpectedly.
- Accepted an authenticated CLI Wake while a prior CLI Sleep is still awaiting its result.
- Enforced per-file log caps with per-user cross-session locking and bounded migration of oversized legacy logs. Omitted arbitrary exception messages and raw worker output from logs.
- Added short retry handling for `QueryDisplayConfig` buffer-size changes (`ERROR_INSUFFICIENT_BUFFER`).
- Added up to 20 verified display configurations with rename, delete, and clear-all controls. Saved configurations include device identity, EDID, layout, and display route, rotation and scaling. Imported proofs require a new safety check.
- Paused sleep when display enumeration is incomplete or ambiguous. Display-change notifications cancel pending sleep immediately, and the worker rechecks the requested configuration under the DDC lock before Off.
- Retried transient D6 failures after the safety-check wake at 500 ms intervals within a 10-second verification window, ending as soon as an On reply and the configuration checks pass.
- Isolated configuration-list updates and optional settings migration from confirmed-wake cleanup. Required safety revocations are still saved before the wake record is cleared.

### 日本語

- 最大20件の安全確認済み構成を保存し、名称変更・個別削除・全削除に対応。機器ID・EDID・画面配置・表示経路・回転・スケーリングを照合し、旧形式の構成は再確認が必要な状態で移行します。
- Windowsのロック中・コンソール離脱中や表示列挙が不完全なときに新規消灯を保留。通知を受けた時点で消灯を取り消し、DDCの排他内で送信直前に要求時の構成を再確認します。
- 通常消灯にも独立復帰監視を追加。要求IDと機器を照合して復帰し、先行するCLIの消灯が応答待ちでもWakeを受け付けます。
- 安全確認テストの再点灯後、一時的なD6取得失敗や応答値の不一致を500ms間隔・10秒の判定枠で読み直します。
- 構成一覧の更新と旧設定の移行を、復帰済み記録の後処理から分離しました。ログは容量と履歴数を制限し、セッションをまたいで排他し、例外本文や子プロセスの生出力を省きます。

## 1.4.0-beta.1 — prerelease

- Added English and Japanese UI selection, localized CLI help, and bilingual documentation.
- Bound private worker requests to the launched child and trusted server image. Kept the independent wake helper available after a UI crash.
- Added first-instance-only, local-only pipes, a physical-console and machine-wide lease, and command expiry before mutations.
- Limited system DLL lookup and selected explicit Windows executables. Minimized identifying fields in new logs.
- Added the new monitor, crescent moon, and star icon supplied for public release.
- Report unavailable machine-wide locks and stop startup or the affected DDC operation safely.
