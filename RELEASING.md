# Release checklist

Windows x64 is the supported release target for this workflow. Use a self-contained ZIP for public releases. It includes the .NET runtime, but not Stockfish or an optional local LLM.

## Build a candidate

1. Merge the changes intended for the release after **Build and test** passes on Windows. The SDK comes from `global.json`; update it for supported .NET servicing releases and rebuild the self-contained ZIP to distribute runtime security fixes.
2. In GitHub Actions, run **Release** manually against the intended branch or tag. Use `self-contained` and optionally a package label such as `v0.1.0-rc.1`. Manual runs only upload artifacts; they do not create tags or releases.
3. Download the Actions artifact. Check its `.zip.sha256` against the ZIP with `Get-FileHash <zip> -Algorithm SHA256`. The ZIP's `build-info.json` identifies the exact commit, version, runtime identifier, and package mode.

## Prepare a draft release

1. After verifying the candidate commit, create and push a new version tag at that exact commit (for example, `v0.1.0-rc.1` for a prerelease). Do not retarget an existing release tag.
2. The tag-triggered **Release** workflow runs the same build and test workflow before packaging. It creates a **draft** for the existing Git tag only after the self-contained ZIP and checksum succeed. A prerelease tag creates a draft marked as a prerelease.
3. Download the ZIP from the draft, compare its checksum, and test that exact ZIP. A tag build can produce different bytes from an earlier manual run. Keep the release as a draft until the checks below pass.

## Validate the exact draft ZIP

- Start the extracted EXE as a standard user on a clean Windows x64 machine without the .NET SDK, Visual Studio, Stockfish or llama.cpp. Verify the app starts, the board and opening seed load, and the missing-engine state is clear.
- Configure an official Stockfish binary through Settings. Import a PGN, replay it, run an analysis, save, restart, and reopen those results. Check Opening Trainer and the Polish and English UI.
- On a disposable Windows profile, start a separate test `llama-server.exe` from under the extracted app directory on a different loopback port. Record its PID and verify it survives launching and closing MoveMentor Chess. Use [Test Advice Model](LOCAL_LLM_SETUP.md#verify-inside-the-app) to verify that the server started by the app stops on normal exit while the separate test server stays running.
- Check an upgrade from the previous public version using a backup of its `%LOCALAPPDATA%\MoveMentorChessServices` directory. Confirm imported games, settings, and training history survive and document any intended analysis cache reset.
- Verify that the release notes list supported Windows versions, explain Stockfish setup, and link to issue reporting.
- Inspect the ZIP for `LICENSE.txt`, `THIRD-PARTY-NOTICES.md`, and `LICENSES/`. Compare the included notices with the resolved packages in `MoveMentorChess.App.deps.json`: revisit the notices when dependencies or assets change. A successful package build checks that notices are present, not that redistribution is cleared.
- Verify the opening seed against `OpeningSeed/provenance.json` and check the project copyright line. Confirm the tracking images are absent from the Windows ZIP and that the GitHub-generated source ZIP and tarball exclude them and their duplicate test fixtures. See the [third-party notices](THIRD-PARTY-NOTICES.md).
- Once the checklist is complete, publish the draft manually on GitHub.

## Read the workflow results

The test job requires at least one executed test and uploads raw TRX and LCOV results when available. Coverage rendering is diagnostic: a missing attachment or a reporting failure does not invalidate a passing test run. Review the test and coverage logs separately before publishing.
