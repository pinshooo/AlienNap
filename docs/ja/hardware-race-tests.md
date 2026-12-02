# 消灯競合の実機検証結果と手順

[English](../en/hardware-race-tests.md)

2026年12月2日にメンテナーが両テストを実施しました。以下の結果はローカルの `app.log` と照合済みです。下記の手順は再試行時の参考として保持します。

## 実施結果

| 試行 | Sleep受付 | 取消条件・処理 | 結果 |
|---|---|---|---|
| Windowsロック | 13:34:51.652 | 13:34:51.780 SessionLock | 13:34:51.884 Rejected sleep |
| AVアンプ切り替え | 13:36:52.399 | 13:36:57.439 消灯要求を送信前に取り消し | 13:36:57.765 wake verified、13:36:58.194 輝度30%、13:36:58.200 Rejected sleep |

各試行の受付と結果は同じ要求IDでした。メンテナーは両試行で終了コード4、アンプの試行でAW3426DWの点灯維持を確認しました。ロックは受付と結果の間に記録されています。アンプの切り替え合図はPowerShell側で13:36:52.421に記録されましたが、構成変更通知自体をアプリはログに出しません。通知の正確な受信時刻や、最終DDCガード直近の競合を捉えたかは未確認です。送信前取消の実機結果として記録します。

## 共通の準備

- 通常権限のPowerShellを、AlienNapと同じユーザーのローカルコンソールで使用します。対象EXEのパスは下のコードで指定します。別の場所から起動している場合は、その実際のパスに合わせてください。
- AW3426DWが点灯し、現在の構成が安全確認済みで、パネルの「スリープ」が使える状態にします。未復帰記録や他の通信が残っていない状態で始めます。スクリーンセーバーは停止させ、他のCLI操作は重ねません。
- AVアンプのテストでは、ON/OFF双方の構成を登録済みにし、リモコンを手元に置きます。対象モニターの物理電源ボタンに手が届く状態にしてください。

## 実行するコード

`$mode = 'lock'` はSleep受付を検出した直後にWindowsをロックします。`$mode = 'receiver'` は受付直後に音と画面表示で切り替えを指示します。Sleepの結果確定を待たずに操作します。各テストは一回ずつ実行してください。

```powershell
$mode = 'lock'   # 'lock' or 'receiver'
$exe = 'C:\Tools\AlienNap\AlienNap.exe' # 実際に稼働しているEXEのパスへ変更
$log = Join-Path $env:LOCALAPPDATA 'AlienNap\app.log'
if ($mode -notin 'lock','receiver') { throw 'Unknown mode' }
if (!(Test-Path -LiteralPath $exe) -or !(Test-Path -LiteralPath $log)) {
    throw 'Check the executable and log paths'
}
if ($mode -eq 'lock' -and !('AlienNapRaceLock' -as [type])) {
    Add-Type @'
using System.Runtime.InteropServices;
public static class AlienNapRaceLock {
    [DllImport("user32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    public static extern bool LockWorkStation();
}
'@
}

$since = [DateTimeOffset]::Now
$info = [Diagnostics.ProcessStartInfo]::new($exe, '--control sleep')
$info.UseShellExecute = $false
$process = [Diagnostics.Process]::Start($info)
try {
    $clock = [Diagnostics.Stopwatch]::StartNew()
    $requestId = $null
    do {
        $recent = @(Get-Content -LiteralPath $log -Encoding UTF8 -Tail 60)
        foreach ($line in $recent) {
            if ($line -match '^(\S+) CLI受付 ([a-f0-9]{32}) sleep$') {
                if ([DateTimeOffset]::Parse($Matches[1]) -ge $since) {
                    $requestId = $Matches[2]
                }
            }
        }
        if ($requestId -or $process.HasExited) { break }
        Start-Sleep -Milliseconds 10
    } while ($clock.ElapsedMilliseconds -lt 3000)

    if (!$requestId -or $process.HasExited -or
        ($recent | Where-Object { $_ -match " CLI結果 $requestId \w+ sleep$" })) {
        Write-Warning 'No pending Sleep captured. Do not count this run as a race test.'
    } elseif ($mode -eq 'lock') {
        "Lock requested at $([DateTimeOffset]::Now.ToString('o'))"
        if (![AlienNapRaceLock]::LockWorkStation()) {
            Write-Warning 'Windows did not accept the lock request.'
        }
    } else {
        "Switch the AV receiver NOW. Cue at $([DateTimeOffset]::Now.ToString('o'))"
        [System.Media.SystemSounds]::Beep.Play()
    }

    if ($process.WaitForExit(45000)) {
        "Sleep exit code = $($process.ExitCode)"
    } else {
        Write-Warning 'CLI is still waiting. Check the app and display before further tests.'
    }
    Get-Content -LiteralPath $log -Encoding UTF8 -Tail 100 |
        Select-String 'CLI受付|CLI結果|SessionLock|SessionUnlock|消灯要求を送信前|消灯送信後|sleep manual|wake verified|復帰未確認|未復帰記録の後処理|復帰後の輝度取得成功'
} finally {
    $process.Dispose()
}
```

コードはログへの受付記録を最大3秒待ち、Sleepがまだ結果待ちなら操作します。ログ読み取りやWindowsの通知には遅延があるため、毎回競合する保証はありません。競合を捕まえられなければ、点灯と接続の安定を確認して個別に再試行します。自動連続実行は行いません。

## 1. 消灯処理中のWindowsロック

1. `$mode = 'lock'` で実行します。Windowsがロックされたら10秒ほど待ち、サインインして結果を確認します。
2. 同じ要求IDの `CLI受付 … sleep` と `CLI結果 … sleep` の間に `SessionLock` が記録されているか確認します。その間にロックが入れば、アプリが処理中の要求にロックを検知した証拠になります。
3. 合格は `Rejected sleep` と、点灯維持または取消後の復帰です。ワーカーで送信前に取り消した場合は `消灯要求を送信前に取り消し`、送信が始まっていた場合は `消灯送信後に取り消し条件を検出: 復帰を優先` と `wake verified` を確認します。初期の取消では取消専用の行や復帰の行が出ないことがあります。
4. `SessionUnlock` も確認します。ロックイベントがSleep結果の後なら、このテストは競合未確認です。通常ロックの合格結果とは別に記録してください。

## 2. 消灯要求処理中の表示構成変更

1. `$mode = 'receiver'` で実行し、音が鳴ったら直ちにリモコンでアンプの電源を一度だけ切り替えます。音の時刻と、画面の点灯／消灯、Windowsでサブ画面が追加・削除されたことを記録します。
2. 合格候補は `Rejected sleep` と、点灯維持または取消後の `wake verified` です。ON/OFF双方を登録していても、要求時と異なる構成で消灯を続けないことを確認します。
3. 現行版は構成変更通知を個別にログへ出しません。受付の合図だけでは、Windowsで構成変更が反映される前にSleepが完了した可能性が残ります。`Completed sleep` や切り替えより先の `sleep manual` は競合成立の証拠になりません。表示が消灯した後にアンプが切り替わった場合は、確認済みの「消灯完了後」のテストとして扱います。
4. `Rejected sleep` が出ても、通常の安全条件不足で拒否された場合は競合の合格に含めません。事前に構成が確認済みであること、実際のサブ画面の追加・削除、取消や復帰のログをあわせて評価します。時系列が判断できなければ未確認のまま残します。音が鳴る前に自動で切り替わる機器では、再現性に限界があります。

## 結果の記録と復旧

各回について、モード、開始時の構成、受付・Lockまたは合図・結果・復帰の時刻、Sleep終了コード、画面での観察、競合成立／不成立／判定不能を記録します。

終了コード2は未受付、5は操作失敗、6は成否不明です。これらを合格扱いにしないでください。終了コード4もログと実機挙動を照合します。消灯したままならテストを止め、パネルの「復帰」を使います。必要なら物理電源ボタンで戻し、未復帰記録は電源Onを確認するまで保持してください。復旧のために追加で送ったWakeは、テストによる自動復帰とは区別して記録します。
