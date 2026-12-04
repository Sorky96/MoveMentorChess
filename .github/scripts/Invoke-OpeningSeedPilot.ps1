[CmdletBinding()]
param(
    [Parameter(Mandatory)] [string] $OutputDirectory
)
$ErrorActionPreference = 'Stop'

if (Test-Path -LiteralPath $OutputDirectory) {
    throw 'The pilot output directory must not already exist.'
}

$root = Join-Path $PSScriptRoot '../..'
$work = Join-Path ([System.IO.Path]::GetTempPath()) "opening-seed-pilot-$([guid]::NewGuid())"
New-Item -ItemType Directory -Path $work | Out-Null

try {
    $source = 'https://database.lichess.org/standard/lichess_db_standard_rated_2013-01.pgn.zst'
    $archiveHash = 'aa40b3671fa3cf1072eb182892cd90b0e1e003a4a5943492f64b77e7f3fd1635'
    $pgnHash = '8963b6a1620a0e9c77e5515a0744ec133e86869487188af047bb0a74400dee37'
    $seedVersion = 'lichess-standard-2013-01-supported-lines-pilot'
    $archive = Join-Path $work 'lichess.pgn.zst'
    $pgn = Join-Path $work 'lichess.pgn'
    $seed = Join-Path $work 'opening-seed-pilot.db'
    $baseline = Join-Path $root 'MoveMentorChess.Persistence/OpeningSeed/opening-seed.db'
    $project = Join-Path $root 'MoveMentorChess.OpeningSeedTool/MoveMentorChess.OpeningSeedTool.csproj'
    $compare = Join-Path $root 'MoveMentorChess.OpeningSeedTool/compare_seeds.py'
    $supportedLinesFile = 'MoveMentorChess.OpeningSeedTool/lichess-pilot-supported-lines.json'
    $supportedLines = Join-Path $root $supportedLinesFile
    $generatorLog = Join-Path $work 'generator.log'

    Invoke-WebRequest -Uri $source -OutFile $archive -MaximumRetryCount 3 -RetryIntervalSec 5
    if ((Get-FileHash -LiteralPath $archive -Algorithm SHA256).Hash -ine $archiveHash) {
        throw 'The downloaded corpus does not match the pinned SHA-256.'
    }
    zstd -d $archive -o $pgn
    if ($LASTEXITCODE -ne 0 -or (Get-FileHash -LiteralPath $pgn -Algorithm SHA256).Hash -ine $pgnHash) {
        throw 'The decompressed corpus does not match the pinned SHA-256.'
    }

    $profile = @(
        '--feed-profile', 'production', '--max-full-moves', '10', '--min-distinct-games', '30',
        '--max-moves-per-position', '5', '--min-move-share', '0.05', '--always-keep-main-move', 'true'
    )
    # Ordinary diagnostics can contain player names. Keep the raw log in scratch and
    # expose only numeric totals and the aggregate seed comparison.
    dotnet run --project $project --configuration Release --no-build --no-launch-profile -- `
        --input-file $pgn --output-seed $seed --seed-version $seedVersion --supported-lines $supportedLines @profile *> $generatorLog
    $generatorExit = $LASTEXITCODE
    if ($generatorExit -ne 0 -or -not (Test-Path -LiteralPath $seed -PathType Leaf)) {
        throw "Seed generator did not produce a database (exit code $generatorExit)."
    }

    $counts = [ordered]@{}
    Get-Content -LiteralPath $generatorLog | ForEach-Object {
        if ($_ -cmatch '^(Games processed|Skipped games|Raw positions|Raw edges|Seed positions|Seed edges|Seed tags): ([0-9]+)$') {
            $counts[$Matches[1]] = [int]$Matches[2]
        }
    }
    if ($counts.Count -ne 7 -or ($counts['Games processed'] + $counts['Skipped games']) -ne 121332) {
        throw 'The generator did not account for all 121,332 records in the pinned corpus.'
    }

    $jsonPath = Join-Path $work 'comparison.json'
    python $compare $baseline $seed --require-all-playable > $jsonPath
    if ($LASTEXITCODE -ne 0) {
        throw 'The opening seed comparison failed its structural or playable-route checks.'
    }
    $comparison = Get-Content -LiteralPath $jsonPath -Raw | ConvertFrom-Json
    if ($comparison.candidate.seed_version -cne $seedVersion -or
        $comparison.candidate.positions -ne $counts['Seed positions'] -or
        $comparison.candidate.edges -ne $counts['Seed edges'] -or
        $comparison.candidate.tags -ne $counts['Seed tags']) {
        throw 'The pilot database does not match the generator summary.'
    }

    $head = (git -C $root rev-parse HEAD).Trim()
    if ($LASTEXITCODE -ne 0 -or $head -cnotmatch '^[0-9a-f]{40}$') {
        throw 'Unable to identify the generator commit.'
    }

    New-Item -ItemType Directory -Path $OutputDirectory | Out-Null
    Copy-Item -LiteralPath $seed, $jsonPath -Destination $OutputDirectory
    [ordered] @{
        source = $source
        license = 'CC0-1.0'
        archiveSha256 = $archiveHash
        decompressedPgnSha256 = $pgnHash
        generatorCommit = $head
        generatorProfile = $profile + @('--supported-lines', $supportedLinesFile)
        supportedLinesSha256 = (Get-FileHash -LiteralPath $supportedLines -Algorithm SHA256).Hash.ToLowerInvariant()
        seedVersion = $seedVersion
        seedSha256 = $comparison.candidate.sha256
        generatorCounts = $counts
    } | ConvertTo-Json -Depth 4 | Set-Content -LiteralPath (Join-Path $OutputDirectory 'provenance.json') -Encoding utf8

    $b = $comparison.baseline
    $c = $comparison.candidate
    $bPlayable = @($b.sample_playable_lines.PSObject.Properties.Value | Where-Object { $_.matched -eq $_.total }).Count
    $cPlayable = @($c.sample_playable_lines.PSObject.Properties.Value | Where-Object { $_.matched -eq $_.total }).Count
    $summary = @(
        '## Opening seed pilot (not a release)',
        '',
        "Games processed: $($counts['Games processed']); skipped: $($counts['Skipped games']).",
        "Raw graph: $($counts['Raw positions']) positions and $($counts['Raw edges']) edges.",
        '',
        '| Metric | Bundled baseline | Lichess pilot |',
        '| --- | ---: | ---: |',
        "| Positions | $($b.positions) | $($c.positions) |",
        "| Move edges | $($b.edges) | $($c.edges) |",
        "| ECO codes | $($b.eco_codes) | $($c.eco_codes) |",
        "| Maximum depth (half-moves) | $($b.max_ply) | $($c.max_ply) |",
        "| Complete playable sample lines (of 8) | $bPlayable | $cPlayable |",
        "| Size (bytes) | $($b.bytes) | $($c.bytes) |",
        '',
        'Both files passed SQLite and graph-structure checks. See the artifact for opening lines, checksums, and generation parameters.'
    )
    $summary | Write-Output
    if ($env:GITHUB_STEP_SUMMARY) {
        $summary | Add-Content -LiteralPath $env:GITHUB_STEP_SUMMARY -Encoding utf8
    }
}
finally {
    try {
        Remove-Item -LiteralPath $work -Recurse -Force -ErrorAction Stop
    }
    catch {
        Write-Warning "Could not remove temporary pilot directory '$work': $_"
    }
}
