# Engine check for MX Keys Always Lit with steady light. A hold switches the light test on, the keyboard's
# own backlight off and takes the Easy-Switch keys, and every way out has to give all three back.
# Loads the engine from bin\MxKeysAlwaysLit.exe (build it first), drives it against the keyboard and reads
# the keyboard's state through a second, independent connection after every step. Needs nobody at the
# keyboard. The light goes on and off a few times; the whole run takes about four minutes.
#
#   powershell -NoProfile -ExecutionPolicy Bypass -File tests\engine-check.ps1              about 180 checks
#   powershell -NoProfile -ExecutionPolicy Bypass -File tests\engine-check.ps1 -Stress 10   quick lock and unlock cycles
#   powershell -NoProfile -ExecutionPolicy Bypass -File tests\engine-check.ps1 -Noise 6     late answers on purpose
#
# Does not start while the program runs (quit it from its tray menu) or while the PC was used in the last
# two minutes. The log goes to bin\, and its last line reads "RESULT: <n> checks, <n> failed, ...".
# Whatever happens, it leaves the keyboard in its normal state: light test off, hidden features off,
# own backlight enabled, Easy-Switch keys with the keyboard.
param([string]$Exe = '', [string]$Out = '', [int]$Stress = 0, [int]$Noise = 0, [int]$MinIdleSeconds = 120)
$ErrorActionPreference = 'Stop'
$here = Split-Path -Parent $MyInvocation.MyCommand.Path
$binDir = Join-Path (Split-Path -Parent $here) 'bin'
if (-not $Exe) { $Exe = Join-Path $binDir 'MxKeysAlwaysLit.exe' }
if (-not (Test-Path -LiteralPath $binDir)) { [void](New-Item -ItemType Directory -Path $binDir) }
if (-not $Out) { $Out = Join-Path $binDir $(if ($Stress -gt 0) { 'engine-stress-log.txt' } elseif ($Noise -gt 0) { 'engine-noise-log.txt' } else { 'engine-check-log.txt' }) }

Add-Type -TypeDefinition @'
using System;
using System.Collections.Generic;
using System.IO;
using System.Runtime.InteropServices;
public static class EngineLog
{
    private static readonly object gate = new object();
    public static string Path;
    private static readonly List<string> lines = new List<string>();
    public static void Write(string s)
    {
        string line = DateTime.Now.ToString("HH:mm:ss.fff ") + s;
        lock (gate) { lines.Add(line); File.AppendAllText(Path, line + "\r\n"); }
    }
    public static void Engine(string s) { Write("   engine: " + s); }
    public static Action<string> Sink() { return Engine; }
    public static string[] Snapshot() { lock (gate) { return lines.ToArray(); } }

    [StructLayout(LayoutKind.Sequential)]
    private struct LASTINPUTINFO { public uint cbSize; public uint dwTime; }
    [DllImport("user32.dll")]
    private static extern bool GetLastInputInfo(ref LASTINPUTINFO info);
    public static int IdleSeconds()
    {
        LASTINPUTINFO i = new LASTINPUTINFO();
        i.cbSize = 8;
        if (!GetLastInputInfo(ref i)) return -1;
        return (int)(unchecked((uint)Environment.TickCount - i.dwTime) / 1000);
    }
}
'@
[EngineLog]::Path = $Out

$running = @(Get-Process -Name 'MxKeysAlwaysLit' -ErrorAction SilentlyContinue)
if ($running.Count -gt 0) {
    Set-Content -LiteralPath $Out -Value ("engine check not started: the program is running (pid " + (($running | ForEach-Object { $_.Id }) -join ', ') + "). Quit it first.") -Encoding UTF8
    exit 3
}
$idle = [EngineLog]::IdleSeconds()
if ($idle -ge 0 -and $idle -lt $MinIdleSeconds) {
    Set-Content -LiteralPath $Out -Value ("engine check not started: the PC was used $idle s ago.") -Encoding UTF8
    exit 4
}

if (-not (Test-Path -LiteralPath $Exe)) {
    Set-Content -LiteralPath $Out -Value ("engine check not started: $Exe was not found. Run build.cmd first.") -Encoding UTF8
    exit 2
}
# A copy is loaded, so that the exe itself stays free for the next build.
$copyDir = Join-Path $binDir 'engine-check-copy'
if (-not (Test-Path $copyDir)) { [void](New-Item -ItemType Directory -Path $copyDir) }
$copy = Join-Path $copyDir 'MxKeysAlwaysLit.exe'
Copy-Item -LiteralPath $Exe -Destination $copy -Force
[void][Reflection.Assembly]::LoadFrom($copy)
Set-Content -LiteralPath $Out -Value ("engine check, " + (Get-Date -Format 'yyyy-MM-dd HH:mm:ss') + ", " + (Get-Item $Exe).VersionInfo.FileVersion + ", PC idle for $idle s") -Encoding UTF8
$script:Fails = 0
$script:Checks = 0
function Note([string]$m) { [EngineLog]::Write($m) }
function Check([string]$what, [string]$got, [string]$want) {
    $script:Checks++
    if ($got -eq $want) { Note ("PASS  $what = $got") }
    else { $script:Fails++; Note ("FAIL  $what = $got, wanted $want") }
}
function Hex($bytes, [int]$n) {
    if ($null -eq $bytes) { return 'none' }
    return (($bytes | Select-Object -First $n | ForEach-Object { $_.ToString('x2') }) -join ' ')
}

# ---- the second connection, with its own software id so that answers cannot be mixed up
function Find-Keyboard {
    $cols = [MxBacklight.HidFinder]::Find()
    $groups = $cols | Group-Object Interface | Sort-Object { if ($_.Group[0].UsagePage -eq 0xFF43) { 0 } else { 1 } }
    foreach ($g in $groups) {
        $link = [MxBacklight.HidppLink]::Open([MxBacklight.HidCollection[]]@($g.Group))
        if ($null -eq $link) { continue }
        $link.SoftwareId = 0x07
        $devs = if ($link.UsagePage -eq 0xFF43) { @(0xFF) } else { @(1, 2, 3, 4, 5, 6, 0xFF) }
        foreach ($dev in $devs) {
            $t = [MxBacklight.BacklightTarget]::Probe($link, $dev, 800, 2)
            if ($null -ne $t) { return $t }
        }
        $link.Dispose()
    }
    return $null
}
function Req([int]$feat, [int]$fn, [byte[]]$a) {
    $e = 0
    $r = $null
    for ($try = 0; $try -lt 3; $try++) {
        $r = $script:T.Link.Request($script:T.Device, $feat, $fn, $a, 1200, [ref]$e)
        if ($null -ne $r -or $e -ne -1) { break }
    }
    return @{ r = $r; e = $e }
}
function Root-Index([int]$feature) {
    $x = Req 0 0 ([byte[]]@((($feature -shr 8) -band 0xFF), ($feature -band 0xFF), 0))
    if ($null -ne $x.r) { return [int]$x.r[0] }
    return -1
}
function Read-Switch {
    $x = Req $script:iHidden 0 $null
    if ($null -ne $x.r) { return [string]$x.r[0] }
    return "error $($x.e)"
}
function Set-Switch([int]$on) {
    $x = Req $script:iHidden 1 ([byte[]]@($on))
    if ($null -eq $x.r) { Note "      could not set the hidden switch to ${on}: error $($x.e)" }
}
function Read-Test {
    $x = Req $script:iTest 1 $null
    if ($null -ne $x.r) { return (Hex $x.r 3) }
    return "error $($x.e)"
}
# The test state can only be read while the switch is on. Leaves the switch as it found it.
function Read-TestQuietly {
    $was = Read-Switch
    if ($was -ne '1') { Set-Switch 1 }
    $v = Read-Test
    if ($was -ne '1') { Set-Switch 0 }
    return $v
}
function Read-Enabled {
    $e = 0
    $c = $script:T.GetConfig([ref]$e)
    if ($null -ne $c) { return [string]$c[0] }
    return "error $e"
}
# A refresh switches the own backlight off for a moment: on counts as soon as one reading says so.
function Read-EnabledSettled {
    $v = ''
    for ($i = 0; $i -lt 3; $i++) {
        $v = Read-Enabled
        if ($v -eq '1') { return $v }
        Start-Sleep -Milliseconds 150
    }
    return $v
}
function Set-Enabled([bool]$on) {
    $e = 0
    $c = $script:T.GetConfig([ref]$e)
    if ($null -eq $c) { Note "      could not read the backlight setting: error $e"; return }
    $ok = $script:T.SetConfig([MxBacklight.BacklightTarget]::BuildSet($c, $on, 0xFF), [ref]$e)
    if (-not $ok) { Note "      could not write the backlight setting: error $e" }
}
# The Easy-Switch keys 1, 2, 3 (controls 0xD1 to 0xD3): + = with a program, - = with the keyboard.
$CIDS = @(0xD1, 0xD2, 0xD3)
function Read-Keys {
    $parts = @()
    for ($i = 0; $i -lt 3; $i++) {
        $cid = $CIDS[$i]
        $got = -1
        for ($try = 0; $try -lt 3 -and $got -lt 0; $try++) {
            $x = Req $script:iKeys 2 ([byte[]]@(0, $cid))
            if ($null -eq $x.r) { break }
            # The answer names its key, so a late answer for another key is not taken for this one.
            if ($x.r.Length -ge 3 -and $x.r[0] -eq 0 -and $x.r[1] -eq $cid) { $got = [int]$x.r[2] }
        }
        if ($got -lt 0) { $parts += ('D' + ($i + 1) + '?') }
        elseif (($got -band 1) -ne 0) { $parts += ('D' + ($i + 1) + '+') }
        else { $parts += ('D' + ($i + 1) + '-') }
    }
    return ($parts -join ' ')
}
function Set-Keys([bool]$divert) {
    $flags = if ($divert) { 3 } else { 2 }
    foreach ($cid in $CIDS) {
        $x = Req $script:iKeys 3 ([byte[]]@(0, $cid, $flags, 0, 0))
        if ($null -eq $x.r) { Note "      could not set key $($cid.ToString('x2')): error $($x.e)" }
    }
}
# What a hold that was never ended leaves behind, made through the second connection.
function Make-Leftovers([bool]$test, [bool]$own, [bool]$keys) {
    if ($test) { Set-Switch 1; [void](Req $script:iTest 2 ([byte[]]@(0x10, 0, 0))) }
    if ($own) { Set-Enabled $false }
    if ($keys) { Set-Keys $true }
}
function Count-Log([string]$pattern) {
    return @([EngineLog]::Snapshot() | Where-Object { $_ -match $pattern }).Count
}
function Last-Log([string]$pattern) {
    return (@([EngineLog]::Snapshot() | Where-Object { $_ -match $pattern }) | Select-Object -Last 1)
}
# Waits until the engine has logged the pattern once more than before. Returns the milliseconds it took, or -1.
function Wait-Log([string]$pattern, [int]$before, [int]$timeoutMs) {
    $sw = [Diagnostics.Stopwatch]::StartNew()
    while ($sw.ElapsedMilliseconds -lt $timeoutMs) {
        if ((Count-Log $pattern) -gt $before) { return [int]$sw.ElapsedMilliseconds }
        Start-Sleep -Milliseconds 50
    }
    return -1
}
$HOLD = 'holding the light on with the factory light test'
$END = 'light test ended'
$OWNOFF = 'its own backlight is off while the light is held'
$KEYSIN = 'its Easy-Switch keys come to this app while the light is held'
$LEFT = 'as a hold that was not ended leaves it'
$OWNON = 'own backlight on again'
$KEYSBACK = 'Easy-Switch keys back with the keyboard'
$KEYSSETTING = 'its Easy-Switch keys are back with the keyboard, as the settings say'
$OWNOUTSIDE = 'something switched its own backlight on again during the hold'
$KEYSOUTSIDE = 'something gave the Easy-Switch keys back to the keyboard during the hold'
$FORGOT = 'the keyboard had forgotten the hold'
$ALLIN = 'D1+ D2+ D3+'
$ALLOUT = 'D1- D2- D3-'

function Expect-Held([string]$step) {
    Check "$step, hidden switch" (Read-Switch) '1'
    Check "$step, light test state" (Read-Test) '10 00 00'
    Check "$step, own backlight enabled" (Read-Enabled) '0'
    Check "$step, Easy-Switch keys" (Read-Keys) $ALLIN
}
function Expect-Free([string]$step) {
    Check "$step, hidden switch" (Read-Switch) '0'
    Check "$step, light test state" (Read-TestQuietly) '00 00 00'
    Check "$step, own backlight enabled" (Read-EnabledSettled) '1'
    Check "$step, Easy-Switch keys" (Read-Keys) $ALLOUT
}
function Expect-Hold([string]$step, [scriptblock]$action, [switch]$NoOwnLine) {
    $n = Count-Log $HOLD
    $o = Count-Log $OWNOFF
    $kk = Count-Log $KEYSIN
    & $action
    $ms = Wait-Log $HOLD $n 9000
    Check "$step, the engine holds again" ([string]($ms -ge 0)) 'True'
    if (-not $NoOwnLine) { Check "$step, own backlight switched off" ([string]((Wait-Log $OWNOFF $o 6000) -ge 0)) 'True' }
    Check "$step, Easy-Switch keys taken" ([string]((Wait-Log $KEYSIN $kk 8000) -ge 0)) 'True'
    Start-Sleep -Milliseconds 1500
    Expect-Held $step
    Note "      (held after $ms ms)"
}
function Expect-Release([string]$step, [string]$why, [scriptblock]$action) {
    $n = Count-Log $END
    & $action
    $ms = Wait-Log $END $n 9000
    Check "$step, the engine ended the test" ([string]($ms -ge 0)) 'True'
    $last = Last-Log $END
    Check "$step, reason logged" ([string]($last -match [regex]::Escape("($why)"))) 'True'
    Check "$step, own backlight on again, logged" ([string]($last -match $OWNON)) 'True'
    Check "$step, keys given back, logged" ([string]($last -match $KEYSBACK)) 'True'
    Start-Sleep -Milliseconds 300
    Expect-Free $step
    Note "      (ended after $ms ms)"
    Start-Sleep -Milliseconds 1500
}
function New-Settings {
    $s = New-Object MxBacklight.KeeperSettings
    $s.KeepLitOnBattery = $true
    $s.SteadyLight = $true
    $s.HandleEasySwitchKeys = $true
    $s.Verbose = $true
    $s.IdlePauseMinutes = 0
    return $s
}
function Clean-Up {
    if ((Read-Switch) -ne '0' -or (Read-TestQuietly) -ne '00 00 00') {
        Set-Switch 1
        [void](Req $script:iTest 2 ([byte[]]@(0, 0, 0)))
        Set-Switch 0
        Note ("cleanup: hidden switch " + (Read-Switch) + ", light test state " + (Read-TestQuietly))
    }
    if ((Read-Enabled) -ne '1') { Set-Enabled $true; Note ("cleanup: own backlight enabled " + (Read-Enabled)) }
    if ((Read-Keys) -ne $ALLOUT) { Set-Keys $false; Note ("cleanup: Easy-Switch keys " + (Read-Keys)) }
}
function Find-Features {
    $script:T = Find-Keyboard
    if ($null -eq $script:T) { throw 'no keyboard found' }
    $script:iHidden = Root-Index 0x1E00
    $script:iTest = Root-Index 0x18A1
    $script:iKeys = Root-Index 0x1B04
    Note "keyboard: $($script:T.Name) via $($script:T.Transport), hidden switch at $($script:iHidden), light test at $($script:iTest), keys at $($script:iKeys)"
    if ($script:iHidden -le 0 -or $script:iTest -le 0 -or $script:iKeys -le 0) { throw 'this keyboard lacks a feature this check needs' }
}

if ($Noise -gt 0) {
    # Late answers on purpose. While the engine starts and looks its features up, this connection sends
    # Root lookups under the engine's own software id, so that answers to questions the engine never
    # asked reach it, as a late answer would. Only the name and the battery features are looked up: if an
    # engine took one of those answers for another feature, it could only send reads there.
    # Afterwards the engine must have found everything where it is: the right name, a hold that works.
    $kn = $null
    try {
        Find-Features
        Expect-Free 'noise, before'
        $sn = New-Settings
        $kn = New-Object MxBacklight.Keeper($sn, [EngineLog]::Sink())
        $nh = Count-Log $HOLD
        $no = Count-Log $OWNOFF
        $nk = Count-Log $KEYSIN
        # Also questions about single controls of the key list (reads), which the engine asks when it
        # looks for the Easy-Switch keys.
        $nc = 0
        $cx = Req $script:iKeys 0 $null
        if ($null -ne $cx.r) { $nc = [int]$cx.r[0] }
        $sent = 0
        $sentKeys = 0
        $ci = 0
        $kn.Start()
        $sw = [Diagnostics.Stopwatch]::StartNew()
        while ($sw.ElapsedMilliseconds -lt ($Noise * 1000)) {
            foreach ($f in @(0x1000, 0x0005)) {
                [void]$script:T.Link.Send($script:T.Device, 0, 0, ([byte[]]@((($f -shr 8) -band 0xFF), ($f -band 0xFF), 0)), 0x0D, 200)
                $sent++
                Start-Sleep -Milliseconds 120
            }
            if ($nc -gt 0) {
                [void]$script:T.Link.Send($script:T.Device, $script:iKeys, 1, ([byte[]]@([byte]($ci % $nc))), 0x0D, 200)
                $sentKeys++
                $ci += 7
                Start-Sleep -Milliseconds 120
            }
        }
        Note "      $sent lookups and $sentKeys questions about controls ($nc in the list) sent under the engine's software id (0x0D) in $Noise s"
        Check 'noise, the engine holds' ([string]((Wait-Log $HOLD $nh 12000) -ge 0)) 'True'
        Check 'noise, own backlight switched off' ([string]((Wait-Log $OWNOFF $no 8000) -ge 0)) 'True'
        Check 'noise, Easy-Switch keys taken' ([string]((Wait-Log $KEYSIN $nk 8000) -ge 0)) 'True'
        Start-Sleep -Milliseconds 1500
        $st = @($kn.GetStatus())
        $name = if ($st.Count -ge 1) { $st[0].Name } else { '' }
        Note ("      the engine calls it '" + ($name -replace '[^\x20-\x7E]', '?') + "', this connection '" + $script:T.Name + "'")
        Check 'noise, keyboard name' ([string]($name -eq $script:T.Name -and $name.Length -gt 0)) 'True'
        Check 'noise, battery not taken for low' ([string]($st.Count -ge 1 -and -not $st[0].BatteryLow)) 'True'
        Check 'noise, status says holding' ([string]($st.Count -ge 1 -and $st[0].Holding)) 'True'
        Check 'noise, status says keys handled here' ([string]($st.Count -ge 1 -and $st[0].SwitchKeys)) 'True'
        Expect-Held 'noise'
        $n = Count-Log $END
        $kn.Stop()
        $kn = $null
        Check 'noise, stop, handed back' ([string]((Count-Log $END) -gt $n)) 'True'
        Expect-Free 'noise, end'
    }
    catch {
        $script:Fails++
        Note ("ERROR " + $_.Exception.Message + " at line " + $_.InvocationInfo.ScriptLineNumber)
    }
    finally {
        if ($null -ne $kn) { try { $kn.Stop() } catch { } }
        if ($null -ne $script:T) {
            try { Clean-Up } catch { Note ("cleanup failed: " + $_.Exception.Message) }
            try { $script:T.Link.Dispose() } catch { }
        }
        $lost = Count-Log 'did not confirm|stopped answering|refused|engine error'
        Note ("RESULT: $($script:Checks) checks, $($script:Fails) failed, $lost engine complaints")
    }
    exit
}

if ($Stress -gt 0) {
    # Many quick lock and unlock cycles while this script keeps talking to the keyboard on its own
    # connection, which makes commands collide and answers arrive late. After every cycle the
    # keyboard itself has to say that the test is over, its own backlight is on and the keys are its own.
    $ks = $null
    try {
        Find-Features
        Expect-Free 'stress, before'
        $ks = New-Object MxBacklight.Keeper((New-Settings), [EngineLog]::Sink())
        $n = Count-Log $HOLD
        $ks.Start()
        Check 'stress, start' ([string]((Wait-Log $HOLD $n 9000) -ge 0)) 'True'
        for ($c = 1; $c -le $Stress; $c++) {
            $sw = [Diagnostics.Stopwatch]::StartNew()
            $reads = 0
            while ($sw.ElapsedMilliseconds -lt 1250) { [void](Read-Switch); [void](Read-Test); $reads += 2 }
            $n = Count-Log $END
            $ks.Locked = $true
            $sw2 = [Diagnostics.Stopwatch]::StartNew()
            while ($sw2.ElapsedMilliseconds -lt 400) { [void](Read-Switch); $reads++ }
            $ms = Wait-Log $END $n 12000
            $state = Read-TestQuietly
            $switch = Read-Switch
            $own = Read-EnabledSettled
            $keys = Read-Keys
            $script:Checks++
            if ($ms -ge 0 -and $state -eq '00 00 00' -and $switch -eq '0' -and $own -eq '1' -and $keys -eq $ALLOUT) {
                Note "PASS  stress cycle ${c}: ended after $ms ms, $reads reads sent meanwhile, test $state, switch $switch, own backlight $own, keys $keys"
            }
            else { $script:Fails++; Note "FAIL  stress cycle ${c}: ended after $ms ms, test $state, switch $switch, own backlight $own, keys $keys" }
            $n = Count-Log $HOLD
            $ks.Locked = $false
            $ms = Wait-Log $HOLD $n 9000
            if ($ms -lt 0) { $script:Fails++; Note "FAIL  stress cycle ${c}: the engine did not hold again" }
        }
        $ks.Stop()
        $ks = $null
        Expect-Free 'stress, end'
    }
    catch {
        $script:Fails++
        Note ("ERROR " + $_.Exception.Message + " at line " + $_.InvocationInfo.ScriptLineNumber)
    }
    finally {
        if ($null -ne $ks) { try { $ks.Stop() } catch { } }
        if ($null -ne $script:T) {
            try { Clean-Up } catch { Note ("cleanup failed: " + $_.Exception.Message) }
            try { $script:T.Link.Dispose() } catch { }
        }
        $lost = Count-Log 'did not confirm|stopped answering|refused|engine error'
        Note ("RESULT: $($script:Checks) checks, $($script:Fails) failed, $lost engine complaints")
    }
    exit
}

$k = $null
$k2 = $null
$k3 = $null
$k4 = $null
$k5 = $null
try {
    Find-Features
    Expect-Free '0 before'

    # The light test as frames, and what a visit to another computer leaves behind.
    $why = ''; $e = 0; $leftOn = $false   # not $left: PowerShell names ignore case, and $LEFT is the log pattern below
    Check '0a find the light test' ([string]$script:T.FindLightTest([ref]$why)) '1'
    Check '0a lights listed' (Hex $script:T.LightTestLights 3) '1b 00 07'
    Check '0a show a frame' ([string]$script:T.LightTestShow([byte[]](0x01, 0, 0x02), [ref]$e)) 'True'
    Check '0a frame read back' (Read-Test) '01 00 02'
    [void]$script:T.LightTestShow([byte[]](0xFF, 0xFF, 0xFF), [ref]$e)
    Check '0a bits outside the list are masked' (Read-Test) '1b 00 07'
    Check '0a end' ([string]$script:T.LightTestRelease([ref]$e)) 'True'
    Expect-Free '0a'
    Set-Switch 1; [void](Req $script:iTest 2 ([byte[]](0x01, 0, 0x04))); Set-Switch 0    # as an Easy-Switch visit leaves it
    $fresh = [MxBacklight.BacklightTarget]::Probe($script:T.Link, $script:T.Device, 800, 2)
    Check '0b leftover found' ("$($fresh.LookForLeftover([ref]$leftOn, [ref]$why)) $leftOn") '1 True'
    Check '0b leftover ended' ([string]$fresh.LightTestRelease([ref]$e)) 'True'
    Expect-Free '0b'
    $fresh = [MxBacklight.BacklightTarget]::Probe($script:T.Link, $script:T.Device, 800, 2)
    Check '0c nothing left' ("$($fresh.LookForLeftover([ref]$leftOn, [ref]$why)) $leftOn") '1 False'
    Check '0c hidden switch off again' (Read-Switch) '0'

    $s = New-Settings
    $k = New-Object MxBacklight.Keeper($s, [EngineLog]::Sink())
    Expect-Hold '1 start' { $k.Start() }
    $st = @($k.GetStatus())
    Check '1 start, status says holding' ([string]($st.Count -ge 1 -and $st[0].Holding)) 'True'
    Check '1 start, status says keys handled here' ([string]($st.Count -ge 1 -and $st[0].SwitchKeys)) 'True'

    Expect-Release '2 lock' 'paused' { $k.Locked = $true }
    Check '2 lock, cause' ([string]$k.Cause) 'Locked'
    $st = @($k.GetStatus())
    Check '2 lock, status says keys with the keyboard' ([string]($st.Count -ge 1 -and -not $st[0].SwitchKeys)) 'True'
    Expect-Hold '3 unlock' { $k.Locked = $false }

    Expect-Release '4 display off' 'paused' { $k.DisplayOff = $true }
    Check '4 display off, cause' ([string]$k.Cause) 'DisplayOff'
    Expect-Hold '5 display on' { $k.DisplayOff = $false }

    # The sleep call itself has to come back with everything handed back: Windows gives a program about two seconds.
    Start-Sleep -Milliseconds 1300     # let the link settle: this step measures time
    $n = Count-Log $END
    $sw = [Diagnostics.Stopwatch]::StartNew()
    $k.Sleep(1800)
    $took = [int]$sw.ElapsedMilliseconds
    Check '6 sleep, handed back before the call returned' ([string]((Count-Log $END) -gt $n)) 'True'
    $last = Last-Log $END
    Check '6 sleep, own backlight and keys in that line' ([string](($last -match $OWNON) -and ($last -match $KEYSBACK))) 'True'
    Note "      (the sleep call returned after $took ms)"
    Expect-Free '6 sleep'
    Check '6 sleep, cause' ([string]$k.Cause) 'Sleep'
    Start-Sleep -Milliseconds 1500
    Expect-Hold '7 wake up' { $k.WakeUp() }

    Expect-Release '8 pause from the menu' 'paused' { $k.Paused = $true }
    Expect-Hold '9 resume' { $k.Paused = $false }

    $st = @($k.GetStatus())
    if ($st.Count -ge 1 -and $st[0].PowerKnown -and $st[0].ExternalPower) {
        Note 'INFO  the keyboard is on its cable, so steps 10 and 11 switch the cable setting'
        Expect-Release '10 cable switch off' 'this power source is left to the keyboard' { $s.KeepLitOnCable = $false; $k.SettingsChanged() }
        Expect-Hold '11 cable switch on' { $s.KeepLitOnCable = $true; $k.SettingsChanged() }
    }
    else {
        Expect-Release '10 battery switch off' 'this power source is left to the keyboard' { $s.KeepLitOnBattery = $false; $k.SettingsChanged() }
        Expect-Hold '11 battery switch on' { $s.KeepLitOnBattery = $true; $k.SettingsChanged() }
    }

    $r0 = Count-Log 'offSends='
    Expect-Release '12 steady light off' 'steady light was switched off' { $s.SteadyLight = $false; $k.SettingsChanged() }
    Check '12 steady light off, the engine refreshes instead' ([string]((Wait-Log 'offSends=' $r0 9000) -ge 0)) 'True'
    Expect-Hold '13 steady light on' { $s.SteadyLight = $true; $k.SettingsChanged() }

    # The Easy-Switch setting switched during a hold: the keys go back at once, and come again.
    $n = Count-Log $KEYSSETTING
    $s.HandleEasySwitchKeys = $false
    $k.SettingsChanged()
    Check '13b keys setting off, keys given back during the hold' ([string]((Wait-Log $KEYSSETTING $n 6000) -ge 0)) 'True'
    Start-Sleep -Milliseconds 500
    Check '13b keys setting off, Easy-Switch keys' (Read-Keys) $ALLOUT
    Check '13b keys setting off, light test state' (Read-Test) '10 00 00'
    Check '13b keys setting off, own backlight enabled' (Read-Enabled) '0'
    $st = @($k.GetStatus())
    Check '13b keys setting off, status says keys with the keyboard' ([string]($st.Count -ge 1 -and -not $st[0].SwitchKeys)) 'True'
    $n = Count-Log $KEYSIN
    $s.HandleEasySwitchKeys = $true
    $k.SettingsChanged()
    Check '13c keys setting on, keys taken again' ([string]((Wait-Log $KEYSIN $n 6000) -ge 0)) 'True'
    Start-Sleep -Milliseconds 500
    Expect-Held '13c keys setting on'

    # Another program switches the own backlight on and gives the keys back: the next check, at most
    # ten seconds later, puts both right.
    $o = Count-Log $OWNOUTSIDE
    $kc = Count-Log $KEYSOUTSIDE
    Set-Enabled $true
    Set-Keys $false
    Note ("      changed from outside: own backlight enabled " + (Read-Enabled) + ", keys " + (Read-Keys))
    $ms = Wait-Log $OWNOUTSIDE $o 14000
    Check '13d changed from outside, own backlight switched off again' ([string]($ms -ge 0)) 'True'
    Check '13d changed from outside, keys taken again' ([string]((Wait-Log $KEYSOUTSIDE $kc 4000) -ge 0)) 'True'
    Note "      (noticed after $ms ms)"
    Start-Sleep -Milliseconds 500
    Expect-Held '13d changed from outside'

    # The keyboard forgets the hidden switch, as it does after an off and on or a trip to another computer.
    $n = Count-Log $FORGOT
    Set-Switch 0
    $ms = Wait-Log $FORGOT $n 6000
    Check '13e hidden switch off from outside, the engine holds again' ([string]($ms -ge 0)) 'True'
    Note "      (noticed after $ms ms)"
    Start-Sleep -Milliseconds 1000
    Expect-Held '13e hidden switch off from outside'

    $n = Count-Log $END
    $k.Stop()
    $k = $null
    Check '14 stop, handed back' ([string]((Count-Log $END) -gt $n)) 'True'
    $last = Last-Log $END
    Check '14 stop, reason logged' ([string]($last -match '\(leaving\)')) 'True'
    Check '14 stop, own backlight and keys in that line' ([string](($last -match $OWNON) -and ($last -match $KEYSBACK))) 'True'
    Expect-Free '14 stop'
    Start-Sleep -Milliseconds 1500

    # For the record: does the test survive the hidden switch going off? Nothing depends on the answer.
    Set-Switch 1
    [void](Req $script:iTest 2 ([byte[]]@(0x10, 0, 0)))
    Set-Switch 0
    Start-Sleep -Milliseconds 1000
    Set-Switch 1
    Note ("INFO  light test state after the hidden switch was off for a second: " + (Read-Test))

    # What a crash in the middle of a hold leaves: test on, own backlight off, keys with a program.
    # A new start that wants the light takes it all over, and its stop gives it all back.
    Make-Leftovers $true $true $true
    Expect-Held '15 left over from a crash'
    $l = Count-Log $LEFT
    $s2 = New-Settings
    $k2 = New-Object MxBacklight.Keeper($s2, [EngineLog]::Sink())
    Expect-Hold '16 new start after a crash' { $k2.Start() } -NoOwnLine
    Check '16 new start after a crash, the leftover was noticed' ([string]((Count-Log $LEFT) -gt $l)) 'True'
    $n = Count-Log $END
    $k2.Stop()
    $k2 = $null
    $last = Last-Log $END
    Check '16 stop, handed back' ([string]((Count-Log $END) -gt $n)) 'True'
    Check '16 stop, own backlight and keys in that line' ([string](($last -match $OWNON) -and ($last -match $KEYSBACK))) 'True'
    Expect-Free '16 stop'
    Start-Sleep -Milliseconds 1500

    # The same, but the new start does not want the light (paused): it hands everything back at once.
    Make-Leftovers $true $true $true
    $l = Count-Log $LEFT
    $s3 = New-Settings
    $k3 = New-Object MxBacklight.Keeper($s3, [EngineLog]::Sink())
    $k3.Paused = $true
    Expect-Release '17 start while paused, after a crash' 'paused' { $k3.Start() }
    Check '17 start while paused, the leftover was noticed' ([string]((Count-Log $LEFT) -gt $l)) 'True'
    $k3.Stop()
    $k3 = $null

    # Only the keys left with a program (stopped hard while it was handing back): the next start gives them back.
    Make-Leftovers $false $false $true
    Check '18 keys left over, Easy-Switch keys' (Read-Keys) $ALLIN
    $s4 = New-Settings
    $k4 = New-Object MxBacklight.Keeper($s4, [EngineLog]::Sink())
    $k4.Paused = $true
    $n = Count-Log $KEYSBACK
    $k4.Start()
    Check '18 start while paused, keys given back' ([string]((Wait-Log $KEYSBACK $n 9000) -ge 0)) 'True'
    $last = Last-Log $KEYSBACK
    Check '18 start while paused, reason logged' ([string]($last -match '\(paused\)')) 'True'
    Check '18 start while paused, nothing else in that line' ([string](-not ($last -match $OWNON) -and -not ($last -match $END))) 'True'
    Start-Sleep -Milliseconds 300
    Expect-Free '18 keys left over'
    $k4.Stop()
    $k4 = $null
    Start-Sleep -Milliseconds 1500

    # Steady light switched off after a crash: own backlight and keys are put right, the light test is left
    # alone (it needs the hidden features, and only an off and on would end it).
    Make-Leftovers $true $true $true
    $s5 = New-Settings
    $s5.SteadyLight = $false
    $k5 = New-Object MxBacklight.Keeper($s5, [EngineLog]::Sink())
    $n = Count-Log $KEYSBACK
    $k5.Start()
    Check '19 start with steady light off after a crash, keys given back' ([string]((Wait-Log $KEYSBACK $n 9000) -ge 0)) 'True'
    $last = Last-Log $KEYSBACK
    Check '19 start with steady light off, own backlight in that line' ([string]($last -match $OWNON)) 'True'
    Check '19 start with steady light off, reason logged' ([string]($last -match '\(steady light was switched off\)')) 'True'
    Start-Sleep -Milliseconds 300
    Check '19 start with steady light off, own backlight enabled' (Read-EnabledSettled) '1'
    Check '19 start with steady light off, Easy-Switch keys' (Read-Keys) $ALLOUT
    Note ("INFO  19: light test left alone, as designed: hidden switch " + (Read-Switch) + ", light test state " + (Read-TestQuietly))
    $k5.Stop()
    $k5 = $null
    Set-Switch 1
    [void](Req $script:iTest 2 ([byte[]]@(0, 0, 0)))
    Set-Switch 0
    Start-Sleep -Milliseconds 500
    Expect-Free '20 end'
}
catch {
    $script:Fails++
    Note ("ERROR " + $_.Exception.Message + " at line " + $_.InvocationInfo.ScriptLineNumber)
}
finally {
    foreach ($e in @($k, $k2, $k3, $k4, $k5)) { if ($null -ne $e) { try { $e.Stop() } catch { } } }
    if ($null -ne $script:T) {
        # Whatever happened above, leave the keyboard as it was found.
        try { Clean-Up } catch { Note ("cleanup failed: " + $_.Exception.Message) }
        try { $script:T.Link.Dispose() } catch { }
    }
    $lost = Count-Log 'did not confirm|stopped answering|refused|engine error'
    Note ("RESULT: $($script:Checks) checks, $($script:Fails) failed, $lost engine complaints")
}
