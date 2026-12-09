# Jellyfin-Steuerung: start | stop | restart
# Funktioniert mit Jellyfin als Windows-Dienst ODER als Programm (wie von der Jellyfin Tray App gestartet).
# restart raeumt zusaetzlich alte SmartSearch-Plugin-Ordner auf (behaelt nur die neueste Version).
param([ValidateSet('start','stop','restart')][string]$Action = 'restart')

$ErrorActionPreference = 'Continue'
$log = Join-Path $PSScriptRoot 'jellyfin-control.log'
function Log($msg) { "$(Get-Date -Format 'yyyy-MM-dd HH:mm:ss')  $msg" | Out-File -FilePath $log -Append -Encoding utf8 }

$exe     = Join-Path $env:ProgramFiles 'Jellyfin\Server\jellyfin.exe'
$dataDir = Join-Path $env:ProgramData 'Jellyfin\Server'
$plugins = Join-Path $dataDir 'plugins'
$svc     = Get-Service | Where-Object { $_.Name -like 'Jellyfin*' -or $_.DisplayName -like 'Jellyfin*' } | Select-Object -First 1

function Get-JellyfinProcess { Get-Process -Name 'jellyfin' -ErrorAction SilentlyContinue }

function Stop-Jellyfin {
    if ($svc) {
        if ($svc.Status -ne 'Stopped') { Stop-Service -Name $svc.Name -Force; $svc.WaitForStatus('Stopped', [TimeSpan]::FromSeconds(60)) }
    }
    $p = Get-JellyfinProcess
    if ($p) {
        $p | Stop-Process -Force
        $p | Wait-Process -Timeout 30 -ErrorAction SilentlyContinue
    }
    Start-Sleep -Seconds 2   # Windows Zeit geben, die Plugin-DLLs freizugeben
    Log "Gestoppt."
}

function Start-Jellyfin {
    if (Get-JellyfinProcess) { Log "Laeuft bereits."; return }
    if ($svc) {
        Start-Service -Name $svc.Name
        $svc.WaitForStatus('Running', [TimeSpan]::FromSeconds(60))
    } else {
        if (-not (Test-Path $exe)) { Log "FEHLER: $exe nicht gefunden."; return }
        Start-Process -FilePath $exe -ArgumentList @('--datadir', "`"$dataDir`"") -WorkingDirectory (Split-Path $exe) -WindowStyle Hidden
    }
    Log "Gestartet."
}

function Remove-OldSmartSearch {
    # Ordner unter dem alten Namen (Hashtag Search, bis 1.9.9.3) immer entfernen - sonst laeuft das Plugin doppelt.
    foreach ($old in @(Get-ChildItem -Path $plugins -Directory -Filter 'HashtagSearch_*' -ErrorAction SilentlyContinue)) {
        try { Remove-Item -Path $old.FullName -Recurse -Force -ErrorAction Stop; Log "Geloescht (alter Name): $($old.Name)" }
        catch { Log "Konnte nicht loeschen: $($old.Name) - $($_.Exception.Message)" }
    }
    $dirs = @(Get-ChildItem -Path $plugins -Directory -Filter 'SmartSearch_*' -ErrorAction SilentlyContinue)
    if ($dirs.Count -le 1) { Log "Keine alten SmartSearch-Ordner."; return }
    $sorted = $dirs | Sort-Object { try { [version]($_.Name -replace '^SmartSearch_', '') } catch { [version]'0.0' } } -Descending
    foreach ($d in ($sorted | Select-Object -Skip 1)) {
        try { Remove-Item -Path $d.FullName -Recurse -Force -ErrorAction Stop; Log "Geloescht: $($d.Name)" }
        catch { Log "Konnte nicht loeschen: $($d.Name) - $($_.Exception.Message)" }
    }
    Log "Behalten: $(($sorted | Select-Object -First 1).Name)"
}

Log "Aktion '$Action' ($(if ($svc) { "Dienst $($svc.Name)" } else { 'Programm-Modus' }))"
switch ($Action) {
    'start'   { Start-Jellyfin }
    'stop'    { Stop-Jellyfin }
    'restart' { Stop-Jellyfin; Remove-OldSmartSearch; Start-Jellyfin }
}
