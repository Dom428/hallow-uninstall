# Hallow Uninstall's own uninstaller (run from Windows Settings > Apps, or directly).
# Your history and registry backups are kept unless you say so - they're what "Restore registry backup" uses.
$dest = Join-Path $env:LOCALAPPDATA 'Programs\Hallow Uninstall'
Add-Type -AssemblyName System.Windows.Forms
$keep = [System.Windows.Forms.MessageBox]::Show("Uninstall Hallow Uninstall?`n`nKeep its history and registry backups (in %LOCALAPPDATA%\HallowUninstall) so you can still restore what it removed?`n`nYes = keep them, No = remove them too.", 'Uninstall Hallow Uninstall', 'YesNoCancel', 'Question')
if ($keep -eq 'Cancel') { return }
$exe = Join-Path $dest 'HallowUninstall.exe'
if ((Get-Process HallowUninstall -ErrorAction SilentlyContinue) -and (Test-Path $exe)) {
    $r = & $exe --cmd quit
    if ($r -like 'error busy*') { [System.Windows.Forms.MessageBox]::Show('Hallow Uninstall is removing something right now. Try again when it has finished.', 'Hallow Uninstall') | Out-Null; return }
    Start-Sleep -Seconds 2
}
Get-Process HallowUninstall -ErrorAction SilentlyContinue | Where-Object { $_.Path -eq $exe } | Stop-Process -Force
Start-Sleep -Milliseconds 600
foreach ($dir in [Environment]::GetFolderPath('Programs'), [Environment]::GetFolderPath('Desktop')) { Remove-Item (Join-Path $dir 'Hallow Uninstall.lnk') -ErrorAction SilentlyContinue }
Remove-Item 'HKCU:\Software\Microsoft\Windows\CurrentVersion\Uninstall\HallowUninstall' -Recurse -ErrorAction SilentlyContinue
Remove-Item (Join-Path $env:APPDATA 'HallowUninstall') -Recurse -Force -ErrorAction SilentlyContinue   # settings, status.json, crash reports
if ($keep -eq 'No') { Remove-Item (Join-Path $env:LOCALAPPDATA 'HallowUninstall') -Recurse -Force -ErrorAction SilentlyContinue }
# the folder holds this script, so remove it a moment after we exit
Start-Process cmd.exe -ArgumentList "/c timeout /t 2 /nobreak >nul & rmdir /s /q `"$dest`"" -WindowStyle Hidden
[System.Windows.Forms.MessageBox]::Show('Hallow Uninstall is uninstalled.', 'Hallow Uninstall') | Out-Null
