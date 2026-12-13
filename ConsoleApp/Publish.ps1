<#
.SYNOPSIS
Builds a release of the ConsoleApp for the assets site.

.DESCRIPTION
Numbers the release from the VERSION file and the version published at the
update location: the VERSION number itself if nothing newer is published yet,
otherwise one more than the higher of the two. Writes the number to VERSION, runs
the Services tests, and publishes the ConsoleApp as one exe that needs the .NET 10
runtime. If any step fails, VERSION is restored.

The files to upload are written to ConsoleApp\bin\Release\upload:
RugbyJunctionTrainTracker.exe, version.txt, Install.ps1, Install.cmd, and
web.config. Upload them to https://assets.rugbyjunction.us/software/consoleapp/,
uploading the exe before version.txt, because beacon PCs update themselves when
version.txt names a newer version.

.PARAMETER Minor
Raises the middle number and resets the last number to 0 (for example, 1.2.7 to 1.3.0).

.PARAMETER Major
Raises the first number and resets the others to 0 (for example, 1.4.2 to 2.0.0).

.EXAMPLE
pwsh ConsoleApp\Publish.ps1
#>
param([switch]$Minor, [switch]$Major)

$ErrorActionPreference = 'Stop'
$root = $PSScriptRoot
$repo = Split-Path -Parent $root
$versionFile = Join-Path $root 'VERSION'
$updateUrl = 'https://assets.rugbyjunction.us/software/consoleapp/version.txt'
$exeName = 'RugbyJunctionTrainTracker.exe'
$out = Join-Path $root 'bin\Release\upload'

$local = [version](Get-Content $versionFile -TotalCount 1).Trim()
$published = $null
try {
    [Net.ServicePointManager]::SecurityProtocol = [Net.ServicePointManager]::SecurityProtocol -bor [Net.SecurityProtocolType]::Tls12
    $text = (Invoke-WebRequest -UseBasicParsing -TimeoutSec 15 -Uri $updateUrl).Content
    if ($text -is [byte[]]) { $text = [Text.Encoding]::UTF8.GetString($text) }
    $m = [regex]::Match($text, '(?m)^\s*version\s*=\s*(\d+\.\d+\.\d+)')
    if ($m.Success) { $published = [version]$m.Groups[1].Value; Write-Host "Published version: $published" }
}
catch {
    $status = $_.Exception.Response.StatusCode.value__
    if ($status -eq 404) { Write-Host 'Nothing is published yet.' }
    else { throw "Cannot read the published version ($($_.Exception.Message)). Publish again when the assets site answers." }
}

if (-not $published -or $local -gt $published) {
    $current = $local
    $next = if ($Major) { [version]::new($current.Major + 1, 0, 0) } elseif ($Minor) { [version]::new($current.Major, $current.Minor + 1, 0) } else { $current }
}
else {
    $current = $published
    $next = if ($Major) { [version]::new($current.Major + 1, 0, 0) }
    elseif ($Minor) { [version]::new($current.Major, $current.Minor + 1, 0) }
    else { [version]::new($current.Major, $current.Minor, $current.Build + 1) }
}
Write-Host "Building version $next"
Set-Content -Path $versionFile -Value "$next"

$staging = Join-Path ([IO.Path]::GetTempPath()) ('RJTT-publish-' + [guid]::NewGuid())
try {
    & dotnet test (Join-Path $repo 'Services.UnitTests\Services.UnitTests.csproj') -c Release
    if ($LASTEXITCODE -ne 0) { throw 'The Services tests failed.' }

    & dotnet publish (Join-Path $root 'ConsoleApp.csproj') -c Release -r win-x64 --self-contained false `
        -p:PublishSingleFile=true -p:DebugType=embedded -o $staging
    if ($LASTEXITCODE -ne 0) { throw 'Publish failed.' }

    $built = & (Join-Path $staging $exeName) --version
    if ($LASTEXITCODE -ne 0 -or "$built".Trim() -ne "$next") { throw "The published exe reports version '$built', not $next." }

    if (Test-Path $out) { Remove-Item -Recurse -Force $out }
    New-Item -ItemType Directory -Path $out | Out-Null
    Copy-Item (Join-Path $staging $exeName) $out
    Copy-Item (Join-Path $root 'deploy\*') $out
    $hash = (Get-FileHash -Algorithm SHA256 (Join-Path $out $exeName)).Hash.ToLowerInvariant()
    [IO.File]::WriteAllText((Join-Path $out 'version.txt'), "version = $next`nsha256 = $hash`n")
}
catch {
    Set-Content -Path $versionFile -Value "$local"
    throw "$($_.Exception.Message) VERSION restored to $local."
}
finally {
    Remove-Item -Recurse -Force -ErrorAction SilentlyContinue $staging
}

Write-Host ''
Write-Host "Version $next is ready in $out"
Write-Host 'Upload every file in that folder to https://assets.rugbyjunction.us/software/consoleapp/,'
Write-Host "uploading $exeName before version.txt."
