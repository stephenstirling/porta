<#
  Smoke test for a release build: starts Porta.exe and refuses the build when it doesn't keep running.
  Used by the release workflow before anything is published, and on every pull request.

  Fails when:
    - Porta stops within -Seconds of starting (a crash, or it quit because its window couldn't be built);
    - porta.log gets an "unexpected error" line while it runs (since 0.4.0 such errors are logged and Porta keeps
      running, so a startup crash like 0.3.7-0.3.9's would otherwise pass);
    - "Porta.exe --quit" doesn't close it (Integra closes Porta that way before updating it), or leaves a process behind;
    - Porta doesn't start again by itself after a crash.

  Pass -ZipPath (the release zip; it is unpacked to a temporary folder) or -ExePath.
  Meant for the release runner: on your own PC, close Porta first, and note that the test copy points Porta's
  search link and Explorer entry at itself, like any Porta that starts.
#>
param(
    [string] $ZipPath,
    [string] $ExePath,
    [int] $Seconds = 15
)

$ErrorActionPreference = 'Stop'

if ($ZipPath) {
    $unpacked = Join-Path ([IO.Path]::GetTempPath()) ("porta-smoke-" + [Guid]::NewGuid().ToString('N'))
    Expand-Archive $ZipPath -DestinationPath $unpacked
    $ExePath = (Get-ChildItem $unpacked -Recurse -Filter Porta.exe | Select-Object -First 1).FullName
    if (-not $ExePath) { throw "The zip $ZipPath has no Porta.exe." }
}
if (-not $ExePath -or -not (Test-Path $ExePath)) { throw 'Pass -ZipPath or -ExePath with an existing Porta.exe.' }

# A Porta that is already running would take the start over (one copy only) and this test would measure nothing.
$name = [IO.Path]::GetFileNameWithoutExtension($ExePath)
if (Get-Process $name -ErrorAction SilentlyContinue) { throw "$name is already running. Close it first." }

# Only the lines this run adds count; an older porta.log is left as it is.
$log = Join-Path $env:LOCALAPPDATA 'Porta\porta.log'
$logStart = if (Test-Path $log) { (Get-Item $log).Length } else { 0 }
function New-LogLines {
    if (-not (Test-Path $log)) { return @() }
    $stream = [IO.File]::Open($log, 'Open', 'Read', 'ReadWrite')
    try {
        $start = if ($stream.Length -ge $logStart) { $logStart } else { 0 }   # rolled over to a new file
        $null = $stream.Seek($start, 'Begin')
        $reader = New-Object IO.StreamReader($stream)
        return $reader.ReadToEnd() -split "`r?`n" | Where-Object { $_ }
    }
    finally { $stream.Dispose() }
}
function Fail([string] $why) {
    Write-Host "porta.log during the test:"
    New-LogLines | ForEach-Object { Write-Host "  $_" }
    throw "Smoke test failed: $why"
}

Write-Host "== Starting $ExePath for $Seconds s"
$proc = Start-Process $ExePath -PassThru
$until = (Get-Date).AddSeconds($Seconds)
while ((Get-Date) -lt $until) {
    if ($proc.HasExited) { Fail "Porta stopped $([int]((Get-Date) - $proc.StartTime).TotalSeconds) s after starting (exit code $($proc.ExitCode))." }
    Start-Sleep -Milliseconds 500
}

$lines = New-LogLines
$errors = $lines | Where-Object { $_ -match 'unexpected error' }
if ($errors) { Fail "Porta logged an unexpected error while starting." }
if (-not ($lines | Where-Object { $_ -match 'Porta .* started from' })) { Fail 'Porta kept running but never logged that it started.' }
Write-Host "Still running after $Seconds s, no errors logged."

Write-Host "== Closing it with --quit"
$quit = Start-Process $ExePath -ArgumentList '--quit' -Wait -PassThru -NoNewWindow   # Porta is a windowed exe: "&" wouldn't wait
$quitCode = $quit.ExitCode
if (-not $proc.WaitForExit(10000)) {
    Stop-Process -Id $proc.Id -Force -ErrorAction SilentlyContinue
    Fail "'Porta.exe --quit' didn't close it within 10 s (exit code $quitCode)."
}
# The second Porta.exe, which starts a crashed one again, must be gone too: it would keep files of an updated version in use.
Start-Sleep -Milliseconds 500
if (Get-Process $name -ErrorAction SilentlyContinue) { Fail "a $name process is still running after --quit." }

Write-Host "== Ending it like a crash: it must start again by itself, and --quit must still close it"
Add-Type -Namespace Smoke -Name Native -MemberDefinition '[DllImport("kernel32.dll", SetLastError = true)] public static extern bool TerminateProcess(IntPtr process, uint exitCode);'
$first = Start-Process $ExePath -ArgumentList '--startup' -PassThru
$null = $first.Handle
Start-Sleep 5
if (-not [Smoke.Native]::TerminateProcess($first.Handle, 3221225477)) { Fail 'the crash could not be simulated.' }   # 0xC0000005
Start-Sleep 8
$status = Start-Process $ExePath -ArgumentList '--status' -Wait -PassThru -NoNewWindow
if ($status.ExitCode -ne 0) { Fail 'Porta did not start again after a crash.' }
$null = Start-Process $ExePath -ArgumentList '--quit' -Wait -PassThru -NoNewWindow
Start-Sleep 3
if (Get-Process $name -ErrorAction SilentlyContinue) { Fail "a $name process is still running after the crash and --quit." }
Write-Host "Closed. Smoke test passed."
