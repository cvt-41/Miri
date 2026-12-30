# Builds dist\Miri-Setup.exe (Inno Setup wizard, see miri.iss) and dist\Miri-Setup.zip (PowerShell installer fallback).
$ErrorActionPreference = 'Stop'
$root = Split-Path $PSScriptRoot
$dist = Join-Path $root 'dist'
$stage = Join-Path $dist 'stage'
Remove-Item (Join-Path $dist 'Miri'), $stage -Recurse -Force -ErrorAction SilentlyContinue
foreach ($app in 'Miri.App', 'Miri.Home') {   # both in one folder: they share the .NET runtime, and the updater covers both
    dotnet publish (Join-Path $root "src\$app") -c Release -r win-x64 --self-contained -o (Join-Path $dist 'Miri')
    if ($LASTEXITCODE) { throw "publish of $app failed" }
}

# ---- zip: Miri folder + install.ps1 for people who prefer scripts
New-Item -ItemType Directory $stage | Out-Null
Copy-Item (Join-Path $dist 'Miri') $stage -Recurse
Copy-Item (Join-Path $root 'LICENSE') (Join-Path $stage 'Miri')
Copy-Item (Join-Path $root 'PRIVACY.md') (Join-Path $stage 'PRIVACY.txt')
Get-ChildItem $PSScriptRoot -File | Where-Object Name -notin 'build.ps1', 'miri.iss' | Copy-Item -Destination $stage
$zip = Join-Path $dist 'Miri-Setup.zip'
Remove-Item $zip -ErrorAction SilentlyContinue
Compress-Archive (Join-Path $stage '*') $zip
Remove-Item $stage -Recurse -Force
Write-Host "Built $zip ($([math]::Round((Get-Item $zip).Length / 1MB)) MB)"

# ---- setup wizard inputs: license page (license + privacy summary) and Miri's face for the wizard images
Set-Content (Join-Path $dist 'license.txt') -Encoding utf8 -Value ((Get-Content (Join-Path $root 'LICENSE') -Raw) + "`r`n`r`n" + (Get-Content (Join-Path $root 'PRIVACY.md') -Raw))
Add-Type -AssemblyName System.Drawing
function New-WizardImage([int]$w, [int]$h, [int]$size, [string]$path) {
    $sheet = New-Object System.Drawing.Bitmap (Join-Path $root 'assets\sprites\miri.png')   # first frame = Miri sitting (32x32)
    $bmp = New-Object System.Drawing.Bitmap $w, $h
    $g = [System.Drawing.Graphics]::FromImage($bmp)
    $g.Clear([System.Drawing.Color]::FromArgb(0xF4, 0xF1, 0xFA))
    $g.InterpolationMode = 'NearestNeighbor'; $g.PixelOffsetMode = 'Half'   # keep the pixel art crisp
    $g.DrawImage($sheet, (New-Object System.Drawing.Rectangle ([int](($w - $size) / 2)), ([int](($h - $size) / 2)), $size, $size),
                 (New-Object System.Drawing.Rectangle 0, 0, 32, 32), 'Pixel')
    $bmp.Save($path, [System.Drawing.Imaging.ImageFormat]::Bmp)
    $g.Dispose(); $bmp.Dispose(); $sheet.Dispose()
}
New-WizardImage 164 314 128 (Join-Path $dist 'wizard-large.bmp')
New-WizardImage 55 55 48 (Join-Path $dist 'wizard-small.bmp')

# ---- compile the wizard (installs Inno Setup per-user with winget if missing)
$iscc = @((Get-Command iscc -ErrorAction SilentlyContinue).Source, "$env:LOCALAPPDATA\Programs\Inno Setup 6\ISCC.exe",
          "${env:ProgramFiles(x86)}\Inno Setup 6\ISCC.exe") | Where-Object { $_ -and (Test-Path $_) } | Select-Object -First 1
if (-not $iscc) {
    winget install --id JRSoftware.InnoSetup -e --scope user
    $iscc = "$env:LOCALAPPDATA\Programs\Inno Setup 6\ISCC.exe"
}
$ver = ([xml](Get-Content (Join-Path $root 'src\Miri.App\Miri.App.csproj'))).Project.PropertyGroup.Version | Where-Object { $_ } | Select-Object -First 1
$exe = Join-Path $dist 'Miri-Setup.exe'
Remove-Item $exe -ErrorAction SilentlyContinue
& $iscc /Qp "/DAppVer=$ver" (Join-Path $PSScriptRoot 'miri.iss')
if ($LASTEXITCODE -or -not (Test-Path $exe)) { throw 'Inno Setup did not produce Miri-Setup.exe' }
Write-Host "Built $exe v$ver ($([math]::Round((Get-Item $exe).Length / 1MB)) MB)"
