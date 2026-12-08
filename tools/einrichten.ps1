# Legt drei geplante Aufgaben (Jellyfin\start, \stop, \restart) mit Admin-Rechten an.
$ErrorActionPreference = 'Stop'
$script = Join-Path $PSScriptRoot 'jellyfin-control.ps1'
$user = [System.Security.Principal.WindowsIdentity]::GetCurrent().Name
$principal = New-ScheduledTaskPrincipal -UserId $user -LogonType Interactive -RunLevel Highest
$settings = New-ScheduledTaskSettingsSet -AllowStartIfOnBatteries -DontStopIfGoingOnBatteries -ExecutionTimeLimit (New-TimeSpan -Minutes 5)
foreach ($a in 'start', 'stop', 'restart') {
    $action = New-ScheduledTaskAction -Execute 'powershell.exe' `
        -Argument ('-NoProfile -ExecutionPolicy Bypass -WindowStyle Hidden -File "{0}" -Action {1}' -f $script, $a)
    Register-ScheduledTask -TaskPath '\Jellyfin\' -TaskName $a -Action $action -Principal $principal -Settings $settings -Force | Out-Null
    Write-Host "Aufgabe Jellyfin\$a angelegt."
}
Write-Host ''
Write-Host 'Fertig. Ab jetzt reichen: "Jellyfin starten.bat", "Jellyfin stoppen.bat", "Jellyfin neu starten.bat".'
