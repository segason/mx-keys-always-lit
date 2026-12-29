# Checks for MX Keys Always Lit that need no keyboard: the animations as data, the flash rule and the rules
# for when the away animations play. Loads the engine from bin\MxKeysAlwaysLit.exe (build it first) and
# takes a few seconds. It may run while the program runs, and while the PC is in use.
#
#   powershell -NoProfile -ExecutionPolicy Bypass -File tests\animation-check.ps1
#
# The log goes to bin\, and its last line reads "RESULT: <n> checks, <n> failed".
param([string]$Exe = '', [string]$Out = '')
$ErrorActionPreference = 'Stop'
$here = Split-Path -Parent $MyInvocation.MyCommand.Path
$binDir = Join-Path (Split-Path -Parent $here) 'bin'
if (-not $Exe) { $Exe = Join-Path $binDir 'MxKeysAlwaysLit.exe' }
if (-not (Test-Path -LiteralPath $binDir)) { [void](New-Item -ItemType Directory -Path $binDir) }
if (-not $Out) { $Out = Join-Path $binDir 'animation-check-log.txt' }

if (-not (Test-Path -LiteralPath $Exe)) {
    Set-Content -LiteralPath $Out -Value ("animation check not started: $Exe was not found. Build it first.") -Encoding UTF8
    exit 2
}
# A copy is loaded, so that the exe itself stays free for the next build.
$copyDir = Join-Path $binDir 'animation-check-copy'
if (-not (Test-Path $copyDir)) { [void](New-Item -ItemType Directory -Path $copyDir) }
$copy = Join-Path $copyDir 'MxKeysAlwaysLit.exe'
Copy-Item -LiteralPath $Exe -Destination $copy -Force
[void][Reflection.Assembly]::LoadFrom($copy)
Set-Content -LiteralPath $Out -Value ("animation check, " + (Get-Date -Format 'yyyy-MM-dd HH:mm:ss') + ", " + (Get-Item $Exe).VersionInfo.FileVersion) -Encoding UTF8
$script:Fails = 0
$script:Checks = 0
function Note([string]$m) {
    $line = (Get-Date -Format 'HH:mm:ss.fff ') + $m
    Add-Content -LiteralPath $Out -Value $line -Encoding UTF8
    Write-Output $line
}
function Check([string]$what, [string]$got, [string]$want) {
    $script:Checks++
    if ($got -eq $want) { Note ("PASS  $what = $got") }
    else { $script:Fails++; Note ("FAIL  $what = $got, wanted $want") }
}
function Hex($bytes, [int]$n) {
    if ($null -eq $bytes) { return 'none' }
    return (($bytes | Select-Object -First $n | ForEach-Object { $_.ToString('x2') }) -join ' ')
}

try {
    # ---- the built-in animations
    $lib = [MxBacklight.AnimationLibrary]
    foreach ($a in $lib::All()) { Check "library, $($a.Name) keeps the flash rule" ([string][MxBacklight.FlashRule]::Broken($a)) '' }
    Check 'library, cycle order' (($lib::Away | ForEach-Object { $_.Name }) -join ',') 'pulse,heartbeat,wave,colors'
    Check 'library, find is case-blind' ($lib::Find('WAVE').Name) 'wave'
    Check 'library, unknown name' ([string]($null -eq $lib::Find('rainbow'))) 'True'
    Check 'library, short ones are short' ([string]@(@($lib::Hello, $lib::Goodbye, $lib::Arrival(1)) | Where-Object { $_.Loops -or $_.LengthMs -gt 2000 }).Count) '0'
    Check 'library, arrival on computer 2 blinks its light' ([string](@($lib::Arrival(1).Frames | Where-Object { ($_.Third -band 0x02) -ne 0 }).Count -ge 2)) 'True'

    # ---- the flash rule
    function F([int]$first, [int]$third, [int]$ms) { [MxBacklight.Frame]::new([byte]$first, [byte]$third, $ms) }
    function A([bool]$loops, [object[]]$frames) { [MxBacklight.Animation]::new('test', $loops, [MxBacklight.Frame[]]$frames) }
    function Breaks($anim) { [string]($null -ne [MxBacklight.FlashRule]::Broken($anim)) }
    Check 'rule, switch-ons 200 ms apart' (Breaks (A $false @((F 0x10 0 100), (F 0 0 100), (F 0x10 0 100)))) 'True'
    Check 'rule, 2.5 pulses a second' (Breaks (A $true @((F 0x10 0 200), (F 0 0 200)))) 'True'
    Check 'rule, 2 pulses a second' (Breaks (A $true @((F 0x10 0 250), (F 0 0 250)))) 'False'
    Check 'rule, the wrap counts' (Breaks (A $true @((F 0x10 0 100), (F 0 0 1000), (F 0x10 0 100), (F 0 0 100)))) 'True'
    Check 'rule, no wrap in a one-shot' (Breaks (A $false @((F 0x10 0 100), (F 0 0 1000), (F 0x10 0 100), (F 0 0 100)))) 'False'
    Check 'rule, red 1200 ms' (Breaks (A $false @((F 0x02 0 1200)))) 'True'
    Check 'rule, orange 1200 ms' (Breaks (A $false @((F 0x03 0 1200)))) 'False'
    Check 'rule, 50 ms frame' (Breaks (A $false @((F 0x08 0 50)))) 'True'
    Check 'rule, a bit outside the light map' (Breaks (A $false @((F 0x04 0 100)))) 'True'

    # ---- which frame shows when
    $a = A $true @((F 0x10 0 100), (F 0 0 300))
    Check 'frames, a loop wraps' ("$($a.FrameAt(0)),$($a.FrameAt(99)),$($a.FrameAt(100)),$($a.FrameAt(450))") '0,0,1,0'
    $o = A $false @((F 0x10 0 100), (F 0 0 300))
    Check 'frames, a one-shot ends' ("$($o.FrameAt(399)),$($o.FrameAt(400))") '1,-1'

    # ---- the guard that keeps switch-ons apart while playing
    $g = New-Object MxBacklight.FlashGuard
    $on = [byte[]](0x10, 0, 0); $off = [byte[]](0x01, 0, 0)
    Check 'guard, first switch-on at once' ([string]$g.EarliestSend($on, 1000)) '1000'
    $g.Sent($on, 1000); $g.Sent($off, 1100)
    Check 'guard, next switch-on waits' ([string]$g.EarliestSend($on, 1200)) '1400'
    Check 'guard, a frame without backlight never waits' ([string]$g.EarliestSend($off, 1200)) '1200'
    $g.Sent($on, 1400)
    Check 'guard, staying on never waits' ([string]$g.EarliestSend($on, 1450)) '1450'
    # The refresh after an animation asks the guard too (Keeper.Refresh): a switch-on, the release, then the refresh.
    $g = New-Object MxBacklight.FlashGuard; $g.Sent($on, 5000); $g.Sent($off, 5150)
    Check 'guard, a refresh 200 ms after a switch-on waits' ([string]$g.EarliestSend($on, 5200)) '5400'
    Check 'guard, a refresh 400 ms after it does not' ([string]$g.EarliestSend($on, 5400)) '5400'

    # ---- the settings file
    $ini = Join-Path $binDir 'animation-check.ini'
    $script:said = New-Object System.Collections.Generic.List[string]
    $sink = [Action[string]]{ param($m) $script:said.Add($m) }
    $created = $false
    Set-Content -LiteralPath $ini -Encoding UTF8 -Value @('Animations = yes', 'AwayAnimation = Wave', 'AwayCycleSeconds = 2', 'AwayWhenLocked = no', 'AwayAfterMinutes = 7', 'AwayMaxMinutes = 500', 'HelloAnimation = no', 'ArrivalAnimation = no', 'GoodbyeAnimation = no', 'AwayAnimation2 = x')
    $s = [MxBacklight.SettingsFile]::Load($ini, $sink, [ref]$created)
    Check 'settings, read and clamped' ("$($s.Animations) $($s.AwayAnimation) $($s.AwayCycleSeconds) $($s.AwayWhenLocked) $($s.AwayAfterMinutes) $($s.AwayMaxMinutes) $($s.HelloAnimation) $($s.ArrivalAnimation) $($s.GoodbyeAnimation)") 'True wave 5 False 7 240 False False False'
    $misread = @($script:said | Where-Object { $_ -match 'did not understand' })
    Check 'settings, an unknown key is reported' ([string]($misread.Count -eq 1 -and $misread[0] -match 'AwayAnimation2')) 'True'
    $script:said.Clear()
    Set-Content -LiteralPath $ini -Encoding UTF8 -Value 'AwayAnimation = rainbow'
    $s = [MxBacklight.SettingsFile]::Load($ini, $sink, [ref]$created)
    Check 'settings, an unknown animation keeps the default' ("$($s.AwayAnimation) $(@($script:said | Where-Object { $_ -match 'did not understand' }).Count)") 'cycle 1'
    Remove-Item -LiteralPath $ini
    $s = [MxBacklight.SettingsFile]::Load($ini, $sink, [ref]$created)
    $text = Get-Content -LiteralPath $ini -Raw
    foreach ($line in 'Animations = no', 'AwayAnimation = cycle', 'AwayCycleSeconds = 30', 'AwayWhenLocked = yes', 'AwayAfterMinutes = 0', 'AwayMaxMinutes = 15', 'HelloAnimation = yes', 'ArrivalAnimation = yes', 'GoodbyeAnimation = yes') {
        Check "settings, a new file has '$line'" ([string]($text -match [regex]::Escape($line))) 'True'
    }
    Check 'settings, defaults' ("$($s.Animations) $($s.AwayMaxMinutes) $($s.WelcomeGraceSeconds) $($s.LowBatteryPercent)") 'False 15 10 10'
    Remove-Item -LiteralPath $ini

    # A file from an older version gets the settings it lacks, each with its explanation, once; its own lines stay.
    $old = Join-Path $binDir 'animation-check-old.ini'
    Set-Content -LiteralPath $old -Encoding UTF8 -Value @('# MX Keys Always Lit - settings', '', 'KeepLitOnCable = yes', '', 'SteadyLight = yes', '', 'Animations = yes', '', 'Verbose = no')
    $script:said.Clear()
    $s = [MxBacklight.SettingsFile]::Load($old, $sink, [ref]$created)
    $text = [IO.File]::ReadAllText($old)
    Check 'settings, an older file gets the new settings' ([string]($text -match '(?m)^AwayCycleSeconds = 30\r?$' -and $text -match '(?m)^GoodbyeAnimation = yes\r?$' -and $text -match '(?m)^KeepLitOnBattery = no\r?$')) 'True'
    Check 'settings, each with its explanation' ([string]($text -match '# Seconds each animation plays in the cycle, from 5 to 600\.\r?\nAwayCycleSeconds = 30')) 'True'
    Check 'settings, its own lines are kept' ("$($s.SteadyLight) $($s.Animations) $([regex]::Matches($text, '(?m)^Animations = ').Count) $([regex]::Matches($text, '(?m)^SteadyLight = ').Count)") 'True True 1 1'
    Check 'settings, the addition is logged' ([string](@($script:said | Where-Object { $_ -match 'added .*AwayCycleSeconds' }).Count)) '1'
    [void][MxBacklight.SettingsFile]::Load($old, $sink, [ref]$created)
    Check 'settings, added once' ([string]([IO.File]::ReadAllText($old) -eq $text)) 'True'
    Remove-Item -LiteralPath $old

    # ---- the away rules: what the keyboards show, from the facts of each round
    function New-Rules([hashtable]$set) {
        $st = New-Object MxBacklight.KeeperSettings
        $st.Animations = $true
        foreach ($key in $set.Keys) { $st.$key = $set[$key] }
        $f = New-Object MxBacklight.ShowFacts
        $f.NowMs = 1000; $f.LastInputTick = 5000
        $r = [MxBacklight.AwayRules]::new($st)
        $r.Next($f)
        return @{ r = $r; f = $f; s = $st }
    }
    function Step($x, [hashtable]$change, [double]$ms) {
        $x.f.NowMs += $ms
        foreach ($key in $change.Keys) { $x.f.$key = $change[$key] }
        $x.r.Next($x.f)
        $t = [string]$x.r.Show
        if ($x.r.GoodbyeNow) { $t += '+goodbye' }
        if ($x.r.Changed -or $x.r.GoodbyeNow) { $t += " ($($x.r.Why))" }
        return $t
    }
    $x = New-Rules @{}
    Check 'rules, lock' (Step $x @{ Locked = $true } 100) 'Away (Windows is locked)'
    Check 'rules, display off keeps away' (Step $x @{ DisplayOff = $true } 100) 'Away'
    Check 'rules, display on ends away' (Step $x @{ DisplayOff = $false } 100) 'Normal (the display is on again)'
    Check 'rules, no new away while still locked' (Step $x @{} 100) 'Normal'
    Check 'rules, unlock' (Step $x @{ Locked = $false } 100) 'Normal'
    Check 'rules, lock again' (Step $x @{ Locked = $true } 100) 'Away (Windows is locked)'
    Check 'rules, input' (Step $x @{ LastInputTick = 6000 } 100) 'Normal (input on this PC)'
    $x = New-Rules @{}; [void](Step $x @{ Locked = $true } 100)
    Check 'rules, unlock ends away' (Step $x @{ Locked = $false } 100) 'Normal (Windows is unlocked)'
    $x = New-Rules @{ AwayMaxMinutes = 1.0 }; [void](Step $x @{ Locked = $true } 100)
    Check 'rules, time is up' (Step $x @{} 60000) 'Dark+goodbye (after 1 min)'
    Check 'rules, dark stays with the display off' (Step $x @{ DisplayOff = $true } 100) 'Dark'
    Check 'rules, dark ends when the display comes on' (Step $x @{ DisplayOff = $false } 100) 'Normal (the display is on again)'
    $x = New-Rules @{ AwayMaxMinutes = 1.0 }; [void](Step $x @{ Locked = $true } 100); [void](Step $x @{} 60000)
    Check 'rules, dark ends at input' (Step $x @{ LastInputTick = 7000 } 100) 'Normal (input on this PC)'
    $x = New-Rules @{ AwayAfterMinutes = 1; AwayMaxMinutes = 1.0 }; [void](Step $x @{ IdleMs = 60000 } 100); [void](Step $x @{ IdleMs = 120000 } 60000)
    Check 'rules, dark ignores a lock' (Step $x @{ Locked = $true } 100) 'Dark'
    $x = New-Rules @{ AwayAnimation = 'none' }
    Check 'rules, no away animation chosen' (Step $x @{ Locked = $true } 100) 'Normal'
    $x = New-Rules @{ GoodbyeAnimation = $false; AwayMaxMinutes = 1.0 }; [void](Step $x @{ Locked = $true } 100)
    Check 'rules, time is up, no goodbye' (Step $x @{} 60000) 'Dark (after 1 min)'
    $x = New-Rules @{}; [void](Step $x @{ Locked = $true } 100)
    Check 'rules, sleep soon' (Step $x @{ SleepSoon = $true } 100) 'Dark (Windows is about to sleep)'
    $x = New-Rules @{}
    Check 'rules, display off at the PC' (Step $x @{ DisplayOff = $true } 100) 'Normal+goodbye (the display is off)'
    $x = New-Rules @{}
    Check 'rules, display off with sleep soon' (Step $x @{ DisplayOff = $true; SleepSoon = $true } 100) 'Normal'
    $x = New-Rules @{ GoodbyeAnimation = $false }
    Check 'rules, display off, goodbye switched off' (Step $x @{ DisplayOff = $true } 100) 'Normal'
    $x = New-Rules @{ AwayWhenLocked = $false }
    Check 'rules, lock without away' (Step $x @{ Locked = $true } 100) 'Normal'
    Check 'rules, display off while the lock let the light go' (Step $x @{ DisplayOff = $true } 100) 'Normal'
    $x = New-Rules @{ PauseWhenDisplayOff = $false }
    Check 'rules, display off without its pause' (Step $x @{ DisplayOff = $true } 100) 'Normal'

    # A PC with modern standby: its display going off may be the start of a sleep, and Windows then stops the program
    # within half a second. So no away animations with the display off, and no goodbye when it goes off.
    $x = New-Rules @{}; $x.f.StandbyAtDisplayOff = $true; [void](Step $x @{ Locked = $true } 100)
    Check 'rules, standby PC, display off ends away at once' (Step $x @{ DisplayOff = $true } 100) 'Dark (the display is off, and the PC sleeps with it)'
    Check 'rules, standby PC, dark ends when the display comes on' (Step $x @{ DisplayOff = $false } 100) 'Normal (the display is on again)'
    $x = New-Rules @{}; $x.f.StandbyAtDisplayOff = $true
    Check 'rules, standby PC, no away at a lock with the display off' (Step $x @{ Locked = $true; DisplayOff = $true } 100) 'Normal'
    $x = New-Rules @{}; $x.f.StandbyAtDisplayOff = $true
    Check 'rules, standby PC, no goodbye when the display goes off' (Step $x @{ DisplayOff = $true } 100) 'Normal'
    # The display goes off within 10 s (on battery): the away animations end with the goodbye.
    $x = New-Rules @{}; [void](Step $x @{ Locked = $true } 100)
    Check 'rules, display soon ends away with the goodbye' (Step $x @{ DisplaySoon = $true } 100) 'Dark+goodbye (the display goes off soon)'
    $x = New-Rules @{ GoodbyeAnimation = $false }; [void](Step $x @{ Locked = $true } 100)
    Check 'rules, display soon, goodbye switched off' (Step $x @{ DisplaySoon = $true } 100) 'Dark (the display goes off soon)'
    $x = New-Rules @{}; $x.f.DisplaySoon = $true
    Check 'rules, no away while the display goes off soon' (Step $x @{ Locked = $true } 100) 'Normal'
    $x = New-Rules @{}
    Check 'rules, display off with display soon' (Step $x @{ DisplayOff = $true; DisplaySoon = $true } 100) 'Normal'
    $x = New-Rules @{ AwayAfterMinutes = 5 }
    Check 'rules, idle start' (Step $x @{ IdleMs = 300000 } 100) 'Away (no input for 5 min)'
    Check 'rules, idle, input' (Step $x @{ IdleMs = 0; LastInputTick = 9000 } 100) 'Normal (input on this PC)'
    Check 'rules, idle again' (Step $x @{ IdleMs = 300000 } 100) 'Away (no input for 5 min)'
    $x = New-Rules @{}; [void](Step $x @{ Locked = $true } 100)
    Check 'rules, user pause' (Step $x @{ Paused = $true } 100) 'Normal (paused)'
    $x = New-Rules @{}; [void](Step $x @{ Locked = $true } 100)
    Check 'rules, sleep' (Step $x @{ Asleep = $true } 100) 'Normal (the PC is going to sleep)'
    Check 'rules, wake up still locked' (Step $x @{ Asleep = $false } 100) 'Normal'
    Check 'rules, wake up still locked, a minute later' (Step $x @{} 60000) 'Normal'
    $x = New-Rules @{}; [void](Step $x @{ Asleep = $true } 100)
    Check 'rules, a lock reported right after a wake' (Step $x @{ Asleep = $false; Locked = $true; SecondsSinceWake = 1 } 100) 'Normal'
    Check 'rules, that lock does not start them later' (Step $x @{ SecondsSinceWake = 61 } 60000) 'Normal'
    $x = New-Rules @{}
    Check 'rules, a lock 30 s after a wake' (Step $x @{ Locked = $true; SecondsSinceWake = 30 } 100) 'Away (Windows is locked)'
    $x = New-Rules @{ AwayAfterMinutes = 5 }
    Check 'rules, no idle start right after a wake' (Step $x @{ IdleMs = 300000; SecondsSinceWake = 2 } 100) 'Normal'
    Check 'rules, idle start once the wake is 30 s old' (Step $x @{ IdleMs = 330000; SecondsSinceWake = 32 } 30000) 'Away (no input for 5 min)'
    $x = New-Rules @{}; [void](Step $x @{ Locked = $true } 100)
    $x.s.Animations = $false
    Check 'rules, animations switched off' (Step $x @{} 100) 'Normal (animations switched off)'
    Check 'rules, animations off, display off' (Step $x @{ Locked = $false; DisplayOff = $true } 100) 'Normal'
    $x = New-Rules @{}
    [void](Step $x @{ LastInputTick = [int]::MaxValue - 10 } 100)
    [void](Step $x @{ Locked = $true } 100)
    Check 'rules, wrapped ticks, input' (Step $x @{ LastInputTick = [int]::MinValue + 5 } 100) 'Normal (input on this PC)'
    $x = New-Rules @{ AwayAfterMinutes = 1 }
    [void](Step $x @{ LastInputTick = -2000000000 } 100)
    Check 'rules, wrapped ticks, idle start' (Step $x @{ IdleMs = 60000 } 100) 'Away (no input for 1 min)'

    # D1: what plays when a keyboard is found. The first rule that fits decides. Seconds below 0: not known.
    function Welcome-Of([bool]$handed, [bool]$left, [double]$sinceWake, [double]$toOther) {
        $why = ''
        $w = [MxBacklight.ConnectRule]::Decide($handed, $left, $sinceWake, $toOther, [ref]$why)
        return "$w ($why)"
    }
    $ARRIVED = 'Arrival (it was sent to another computer with an Easy-Switch key)'
    $LEFTON = 'Arrival (a light of the light test was left on)'
    $WOKE = 'None (the PC woke up less than 30 s ago)'
    $FLOW = 'Arrival (another device connected with it, as Logi Flow does)'
    $HELLO = 'Hello (no sign that it comes from another computer)'
    Check 'connect, handed away' (Welcome-Of $true $false -1 -1) $ARRIVED
    Check 'connect, light left on' (Welcome-Of $false $true -1 -1) $LEFTON
    Check 'connect, handed away and light left on' (Welcome-Of $true $true -1 -1) $ARRIVED
    Check 'connect, light left on, right after a wake' (Welcome-Of $false $true 5 0.3) $LEFTON
    Check 'connect, right after a wake, with the mouse' (Welcome-Of $false $false 5 0.3) $WOKE
    Check 'connect, at the wake' (Welcome-Of $false $false 0 -1) $WOKE
    Check 'connect, 30 s after a wake' (Welcome-Of $false $false 30 -1) $HELLO
    Check 'connect, the mouse 0.45 s before' (Welcome-Of $false $false -1 0.45) $FLOW
    Check 'connect, the mouse at the same moment' (Welcome-Of $false $false 600 0) $FLOW
    Check 'connect, the mouse 1.9 s apart' (Welcome-Of $false $false -1 1.9) $FLOW
    Check 'connect, the mouse 2 s apart' (Welcome-Of $false $false -1 2) $HELLO
    Check 'connect, alone' (Welcome-Of $false $false -1 -1) $HELLO
    Check 'connect, alone, long after a wake' (Welcome-Of $false $false 3600 -1) $HELLO

    # Whether a find is a connect at all. Bluetooth, listed in the engine's first scan, found before, gone for ms.
    $cr = [MxBacklight.ConnectRule]
    Check 'is connect, Bluetooth, new interface' ([string]$cr::IsConnect($true, $false, $false, -1)) 'True'
    Check 'is connect, Bluetooth, listed at the start, found late' ([string]$cr::IsConnect($true, $true, $false, 12000)) 'False'
    Check 'is connect, Bluetooth, hiccup' ([string]$cr::IsConnect($true, $false, $true, 2000)) 'False'
    Check 'is connect, Bluetooth, gone 6 s on a kept interface' ([string]$cr::IsConnect($true, $false, $true, 6000)) 'True'
    Check 'is connect, receiver, found at the start' ([string]$cr::IsConnect($false, $true, $false, -1)) 'False'
    Check 'is connect, receiver, gone 3 s' ([string]$cr::IsConnect($false, $true, $true, 3000)) 'False'
    Check 'is connect, receiver, gone 5 s' ([string]$cr::IsConnect($false, $true, $true, 5000)) 'True'
    Check 'is connect, receiver, never found, then found after 60 s' ([string]$cr::IsConnect($false, $true, $false, 60000)) 'True'

    # Whether Windows is about to sleep (D2, D3). Seconds since the lid closed (below 0: open, or closed
    # since before the program started), lid action, sleep timeout, display timeout on battery (-1: on the
    # charger), idle seconds. A lid closed for longer than a minute does not count: the laptop is docked.
    function Soon([double]$lidFor, [int]$lid, [int]$sleep, [int]$display, [double]$idle) {
        $w = [MxBacklight.SleepComing]::Why($lidFor, $lid, $sleep, $idle)
        if ($null -eq $w) { return 'no' }
        return $w
    }
    Check 'sleep coming, the lid just closed' (Soon 5 1 0 -1 0) 'the lid is closed'
    Check 'sleep coming, the lid closed 2 min ago (docked)' (Soon 120 1 0 -1 0) 'no'
    Check 'sleep coming, the lid closed, closing does nothing' (Soon 5 0 0 -1 0) 'no'
    Check 'sleep coming, the lid open' (Soon -1 1 0 -1 0) 'no'
    Check 'sleep coming, 10 s before the sleep timeout' (Soon -1 1 180 -1 170) 'Windows sleeps in 10 s'
    Check 'sleep coming, 11 s before the sleep timeout' (Soon -1 1 180 -1 169) 'no'
    Check 'sleep coming, past the sleep timeout' (Soon -1 1 180 -1 400) 'Windows sleeps in 0 s'
    Check 'sleep coming, sleep never' (Soon -1 1 0 -1 5000) 'no'
    Check 'sleep coming, sleep timeout unknown' (Soon -1 1 -1 -1 5000) 'no'
    Check 'sleep coming, the display timeout is not a sleep' (Soon -1 1 600 30 25) 'no'

    # A PC with modern standby stops the program at a sleep without telling it: a round of the engine that took this
    # long, in ms, was a sleep. Without modern standby Windows announces the wake itself.
    $sc = [MxBacklight.SleepComing]
    Check 'was stopped, 75 s, modern standby' ([string]$sc::WasStopped(75000, $true)) 'True'
    Check 'was stopped, a slow round of 9 s' ([string]$sc::WasStopped(9000, $true)) 'False'
    Check 'was stopped, 75 s, no modern standby' ([string]$sc::WasStopped(75000, $false)) 'False'

    # Whether the display goes off within 10 s and the away animations should end before it (D3): on battery only.
    # On the charger programs keep running when the display times out, also on a PC with modern standby.
    # Display timeout (0 never, below 0 not known), idle seconds, on battery.
    function DisplaySoon([int]$display, [double]$idle, [bool]$battery) {
        $w = [MxBacklight.SleepComing]::DisplayWhy($display, $idle, $battery)
        if ($null -eq $w) { return 'no' }
        return $w
    }
    Check 'display soon, on battery, 10 s before the display goes off' (DisplaySoon 30 20 $true) 'the display goes off in 10 s, on battery'
    Check 'display soon, on battery, 11 s before the display goes off' (DisplaySoon 30 19 $true) 'no'
    Check 'display soon, display never off' (DisplaySoon 0 5000 $true) 'no'
    Check 'display soon, display timeout not known' (DisplaySoon -1 5000 $true) 'no'
    Check 'display soon, on the charger' (DisplaySoon 30 25 $false) 'no'

    # The power plan as the program reads it, against powercfg. powercfg's last two hex values are the AC and
    # the DC index, in any Windows language. /qh, because some power plans hide the lid action from /q.
    function Powercfg-Value([string]$sub, [string]$setting, [bool]$dc) {
        $vals = @(powercfg /qh SCHEME_CURRENT $sub $setting | Select-String '0x[0-9a-fA-F]+\s*$' | ForEach-Object { $_.Matches[0].Value.Trim() })
        return [Convert]::ToInt32($vals[$(if ($dc) { -1 } else { -2 })], 16)
    }
    $pp = [MxBacklight.PowerPlan]
    Check 'power plan, sleep on battery' ([string]$pp::SleepTimeoutSeconds($true)) ([string](Powercfg-Value 'SUB_SLEEP' 'STANDBYIDLE' $true))
    Check 'power plan, sleep on the charger' ([string]$pp::SleepTimeoutSeconds($false)) ([string](Powercfg-Value 'SUB_SLEEP' 'STANDBYIDLE' $false))
    Check 'power plan, lid on battery' ([string]$pp::LidAction($true)) ([string](Powercfg-Value 'SUB_BUTTONS' 'LIDACTION' $true))
    Check 'power plan, display when locked, on battery' ([string]$pp::DisplayTimeoutSeconds($true, $true)) ([string](Powercfg-Value 'SUB_VIDEO' 'VIDEOCONLOCK' $true))
    Check 'power plan, display, on the charger' ([string]$pp::DisplayTimeoutSeconds($false, $false)) ([string](Powercfg-Value 'SUB_VIDEO' 'VIDEOIDLE' $false))
    Check 'power plan, display when locked, on the charger' ([string]$pp::DisplayTimeoutSeconds($false, $true)) ([string](Powercfg-Value 'SUB_VIDEO' 'VIDEOCONLOCK' $false))
    # powercfg /a lists the sleep states this PC has before its first blank line; modern standby is S0 low power idle.
    $states = ((powercfg /a | Out-String) -split '(\r?\n){2,}')[0]
    Check 'power plan, modern standby' ([string]$pp::ModernStandby()) ([string]($states -match 'S0'))
}
catch {
    $script:Fails++
    Note ("ERROR " + $_.Exception.Message + " (line " + $_.InvocationInfo.ScriptLineNumber + ")")
}

Note ("RESULT: $($script:Checks) checks, $($script:Fails) failed")
if ($script:Fails -gt 0) { exit 1 }
exit 0
