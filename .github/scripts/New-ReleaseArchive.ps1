[CmdletBinding()]
param(
    [Parameter(Mandatory)] [string] $PublishDirectory,
    [Parameter(Mandatory)] [string] $OutputDirectory,
    [Parameter(Mandatory)] [string] $Label,
    [Parameter(Mandatory)] [string] $Version,
    [Parameter(Mandatory)] [ValidatePattern('^[0-9a-f]{40}$')] [string] $Commit,
    [Parameter(Mandatory)] [ValidateSet('self-contained', 'framework-dependent')] [string] $Mode,
    [Parameter(Mandatory)] [string] $LicensePath
)
$ErrorActionPreference = 'Stop'

if ($Label -cnotmatch '^[a-zA-Z0-9.-]+$' -or $Version -cnotmatch '^[a-zA-Z0-9.-]+$') {
    throw 'The package label and version must contain only letters, digits, dots, and hyphens.'
}

$required = @(
    'MoveMentorChess.App.exe',
    'MoveMentorChess.App.runtimeconfig.json',
    'OpeningSeed/opening-seed.db',
    'Images/wK.png',
    'Images/bK.png'
)
if ($Mode -eq 'self-contained') {
    $required += 'hostfxr.dll', 'coreclr.dll'
}
foreach ($relativePath in $required) {
    $path = Join-Path $PublishDirectory $relativePath
    if (-not (Test-Path -LiteralPath $path -PathType Leaf) -or (Get-Item -LiteralPath $path).Length -eq 0) {
        throw "Missing or empty publish output: $relativePath"
    }
}

Copy-Item -LiteralPath $LicensePath -Destination (Join-Path $PublishDirectory 'LICENSE.txt')
[ordered] @{
    version = $Version
    label = $Label
    commit = $Commit
    runtimeIdentifier = 'win-x64'
    publishMode = $Mode
} | ConvertTo-Json | Set-Content -LiteralPath (Join-Path $PublishDirectory 'build-info.json') -Encoding utf8

New-Item -ItemType Directory -Force -Path $OutputDirectory | Out-Null
$zipName = "MoveMentorChess-$Label-win-x64-$Mode.zip"
$zipPath = Join-Path $OutputDirectory $zipName
Compress-Archive -Path (Join-Path $PublishDirectory '*') -DestinationPath $zipPath
$hash = (Get-FileHash -LiteralPath $zipPath -Algorithm SHA256).Hash.ToLowerInvariant()
"$hash  $zipName" | Set-Content -LiteralPath "$zipPath.sha256" -Encoding ascii
