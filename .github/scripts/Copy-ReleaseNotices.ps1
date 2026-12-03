[CmdletBinding()]
param(
    [Parameter(Mandatory)] [string] $PublishDirectory,
    [Parameter(Mandatory)] [string] $NuGetPackageDirectory,
    [Parameter(Mandatory)] [ValidateSet('self-contained', 'framework-dependent')] [string] $Mode
)
$ErrorActionPreference = 'Stop'

$repository = Join-Path $PSScriptRoot '../..'
$destination = Join-Path $PublishDirectory 'LICENSES'
$depsPath = Join-Path $PublishDirectory 'MoveMentorChess.App.deps.json'
$dependencies = (Get-Content -LiteralPath $depsPath -Raw | ConvertFrom-Json -AsHashtable).libraries

$noticeIndex = Get-Item -LiteralPath (Join-Path $repository 'THIRD-PARTY-NOTICES.md')
if ($noticeIndex.Length -eq 0) {
    throw 'The third-party notice index is empty.'
}
Copy-Item -LiteralPath $noticeIndex.FullName -Destination $PublishDirectory
New-Item -ItemType Directory -Force -Path $destination | Out-Null
$staticLicenses = 'Apache-2.0.txt', 'Avalonia.txt', 'Inter-OFL.txt', 'InteropDotNet.txt', 'Leptonica.txt', 'MicroCom.txt', 'Tmds.DBus.txt'
foreach ($file in $staticLicenses) {
    $notice = Get-Item -LiteralPath (Join-Path $repository 'LICENSES' $file)
    if ($notice.Length -eq 0) {
        throw "Empty release license: $file"
    }

    Copy-Item -LiteralPath $notice.FullName -Destination $destination
}

# Copy the notices from the exact packages used by the published application.
# The runtime pack entries carry a runtimepack. prefix in the deps manifest.
$requiredPackages = [ordered] @{
    'Avalonia.Angle.Windows.Natives' = @('LICENSE')
    'SkiaSharp' = @('LICENSE.txt')
    'SkiaSharp.NativeAssets.Win32' = @('LICENSE.txt', 'THIRD-PARTY-NOTICES.txt')
    'HarfBuzzSharp' = @('LICENSE.txt')
    'HarfBuzzSharp.NativeAssets.Win32' = @('LICENSE.txt', 'THIRD-PARTY-NOTICES.txt')
}
if ($Mode -eq 'self-contained') {
    $requiredPackages['runtimepack.Microsoft.NETCore.App.Runtime.win-x64'] = @('LICENSE.TXT', 'THIRD-PARTY-NOTICES.TXT')
    $requiredPackages['runtimepack.Microsoft.WindowsDesktop.App.Runtime.win-x64'] = @('LICENSE')
}

foreach ($id in $requiredPackages.Keys) {
    $matching = @($dependencies.Keys | Where-Object { $_.StartsWith("$id/", [StringComparison]::OrdinalIgnoreCase) })
    if ($matching.Count -ne 1) {
        throw "Expected one resolved package for release notices: $id"
    }

    $package, $version = $matching[0] -split '/', 2
    $package = $package -replace '^runtimepack\.', ''
    if ($version -cnotmatch '^[A-Za-z0-9][A-Za-z0-9.+-]*$') {
        throw "Unexpected version for release notices: $id"
    }

    $source = Join-Path $NuGetPackageDirectory $package.ToLowerInvariant() $version.ToLowerInvariant()
    $packageDestination = Join-Path $destination "$package-$version"
    New-Item -ItemType Directory -Force -Path $packageDestination | Out-Null

    $noticeFiles = @(Get-ChildItem -LiteralPath $source -File | Where-Object {
        $_.Name -match '^(LICENSE|THIRD-PARTY-NOTICES)(\.txt)?$' -and $_.Length -gt 0
    })
    foreach ($requiredFile in $requiredPackages[$id]) {
        if ($requiredFile -notin $noticeFiles.Name) {
            throw "Missing or empty release notice: $package/$version/$requiredFile"
        }
    }

    $noticeFiles | Copy-Item -Destination $packageDestination
}
