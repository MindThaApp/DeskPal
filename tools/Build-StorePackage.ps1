#requires -Version 7
<#
.SYNOPSIS
    Builds the unsigned Microsoft Store upload for Desk Pal (x64, or x64 + ARM64 in a bundle with -Arch both).

.DESCRIPTION
    dotnet build with -p:DeskPalStore=true produces an MSIX from src/DeskPal/Package.appxmanifest (Partner Center
    identity). The Store signs the package on ingestion, so it is not signed here, and nothing is installed.

    Output in builds/store/<version>/: DeskPal_<version>_<arch>.msix per architecture and the .msixupload to upload
    (with -Arch both, DeskPal_<version>_x64_arm64.msixbundle inside DeskPal_<version>_x64_arm64.msixupload).
    Refuses to run when an output file already exists; move it away first.
#>
[CmdletBinding()]
param(
    [string]$Configuration = 'Release',
    [ValidateSet('x64', 'both')][string]$Arch = 'x64',
    [string]$OutputDir = '',
    [switch]$DryRun
)

$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent $PSScriptRoot
$manifestPath = Join-Path $root 'src\DeskPal\Package.appxmanifest'
$csprojPath = Join-Path $root 'src\DeskPal\DeskPal.csproj'
$manifest = [xml](Get-Content -LiteralPath $manifestPath -Raw)
$csproj = [xml](Get-Content -LiteralPath $csprojPath -Raw)
$version = $manifest.Package.Identity.Version
$csprojVersion = ($csproj.Project.PropertyGroup.Version | Where-Object { $_ } | Select-Object -First 1)
if (-not $csprojVersion -or ($csprojVersion + '.0') -ne $version) {
    throw "Version mismatch: DeskPal.csproj ($csprojVersion) vs Package.appxmanifest ($version)."
}
$strings = @(Get-ChildItem -LiteralPath (Join-Path $root 'src\DeskPal\Strings') -Filter 'Resources.resw' -Recurse)
if ($strings.Count -lt 20) {
    throw "Expected at least 20 Resources.resw locale files, found $($strings.Count)."
}
$requiredStoreAssetPrefixes = @(
    'StoreLogo', 'Square150x150Logo', 'Square44x44Logo',
    'Wide310x150Logo', 'Square71x71Logo', 'Square310x310Logo', 'SplashScreen'
)
$storeAssetDir = Join-Path $root 'src\DeskPal\Assets\Store'
foreach ($prefix in $requiredStoreAssetPrefixes) {
    $matches = @(Get-ChildItem -LiteralPath $storeAssetDir -Filter "$prefix*.png" -ErrorAction SilentlyContinue)
    if ($matches.Count -eq 0) { throw "Missing required Store asset for ${prefix}: $storeAssetDir" }
}
$out = if ([string]::IsNullOrWhiteSpace($OutputDir)) { Join-Path $root "builds\store\$version" } else { $OutputDir }
$archs = @(if ($Arch -eq 'both') { 'x64'; 'ARM64' } else { 'x64' })
$tag = if ($Arch -eq 'both') { 'x64_arm64' } else { 'x64' }
if ($DryRun) {
    Write-Host "DryRun OK: Version=$version Config=$Configuration Arch=$($archs -join ',') Locales=$($strings.Count) OutputDir=$out" -ForegroundColor Cyan
    return
}
$msixFiles = @($archs | ForEach-Object { Join-Path $out "DeskPal_${version}_$($_.ToLowerInvariant()).msix" })
$bundleFinal = Join-Path $out "DeskPal_${version}_$tag.msixbundle"
$uploadFinal = Join-Path $out "DeskPal_${version}_$tag.msixupload"
foreach ($f in $msixFiles + $bundleFinal + $uploadFinal) { if (Test-Path -LiteralPath $f) { throw "$f already exists; move it away first." } }
New-Item -ItemType Directory -Force $out | Out-Null

$work = Join-Path ([System.IO.Path]::GetTempPath()) ('dp-store-' + [guid]::NewGuid().ToString('N'))
try {
    Add-Type -AssemblyName System.IO.Compression.FileSystem
    for ($i = 0; $i -lt $archs.Count; $i++) {
        $plat = $archs[$i]
        $rid = if ($plat -eq 'ARM64') { 'win-arm64' } else { 'win-x64' }
        & dotnet build $csprojPath -c $Configuration -r $rid "-p:Platform=$plat" '-p:Platforms=x64%3BARM64' `
            -p:DeskPalStore=true -p:NoPdb=true -p:GenerateAppxPackageOnBuild=true "-p:AppxPackageDir=$work\$plat\" -v q -nologo
        if ($LASTEXITCODE -ne 0) { throw "dotnet build failed for $plat ($LASTEXITCODE)" }
        $msix = Get-ChildItem -LiteralPath "$work\$plat" -Recurse -Filter *.msix | Select-Object -First 1
        if (-not $msix) { throw "No .msix produced for $plat" }
        Copy-Item -LiteralPath $msix.FullName -Destination $msixFiles[$i]
        $zip = [System.IO.Compression.ZipFile]::OpenRead($msixFiles[$i])
        try {
            $reader = [System.IO.StreamReader]::new($zip.GetEntry('AppxManifest.xml').Open())
            $xml = [xml]$reader.ReadToEnd(); $reader.Dispose()
            $pdbEntries = @($zip.Entries | Where-Object { $_.FullName -match '\.(pdb|appxsym)$' })
            if ($pdbEntries.Count -gt 0) {
                throw "Package contains unexpected symbol files: $($pdbEntries.FullName -join ', ')"
            }
            $dotLeak = '\.' + 'cla' + 'ude'
            $leakRegex = $dotLeak + '|\.worktrees|' + [regex]::Escape($root) + '|' + [regex]::Escape($env:USERPROFILE)
            $leakEntries = @($zip.Entries | Where-Object { $_.FullName -match $leakRegex })
            if ($leakEntries.Count -gt 0) {
                throw "Package contains unexpected path leaks: $($leakEntries.FullName -join ', ')"
            }
        }
        finally { $zip.Dispose() }
        $id = $xml.Package.Identity
        Write-Host "Package: Name=$($id.Name) Version=$($id.Version) Arch=$($id.ProcessorArchitecture)" -ForegroundColor Green
    }

    $upload = $msixFiles
    if ($archs.Count -gt 1) {
        $makeAppx = Get-ChildItem "${env:ProgramFiles(x86)}\Windows Kits\10\bin\*\x64\makeappx.exe" | Sort-Object FullName -Descending | Select-Object -First 1
        if (-not $makeAppx) { throw 'makeappx.exe (Windows SDK) is needed for the bundle.' }
        $bundleSrc = Join-Path $work 'bundle-src'
        New-Item -ItemType Directory -Force $bundleSrc | Out-Null
        $msixFiles | ForEach-Object { Copy-Item -LiteralPath $_ -Destination $bundleSrc }
        & $makeAppx.FullName bundle /d $bundleSrc /p $bundleFinal /bv $version | Out-Null
        if ($LASTEXITCODE -ne 0) { throw "makeappx bundle failed ($LASTEXITCODE)" }
        $upload = @($bundleFinal)
    }

    # The .msixupload is a zip holding the package (or the bundle).
    $tmpZip = Join-Path $work 'upload.zip'
    Compress-Archive -LiteralPath $upload -DestinationPath $tmpZip
    Copy-Item -LiteralPath $tmpZip -Destination $uploadFinal
    Get-ChildItem -LiteralPath $out -File | ForEach-Object { Write-Host ("  {0} ({1:N1} MB)" -f $_.Name, ($_.Length / 1MB)) }
}
finally {
    if (Test-Path -LiteralPath $work) { Remove-Item -LiteralPath $work -Recurse -Force -ErrorAction SilentlyContinue }
}
