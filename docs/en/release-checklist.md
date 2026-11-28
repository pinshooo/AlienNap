# v1.4.0-beta.1 release checklist

- LICENSE uses MIT with `Copyright (c) 2026 pinshooo`. Confirm the maintainer has permission to license the included code and documentation. Review any earlier contributions or copied material whose provenance is missing before release.
- Check the new icon against [its provenance record](../../assets/README.md). The EXE includes the new icon as both a Windows icon resource and a managed resource. The former icon is excluded.
- The source and package use Windows APIs and .NET Framework without bundling third-party packages, Windows binaries, third-party logos, or fonts. The published UI examples were rendered from synthetic data. For each new bundle, check screenshots, source, binary metadata, archive file paths, and checksums.
- Verify the GitHub noreply address and audit author, committer, and commit message metadata before the first push. See [GitHub noreply setup](../ja/git-identity.md).
- Maintainer hardware checks passed for the Japanese and English UI, Stream Deck, and automatic display off and wake. Keep the remaining [hardware checks](upgrade-rollback.md#hardware-checks) open until verified. Review the final changes against the independent security review findings.
- After approval, create the empty private repository `pinshooo/AlienNap`, push `main`, then create the `v1.4.0-beta.1` prerelease with the portable ZIP and SHA-256 file. The EXE inside the ZIP is unsigned.
- Keep the repository private until public visibility is separately approved. After the change, enable GitHub Private vulnerability reporting and confirm that **Security → Advisories → Report a vulnerability** is available. The reporting procedure is in [SECURITY.md](../../SECURITY.md).
