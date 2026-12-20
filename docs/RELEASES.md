# Nightly builds and releases

This document tells how GitHub Actions builds and publishes Hyper-VMware. For the other workflows, see [ARCHITECTURE.md](ARCHITECTURE.md#10-build-check).

## 1. Files in a release

Each release and each nightly build has these files:

| File | Content |
|---|---|
| `HyperVmware-<label>-win-x64.zip` | The application for 64-bit Intel and AMD computers. |
| `HyperVmware-<label>-win-arm64.zip` | The application for 64-bit ARM computers. |
| `HyperVmware-GuestAdditions-<label>.iso` | The Guest Additions CD. |
| `HyperVmware-GuestAdditions-<label>.iso.sha256` | The SHA-256 checksum of the ISO. |
| `SHA256SUMS.txt` | The SHA-256 checksums of all files. |

The label is the tag of a release (for example `v1.2.0`) or the date of a nightly build (for example `nightly-20261217`).

Each zip file contains `HyperVmware.exe`. This file is self-contained: the .NET runtime is not necessary on the computer. To start the application, extract the zip file and run `HyperVmware.exe`. Your account must be an administrator or a member of the "Hyper-V Administrators" group.

To verify a file in PowerShell, type `Get-FileHash <file>` and compare the value with `SHA256SUMS.txt`.

The application can look for a newer release or nightly build (Help > Check for Updates). It reads the tag, the title, the publication time and the zip file names of the releases. Keep the tag forms `vX.Y.Z` and `nightly`, the title `Nightly build (nightly.YYYYMMDD)` and the file names in the table above, so that the check continues to work. See [PREFERENCES.md](PREFERENCES.md#4-updates-page).

## 2. Nightly builds

The workflow `nightly.yml` runs each day at 06:00 UTC. It does these steps:

1. It compares the last commit of `main` with the commit of the tag `nightly`. If they are the same, the run stops.
2. It runs the full test suite (`all-tests.yml`).
3. It builds the files (`package.yml`).
4. It deletes the previous release `nightly` and its tag. Then it makes a new prerelease `nightly` on the last commit of `main`.

The nightly release is always at the same address: `https://github.com/<owner>/<repo>/releases/tag/nightly`.

To make a nightly build at once, go to Actions > nightly > Run workflow and select `main`.

The version of a nightly build is `VersionPrefix` from `Directory.Build.props` with the suffix `nightly.<date>`, for example `0.1.0-nightly.20261217`.

## 3. Releases

To make a release:

1. Make sure that `VersionPrefix` in `Directory.Build.props` is the version that you release. This is not necessary for the build, but it keeps the nightly versions in sequence.
2. Push a version tag:

   ```
   git tag v1.2.0
   git push origin v1.2.0
   ```

3. The workflow `release.yml` runs the full test suite, builds the files with version `1.2.0` and publishes the GitHub release `v1.2.0`. GitHub writes the release notes from the merged pull requests.
4. Set `VersionPrefix` to the next version, for example `1.3.0`.

A tag with a pre-release part, for example `v1.2.0-rc.1`, gives a prerelease. A tag that is not a version, for example `v1`, stops the workflow with an error.

You can also make the release on github.com (Releases > Draft a new release) with a new tag. GitHub then pushes the tag, and the workflow attaches the files to your release.

To build the files of a tag again, go to Actions > release > Run workflow and select the tag. The workflow replaces the files of the release.

## 4. Workflows

| Workflow | Function |
|---|---|
| `nightly.yml` | Starts a nightly build each day, or by hand. |
| `release.yml` | Starts a release for each version tag, or by hand. |
| `all-tests.yml` | Calls `build.yml`, `test.yml`, `usb.yml`, `library-tests.yml`, `hosts-tests.yml`, `guest-additions.yml` and `preferences-tests.yml`. |
| `package.yml` | Builds the application for each architecture and the Guest Additions ISO. When the caller gives a tag, it publishes the files. |

`package.yml` also runs for a pull request that changes the packaging, and by hand. It then keeps the files as workflow artifacts and does not publish a release.

The script `.github/scripts/Publish-App.ps1` publishes the application, `hvrun.exe` and the DHCP service for one architecture. `package.yml` uses it for the release files. `build.yml` uses it for each pull request, and uploads the files for win-x64 as the artifact `HyperVmware-pr<number>-win-x64`. To test a pull request, open its build run on the Actions page, download the artifact, extract it and run `HyperVmware.exe`.

The application and `hvrun.exe` are published with `PublishSingleFile` and `PublishReadyToRun`, without compression, so that they start quickly. The release zip file compresses them. Trimming is not used, because WPF does not support it. The DHCP service is trimmed and compressed.

The Guest Additions ISO contains the legacy Windows files from `vmguest.iso` when the URL in `.github/legacy-windows.env` or the secret `VMGUEST_ISO_URL` is set. For the details, see [GUEST-ADDITIONS.md](GUEST-ADDITIONS.md).
