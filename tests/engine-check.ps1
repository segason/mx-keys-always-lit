# Engine check for MX Keys Always Lit with steady light and animations. A hold switches the light test on,
# the keyboard's own backlight off and takes the Easy-Switch keys, an animation plays frames of the light
# test, and every way out has to give all of it back.
# Loads the engine from bin\MxKeysAlwaysLit.exe (build it first), drives it against the keyboard and reads
# the keyboard's state through a second, independent connection after every step. Needs nobody at the
# keyboard. The light goes on and off a few times: about ten minutes, seven and a half of them for the
# animation steps and the sleep steps.
#
#   powershell -NoProfile -ExecutionPolicy Bypass -File tests\engine-check.ps1              about 750 checks
#   powershell -NoProfile -ExecutionPolicy Bypass -File tests\engine-check.ps1 -Stress 10   quick lock and unlock cycles
#   powershell -NoProfile -ExecutionPolicy Bypass -File tests\engine-check.ps1 -Noise 6     late answers on purpose
#   powershell -NoProfile -ExecutionPolicy Bypass -File tests\engine-check.ps1 -AnimationsOnly   the animation steps alone
#   powershell -NoProfile -ExecutionPolicy Bypass -File tests\engine-check.ps1 -SleepOnly   the sleep steps alone
#
# -AnimationsOnly runs step 0, the light test steps 0a to 0d, the animation steps 21 to 42 and the sleep steps
# 43 to 47, without steps 1 to 20. It takes about eight minutes, and its log is bin\engine-animations-log.txt.
# -SleepOnly runs step 0 and the sleep steps 43 to 47 alone: about three minutes, log bin\engine-sleep-log.txt.
# (-SleepChild is for the script itself: step 47 starts it a second time, as the process that it then stops.)
# The animation steps move the mouse pointer by one pixel and back now and then, so that Windows counts input.
# Does not start while the program runs (quit it from its tray menu) or while the PC was used in the last
# two minutes. The log goes to bin\, and its last line reads "RESULT: <n> checks, <n> failed, ...".
# Whatever happens, it leaves the keyboard in its normal state: light test off, hidden features off,
# own backlight enabled, Easy-Switch keys with the keyboard.
param([string]$Exe = '', [string]$Out = '', [int]$Stress = 0, [int]$Noise = 0, [int]$MinIdleSeconds = 120, [switch]$AnimationsOnly, [switch]$SleepOnly, [string]$SleepChild = '')
$ErrorActionPreference = 'Stop'
$here = Split-Path -Parent $MyInvocation.MyCommand.Path
$binDir = Join-Path (Split-Path -Parent $here) 'bin'
if (-not $Exe) { $Exe = Join-Path $binDir 'MxKeysAlwaysLit.exe' }
if (-not (Test-Path -LiteralPath $binDir)) { [void](New-Item -ItemType Directory -Path $binDir) }
if (-not $Out) { $Out = Join-Path $binDir $(if ($Stress -gt 0) { 'engine-stress-log.txt' } elseif ($Noise -gt 0) { 'engine-noise-log.txt' } elseif ($AnimationsOnly) { 'engine-animations-log.txt' } elseif ($SleepOnly) { 'engine-sleep-log.txt' } else { 'engine-check-log.txt' }) }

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
    public static void Engine(string s) { Write("   engine: " + s); if (s.StartsWith("paused")) running.WaitOne(); }

    // As Windows does to a program when the PC goes to sleep: after Freeze the engine's thread stops at its next line
    // "paused...", which it logs before it hands anything back. Thaw lets it run on, as after the wake.
    private static readonly System.Threading.ManualResetEvent running = new System.Threading.ManualResetEvent(true);
    public static void Freeze() { running.Reset(); }
    public static void Thaw() { running.Set(); }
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

    // Stops every thread of a process, as Windows does at a sleep, and lets it run on.
    [DllImport("ntdll.dll")]
    private static extern int NtSuspendProcess(IntPtr process);
    [DllImport("ntdll.dll")]
    private static extern int NtResumeProcess(IntPtr process);
    public static int Suspend(System.Diagnostics.Process p) { return NtSuspendProcess(p.Handle); }
    public static int Resume(System.Diagnostics.Process p) { return NtResumeProcess(p.Handle); }

    // Input for Windows, as a person at the PC makes it: the pointer one pixel to the right and back.
    [StructLayout(LayoutKind.Sequential)]
    private struct MOUSEINPUT { public int dx; public int dy; public uint mouseData; public uint dwFlags; public uint time; public IntPtr dwExtraInfo; }
    [StructLayout(LayoutKind.Sequential)]
    private struct INPUT { public uint type; public MOUSEINPUT mi; }
    [DllImport("user32.dll")]
    private static extern uint SendInput(uint count, INPUT[] inputs, int size);
    public static uint Poke()
    {
        INPUT[] moves = new INPUT[2];
        moves[0].mi.dx = 1; moves[0].mi.dwFlags = 0x0001;      // INPUT_MOUSE, MOUSEEVENTF_MOVE
        moves[1].mi.dx = -1; moves[1].mi.dwFlags = 0x0001;
        return SendInput(2, moves, Marshal.SizeOf(typeof(INPUT)));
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
if (-not $SleepChild) {
    # A run that was stopped hard in step 47 leaves its second process standing, with the copy in use.
    Get-CimInstance Win32_Process -Filter "Name='powershell.exe'" | Where-Object { $_.CommandLine -match 'engine-check\.ps1.* -SleepChild Local' } | ForEach-Object { Stop-Process -Id $_.ProcessId -Force -ErrorAction SilentlyContinue }
    try { Copy-Item -LiteralPath $Exe -Destination $copy -Force }
    catch {
        Set-Content -LiteralPath $Out -Value ("engine check not started: " + $_.Exception.Message) -Encoding UTF8
        exit 2
    }
}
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
# Asked up to six times: the engine talks to the keyboard meanwhile, and a command of its own in the same radio slot
# pushes this question out. Three in a row were lost once (2026-12-29), which says nothing about the engine.
function Req([int]$feat, [int]$fn, [byte[]]$a) {
    $e = 0
    $r = $null
    for ($try = 0; $try -lt 6; $try++) {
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
$AWAY = 'animation away started'
$AWAYEND = 'animation away ended'
$GOODBYE = 'animation goodbye started'
$ARRIVAL = 'animation arrival started \(arrived\)'
$ARRIVALEND = 'animation arrival ended'
$LEFTTEST = 'a light of the light test was left on, by another computer or an earlier run'

function Expect-Held([string]$step) {
    Check "$step, hidden switch" (Read-Switch) '1'
    Check "$step, light test state" (Read-Test) '10 00 00'
    Check "$step, own backlight enabled" (Read-Enabled) '0'
    Check "$step, Easy-Switch keys" (Read-Keys) $ALLIN
}
# A light of the light test left on before the check, by another computer or an earlier run, is noted and cleared:
# the check is about the engine, not about the state the keyboard arrives in.
function Clear-Before {
    $state = Read-TestQuietly
    if ($state -eq '00 00 00' -or $state -match '^error') { return }
    Note "INFO  0: a light of the light test was left on before the check ($state), by another computer or an earlier run: cleared"
    Set-Switch 1
    [void](Req $script:iTest 2 ([byte[]]@(0, 0, 0)))
    Set-Switch 0
    Start-Sleep -Milliseconds 300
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
# The light test as frames, and what a visit to another computer leaves behind.
function Run-LightTestSteps {
    $why = ''; $e = 0; $leftOn = $false   # not $left: PowerShell names ignore case, and $LEFT is a log pattern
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
    # The let-go of a sleep can meet a frame under way. A dark frame takes no light, but it must not switch the hidden
    # features on again. The release has to: it cannot reach the test without them.
    Check '0d show a frame' ([string]$script:T.LightTestShow([byte[]](0x10, 0, 0), [ref]$e)) 'True'
    Check '0d let go, commands sent' ([string]$script:T.LetGoNow($false)) '3'
    Check '0d a dark frame is held back' ([string]$script:T.LightTestShow([byte[]](0, 0, 0), [ref]$e)) 'False'
    Check '0d a lit frame is held back' ([string]$script:T.LightTestShow([byte[]](0x10, 0, 0), [ref]$e)) 'False'
    Expect-Free '0d after the let-go'
    Check '0d release' ([string]$script:T.LightTestRelease([ref]$e)) 'True'
    Expect-Free '0d after the release'
    $script:T.TakeAgain()
    Check '0d a frame may be shown again' ([string]$script:T.LightTestShow([byte[]](0x10, 0, 0), [ref]$e)) 'True'
    Check '0d end' ([string]$script:T.LightTestRelease([ref]$e)) 'True'
    Expect-Free '0d end'
}

# 'True' when six reads of the light test, 500 ms apart, saw at least two different states. Six, not four: a read can
# wait 700 ms for an answer that the radio lost, and the pulse changes only every 1.25 s.
function Frames-Change {
    $seen = @{}
    $all = @()
    for ($i = 0; $i -lt 6; $i++) {
        $v = Read-Test
        $all += $v
        if ($v -notmatch '^error') { $seen[$v] = $true }
        if ($i -lt 5) { Start-Sleep -Milliseconds 500 }
    }
    Note ("      (frames read: " + ($all -join ' | ') + ")")
    return [string]($seen.Count -ge 2)
}
# Locks Windows for the engine and checks that the away animations start.
function Lock-Away([string]$step) {
    $n = Count-Log $AWAY
    $script:ka.Locked = $true
    Check "$step, away started" ([string]((Wait-Log $AWAY $n 6000) -ge 0)) 'True'
}
function Poke {
    $sent = [EngineLog]::Poke()
    if ($sent -ne 2) { Note "      the input for Windows did not go through ($sent of 2 moves)" }
}

# The animations, played by an engine with Animations on. The pulse changes once a second, so that reads
# through the second connection stay rare.
function Run-AnimationSteps {
    $script:sa = New-Settings
    $script:sa.Animations = $true
    $script:sa.AwayAnimation = 'pulse'
    $script:ka = New-Object MxBacklight.Keeper($script:sa, [EngineLog]::Sink())
    $sa = $script:sa
    $ka = $script:ka

    $n = Count-Log 'animation \w+ started'
    Expect-Hold '21 start with animations' { $ka.Start() }
    Check '21 nothing played at the start' ([string](Count-Log 'animation \w+ started')) ([string]$n)
    $n = Count-Log $AWAY; $ka.Locked = $true
    Check '22 lock, away started' ([string]((Wait-Log "$AWAY \(Windows is locked\)" $n 6000) -ge 0)) 'True'
    Check '22 frames change' (Frames-Change) 'True'
    Check '22 own backlight' (Read-Enabled) '0'
    Check '22 keys' (Read-Keys) $ALLIN
    Check '22 status' (@($ka.GetStatus())[0].Animation) 'away'
    $n = Count-Log $AWAYEND; $ka.DisplayOff = $true; Start-Sleep -Milliseconds 3000
    Check '23 display off keeps away' ([string](Count-Log $AWAYEND)) ([string]$n)
    Expect-Release '24 display on' 'paused' { $ka.DisplayOff = $false }
    Check '24 away ended for the display' ([string]((Last-Log $AWAYEND) -match 'the display is on again')) 'True'
    Check-Played '24 away' 'away' 0.1 -NoTiming
    Expect-Hold '25 unlock' { $ka.Locked = $false }
    $n = Count-Log 'animation goodbye started \(the display is off\)'
    Expect-Release '26 display off at the PC' 'paused' { $ka.DisplayOff = $true }
    Check '26 goodbye before the light went' ([string]((Count-Log 'animation goodbye started \(the display is off\)') -gt $n)) 'True'
    Check-Played '26 goodbye' 'goodbye' 0.15
    Expect-Hold '26b display on' { $ka.DisplayOff = $false }

    # A sleep cuts the goodbye short: the light is handed back before Sleep returns.
    $g = Count-Log $GOODBYE
    $ka.DisplayOff = $true
    Check '27 goodbye started' ([string]((Wait-Log $GOODBYE $g 6000) -ge 0)) 'True'
    $n = Count-Log $END
    $sw = [Diagnostics.Stopwatch]::StartNew()
    $ka.Sleep(1800)
    $took = $sw.ElapsedMilliseconds
    Check '27 handed back before the call returned' ([string]((Count-Log $END) -gt $n)) 'True'
    Check '27 within 1.9 s' ([string]($took -le 1900)) 'True'
    Note "      (Sleep returned after $took ms)"
    Start-Sleep -Milliseconds 300
    Expect-Free '27'
    $ka.DisplayOff = $false
    $wokeAt = [Diagnostics.Stopwatch]::StartNew()
    Expect-Hold '27b wake up' { $ka.WakeUp() }

    # No away animations start in the first 30 s after a wake: Windows may report the lock it took at the sleep
    # only then (AwayRules.WakeQuietSeconds). The lock lets the light go as without animations.
    $n = Count-Log $AWAY
    Expect-Release '27c lock right after the wake' 'paused' { $ka.Locked = $true }
    Check '27c no away animations' ([string](Count-Log $AWAY)) ([string]$n)
    Expect-Hold '27c unlock' { $ka.Locked = $false }
    $left = 31000 - $wokeAt.ElapsedMilliseconds
    if ($left -gt 0) { Start-Sleep -Milliseconds $left }

    # Input on this PC ends the away animations.
    Lock-Away '28'
    Expect-Release '28 input' 'paused' { Poke }
    Check '28 away ended for the input' ([string]((Last-Log $AWAYEND) -match 'input on this PC')) 'True'
    Expect-Hold '28b unlock' { $ka.Locked = $false }

    # Windows about to sleep: dark at once, no goodbye.
    Lock-Away '29'
    $g = Count-Log $GOODBYE
    Expect-Release '29 sleep soon' 'paused' { $ka.SleepSoon = $true }
    Check '29 no goodbye' ([string](Count-Log $GOODBYE)) ([string]$g)
    Check '29 away ended for the sleep' ([string]((Last-Log $AWAYEND) -match 'Windows is about to sleep')) 'True'
    $ka.SleepSoon = $false
    Poke
    Expect-Hold '29b unlock' { $ka.Locked = $false }

    # A PC with modern standby: the display going off ends the away animations at once, without the goodbye
    # (at a sleep Windows stops the program within half a second), and the light goes. See also steps 43 to 46.
    $ka.StandbyAtDisplayOff = $true
    Lock-Away '29c'
    $g = Count-Log $GOODBYE
    Expect-Release '29c display off, standby PC' 'paused' { $ka.DisplayOff = $true }
    Check '29c no goodbye' ([string](Count-Log $GOODBYE)) ([string]$g)
    Check '29c away ended for the standby' ([string]((Last-Log $AWAYEND) -match 'maybe for a sleep')) 'True'
    $ka.DisplayOff = $false
    Start-Sleep -Milliseconds 500
    Expect-Hold '29d unlock' { $ka.Locked = $false }
    $ka.StandbyAtDisplayOff = $false

    # The display goes off within 10 s (D3: on battery): the goodbye, then dark.
    Lock-Away '29e'
    $g = Count-Log 'animation goodbye started \(the display goes off soon\)'
    $n = Count-Log $END
    $ka.DisplaySoon = $true
    Check '29e goodbye' ([string]((Wait-Log 'animation goodbye started \(the display goes off soon\)' $g 6000) -ge 0)) 'True'
    Check '29e handed back' ([string]((Wait-Log $END $n 9000) -ge 0)) 'True'
    Start-Sleep -Milliseconds 300
    Expect-Free '29e'
    $ka.DisplaySoon = $false
    Poke
    Expect-Hold '29f unlock' { $ka.Locked = $false }

    # Time up: the goodbye, then dark until somebody is back.
    $sa.AwayMaxMinutes = 0.2
    $g = Count-Log 'animation goodbye started \(after 0\.2 min\)'
    $o = Count-Log 'away animations: over'
    $n = Count-Log $END
    Lock-Away '30'
    Check '30 time up, goodbye' ([string]((Wait-Log 'animation goodbye started \(after 0\.2 min\)' $g 20000) -ge 0)) 'True'
    Check '30 away animations over, logged' ([string]((Count-Log 'away animations: over') -gt $o)) 'True'
    Check '30 handed back' ([string]((Wait-Log $END $n 9000) -ge 0)) 'True'
    Check-Played '30 away' 'away' 0.1
    Start-Sleep -Milliseconds 300
    Expect-Free '30'
    Poke
    Expect-Hold '30b unlock' { $ka.Locked = $false }
    $sa.AwayMaxMinutes = 15

    # Animations switched off in the middle of the away animations.
    Lock-Away '31'
    Expect-Release '31 animations off' 'paused' { $sa.Animations = $false; $ka.SettingsChanged() }
    Check '31 away ended for the setting' ([string]((Last-Log $AWAYEND) -match 'animations switched off')) 'True'
    $sa.Animations = $true; $ka.SettingsChanged()
    Expect-Hold '31b unlock' { $ka.Locked = $false }

    # Steady light switched off in the middle of the away animations: they go on, with the keyboard's own backlight on.
    Lock-Away '32'
    $sa.SteadyLight = $false; $ka.SettingsChanged()
    Start-Sleep -Milliseconds 4000
    Check '32 own backlight back on' (Read-EnabledSettled) '1'
    Check '32 keys still here' (Read-Keys) $ALLIN
    # What the keyboard shows, for the log: this script's reads make the frames late here, so a read can miss an off phase.
    [void](Frames-Change)
    $n = Count-Log $END
    $r0 = Count-Log 'offSends='
    $ka.Locked = $false
    Check '32b unlock, handed back' ([string]((Wait-Log $END $n 9000) -ge 0)) 'True'
    Check '32b reason logged' ([string]((Last-Log $END) -match '\(animation over\)')) 'True'
    # The engine counts a frame only once the keyboard confirmed it: the frames went on after steady light was switched off.
    $pm = [regex]::Match([string](Last-Log 'animation away played: '), 'played: (\d+) frames')
    Check '32 frames went on' ([string]($pm.Success -and [int]$pm.Groups[1].Value -ge 4)) 'True'
    Note ("      (32: " + $pm.Value + ")")
    Start-Sleep -Milliseconds 300
    Expect-Free '32b'
    Check '32b refreshed again' ([string]((Wait-Log 'offSends=' $r0 9000) -ge 0)) 'True'
    $sa.SteadyLight = $true
    Expect-Hold '32c steady light on again' { $ka.SettingsChanged() }

    # The away animations without steady light, from the start.
    $r0 = Count-Log 'offSends='
    $sa.SteadyLight = $false; $ka.SettingsChanged()
    Check '33 refreshed' ([string]((Wait-Log 'offSends=' $r0 9000) -ge 0)) 'True'
    Lock-Away '33'
    Start-Sleep -Milliseconds 1500
    Check '33 own backlight untouched' (Read-EnabledSettled) '1'
    Check '33 keys taken' (Read-Keys) $ALLIN
    Check '33 hidden switch' (Read-Switch) '1'
    $n = Count-Log $END
    $ka.Locked = $false
    Check '33b unlock, handed back' ([string]((Wait-Log $END $n 9000) -ge 0)) 'True'
    Check '33b reason logged' ([string]((Last-Log $END) -match '\(animation over\)')) 'True'
    Start-Sleep -Milliseconds 300
    Expect-Free '33b'
    $sa.SteadyLight = $true
    Expect-Hold '33c steady light on again' { $ka.SettingsChanged() }

    # Quick lock and unlock cycles: the hold is back at the end.
    for ($c = 1; $c -le 5; $c++) {
        $ka.Locked = $true; Start-Sleep -Milliseconds 1000
        $ka.Locked = $false; Start-Sleep -Milliseconds 1000
    }
    Start-Sleep -Milliseconds 3000
    Expect-Held '34 quick cycles'

    # Every pattern of the cycle plays without trouble. No reads meanwhile: colors starts after about 17 s.
    $sa.AwayAnimation = 'cycle'; $sa.AwayCycleSeconds = 5
    $n = Count-Log 'animation away now colors'
    Lock-Away '35'
    Start-Sleep -Seconds 25
    Expect-Release '35 input' 'paused' { Poke }
    Check '35 colors played' ([string]((Count-Log 'animation away now colors') -gt $n)) 'True'
    Check-Played '35 cycle' 'away' 0.1
    Expect-Hold '35b unlock' { $ka.Locked = $false }
    $sa.AwayAnimation = 'pulse'

    # A nearly empty battery plays no animation: the usual pause rules decide.
    $st = @($ka.GetStatus())
    if ($st.Count -ge 1 -and $st[0].PowerKnown -and $st[0].ExternalPower) {
        Note 'INFO  36 skipped: the keyboard is on its cable, and the low battery rule needs it on battery'
    }
    else {
        $sa.SteadyLight = $false; $sa.LowBatteryPercent = 100; $ka.SettingsChanged()
        Start-Sleep -Milliseconds 2000
        $n = Count-Log $AWAY
        $ka.Locked = $true
        Start-Sleep -Milliseconds 3000
        Check '36 no away animation at low battery' ([string](Count-Log $AWAY)) ([string]$n)
        Expect-Free '36'
        $ka.Locked = $false
        $sa.LowBatteryPercent = 10; $sa.SteadyLight = $true
        Expect-Hold '36b' { $ka.SettingsChanged() }
    }

    # A stop in the middle of the away animations hands everything back.
    Lock-Away '37'
    $n = Count-Log $END
    $ka.Stop()
    $script:ka = $null
    Check '37 stop, handed back' ([string]((Count-Log $END) -gt $n)) 'True'
    Check '37 stop, reason logged' ([string]((Last-Log $END) -match '\(leaving\)')) 'True'
    Start-Sleep -Milliseconds 300
    Expect-Free '37'

    # A keyboard already connected when the engine starts did not connect (ConnectRule.IsConnect): nothing plays,
    # also with a light of the light test left on, as a visit to another computer leaves it. The hold takes that
    # light over. The arrival after a real connect (D1, rule 1) needs a person: the guided session looks at it.
    Leave-LightTest
    $s6 = New-Settings; $s6.Animations = $true; $s6.WelcomeGraceSeconds = 0
    $k6 = New-Object MxBacklight.Keeper($s6, [EngineLog]::Sink()); $script:kw = $k6
    $n = Count-Log $ARRIVAL
    $m = Count-Log 'animation hello started'
    Expect-Hold '38 leftover at the start' { $k6.Start() }
    Start-Sleep -Seconds 3
    Check '38 nothing played at the start' ("$(Count-Log $ARRIVAL) $(Count-Log 'animation hello started')") ("$n $m")
    $k6.Stop(); $script:kw = $null
    Start-Sleep -Milliseconds 300
    Expect-Free '38b'

    # Started with the display off: nothing plays when it comes on either.
    Leave-LightTest
    $s7 = New-Settings; $s7.Animations = $true; $s7.WelcomeGraceSeconds = 0
    $k7 = New-Object MxBacklight.Keeper($s7, [EngineLog]::Sink()); $script:kw = $k7
    $n = Count-Log $ARRIVAL
    $k7.DisplayOff = $true
    $k7.Start()
    Start-Sleep -Seconds 4
    Check '39 no arrival while the display is off' ([string](Count-Log $ARRIVAL)) ([string]$n)
    Expect-Hold '39 display on' { $k7.DisplayOff = $false }
    Start-Sleep -Seconds 3
    Check '39 nothing after the display came on' ([string](Count-Log $ARRIVAL)) ([string]$n)
    $k7.Stop(); $script:kw = $null
    Start-Sleep -Milliseconds 300
    Expect-Free '39b'

    # A leftover with animations on and steady light off, paused: it is switched off.
    Leave-LightTest
    $s8 = New-Settings; $s8.Animations = $true; $s8.SteadyLight = $false
    $k8 = New-Object MxBacklight.Keeper($s8, [EngineLog]::Sink()); $script:kw = $k8
    $k8.Paused = $true
    $l = Count-Log $LEFTTEST
    $n = Count-Log $END
    $k8.Start()
    Check '40 leftover ended' ([string]((Wait-Log $END $n 9000) -ge 0)) 'True'
    Check '40 leftover line logged' ([string]((Count-Log $LEFTTEST) -gt $l)) 'True'
    Check '40 reason (paused)' ([string]((Last-Log $END) -match '\(paused\)')) 'True'
    Start-Sleep -Milliseconds 300
    Expect-Free '40'
    $k8.Stop(); $script:kw = $null

    # The same with steady light instead of animations.
    Leave-LightTest
    $s8b = New-Settings; $s8b.Animations = $false
    $k8b = New-Object MxBacklight.Keeper($s8b, [EngineLog]::Sink()); $script:kw = $k8b
    $k8b.Paused = $true
    $l = Count-Log $LEFTTEST
    $n = Count-Log $END
    $k8b.Start()
    Check '40b leftover ended' ([string]((Wait-Log $END $n 9000) -ge 0)) 'True'
    Check '40b leftover line logged' ([string]((Count-Log $LEFTTEST) -gt $l)) 'True'
    Check '40b reason (paused)' ([string]((Last-Log $END) -match '\(paused\)')) 'True'
    Start-Sleep -Milliseconds 300
    Expect-Free '40b'
    $k8b.Stop(); $script:kw = $null

    # Animations and steady light off: the light test is not this program's business, and is left alone.
    Leave-LightTest
    $s9 = New-Settings; $s9.Animations = $false; $s9.SteadyLight = $false
    $k9 = New-Object MxBacklight.Keeper($s9, [EngineLog]::Sink()); $script:kw = $k9
    $k9.Start()
    Start-Sleep -Seconds 5
    Check '41 left alone' (Read-TestQuietly) '01 00 04'
    $k9.Stop(); $script:kw = $null
    Set-Switch 1
    [void](Req $script:iTest 2 ([byte[]]@(0, 0, 0)))
    Set-Switch 0
    Start-Sleep -Milliseconds 500
    Expect-Free '41 end'

    # Keys that the away animations took, left with a run that ended hard, with steady light off: the next
    # start gives them back, together with the light.
    Set-Switch 1
    [void](Req $script:iTest 2 ([byte[]](0x11, 0, 0)))
    Set-Switch 0
    Set-Keys $true
    Check '42 before, keys taken' (Read-Keys) $ALLIN
    $s10 = New-Settings; $s10.Animations = $true; $s10.SteadyLight = $false
    $k10 = New-Object MxBacklight.Keeper($s10, [EngineLog]::Sink()); $script:kw = $k10
    $k10.Paused = $true
    $n = Count-Log $END
    $k10.Start()
    Check '42 leftover ended' ([string]((Wait-Log $END $n 9000) -ge 0)) 'True'
    Start-Sleep -Milliseconds 1500
    Check '42 keys given back' (Read-Keys) $ALLOUT
    $k10.Stop(); $script:kw = $null
    Start-Sleep -Milliseconds 300
    Expect-Free '42'
}

# The timing of a play, from the engine's line "animation <name> played: <f> frames, <s> skipped, <l> more than
# 50 ms late, <r> reads to keep the radio awake". The radio must have been kept awake, and at most this share of
# the frames may be late.
# Frames on time is checked only for plays during which this script does not read the keyboard (-NoTiming
# otherwise): its reads go over the same radio, and a keep-awake read of the engine can then wait 700 ms for an
# answer that was lost, which makes the next frame late. Without such reads no read took more than 68 ms.
function Check-Played([string]$step, [string]$name, [double]$lateShare, [switch]$NoTiming) {
    $line = Last-Log "animation $name played: "
    $m = [regex]::Match([string]$line, 'played: (\d+) frames, (\d+) skipped, (\d+) more than 50 ms late, (\d+) reads')
    Check "$step, timing logged" ([string]$m.Success) 'True'
    if (-not $m.Success) { return }
    $frames = [int]$m.Groups[1].Value
    $late = [int]$m.Groups[3].Value
    $reads = [int]$m.Groups[4].Value
    $d = [regex]::Match([string]$line, 'latest frame (-?\d+) ms after its time, slowest frame answer (\d+) ms, slowest read (\d+) ms')
    $more = if ($d.Success) { ", latest $($d.Groups[1].Value) ms, slowest answer $($d.Groups[2].Value) ms, slowest read $($d.Groups[3].Value) ms" } else { '' }
    Note "      (${name}: $frames frames, $($m.Groups[2].Value) skipped, $late late, $reads reads$more)"
    Check "$step, radio kept awake" ([string]($reads -gt 0)) 'True'
    if ($NoTiming) { Note "      (${step}: frames on time not checked, this script read the keyboard during the play)"; return }
    # The radio dozing makes frames 350 ms to 1.4 s late; a few tens of ms are the radio's own rhythm.
    $latest = if ($d.Success) { [int]$d.Groups[1].Value } else { 0 }
    Check "$step, no frame 250 ms late" ([string]($latest -lt 250)) 'True'
    Check "$step, frames on time" ([string]($late -le [Math]::Max(1, [Math]::Floor($frames * $lateShare)))) 'True'
}

# A light of the light test left on with the hidden switch off, as a visit to another computer leaves it.
# The display goes off because the PC goes to sleep (modern standby): Windows stops the program within half a
# second, and the keyboard's radio naps for 0.3 to 0.9 s before it hears a question. So the light has to be out
# without the engine's thread, which stands still here until Thaw.
function Sleep-Frozen([string]$step, $engine) {
    $n = Count-Log $END
    [EngineLog]::Freeze()
    try {
        $sw = [Diagnostics.Stopwatch]::StartNew()
        $engine.DisplayOff = $true
        $took = [int]$sw.ElapsedMilliseconds
        Start-Sleep -Milliseconds 1800
        Expect-Free "$step, program stopped"
        Check "$step, program stopped, nothing handed back by the engine yet" ([string](Count-Log $END)) ([string]$n)
        # Windows leaves the program about 0.3 s after the display event.
        Check "$step, the display event was over in time" ([string]($took -lt 150)) 'True'
        Note "      (the display event took $took ms)"
    }
    finally { [EngineLog]::Thaw() }
    Check "$step, handed back after the wake" ([string]((Wait-Log $END $n 9000) -ge 0)) 'True'
    $last = Last-Log $END
    Check "$step, own backlight on again, logged" ([string]($last -match $OWNON)) 'True'
    Check "$step, keys given back, logged" ([string]($last -match $KEYSBACK)) 'True'
    Start-Sleep -Milliseconds 300
    Expect-Free $step
}
function Run-SleepSteps {
    $script:kz = New-Object MxBacklight.Keeper((New-Settings), [EngineLog]::Sink())
    $kz = $script:kz
    $kz.StandbyAtDisplayOff = $true
    Expect-Hold '43 start' { $kz.Start() }
    # At different moments of the hold's one-second rhythm: the engine may be waiting for an answer just then.
    for ($i = 1; $i -le 3; $i++) {
        Start-Sleep -Milliseconds (300 * $i)
        Sleep-Frozen "43.$i sleep during a hold" $kz
        Expect-Hold "43.$i wake" { $kz.DisplayOff = $false } -NoOwnLine
    }
    # The PC goes to sleep while the light is only just being taken: nothing counts as held yet, but the commands are
    # on their way.
    Expect-Release '45 before' 'paused' { $kz.DisplayOff = $true }
    $n = Count-Log 'let go of the light at once'
    foreach ($wait in 60, 250, 450, 700, 1000, 1500) {
        $kz.DisplayOff = $false
        Start-Sleep -Milliseconds $wait
        [EngineLog]::Freeze()
        try {
            $kz.DisplayOff = $true
            Start-Sleep -Milliseconds 2200
            Check "45 sleep $wait ms into a new hold, own backlight enabled" (Read-Enabled) '1'
            Check "45 sleep $wait ms into a new hold, light test state" (Read-TestQuietly) '00 00 00'
            Check "45 sleep $wait ms into a new hold, Easy-Switch keys" (Read-Keys) $ALLOUT
            # A hold starts with the hidden switch. It lights nothing by itself, and the engine switches it off after the wake.
            Note ("      (hidden switch " + (Read-Switch) + ")")
        }
        finally { [EngineLog]::Thaw() }
        Start-Sleep -Milliseconds 2500
    }
    # The short waits find nothing taken yet: there the next step of the hold has to stay away. The long ones do.
    Check '45 something was taken and given back' ([string]((Count-Log 'let go of the light at once') -gt $n)) 'True'
    Expect-Free '45 after the wake'
    $kz.Stop()
    $script:kz = $null
    Expect-Free '43 end'

    $script:sa = New-Settings
    $script:sa.Animations = $true
    $script:sa.AwayAnimation = 'pulse'
    $script:ka = New-Object MxBacklight.Keeper($script:sa, [EngineLog]::Sink())
    $ka = $script:ka
    $ka.StandbyAtDisplayOff = $true
    Expect-Hold '44 start with animations' { $ka.Start() }
    for ($i = 1; $i -le 2; $i++) {
        Lock-Away "44.$i"
        Start-Sleep -Milliseconds (2000 + 370 * $i)
        Sleep-Frozen "44.$i sleep during the away animations" $ka
        $ka.DisplayOff = $false
        Start-Sleep -Milliseconds 500
        Expect-Hold "44.$i unlock" { $ka.Locked = $false } -NoOwnLine
    }
    # Windows reports the lock of a sleep only after the wake: no away animations while somebody signs in again.
    $n = Count-Log $AWAY
    $w = Count-Log 'the program stood still for'
    [EngineLog]::Freeze()
    try {
        $ka.DisplayOff = $true
        Start-Sleep -Milliseconds 11500
        $ka.Locked = $true
        $ka.DisplayOff = $false
    }
    finally { [EngineLog]::Thaw() }
    Start-Sleep -Milliseconds 4000
    Check '46 the sleep was noticed' ([string]((Count-Log 'the program stood still for') -gt $w)) 'True'
    Check '46 no away animations at the sign-in' ([string](Count-Log $AWAY)) ([string]$n)
    Expect-Free '46 locked after the wake'
    Expect-Hold '46 unlock' { $ka.Locked = $false } -NoOwnLine
    $ka.Stop()
    $script:ka = $null
    Expect-Free '44 end'
    Run-StoppedProcess
}

# The same with the engine in a process of its own, all of which is stopped right after it saw the display go off: what it
# handed over to Windows until then has to reach the keyboard all the same.
function Count-Child([string]$pattern) {
    return @(Get-Content -LiteralPath $script:childLog -ErrorAction SilentlyContinue | Where-Object { $_ -match $pattern }).Count
}
function Wait-Child([string]$pattern, [int]$before, [int]$timeoutMs) {
    $sw = [Diagnostics.Stopwatch]::StartNew()
    while ($sw.ElapsedMilliseconds -lt $timeoutMs) {
        if ((Count-Child $pattern) -gt $before) { return $true }
        Start-Sleep -Milliseconds 100
    }
    return $false
}
function Run-StoppedProcess {
    $name = 'Local\mxkeys-engine-check-' + [Guid]::NewGuid().ToString('N')
    $do = New-Object Threading.EventWaitHandle($false, [Threading.EventResetMode]::AutoReset, "$name-do")
    $did = New-Object Threading.EventWaitHandle($false, [Threading.EventResetMode]::AutoReset, "$name-did")
    $over = New-Object Threading.EventWaitHandle($false, [Threading.EventResetMode]::ManualReset, "$name-over")     # not $end: $END is a log pattern
    $script:childLog = Join-Path $binDir 'engine-sleep-child-log.txt'
    Remove-Item -LiteralPath $script:childLog -ErrorAction SilentlyContinue
    $child = Start-Process -FilePath 'powershell.exe' -WindowStyle Hidden -PassThru -ArgumentList @('-NoProfile', '-ExecutionPolicy', 'Bypass',
        '-File', ('"' + $PSCommandPath + '"'), '-Exe', ('"' + $copy + '"'), '-Out', ('"' + $script:childLog + '"'), '-MinIdleSeconds', '0', '-SleepChild', $name)
    try {
        for ($i = 1; $i -le 3; $i++) {
            $n = Count-Child $END
            Check "47.$i the other process holds" ([string](Wait-Child $KEYSIN ($i - 1) 20000)) 'True'
            Start-Sleep -Milliseconds (1500 + 300 * $i)
            Expect-Held "47.$i held by the other process"
            Start-Sleep -Milliseconds 700
            [void]$do.Set()
            Check "47.$i display off seen" ([string]($did.WaitOne(3000))) 'True'
            Check "47.$i process stopped" ([string][EngineLog]::Suspend($child)) '0'
            try {
                Start-Sleep -Milliseconds 2200
                Expect-Free "47.$i process stopped"
                Check "47.$i process stopped, nothing handed back by the engine yet" ([string](Count-Child $END)) ([string]$n)
            }
            finally { [void][EngineLog]::Resume($child) }
            Check "47.$i handed back after the wake" ([string](Wait-Child $END $n 9000)) 'True'
            Start-Sleep -Milliseconds 300
            Expect-Free "47.$i after the wake"
            [void]$do.Set()
            Check "47.$i display on seen" ([string]($did.WaitOne(3000))) 'True'
        }
    }
    finally {
        [void]$over.Set()
        [void]$do.Set()
        if (-not $child.WaitForExit(20000)) { Note 'the other process did not end by itself: stopped'; $child.Kill() }
        Get-Content -LiteralPath $script:childLog -ErrorAction SilentlyContinue | ForEach-Object { Note ('   other process ' + $_) }
    }
    Expect-Free '47 end'
}

# The process of step 47: holds the light, and changes the display between off and on each time it is told to.
function Run-SleepChild {
    $do = New-Object Threading.EventWaitHandle($false, [Threading.EventResetMode]::AutoReset, "$SleepChild-do")
    $did = New-Object Threading.EventWaitHandle($false, [Threading.EventResetMode]::AutoReset, "$SleepChild-did")
    $over = New-Object Threading.EventWaitHandle($false, [Threading.EventResetMode]::ManualReset, "$SleepChild-over")
    $k = New-Object MxBacklight.Keeper((New-Settings), [EngineLog]::Sink())
    $k.StandbyAtDisplayOff = $true
    try {
        $k.Start()
        while ($do.WaitOne(60000) -and -not $over.WaitOne(0)) {
            $k.DisplayOff = -not $k.DisplayOff
            [void]$did.Set()
        }
    }
    finally { $k.Stop() }
}

function Leave-LightTest {
    Set-Switch 1
    [void](Req $script:iTest 2 ([byte[]](0x01, 0, 0x04)))
    Set-Switch 0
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

if ($SleepChild) {
    Run-SleepChild
    exit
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

$script:ka = $null
$script:kw = $null
$script:kz = $null
if ($AnimationsOnly -or $SleepOnly) {
    try {
        Find-Features
        Clear-Before; Expect-Free '0 before'
        if ($AnimationsOnly) {
            Run-LightTestSteps
            Run-AnimationSteps
        }
        Run-SleepSteps
    }
    catch {
        $script:Fails++
        Note ("ERROR " + $_.Exception.Message + " at line " + $_.InvocationInfo.ScriptLineNumber)
    }
    finally {
        [EngineLog]::Thaw()
        foreach ($e in @($script:ka, $script:kw, $script:kz)) { if ($null -ne $e) { try { $e.Stop() } catch { } } }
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
    Clear-Before; Expect-Free '0 before'
    Run-LightTestSteps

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

    Run-AnimationSteps
    Run-SleepSteps
}
catch {
    $script:Fails++
    Note ("ERROR " + $_.Exception.Message + " at line " + $_.InvocationInfo.ScriptLineNumber)
}
finally {
    [EngineLog]::Thaw()
    foreach ($e in @($k, $k2, $k3, $k4, $k5, $script:ka, $script:kw, $script:kz)) { if ($null -ne $e) { try { $e.Stop() } catch { } } }
    if ($null -ne $script:T) {
        # Whatever happened above, leave the keyboard as it was found.
        try { Clean-Up } catch { Note ("cleanup failed: " + $_.Exception.Message) }
        try { $script:T.Link.Dispose() } catch { }
    }
    $lost = Count-Log 'did not confirm|stopped answering|refused|engine error'
    Note ("RESULT: $($script:Checks) checks, $($script:Fails) failed, $lost engine complaints")
}
