# Removes Miri (leaves Ollama, its models and Miri's settings in %APPDATA% alone).
$dest = Join-Path $env:LOCALAPPDATA 'Programs\Miri'
Get-Process Miri.App -ErrorAction SilentlyContinue | Stop-Process -Force
$house = Join-Path $dest 'Miri.Home.exe'
if (Test-Path $house) { [void](Start-Process $house '--restore' -PassThru).WaitForExit(30000) }   # puts the wallpaper back and closes the house
Get-Process Miri.Home -ErrorAction SilentlyContinue | Stop-Process -Force
Start-Sleep -Milliseconds 500
Remove-Item (Join-Path ([Environment]::GetFolderPath('Programs')) 'Miri') -Recurse -Force -ErrorAction SilentlyContinue
Remove-Item (Join-Path ([Environment]::GetFolderPath('Desktop')) 'Miri.lnk') -Force -ErrorAction SilentlyContinue
Remove-Item 'HKCU:\Software\Microsoft\Windows\CurrentVersion\Uninstall\Miri' -Force -ErrorAction SilentlyContinue
Remove-ItemProperty 'HKCU:\Software\Microsoft\Windows\CurrentVersion\Run' Miri -ErrorAction SilentlyContinue
Set-Location $env:TEMP
Remove-Item $dest -Recurse -Force -ErrorAction SilentlyContinue
Write-Host "Miri has been removed."
