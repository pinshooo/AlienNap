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
- [x] No new Off during about 90 seconds of ordinary Windows lock. Lock and unlock events were recorded.
- [x] CLI Wake accepted before the Sleep result. The log recorded `Rejected sleep`, `wake verified`, final `Completed wake`, and 30% brightness readback.

## Before making the repository or release public

- [ ] Complete the remaining focused beta.2 safety checks. Test changes to display topology while Off is pending or the monitor is already off, and exercise lock during an in-flight Off, physical-console disconnect, and Windows user/session switching. Record the outcomes and keep other unverified compatibility cases visible. See the [operation guide](operation.md#verification-and-known-limitations).
- [ ] Confirm that the maintainer can publish and license the complete code and documentation under the project [MIT license](../../LICENSE) and verify provenance for any earlier contributions or copied code. The maintainer selected the newly generated icon for public use. See the [icon provenance record](../../assets/README.md).
- [ ] Verify that the GitHub account can change the visibility of `pinshooo/AlienNap` and obtain explicit approval for public visibility. Review the history, tags, both prereleases and their assets, and other repository content that will become visible. Recheck commit email addresses and file hashes at the final refs.
- [ ] After approval, push the updated verification documentation and change repository visibility to Public. Keep the beta.2 tag and download hashes tied to the tested candidate. From a signed-out session, verify the README language links, the prerelease listings, and the beta.2 ZIP and checksum. See [GitHub's visibility guide](https://docs.github.com/en/repositories/managing-your-repositorys-settings-and-features/managing-repository-settings/setting-repository-visibility).
- [ ] Enable GitHub Private vulnerability reporting when available and verify the reporting button. See [SECURITY.md](../../SECURITY.md).
