# Ohman keyboard colour check. For "the colours change in Ohman but the keys do not" on 2026 keyboards (#196, #208).
# Run from Terminal (Admin), with Ohman closed:
#   irm https://raw.githubusercontent.com/P4R1H/ohman/main/tools/check-keycolour.ps1 | iex
# What it does to the machine: it turns the keyboard red with the command HP's own lighting driver uses, asks whether
# the keys changed, and sends the colours it found back the same way. That command is kept by the keyboard through a
# restart, so it is sent twice and no more. If a part of the keyboard ends up in another colour than before, set it
# once where you normally do. It touches no fans, modes or power.
# Writes ohman-keycolour.txt to the Desktop.
$ErrorActionPreference = 'Continue'
if ($PSVersionTable.PSEdition -eq 'Core') {
    # HP's firmware calls need Windows PowerShell's WMI objects; PowerShell 7 does not have them. Say so rather than
    # relaunching: a script that starts powershell.exe with a download-and-run command is what Defender blocks as ClickFix.
    Write-Host "This one needs Windows PowerShell. Search the Start menu for Windows PowerShell, right click it, Run as administrator, and paste the line there." -ForegroundColor Yellow; return
}
# The enum, not the string: IsInRole('Administrator') looks up the built-in *user* account of that name (RID 500)
# and is false in every elevated window except that account's own, whatever the language of Windows.
if (-not ([Security.Principal.WindowsPrincipal][Security.Principal.WindowsIdentity]::GetCurrent()).IsInRole([Security.Principal.WindowsBuiltInRole]::Administrator)) {
    Write-Host "This needs administrator rights. Close this window, right click the Start button and pick Terminal (Admin) on Windows 11, or Windows PowerShell (Admin) on Windows 10. Click Yes, then paste the line again." -ForegroundColor Yellow; return
}
if (Get-Process Ohman -ErrorAction SilentlyContinue) {
    Write-Host "Quit Ohman first (right click its tray icon, Exit), then paste the line again." -ForegroundColor Yellow; return
}
$out = Join-Path ([Environment]::GetFolderPath('Desktop')) 'ohman-keycolour.txt'
Set-Content $out "ohman key colour check $(Get-Date -Format 'yyyy-MM-dd HH:mm')" -Encoding utf8
function Scrub([string]$s) { $s -replace [regex]::Escape($env:USERNAME), '<user>' -replace [regex]::Escape($env:COMPUTERNAME), '<pc>' }
function W([string]$s) { $s = Scrub $s; Write-Host $s; Add-Content $out $s -Encoding utf8 }
function Hex($b, $n) { ($b | Select-Object -First $n | ForEach-Object { $_.ToString('X2') }) -join ' ' }
function Ask([string]$q) { $a = Read-Host "$q (y/n)"; W "  $q -> $a"; return $a }

$intf = Get-WmiObject -Namespace root\wmi -Class hpqBIntM | Select-Object -First 1
if (-not $intf) { W "HP's firmware interface is not present."; return }
function Call($cmd, $type, [byte[]]$data, $outSize) {
    $in = ([wmiclass]"root\wmi:hpqBDataIn").CreateInstance()
    $in.Sign = [byte[]](0x53,0x45,0x43,0x55); $in.Command = $cmd; $in.CommandType = $type; $in.Size = $data.Length; $in.hpqBData = $data
    $p = $intf.GetMethodParameters("hpqBIOSInt$outSize"); $p.InData = $in
    $od = $intf.InvokeMethod("hpqBIOSInt$outSize", $p, $null).OutData
    $bytes = [byte[]]@(); if ($od -and $od.Data) { $bytes = [byte[]]@($od.Data) }
    [pscustomobject]@{ rc = $(if ($od) { $od.rwReturnCode } else { -1 }); data = $bytes }
}
$L = 0x20009
function Colors { Call $L 0x02 ([byte[]]@(0)) 128 }
function Level { Call $L 0x04 ([byte[]]@(0)) 128 }
# 0x0B, as HP's OMENLighting.sys builds it: a seven byte header, then four colours.
function Store([byte[]]$rgb12) {
    $buf = New-Object byte[] 128; $buf[0] = 1; $buf[3] = 0xFF; $buf[6] = 4
    [Array]::Copy($rgb12, 0, $buf, 7, 12)
    (Call $L 0x0B $buf 128).rc
}

W ("Board:  " + (Get-CimInstance Win32_BaseBoard).Product + "   Model: " + (Get-CimInstance Win32_ComputerSystem).Model + "   BIOS: " + (Get-CimInstance Win32_BIOS).SMBIOSBIOSVersion)
$kt = Call 0x20008 0x2B ([byte[]]@(0,0,0,0)) 4
W ("keyboard type (0x2B): rc=" + $kt.rc + " " + (Hex $kt.data 4))
$sup = Call $L 0x01 ([byte[]]@(0,0,0,0)) 128; W ("support    (01): rc=" + $sup.rc + " " + (Hex $sup.data 16))
$orig = Colors;                                 W ("colours    (02): rc=" + $orig.rc + " " + (Hex $orig.data 40))
$lvl = Level;                                   W ("backlight  (04): rc=" + $lvl.rc + " " + (Hex $lvl.data 4))

W ""; W "===== Lighting devices ====="
Get-PnpDevice -PresentOnly -Class HIDClass -ErrorAction SilentlyContinue | Where-Object { ((Get-PnpDeviceProperty -InstanceId $_.InstanceId -KeyName DEVPKEY_Device_HardwareIds -ErrorAction SilentlyContinue).Data -join ' ') -match 'HID_DEVICE_UP:0059' } | ForEach-Object {
    $id = if ($_.InstanceId -match 'VID_[0-9A-F]{4}&PID_[0-9A-F]{4}(&MI_[0-9A-F]{2})?') { $Matches[0] } elseif ($_.InstanceId -match 'VHF') { 'HP virtual' } else { '?' }
    W ("  " + $id + "  " + $_.FriendlyName)
}
W "===== Windows Dynamic Lighting ====="
try {
    $g = Get-ItemProperty 'HKCU:\Software\Microsoft\Lighting' -ErrorAction Stop; W ("  global AmbientLightingEnabled=" + $g.AmbientLightingEnabled)
    Get-ChildItem 'HKCU:\Software\Microsoft\Lighting\Devices' -ErrorAction Stop | ForEach-Object {
        $v = (Get-ItemProperty $_.PSPath).AmbientLightingEnabled
        $n = if ($_.PSChildName -match 'VID_[0-9A-F]{4}&PID_[0-9A-F]{4}') { $Matches[0] } elseif ($_.PSChildName -match 'VHF') { 'HP virtual' } else { 'other' }
        W ("  $n AmbientLightingEnabled=$v")
    }
} catch { W "  (no Dynamic Lighting settings)" }
W ("HP lighting software running: " + ((Get-Process | Where-Object { $_.Name -match 'OMEN|Omen|HyperX|LightStudio' } | ForEach-Object { $_.Name } | Sort-Object -Unique) -join ', '))

W ""; W "===== Test ====="
if ($orig.rc -ne 0 -or $orig.data.Length -lt 37 -or $lvl.rc -ne 0 -or $lvl.data.Length -lt 1) {
    W "  skipped: the firmware did not answer the colour or backlight read, so nothing could be put back afterwards"
    Write-Host ""; Write-Host "Done. Drag ohman-keycolour.txt from your Desktop into the GitHub issue." -ForegroundColor Green
    Start-Process explorer.exe "/select,`"$out`""; return
}
# Windows Dynamic Lighting repaints the keyboard through HP's virtual devices while their switch is on, over
# anything written here, so the test switches it off for them (Ohman does the same for the keyboard). Every value is
# recorded first (a missing value stays missing) and put back in the finally below, whatever happens in between. A
# device whose value cannot be read is left alone rather than risk putting back the wrong thing.
$dlSaved = @(); $stored = $false
try {
    $dlSaved = @(Get-ChildItem 'HKCU:\Software\Microsoft\Lighting\Devices' -ErrorAction Stop | Where-Object { $_.PSChildName -match 'VHF' } | ForEach-Object {
        try { $props = Get-ItemProperty $_.PSPath -ErrorAction Stop; [pscustomobject]@{ Path = $_.PSPath; Value = $props.AmbientLightingEnabled } } catch { }
    })
} catch { }
if ($dlSaved.Count -gt 0) {
    Write-Host "If this window is closed before it finishes, turn Dynamic Lighting back on in Windows Settings > Personalization > Dynamic Lighting." -ForegroundColor DarkGray
}
try {
    foreach ($d in $dlSaved) { Set-ItemProperty -Path $d.Path -Name AmbientLightingEnabled -Value 0 -Type DWord -ErrorAction Stop }
    W ("  Dynamic Lighting switched off for " + $dlSaved.Count + " HP virtual device(s) for the test")
    Start-Sleep -Seconds 2
    $s1 = Hex ((Colors).data | Select-Object -Skip 25) 12; Start-Sleep -Seconds 1; $s2 = Hex ((Colors).data | Select-Object -Skip 25) 12
    W ("  table with Windows off: $s1, 1 s later: $s2" + $(if ($s1 -eq $s2) { "  (steady)" } else { "  (STILL CHANGING: something other than Windows is painting)" }))
    [void](Call $L 0x05 ([byte[]]@(0xE4,0,0,0)) 4)
    $red = [byte[]](@(255,0,0) * 4)
    $t = (Colors).data; $buf = New-Object byte[] 128; [Array]::Copy($t, $buf, [Math]::Min($t.Length, 128)); [Array]::Copy($red, 0, $buf, 25, 12)
    W ("  red, the way Ohman writes it: rc=" + (Call $L 0x03 $buf 4).rc); Start-Sleep -Milliseconds 800
    [void](Ask "Is the whole keyboard red now?")
    $stored = $true
    W ("  red, the way HP's driver writes it: rc=" + (Store $red)); Start-Sleep -Milliseconds 800
    [void](Ask "And now?")
} finally {
    # Put back exactly what was there: the whole colour table, the backlight byte, then Windows' switches. Each step
    # on its own, so one that fails does not leave the others undone.
    try { $buf = New-Object byte[] 128; [Array]::Copy($orig.data, $buf, [Math]::Min($orig.data.Length, 128)); [void](Call $L 0x03 $buf 4) } catch { W ("  colour restore failed: " + $_) }
    # The table runs right, middle, left, WASD; the storing command takes WASD, left, middle, right.
    if ($stored) { try { $c = [byte[]]($orig.data | Select-Object -Skip 25 -First 12); W ("  your colours again: rc=" + (Store ([byte[]]($c[9..11] + $c[6..8] + $c[3..5] + $c[0..2])))) } catch { W ("  stored colour restore failed: " + $_) } }
    try { [void](Call $L 0x05 ([byte[]]@($lvl.data[0],0,0,0)) 4) } catch { W ("  backlight restore failed: " + $_) }
    foreach ($d in $dlSaved) {
        try {
            if ($null -eq $d.Value) { Remove-ItemProperty -Path $d.Path -Name AmbientLightingEnabled -ErrorAction SilentlyContinue }
            else { Set-ItemProperty -Path $d.Path -Name AmbientLightingEnabled -Value $d.Value -Type DWord -ErrorAction Stop }
        } catch { W ("  Dynamic Lighting restore failed: " + $_) }
    }
    W "  colours, backlight and Windows Dynamic Lighting put back"
}

Write-Host ""
Write-Host "Done. Drag ohman-keycolour.txt from your Desktop into the GitHub issue, then open Ohman again." -ForegroundColor Green
Start-Process explorer.exe "/select,`"$out`""
