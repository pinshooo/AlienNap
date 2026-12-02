# v1.4.0-beta.2 release checklist

## Candidate

- [x] Freeze the executable used by the maintainer for ordinary hardware use. The Windows 11 x64 EXE has SHA-256 `6C118A99573D93105C7DE8BAD50DBB58BAD1993F94F05D7AE6BF3958F56CD3AA`.
- [x] Re-run all 366 self-tests on a byte-identical copy. The fixtures perform no monitor writes.
- [x] Review changes since beta.1. Update both READMEs, the changelog, the security policy, the operation and rollback guides, and the separate Release notes.
- [x] Verify the runtime dependencies against the candidate. The ZIP includes no third-party libraries, Windows binaries, fonts or vendor logos. The project uses Windows APIs and .NET Framework. The README images use synthetic beta.1 data.
- [x] Audit local commit author and committer metadata for private email addresses. The checked local history uses GitHub noreply. Recheck the final public refs and any new commit after preparing publication. See the [GitHub noreply guide](../ja/git-identity.md).
- [x] Prepare the ZIP and external SHA-256. Verify its internal file manifest, the packaged EXE against the hardware-used EXE, and the public source and package for credentials and local data.
- [x] Register `v1.4.0-beta.2` as a Private GitHub prerelease. Verify the bilingual Release text, both README links, and both downloads against their local copies. Confirm that the beta.1 tag, release and asset metadata remained unchanged.

## Beta.2 hardware results

- [x] About two days of ordinary use without issues, a successful safety check, and normal PowerNap cancellation and wake.
- [x] Independent recovery after terminating the main app, no helper left behind, and normal restart. The main app also recovered when only the helper was terminated. No re-sleep was observed for about four minutes in the same screen saver.
- [x] Saved configuration switching with the AV receiver on or off, and configuration retention after a PC restart.
- [x] Receiver switching after completed automatic Off followed the intended behavior. The monitor stayed off until the screen saver ended, then power On and 30% brightness were confirmed. The log does not establish notification receipt.
- [x] No new Off during about 90 seconds of ordinary Windows lock. Lock and unlock events were recorded.
- [x] CLI Wake accepted before the Sleep result. The log recorded `Rejected sleep`, `wake verified`, final `Completed wake`, and 30% brightness readback.
- [x] Windows lock during Sleep. The local log shows acceptance at 13:34:51.652, `SessionLock` at 13:34:51.780 and rejection for the same request ID at 13:34:51.884. The maintainer reported exit code 4.
- [x] AV receiver switching trial during Sleep. The local log shows acceptance at 13:36:52.399, pre-write cancellation at 13:36:57.439, verified wake at 13:36:57.765, brightness 30% at 13:36:58.194 and rejection for the same ID at 13:36:58.200. The maintainer reported exit code 4 and that the target stayed on. The cue was at 13:36:52.421. Notification receipt time and the immediate final-DDC-guard timing remain unverified.

## Before making the repository or release public

- [x] Record the two focused beta.2 request-race trials and their evidence limits. Lock overlap and pre-write cancellation in the receiver trial were confirmed. Preserve the unmeasured topology notification timing as a limitation. See the [race-test results](hardware-race-tests.md).
- [x] Define the Beta hardware scope as a single standard user in a local console session. User/session switching and physical-console disconnect remain unverified limitations, outside the required checks for this Beta scope. Keep those limitations visible in the README, security policy and operation guide.
- [x] Review the provenance of the code, documentation and artwork and record the maintainer's MIT publication approval on December 2, 2026. The maintainer knows of no unrecorded third-party code or artwork imports or contractual restrictions on publication. See the scope and limits below and the [icon provenance record](../../assets/README.md).
- [x] Confirm explicit public-visibility approval and repository admin permission. Review all public refs, both prereleases and their assets. The repository has one branch, both beta tags, no Issues, pull requests or comments at inspection, and no wiki or Discussions. Commit author and committer emails use GitHub noreply. Recheck the final commit and file hashes before publication.
- [x] Push the approved verification documentation to main and change visibility to Public on December 2, 2026. Requests without authentication headers or cookies returned HTTP 200 for the repository, both READMEs, both prereleases, Issues and Security. Public main documentation matched the pushed files. Both beta tags, Release bodies, prerelease flags and asset identities were preserved. See [GitHub's visibility guide](https://docs.github.com/en/repositories/managing-your-repositorys-settings-and-features/managing-repository-settings/setting-repository-visibility).
- [x] Enable GitHub Private vulnerability reporting and verify its enabled status and public reporting link. Opening the submission form while signed out requires GitHub sign-in, as expected. See [SECURITY.md](../../SECURITY.md).

The anonymous beta.2 ZIP download and checksum matched the frozen local files. ZIP SHA-256: `1BD0CB056F653A242AACBDB63C477A36CAF943B3BE5EC6B54ED62148586CAD39`. The packaged EXE still matches the hardware-used EXE. Both ZIPs passed their internal file manifests and source-to-tag checks. Reachable history, pending publication files and release text were inspected for credentials and local identifiers; no remaining finding was identified in that inspection. Commit emails use GitHub noreply. Product code, UI, executable and ZIP files were not changed for publication. The immutable tags and ZIPs retain their release-time documentation; main contains the subsequent hardware results and publication record.

未認証で取得したbeta.2のZIPとチェックサムは凍結済みのローカル配布物と一致し、同梱EXEも実機検証版と一致しました。beta.1・beta.2のタグ、Release本文、Pre-release設定、添付ファイルを維持しています。履歴・公開文書・Release本文の検査で、認証情報や個人環境の識別情報の残存は検出していません。製品コード・UI・EXE・ZIPは変更せず、追加の実機結果と公開記録はmainの文書に反映しています。

## MIT publication rights

On December 2, 2026, the maintainer reviewed the provenance investigation and approved publication under MIT and public visibility for `pinshooo/AlienNap`. To the maintainer's knowledge, there are no third-party code or artwork imports outside the recorded history and no contractual restrictions on publication.

2026年12月2日、メンテナーは来歴調査の結果を確認し、MITライセンスでの公開と `pinshooo/AlienNap` のPublic化を承認しました。メンテナーが把握する範囲でも、履歴外での第三者コード・素材の持ち込みや、公開を制限する契約上の制約はありません。

The investigation covered available AI development records, archived sources and ZIPs from the initial version through beta.2, development snapshots and all three existing Git commits. Records show AI creation and subsequent editing of the application, tests, documents and scripts. The former geometric icon was drawn by an AI-generated script; it is not used in the public candidate. The current icon was supplied by the maintainer as newly generated ChatGPT artwork and has a recorded conversion history. The README screenshots were rendered from the app with synthetic data. Official Windows API documentation, a Dell manual and Stream Deck instructions were consulted; no substantial third-party source import, external contributor patch, incompatible licensed dependency or missing required third-party notice was identified in the inspected material.

調査対象は初期版からbeta.2までの参照可能なAI開発記録、保存済みソース・ZIP、作業スナップショット、既存のGit全3コミットです。コード・テスト・文書・スクリプトのAIによる作成と更新を確認しました。旧アイコンもAIが生成した描画スクリプトで作成され、公開候補では不使用です。現アイコンはメンテナーがChatGPTで新規生成したものとして提供し、加工履歴を残しています。画面画像はサンプルデータで描画しています。公式API等の参照はありますが、調査範囲では第三者コードのまとまった取り込み、外部寄稿、非互換ライセンスの依存物、必要な第三者表示の欠落は見つかりませんでした。

These findings and the maintainer's statement support the publication decision; they do not guarantee exclusive ownership, complete originality, non-infringement or operation in every environment. Unrecorded edits, the current icon's original image-generation conversation, employment or other contractual ownership terms, and a worldwide comparison against existing code and artwork were not independently verified. The raw development conversations and local archives are not part of the public repository.

この調査とメンテナーの申告を公開判断の根拠とし、独占的な権利、完全な独自性、非侵害、すべての環境での動作を保証するものではありません。記録外の編集、現アイコンの元の画像生成会話、雇用等による権利帰属、世界中の既存コード・画像との一致は独立に確認できていません。開発会話や個人環境のアーカイブは公開対象に含めません。

- [x] The project license is MIT with `Copyright (c) 2026 pinshooo`. The maintainer previously selected MIT.
- [x] The maintainer supplied the current icon as newly generated ChatGPT artwork for public AlienNap use. The provenance record describes the supplied original and transformations.
- [x] The inspected candidate references Windows and .NET Framework assemblies. No third-party dependency binaries are bundled, and no additional third-party license or attribution declarations were found in the current source or scripts.
- [x] Record the maintainer's informed MIT publication approval and statement about unrecorded imports and contractual restrictions. Preserve the investigation limits above; dependency inspection alone is not proof of authorship or legal authority.
