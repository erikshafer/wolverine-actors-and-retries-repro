<#
.SYNOPSIS
  Runs the four Wolverine reproductions. Docker must be running, except for MultipliedRetries.

.EXAMPLE
  ./run.ps1
  ./run.ps1 -Repro OnCommitFailed,MultipliedRetries
  ./run.ps1 -WolverineVersion 7.4.0 -MartenVersion 10.6.0
#>
param(
    [string[]] $Repro = @('OnCommitFailed', 'MultipliedRetries', 'ShareClockReminders', 'ResetReminders'),
    [string] $WolverineVersion = '7.3.0',
    [string] $MartenVersion = '10.5.0',
    [string] $BobcatVersion = '1.5.2'
)

$ErrorActionPreference = 'Stop'
$env:DOTNET_CLI_TELEMETRY_OPTOUT = '1'
$env:DOTNET_NOLOGO = '1'
Set-Location $PSScriptRoot

$lookFor = @{
    OnCommitFailed      = 'it_runs_on_an_ordinary_handler passes. The document saga, the event-sourced saga and the event-sourced actor fail.'
    MultipliedRetries   = 'posting_to_an_endpoint_that_relays_runs_it_3_times fails, because the handler ran 9 times. The other two pass.'
    ShareClockReminders = 'The test whose host calls ShareClock() fails. The one whose host registers the clock itself passes.'
    ResetReminders      = 'Both fail. On Wolverine''s main branch, only the one for ResetAsync() fails.'
}

# A list passed through pwsh -File arrives as one comma-separated string
$Repro = $Repro | ForEach-Object { $_ -split ',' } | Where-Object { $_ }
foreach ($name in $Repro) {
    if (-not $lookFor.ContainsKey($name)) { throw "Unknown repro '$name'. Use $($lookFor.Keys -join ', ')." }
}

$props = @("-p:WolverineVersion=$WolverineVersion", "-p:MartenVersion=$MartenVersion", "-p:BobcatVersion=$BobcatVersion")

foreach ($name in $Repro) {
    Write-Host ''
    Write-Host "=== $name (WolverineFx $WolverineVersion, Marten $MartenVersion, Bobcat $BobcatVersion)" -ForegroundColor Cyan

    dotnet build "src/$name" -c Release @props -v q
    if ($LASTEXITCODE -ne 0) { throw "The build of $name failed." }

    dotnet run --project "src/$name" -c Release --no-build @props -- --show-test-results all --progress off
    $exit = $LASTEXITCODE

    Write-Host ''
    Write-Host "$name exited $exit." -ForegroundColor Cyan
    Write-Host "What to look for, on 7.3.0:" -ForegroundColor Yellow
    Write-Host "  $($lookFor[$name])" -ForegroundColor Yellow
    Write-Host '  Once fixed, every test passes.' -ForegroundColor Yellow
}
