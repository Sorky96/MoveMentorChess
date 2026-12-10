# Opening seed provenance pilot

This page documents the experiment that produced the bundled Lichess opening
seed. The short pilot and comparisons below describe the historical experiment.
See the [bundled seed provenance](../MoveMentorChess.Persistence/OpeningSeed/provenance.json)
for the exact full-month artifact selected for distribution.

## Pinned source

Use the [January 2013 Lichess standard rated dump](https://database.lichess.org/standard/lichess_db_standard_rated_2013-01.pgn.zst).
[Lichess publishes this standard-games dataset under CC0](https://database.lichess.org/#standard).
This is not the separately licensed broadcast dataset. Verify the archive
against the [publisher's checksums](https://database.lichess.org/standard/sha256sums.txt):

| File | SHA-256 |
| --- | --- |
| `lichess_db_standard_rated_2013-01.pgn.zst` | `aa40b3671fa3cf1072eb182892cd90b0e1e003a4a5943492f64b77e7f3fd1635` |
| Decompressed `lichess.pgn` | `8963b6a1620a0e9c77e5515a0744ec133e86869487188af047bb0a74400dee37` |
| `first-8000.pgn` used for the short pilot | `af37b0f7985f68fe4bd4453b05f402713de6f0475a911f7e74049f4d796e06c3` |

The short sample is the first 8,000 complete records in dump order, not a random
or representative sample. The full archive has 121,332 records. No player PGNs
or logs with player names should be committed to this repository.

## Reproduce the short pilot on Windows

Use the SDK from `global.json`, Python 3.11 or newer, and `zstd`. Run from the
repository root in PowerShell. Use a fresh scratch directory: the seed tool
deletes a preexisting file at the chosen output path.

```powershell
$work = Join-Path $env:TEMP "MoveMentorChess-seed-$([guid]::NewGuid())"
New-Item -ItemType Directory -Path $work | Out-Null
$archive = Join-Path $work 'lichess.pgn.zst'
$pgn = Join-Path $work 'lichess.pgn'
$sample = Join-Path $work 'first-8000.pgn'
$seed = Join-Path $work 'opening-seed-pilot.db'

$url = 'https://database.lichess.org/standard/lichess_db_standard_rated_2013-01.pgn.zst'
Invoke-WebRequest -Uri $url -OutFile $archive
if ((Get-FileHash $archive -Algorithm SHA256).Hash -ine 'aa40b3671fa3cf1072eb182892cd90b0e1e003a4a5943492f64b77e7f3fd1635') {
    throw 'The downloaded corpus does not match the pinned SHA-256.'
}
zstd -d $archive -o $pgn
if ($LASTEXITCODE -ne 0) { throw 'Could not decompress the corpus.' }
if ((Get-FileHash $pgn -Algorithm SHA256).Hash -ine '8963b6a1620a0e9c77e5515a0744ec133e86869487188af047bb0a74400dee37') {
    throw 'The decompressed corpus does not match the pinned SHA-256.'
}

@'
from pathlib import Path
import sys

records = 0
with Path(sys.argv[1]).open("rb") as source, Path(sys.argv[2]).open("xb") as sample:
    for line in source:
        if line.startswith(b"[Event "):
            records += 1
            if records == 8001:
                break
        sample.write(line)
if records != 8001:
    raise SystemExit("The pinned corpus did not contain enough records.")
'@ | python - $pgn $sample
if ($LASTEXITCODE -ne 0) { throw 'Could not extract the pilot sample.' }
if ((Get-FileHash $sample -Algorithm SHA256).Hash -ine 'af37b0f7985f68fe4bd4453b05f402713de6f0475a911f7e74049f4d796e06c3') {
    throw 'The extracted sample does not match the pinned SHA-256.'
}

dotnet run --project MoveMentorChess.OpeningSeedTool -c Release -- `
    --input-file $sample --output-seed $seed --seed-version lichess-standard-2013-01-first-8000-pilot `
    --feed-profile production --max-full-moves 10 --min-distinct-games 30 `
    --max-moves-per-position 5 --min-move-share 0.05 --always-keep-main-move true
if ($LASTEXITCODE -ne 0) { throw 'The pilot seed was not generated.' }

$baseline = 'MoveMentorChess.Persistence/OpeningSeed/opening-seed.db'
python MoveMentorChess.OpeningSeedTool/compare_seeds.py $baseline $seed
```

For the full-month run, pass `$pgn` instead of `$sample`, and choose a different
output file and seed version. Keep the generator commit, parameters, counts,
and checksums with the result. Compare structure and coverage rather than
assuming the database bytes will be identical across SQLite versions.

## Run the full month in GitHub Actions

The **Opening seed pilot** workflow runs on Windows independently of any
local session. It runs on workflow changes pushed to the pilot branch and can
also be launched manually once the workflow is on the default branch. The
workflow verifies the corpus hashes, structural checks, and all eight
representative playable routes before uploading
the generated pilot database, aggregate comparison, and provenance manifest.
It does not build a release, replace the bundled seed, or upload the raw
PGN or generator log.

The full-month workflow opts into
[`lichess-pilot-supported-lines.json`](lichess-pilot-supported-lines.json)
with `--supported-lines`. It keeps the observed moves along the Caro-Kann,
English, and Reti routes even when the ordinary pruning rules would drop a
move, and marks them playable without changing their counts or
frequency-based ordering. These edges do not displace normally retained
moves. The tool rejects a route unless each move was observed in at least
two distinct games at the corresponding position. It does not invent moves
or add synthetic observations. The standard profile is unchanged when this
option is omitted.

## Short-pilot result

The generator at commit `47bca444fd7268e1c552db0d42a7e497bc952899` processed
7,904 records and skipped 96. This run used .NET 10.0.404 and native SQLite
on Linux for the data-only path; an actual Windows ZIP was not tested.

| Metric | Bundled v1 seed | Short CC0 pilot |
| --- | ---: | ---: |
| Positions | 36,407 | 196 |
| Move edges | 40,018 | 199 |
| Distinct nonempty ECO codes | 220 | 64 |
| Deepest half-move | 20 | 9 |
| File size (bytes) | 71,184,384 | 610,304 |
| Complete representative lines (any stored edge) | 4 of 8 | 7 of 8 |
| Complete representative lines (playable edges only) | 4 of 8 | 4 of 8 |

Both files passed SQLite integrity checks, had no dangling edges or tags, and
contained no saved games or analysis. A local bootstrap probe imported the seed
on a fresh profile and replaced the old tree in a copied profile without losing
its synthetic saved PGN. Reopening did not import the same seed twice. This
does not validate the Windows runtime or retention of all user data.

The pilot file from this run had SHA-256
`96ce30309f9b4578ce282d5049990dfe19a1c12ce42c0282e8447f8ad9043bc2`.
It reaches some common defenses the bundled tree does not, but its overall
coverage and depth are too small for a production replacement. Evaluate a
larger, pinned corpus before changing the bundled file.

## Before replacing the shipped seed

- Compare representative opening lines, ECO coverage, and candidate size and depth.
  The comparison script reads both closed databases without modifying them. A
  structural pass is not approval of the training coverage.
- Record the final source, input SHA-256, license, generator commit, explicit
  parameters, and output SHA-256. A changed seed version replaces the
  opening tree on first use; it does not merge the two trees.
- Verify the exact candidate ZIP on a fresh Windows profile and on an upgrade
  from the public version. Check saved games, analysis, settings, and training
  history separately from the available opening positions.
