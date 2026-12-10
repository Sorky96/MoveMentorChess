# Code signing policy

MoveMentorChess publishes Windows release packages on [GitHub Releases](https://github.com/Sorky96/MoveMentorChess/releases). The current Windows packages are unsigned. The policy below applies when release signing is enabled.

## Signing provider

If the project is accepted into the open source program, free code signing will be provided by [SignPath.io](https://about.signpath.io/) with a certificate from [SignPath Foundation](https://signpath.org/). Release notes will identify packages that have a verified signature.

## Roles

| Role | Responsible |
| --- | --- |
| Committer and release workflow maintainer | [Sorky96](https://github.com/Sorky96) |
| Reviewer for contributions from outside the maintainer team | [Sorky96](https://github.com/Sorky96) |
| Release signing approver | [Sorky96](https://github.com/Sorky96) |

Team members must use multi-factor authentication on GitHub and SignPath. Contributions from people outside the maintainer team require maintainer review before merge. Every production signing request requires manual approval.

## What we sign

Production signing is limited to MoveMentorChess binaries built from the project repository by GitHub Actions on GitHub-hosted runners with verified build provenance. The approver checks the source commit, version, and passing release checks before approving the signing request. The release workflow verifies the signature before packaging the signed executable and generating the ZIP checksum.

Third-party binaries retain their original signatures and are covered by the [third-party notices](THIRD-PARTY-NOTICES.md). See the [privacy notice](PRIVACY.md) for what the desktop application stores and shares.
