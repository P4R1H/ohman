# Ohman GPU power limit check. For "the GPU gets more power in Eco than in Balanced" (#164).
# Run it from Terminal (normal or Admin) with a game or GPU load running, once in each mode you are comparing:
#   irm https://raw.githubusercontent.com/P4R1H/ohman/main/tools/check-gpulimit.ps1 | iex
# What it does to the machine: nothing. Ohman keeps running and nothing is written. For 60 seconds it asks the
# NVIDIA driver (nvidia-smi) what the GPU draws and what limit it is held to, beside the mode and GPU power setting
# Ohman is on. Run it in Eco, then in Balanced, under the same load. Each run adds to ohman-gpulimit.txt on the Desktop.
$ErrorActionPreference = 'Continue'
$out = Join-Path ([Environment]::GetFolderPath('Desktop')) 'ohman-gpulimit.txt'
function Scrub([string]$s) { $s -replace [regex]::Escape($env:USERNAME), '<user>' -replace [regex]::Escape($env:COMPUTERNAME), '<pc>' }
function W([string]$s) { $s = Scrub $s; Write-Host $s; Add-Content $out $s -Encoding utf8 }
function Shared([string]$p) {
    try { $fs = [IO.File]::Open($p, 'Open', 'Read', 'ReadWrite,Delete'); $r = New-Object IO.StreamReader($fs); $t = $r.ReadToEnd(); $r.Close(); $t -split "`r?`n" } catch { @() }
}
function FindOhman {
    $p = Get-Process Ohman -ErrorAction SilentlyContinue | Select-Object -First 1
    if ($p -and $p.Path) { return $p.Path }
    foreach ($d in @("$env:USERPROFILE\Downloads", "$env:USERPROFILE\Desktop", "$env:USERPROFILE\Documents", "$env:LOCALAPPDATA\Ohman")) {
        $f = Get-ChildItem $d -Filter Ohman.exe -Recurse -Depth 2 -ErrorAction SilentlyContinue | Sort-Object LastWriteTime -Descending | Select-Object -First 1
        if ($f) { return $f.FullName }
    }
    $null
}
$smi = $null
foreach ($p in @((Join-Path $env:SystemRoot 'System32\nvidia-smi.exe'), 'C:\Program Files\NVIDIA Corporation\NVSMI\nvidia-smi.exe')) { if (Test-Path $p) { $smi = $p; break } }
Add-Content $out "" -Encoding utf8
W ("===== ohman gpu limit check " + (Get-Date -Format 'yyyy-MM-dd HH:mm:ss') + " =====")
W ("Board:  " + (Get-CimInstance Win32_BaseBoard).Product + "   Model: " + (Get-CimInstance Win32_ComputerSystem).Model)
if (-not $smi) { W "nvidia-smi was not found, so the NVIDIA driver cannot be asked. Nothing else to do."; Start-Process explorer.exe "/select,`"$out`""; return }
$exe = FindOhman
if ($exe) {
    $dir = Split-Path $exe
    W ("Ohman:  " + (Get-Item $exe).VersionInfo.FileVersion + "   running: " + [bool](Get-Process Ohman -ErrorAction SilentlyContinue))
    W "Ohman's settings now (ModeIndex: 0 eco, 1 balanced, 2 performance; Gpu: 0 base, 1 boost, 2 max):"
    Shared (Join-Path $dir 'ohman.state') | Where-Object { $_ -match '^(ModeIndex|GpuAuto|M\d\.Gpu|Gpu\w*)=' } | ForEach-Object { W "  $_" }
} else { W "Ohman.exe not found; the GPU numbers below are still useful." }
W ""
W "time      draw W   enforced limit W   default limit W   max limit W   pstate   gpu %"
$end = (Get-Date).AddSeconds(60)
while ((Get-Date) -lt $end) {
    $line = & $smi --query-gpu=power.draw,enforced.power.limit,power.default_limit,power.max_limit,pstate,utilization.gpu --format=csv,noheader,nounits 2>$null | Select-Object -First 1
    # nvidia-smi reports draws like 365 W on an idle laptop GPU in P3; a draw above the card's own maximum is not real.
    $f = "$line" -split ',\s*'
    $note = ''
    $d = 0.0; $mx = 0.0
    if ($f.Count -ge 4 -and [double]::TryParse($f[0], [ref]$d) -and [double]::TryParse($f[3], [ref]$mx) -and $mx -gt 0 -and $d -gt $mx) { $note = '   (draw above the card''s maximum: not a real reading)' }
    W ("{0}  {1}{2}" -f (Get-Date -Format 'HH:mm:ss'), $line, $note)
    Start-Sleep -Seconds 3
}
Write-Host ""
Write-Host "Done. Switch the mode in Ohman and run it again under the same load, then drag ohman-gpulimit.txt from your Desktop into the GitHub issue." -ForegroundColor Green
Start-Process explorer.exe "/select,`"$out`""
