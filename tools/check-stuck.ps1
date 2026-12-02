# Ohman stuck-fans check. For "the fans sit at one speed and nothing I pick in Ohman moves them" (#161, #148).
# Run it WHILE the fans are stuck, with Ohman still open, from Terminal (Admin):
#   irm https://raw.githubusercontent.com/P4R1H/ohman/main/tools/check-stuck.ps1 | iex
# What it does to the machine: nothing. Ohman keeps running and nothing is written to the laptop. For two minutes it
# reads the fan speeds, the max-fan flag and the temperatures the firmware reports, every two seconds, beside the
# setting and the fan levels Ohman last wrote. Pick Max in Ohman during the run if you can, so it shows whether even
# that is held down. Writes ohman-stuck.txt to the Desktop.
$ErrorActionPreference = 'Continue'
if ($PSVersionTable.PSEdition -eq 'Core') {
    Write-Host "This needs Windows PowerShell, not PowerShell 7. Open 'Windows PowerShell' (Admin) from the Start menu and paste the line again." -ForegroundColor Yellow
    return
}
if (-not ([Security.Principal.WindowsPrincipal][Security.Principal.WindowsIdentity]::GetCurrent()).IsInRole([Security.Principal.WindowsBuiltInRole]::Administrator)) {
    Write-Host "Run this from Terminal (Admin): right-click Start, Terminal (Admin), then paste the line again." -ForegroundColor Yellow
    return
}
$out = Join-Path ([Environment]::GetFolderPath('Desktop')) 'ohman-stuck.txt'
Set-Content $out "ohman stuck-fans check $(Get-Date -Format 'yyyy-MM-dd HH:mm:ss')" -Encoding utf8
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
W ("Board:  " + (Get-CimInstance Win32_BaseBoard).Product + "   Model: " + (Get-CimInstance Win32_ComputerSystem).Model + "   BIOS: " + (Get-CimInstance Win32_BIOS).SMBIOSBIOSVersion)
$exe = FindOhman
$running = [bool](Get-Process Ohman -ErrorAction SilentlyContinue)
if (-not $exe) { W "Ohman.exe not found. Open Ohman, wait for the fans to get stuck, then run this again."; return }
if (-not $running) { W "Ohman is not running. Open it, wait for the fans to get stuck, then run this again."; return }
$dir = Split-Path $exe
W ("Ohman:  " + (Get-Item $exe).VersionInfo.FileVersion)

$intf = Get-WmiObject -Namespace root\wmi -Class hpqBIntM | Select-Object -First 1
if (-not $intf) { W "HP's firmware interface is not present."; return }
# Read-only queries only: 0x2D fan levels, 0x26 max-fan flag, 0x23 temperature sensor 1.
function Call($type, [byte[]]$data, $outSize) {
    try {
        $in = ([wmiclass]"root\wmi:hpqBDataIn").CreateInstance()
        $in.Sign = [byte[]](0x53,0x45,0x43,0x55); $in.Command = 0x20008; $in.CommandType = $type; $in.Size = $data.Length; $in.hpqBData = $data
        $p = $intf.GetMethodParameters("hpqBIOSInt$outSize"); $p.InData = $in
        $od = $intf.InvokeMethod("hpqBIOSInt$outSize", $p, $null).OutData
        $bytes = [byte[]]@(); if ($od -and $od.Data) { $bytes = [byte[]]@($od.Data) }
        [pscustomobject]@{ rc = $(if ($od) { $od.rwReturnCode } else { -1 }); data = $bytes }
    } catch { [pscustomobject]@{ rc = -2; data = [byte[]]@() } }
}
function Zone {
    try { [math]::Round(((Get-Counter '\Thermal Zone Information(*)\Temperature' -ErrorAction Stop).CounterSamples | Measure-Object -Property CookedValue -Maximum).Maximum - 273.15) } catch { -1 }
}

W ""; W "===== Ohman's settings (Fan: 0 auto, 1 max, 2 manual, 3 curve; M0 eco, M1 balanced, M2 performance) ====="
Shared (Join-Path $dir 'ohman.state') | Where-Object { $_ -match '^(ModeIndex|M\d\.(Fan\d?|Curve\w*)|Guard\w*|Max\w*|FanCeiling\w*|FanLevelsRefusedOn|DriverUse)=' } | ForEach-Object { W "  $_" }

W ""; W "===== Every 2 s for 2 minutes: what the firmware reports ====="
W "  time      fans (rpm)       max flag  chassis  windows zone"
$end = (Get-Date).AddSeconds(120)
while ((Get-Date) -lt $end) {
    $f = Call 0x2D ([byte[]]@(0,0,0,0)) 128
    $m = Call 0x26 ([byte[]]@(0,0,0,0)) 4
    $t = Call 0x23 ([byte[]]@(1,0,0,0)) 4
    $fans = if ($f.rc -eq 0 -and $f.data.Length -ge 2) { "{0,5} / {1,5}" -f ($f.data[0] * 100), ($f.data[1] * 100) } else { "rc " + $f.rc }
    $max = if ($m.rc -eq 0 -and $m.data.Length -ge 1) { "{0}" -f $m.data[0] } else { "rc " + $m.rc }
    $ch = if ($t.rc -eq 0 -and $t.data.Length -ge 1) { "{0} C" -f $t.data[0] } else { "rc " + $t.rc }
    W ("  {0}  {1,-15}  {2,-8}  {3,-7}  {4} C" -f (Get-Date -Format 'HH:mm:ss'), $fans, $max, $ch, (Zone))
    Start-Sleep -Seconds 2
}

W ""; W "===== What Ohman wrote and decided over the same time (its log, last 15 minutes) ====="
$since = (Get-Date).AddMinutes(-15)
$pat = '---- Ohman|THERMAL GUARD|thermal guard|curve \d+/\d+|manual|Manual|max fan|Max fan|Set mode|mode |fans held by the firmware|fans back with the curve|fan ceiling|FAIL|refused|returned'
Shared (Join-Path $dir 'ohman.log') | Where-Object {
    $ts = [datetime]::MinValue
    $_ -match $pat -and $_.Length -ge 19 -and [datetime]::TryParseExact($_.Substring(0, 19), 'yyyy-MM-dd HH:mm:ss', [Globalization.CultureInfo]::InvariantCulture, 'None', [ref]$ts) -and $ts -ge $since } |
    Select-Object -Last 300 | ForEach-Object { W "  $_" }
Write-Host ""
Write-Host "Done. Drag ohman-stuck.txt from your Desktop into the GitHub issue." -ForegroundColor Green
Start-Process explorer.exe "/select,`"$out`""
