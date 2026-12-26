# Changelog

## 1.4.0-beta.3

- Restart the delay if the screen saver stops or cannot be queried during sleep preparation. Retry unreadable startup records without logging exception text. A timer gap cancels pending automatic sleep. Discard unbound Wake requests on display changes. Validate request IDs and internal message lengths, recheck legacy records and verify the target and SDR state before brightness writes.
- [Update startup and Stream Deck paths](docs/en/upgrade-rollback.md) when switching folders. See the operation guide for Smart HDR and hardware test limits.

- The independent wake helper retries transient record reads and rechecks the active request. A timer gap no longer consumes a necessary official resume. Loss of saver status cannot clear the hold after wake.
- Check Windows display routes and mode consistency before reusing a saved result. Discard stale scans, confirm stability after changes, and preserve a manual wake request received during initial status detection.
- Compare saved and current displays, including portrait layouts and signal diagnostics. Keep beta.2 safety records and matching rules. Label details captured later on an exact match.
- Measure the additional PowerNap delay with a monotonic clock. Reject invalid entries and preserve the saved value during edits.
- Check the source allowlist, build inputs and separately recorded EXE digest before packaging. See the [operation guide](docs/en/operation.md#verification-and-known-limitations) for hardware coverage and remaining limits.

### 日本語

- 消灯準備中にセーバーが停止または取得不能になった場合は待機をリセットします。起動時に読めない未復帰記録を再試行し、例外本文はログに残しません。タイマー空白の検出時は進行中の自動消灯を取り消し、表示構成の変更時は対象未確定の復帰予約を破棄します。要求IDと内部通信の項目数を厳密に検査し、旧形式の記録も再照合します。輝度書き込み直前に対象とSDR状態を再確認します。
- 別フォルダーへの移行時は[自動起動とStream Deckの参照先](docs/ja/upgrade-rollback.md)を更新してください。Smart HDRの影響と実機確認範囲は操作ガイドに記載しています。
- 独立復帰ヘルパーが一時的な記録読み取り失敗を再試行し、要求を再確認します。推定復帰直後の正式通知を処理し、スクリーンセーバー取得不能時も復帰後の再消灯抑止を保ちます。
- Windowsの表示経路・モードの整合性と変更後の安定を確認し、古い取得結果を破棄します。初回の状態確認中に受けた手動復帰要求を引き継ぎます。
- 縦置きや信号情報を含む構成差分を表示します。beta.2の安全確認結果と照合条件を維持し、後日の完全一致で補完した詳細は取得元を明示します。
- PowerNapの追加待機を単調時計で測り、入力途中や範囲外の値で保存済み秒数が変わる問題を修正しました。
- 配布時にソース許可リスト、ビルド入力、別途記録したEXEのハッシュを照合します。[操作ガイド](docs/ja/operation.md#検証範囲と既知の制限)に実機検証範囲と制限を記載しています。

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
