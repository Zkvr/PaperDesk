# Building and releasing PaperDesk for Windows

## Prepare a version

Use the SDK in [global.json](../global.json), Node 24.12.0, PowerShell 7.4+ and Inno Setup 7.1.1 x64. The workflow pins the compiler installer and ISCC hashes. Run interactive checks in an isolated Windows session with synthetic data. Review [the dependency inventory](../licenses/components.json) when updating packages.

1. Set `Version` in `PaperDesk.Desktop/PaperDesk.Desktop.csproj`. Use a matching `vMAJOR.MINOR.PATCH` tag. Preview, beta and RC suffixes mean prerelease.
2. Add `docs/releases/VERSION.txt` and `PaperDesk.Desktop/Assets/Changes/VERSION.ru.txt` for the offline viewer. Write the full GitHub notes in `docs/releases/VERSION.md` and update [the changelog](../CHANGELOG.md).
3. Review links, screenshots and signing status. Check that the release commit contains no profiles, build products, credentials or private keys.

```powershell
./scripts/verify-windows.ps1 -Interactive
$build = 'artifacts/release'
$compiler = ./scripts/install-inno.ps1 -Destination (Join-Path $env:TEMP 'PaperDeskInno')
./scripts/package-release.ps1 -Compiler $compiler -Output $build -ExpectedTag v1.0.0
```

Branch checks build the ZIP. Tag pushes and manual runs also build Setup and WinGet manifests. CI does not have the production update key. For an Authenticode-enabled build, follow [Windows signing](WINDOWS-SIGNING.md) **before** signing the update metadata. PaperDesk 1.0.0 has no Authenticode certificate.

## Prepare the signed feed

Test the exact build on a clean profile and as an upgrade. Check first launch, relaunch, editing, clips, projects, settings, backups and uninstall. Copy any release videos into the package folder first. On the release machine use the Windows account that holds the matching CNG key. Never upload or commit a private key. A replacement public key needs a migration through a version trusted by existing clients.

```powershell
./scripts/sign-update.ps1 -Release $build -Notes docs/releases/1.0.0.txt
$manifest = ./scripts/write-winget-manifests.ps1 -Release $build
winget validate --manifest $manifest
```

The detached signature covers the exact UTF-8 bytes of `PaperDesk-Update.json`. It authenticates the tag, release notes, filenames, sizes and SHA-256 of Setup and ZIP. The signature uses ECDSA P-256 with SHA-256 and 64-byte IEEE P1363 encoding. The separate checksum list also covers the manifest, signature, release metadata and included films. Do not edit the manifest after signing.

## Verify the package signature

Use a previously trusted checkout containing [the verification key](../PaperDesk.Desktop/Assets/update-public.pem). Save either or both packages, `PaperDesk-Update.json` and `PaperDesk-Update.sig` to the same folder. In PowerShell 7.4+ run

```powershell
./scripts/verify-update.ps1 -Release 'C:\Downloads\PaperDesk' -Tag v1.0.0
```

A successful check names each verified package. Stop if the tag, signature or file does not match. Checksums alone cannot establish the identity of a publisher. On first installation, make sure the verification key comes from a source you trust.

## Publish and test

Push the reviewed commit and matching tag, and wait for the Windows workflow. Create a draft [GitHub release](https://cli.github.com/manual/gh_release_create) against that tag. Use the exact files tested together, including the two packages, manifest, signature, `release.json`, `SHA256SUMS.txt` and any films. Compare remote sizes and digests before publishing. Mark previews as prereleases, keep them out of Latest and use Latest for a stable release. Do not replace an already published package in place.

The desktop test assembly supports `--verify-release <empty-test-dir> <release-dir>` before publishing and `--live-release <empty-test-dir>` after publishing. These checks use the production client, validate both packages and exercise portable profile reuse. Verify the release links and check **Settings → Updates** from a packaged build.

WinGet submission is separate. The stable manifest uses `Zkvr.PaperDesk` and previews use `Zkvr.PaperDesk.Preview`. Validate the URL and hash against the public installer before any [catalog submission](https://learn.microsoft.com/en-us/windows/package-manager/package/winget-validation).

## Notices

PaperDesk has no open-source license grant at this time. The licenses of bundled components apply to those components. The distribution includes [dependency notices](../licenses/), the [editor notices](../PaperDesk.Desktop/WebEditor/THIRD-PARTY-NOTICES.txt) and required runtime notices. [Inno Setup license](https://github.com/jrsoftware/issrc/blob/is-7_1_1/license.txt).
