<#
.SYNOPSIS
Installs the Rugby Junction Train Tracker ConsoleApp on a beacon PC.

.DESCRIPTION
Downloads RugbyJunctionTrainTracker.exe from the update location, checks it
against the SHA-256 in version.txt, and installs it in C:\TrainTracker\ConsoleApp.
The account that runs it gets write access to that folder, so the program can
update itself when it starts. The .NET 10 runtime is installed first if it is
missing.

The program is not started at logon by this script; the beacon PC's Startup task
starts it. If the program was running for the account, it is stopped and started
again on that account's desktop.

Shortcuts of an earlier ClickOnce install are removed from the account's Start
menu and desktop, so nothing starts that copy. Its settings are kept and used,
because both keep them in the account's %LOCALAPPDATA%\RugbyJunctionTrainTracker.

Configure it with RugbyJunctionTrainTracker.exe --configure, or with Ctrl+U while
it runs. Run this script from an elevated PowerShell. Running it again reinstalls
the program and keeps the settings.

.PARAMETER User
The account that runs the program.

.EXAMPLE
Install.cmd
Double-click Install.cmd in the same folder; it requests administrator rights.

.EXAMPLE
powershell -ExecutionPolicy Bypass -File Install.ps1 -User 'Rugby Junction'
#>
param(
    [string]$User = 'Rugby Junction',
    [string]$InstallDir = 'C:\TrainTracker\ConsoleApp',
    [string]$BaseUrl = 'https://assets.rugbyjunction.us/software/consoleapp/'
)

$ErrorActionPreference = 'Stop'
$ProgressPreference = 'SilentlyContinue'
$ExeName = 'RugbyJunctionTrainTracker.exe'
$ProcessName = 'RugbyJunctionTrainTracker'
if (-not $BaseUrl.EndsWith('/')) { $BaseUrl += '/' }
$account = if ($User -match '\\') { $User } else { "$env:COMPUTERNAME\$User" }
$userName = $account.Split('\')[-1]

$admin = ([Security.Principal.WindowsPrincipal][Security.Principal.WindowsIdentity]::GetCurrent()).IsInRole(
    [Security.Principal.WindowsBuiltInRole]::Administrator)
if (-not $admin) { throw 'Run this script from an elevated (Run as administrator) PowerShell.' }

try { $sid = (New-Object Security.Principal.NTAccount($account)).Translate([Security.Principal.SecurityIdentifier]).Value }
catch { throw "The account '$account' does not exist on this computer." }

[Net.ServicePointManager]::SecurityProtocol = [Net.ServicePointManager]::SecurityProtocol -bor [Net.SecurityProtocolType]::Tls12

function Get-ReleaseFile([string]$Url, [string]$OutFile) {
    try {
        if ($OutFile) { Invoke-WebRequest -UseBasicParsing -Uri $Url -OutFile $OutFile | Out-Null; return }
        $content = (Invoke-WebRequest -UseBasicParsing -Uri $Url).Content
        if ($content -is [byte[]]) { $content = [Text.Encoding]::UTF8.GetString($content) }
        return $content
    }
    catch {
        $status = $_.Exception.Response.StatusCode.value__
        if ($status) { throw "Cannot download $Url (HTTP $status)." }
        throw "Cannot download $Url ($($_.Exception.Message))."
    }
}

# The account's desktop, if it is signed in.
function Test-SignedIn {
    @(Get-Process -Name explorer -IncludeUserName -ErrorAction SilentlyContinue |
        Where-Object { $_.UserName -ieq $account }).Count -gt 0
}

$staging = Join-Path ([IO.Path]::GetTempPath()) ('RJTT-' + [guid]::NewGuid())
New-Item -ItemType Directory -Path $staging | Out-Null
try {
    # Download and check everything before changing this computer.
    Write-Host "Downloading from $BaseUrl"
    $manifest = Get-ReleaseFile ($BaseUrl + 'version.txt')
    $version = [regex]::Match($manifest, '(?m)^\s*version\s*=\s*(\S+)').Groups[1].Value
    $sha256 = [regex]::Match($manifest, '(?m)^\s*sha256\s*=\s*([0-9A-Fa-f]{64})').Groups[1].Value
    if (-not $version -or -not $sha256) { throw 'version.txt is missing version or sha256.' }
    $newExe = Join-Path $staging $ExeName
    Get-ReleaseFile ($BaseUrl + $ExeName) $newExe
    if ((Get-FileHash -Algorithm SHA256 $newExe).Hash -ne $sha256.ToUpper()) {
        throw "$ExeName does not match the SHA-256 in version.txt."
    }

    # .NET 10 runtime, which the program needs.
    $dotnetKey = 'HKLM:\SOFTWARE\dotnet\Setup\InstalledVersions\x64\sharedfx\Microsoft.NETCore.App'
    if (-not ((Test-Path $dotnetKey) -and ((Get-Item $dotnetKey).GetValueNames() -like '10.*'))) {
        Write-Host 'Installing the .NET 10 runtime.'
        $setup = Join-Path $staging 'dotnet-runtime.exe'
        Get-ReleaseFile 'https://aka.ms/dotnet/10.0/dotnet-runtime-win-x64.exe' $setup
        $process = Start-Process -FilePath $setup -ArgumentList '/install', '/quiet', '/norestart' -Wait -PassThru
        if ($process.ExitCode -notin 0, 3010) { throw ".NET runtime setup failed with exit code $($process.ExitCode)." }
    }

    # Stop the program, this version or a ClickOnce copy, noting whether it was running.
    $running = @(Get-Process -Name $ProcessName -ErrorAction SilentlyContinue)
    if ($running) {
        $running | Stop-Process -Force
        # Wait for it to exit, so Windows lets go of its exe.
        $running | Wait-Process -Timeout 30 -ErrorAction SilentlyContinue
        Write-Host "Stopped the running ConsoleApp."
    }

    # Install. The account needs write access so the program can replace itself when it updates.
    New-Item -ItemType Directory -Force -Path $InstallDir | Out-Null
    & icacls.exe $InstallDir /grant "${account}:(OI)(CI)M" /Q | Out-Null
    if ($LASTEXITCODE -ne 0) { throw "Cannot give $account write access to $InstallDir." }
    $exe = Join-Path $InstallDir $ExeName
    # Windows can keep the old exe open for a few seconds after the program exits, for
    # example while an antivirus scans it, so the copy is retried for up to 30 seconds.
    for ($attempt = 1; ; $attempt++) {
        try { Copy-Item -Force $newExe $exe; break }
        catch [System.IO.IOException] {
            if ($attempt -ge 15) { throw "Cannot replace $exe, which is still in use: $($_.Exception.Message)" }
            Start-Sleep -Seconds 2
        }
    }
    Remove-Item -Force -ErrorAction SilentlyContinue "$exe.old", "$exe.new"
    Write-Host "Installed version $version in $InstallDir"

    # Remove the shortcuts of a ClickOnce install, so only this copy is started.
    $profileDir = (Get-ItemProperty -LiteralPath "HKLM:\SOFTWARE\Microsoft\Windows NT\CurrentVersion\ProfileList\$sid" -ErrorAction SilentlyContinue).ProfileImagePath
    if ($profileDir) {
        $folders = @(
            Join-Path $profileDir 'AppData\Roaming\Microsoft\Windows\Start Menu\Programs'
            Join-Path $profileDir 'Desktop'
        )
        foreach ($folder in $folders | Where-Object { Test-Path -LiteralPath $_ }) {
            Get-ChildItem -LiteralPath $folder -Recurse -File -Filter 'RugbyJunctionTrainTracker*.appref-ms' -ErrorAction SilentlyContinue | ForEach-Object {
                Remove-Item -LiteralPath $_.FullName -Force
                Write-Host "Removed the ClickOnce shortcut $($_.FullName)"
            }
        }
    }

    # Start it again on the account's desktop if it was running. A task that runs as the account starts
    # it through Explorer, so the program is not a child of the task and keeps running after the task is
    # removed.
    if ($running -and (Test-SignedIn)) {
        $taskPath = '\TrainTracker\'
        $taskName = 'Start ConsoleApp after install'
        $action = New-ScheduledTaskAction -Execute (Join-Path $env:SystemRoot 'explorer.exe') -Argument "`"$exe`""
        $principal = New-ScheduledTaskPrincipal -UserId $account -LogonType Interactive -RunLevel Limited
        Register-ScheduledTask -Force -TaskPath $taskPath -TaskName $taskName -Action $action -Principal $principal | Out-Null
        try {
            Start-ScheduledTask -TaskPath $taskPath -TaskName $taskName
            $started = $false
            for ($i = 0; $i -lt 30 -and -not $started; $i++) {
                Start-Sleep -Seconds 1
                $started = [bool](Get-Process -Name $ProcessName -ErrorAction SilentlyContinue)
            }
            if ($started) { Write-Host "Started the ConsoleApp on the desktop of $userName." }
            else { Write-Warning "The ConsoleApp did not start. It starts at the next sign-in of $userName." }
        }
        finally {
            Unregister-ScheduledTask -TaskPath $taskPath -TaskName $taskName -Confirm:$false
        }
    }
    elseif (-not $running) {
        Write-Host "The ConsoleApp starts at the next sign-in of $userName."
    }
}
finally {
    Remove-Item -Recurse -Force -ErrorAction SilentlyContinue $staging
}
