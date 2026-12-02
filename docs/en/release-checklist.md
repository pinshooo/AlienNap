# v1.4.0-beta.2 release checklist

## Candidate

- [x] Freeze the executable used by the maintainer for ordinary hardware use. The Windows 11 x64 EXE has SHA-256 `6C118A99573D93105C7DE8BAD50DBB58BAD1993F94F05D7AE6BF3958F56CD3AA`.
- [x] Re-run all 366 self-tests on a byte-identical copy. The fixtures perform no monitor writes.
- [x] Review changes since beta.1. Update both READMEs, the changelog, the security policy, the operation and rollback guides, and the separate Release notes.
- [x] Verify the runtime dependencies against the candidate. The ZIP includes no third-party libraries, Windows binaries, fonts or vendor logos. The project uses Windows APIs and .NET Framework. The README images use synthetic beta.1 data.
- [x] Audit local commit author and committer metadata for private email addresses. The checked local history uses GitHub noreply. Recheck the final public refs and any new commit after preparing publication. See the [GitHub noreply guide](../ja/git-identity.md).
- [x] Prepare the ZIP and external SHA-256. Verify its internal file manifest, the packaged EXE against the hardware-used EXE, and the public source and package for credentials and local data.

## Before making the repository or release public

- [ ] Record focused beta.2 hardware results for target-only Off and wake, receiver on/off/on and restart, cancellation during sleep, recovery during topology changes and after unexpected app or helper exit, and the Windows lock or console hold. Ordinary use and automated fixtures have separate scope. The [operation guide](operation.md#verification-and-known-limitations) lists unverified compatibility cases and limitations.
- [ ] Confirm that the maintainer can publish and license the complete code and documentation under the project [MIT license](../../LICENSE) and verify provenance for any earlier contributions or copied code. The maintainer selected the newly generated icon for public use. See the [icon provenance record](../../assets/README.md).
- [ ] Verify the GitHub account's administrative access to `pinshooo/AlienNap` and obtain separate approval to publish. Keep the repository private until that approval. Enable GitHub Private vulnerability reporting as soon as public visibility allows and verify the reporting button. See [SECURITY.md](../../SECURITY.md).
- [ ] Check the final refs and file hashes, then attach the beta.2 ZIP and its matching `.zip.sha256`. Publish beta.2 as a prerelease using the prepared Release text.
