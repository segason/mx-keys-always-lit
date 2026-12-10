# Animations Implementation Plan

> **For agentic workers:** REQUIRED SUB-SKILL: Use superpowers:subagent-driven-development (recommended) or superpowers:executing-plans to implement this plan task-by-task. Steps use checkbox (`- [ ]`) syntax for tracking.

**Goal:** Version 1.3 of MX Keys Always Lit: the keyboard's lights play built-in animations while the owner is away, when a keyboard connects, and before the light goes out.

**Architecture:** An animation is a list of frames of the factory light test (`0x18A1` function 2), played by the existing engine in place of the hold or the refresh. The parts without a keyboard (frame tables, flash rule, the rules for when the away animations play) go in a new `src/Animations.cs`, checked in seconds by a new `tests/animation-check.ps1`. The engine wiring in `src/Keeper.cs` is checked against the real keyboard by new steps in `tests/engine-check.ps1`. Two sessions with the owner come first: a try-out that picks the looks, and measurements that settle how "switched on" is told from "arrived" and how close to a sleep the animations may play.

**Tech Stack:** C# 5 (the compiler in Windows' .NET Framework 4), WinForms tray program, HID++ 2.0 over Bluetooth LE, Windows PowerShell 5.1 check scripts.

**Spec:** `docs/superpowers/specs/2026-12-09-animations-design.md` (approved 2026-12-09, commit 538e275). Read it, `CLAUDE.md` and the "How it works" part of `README.md` before Task 1.

## Global Constraints

- C# 5 only: no `$"..."`, no `?.`, no expression-bodied members, no auto-property initializers, no `nameof`.
- Build with the direct compiler command, never `build.cmd`: its `--quit` stops the owner's running copy, wherever it runs. From Task 3 on the file list ends with `src\Animations.cs`:
  `%WINDIR%\Microsoft.NET\Framework64\v4.0.30319\csc.exe /nologo /target:winexe /optimize+ /out:bin\MxKeysAlwaysLit.exe /r:System.dll /r:System.Core.dll /r:System.Drawing.dll /r:System.Windows.Forms.dll src\Hidpp.cs src\Backlight.cs src\Keeper.cs src\Program.cs src\Animations.cs`
- The keyboard rules of `CLAUDE.md`, in full: only commands the keyboard forgets when switched off; the one stored write is the `0x1982` "enabled" flag, always put back to enabled; never call `0x1802`, `0x1805`, `0x1806`, `0x1830`, `0x00C2`, `0x1861`, `0x18B0`, `0x1803`; never write `0x1EB0` or `0x1A20`; Easy-Switch keys diverted only the temporary way; every feature index confirmed by FeatureSet; a set answer proves nothing, only reads do; every experiment ends with the test cleared (`0x18A1` fn 2 with zeros) before the hidden features go off (`0x1E00` fn 1 with 0), the own backlight enabled and the keys given back, each read back.
- Light map (measured 2026-12-09), byte 1: `0x01` battery green, `0x02` battery red, `0x03` orange, `0x08` Caps Lock, `0x10` backlight. Byte 3: `0x01`, `0x02`, `0x04` Easy-Switch 1, 2, 3. Byte 2 is always 0. A 0 bit leaves that light to the keyboard.
- Flash rule: two backlight switch-ons at least 400 ms apart; the backlight pulses at 2 per second or slower; frames last at least 100 ms; red alone (`0x02` without `0x01`) is lit at most 1000 ms at a time; hello, arrival and goodbye last about 1.5 s, at most 2 s.
- New settings and defaults: `Animations = no`, `AwayAnimation = cycle` (`cycle`, `pulse`, `heartbeat`, `wave`, `colors`, `none`), `AwayCycleSeconds = 30`, `AwayWhenLocked = yes`, `AwayAfterMinutes = 0`, `AwayMaxMinutes = 15`, `HelloAnimation = yes`, `ArrivalAnimation = yes`, `GoodbyeAnimation = yes`.
- A keyboard animates only when its power source is kept lit (`KeepLitOnCable`, `KeepLitOnBattery`), it has the light test, and it is on its cable or its battery is above 10 %. The program never keeps the PC awake.
- With `Animations = no` the program does what 1.2 does, with the one change the spec makes: with steady light on, a light test found left on is cleared when the keyboard is found. Every existing check of `tests\engine-check.ps1` keeps passing.
- Every run of `tests\engine-check.ps1` ends with `0 failed, 0 engine complaints`. A complaint is a log line matching `did not confirm|stopped answering|refused|engine error`, so no new log line may contain those words. The checks find log lines by the exact texts in this plan.
- `tests\engine-check.ps1` needs the owner: the program quit (tray menu, Exit), the keyboard connected, the PC untouched for 2 minutes before and during the run. Ask first; afterwards tell them to start the program again.
- Commit after every task on the branch `worktree-animations-design` and push it. Never push to `main`.

## Review Focus

1. Windows goes to sleep while a short animation plays (goodbye at display off, then the lid closes): `Keeper.Sleep(1800)` must return with the light handed back, without waiting for the animation. Test: Task 7, step 27.
2. A setting is switched from the menu while the away animations play. `Animations` off ends them and leaves the keyboard as the pause rules say. `SteadyLight` off switches the own backlight back on while the animations go on. Tests: Task 7, steps 31 and 32.
3. Quick lock and unlock, five times a second apart, with animations on: after the last unlock the keyboard is held exactly as without animations. Test: Task 7, step 34.
4. The PC wakes up still locked after a sleep that ended the away animations: they do not start again before the next lock, and the light stays with the keyboard until the unlock. Test: Task 5, checks "rules, wake up still locked".
5. A PC that has run longer than 24.8 days, so tick counts are negative or wrapped: input still ends the away animations and the idle start still works. Test: Task 5, checks "rules, wrapped ticks".

---

### Task 1: Try-out of the looks, with the owner

**Files:**
- Create (scratch, in a folder outside the repo; in a background job, its tmp folder): `tryout.ps1`
- Create: `docs/superpowers/specs/2026-12-09-animations-findings.md`

**Interfaces:**
- Produces, in the findings doc: **D4** (yes/no: lighting the battery light changes the keyboard's own brightness; the README reports it), **D5** (the frame tables of every animation, one line per frame: byte 1, byte 3, ms), **D6** (the shortest frame, in ms), and the delay of a first frame sent to a keyboard that had gone quiet.

- [ ] **Step 1: Build `bin\MxKeysAlwaysLit.exe` in the worktree** with the direct command (still without `src\Animations.cs`). The try-out loads a copy of it.
- [ ] **Step 2: Write `tryout.ps1`** in the style of the look tests of 2026-12-09. It opens a second connection with software id `0x07`, looks the feature indexes up through root `0x0000`, and exits with code 3, touching nothing, if the hidden switch reads 1. After a 15 s start delay it plays every animation of Task 3's default tables, each loop 3 times and each one-shot 2 times, printing the name before each and leaving 3 s dark between them. Before the last one it sends nothing for 15 s, so that its first frame shows the delay of a keyboard that has gone quiet. Every frame is `0x18A1` fn 2, waits for its answer, and is never sent earlier than the flash rule allows. Per frame it logs the planned time, the send time and the answer time. In `finally`, and only if it switched anything, it clears the test and reads back `00 00 00`, switches the hidden features off and reads back `0`, and reads the own backlight enabled as 1 (enabling it if not).
- [ ] **Step 3: Add the battery-light check at the end.** Ask the owner to press a key so the keyboard's own backlight is on. Then, for 10 s, switch the battery light green, off, red, off, every 2 s, without the backlight bit. Ask whether the backlight's brightness changed.
- [ ] **Step 4: Run it with the owner.** Ask them to choose Pause in the tray menu, then run it. For each animation, write down keep, change (what) or drop. Change timings and order with them and replay the changed ones, always within the flash rule. Then ask them to resume.
- [ ] **Step 5: Write the findings doc.** Record the D5 tables and the D4 answer. For D6, keep 100 unless more than 1 frame in 20 was answered more than 50 ms after its planned time; in that case use the smallest of 150, 200 and 250 that met it, and lengthen D5's frames to match. Also record the median and worst answer times, and the delay of the first frame after the 15 s of quiet.
- [ ] **Step 6: Commit**

```bash
git add docs/superpowers/specs/2026-12-09-animations-findings.md
git commit -m "Animations: findings of the try-out (looks, frame timing, battery light)"
```

### Task 2: Measurements, with the owner

**Files:**
- Create (scratch, the same folder as Task 1): `measure.cs`, built to `measure.exe` with the same compiler plus `/r:bin\MxKeysAlwaysLit.exe` (copy the exe next to it)
- Modify: `docs/superpowers/specs/2026-12-09-animations-findings.md`

**Interfaces:**
- Produces, in the findings doc: **D1** (the connect rule: an ordered list of what plays when a keyboard is found), **D2** (`SleepMarginSeconds`), **D3** (yes/no: on battery Windows stops the program when the display goes off, before the sleep timeout).

- [ ] **Step 1: Write `measure.cs`**, a read-only logger: no set command at all. It is a hidden WinForms window that logs, with timestamps:
  - every 500 ms: a heartbeat with `Environment.TickCount`, the `GetLastInputInfo` tick, the session lock state and the display state;
  - each `GUID_CONSOLE_DISPLAY_STATE` and `GUID_LIDSWITCH_STATE_CHANGE` (`BA3E0F4D-B817-4094-A2D1-D56379E6A0F3`) notification, each `SystemEvents.PowerModeChanged` and each `SessionSwitch`;
  - HID++: it polls `HidFinder.Find()` every 100 ms, opens the keyboard's interface as soon as it appears (`HidppLink.Open`, then `SoftwareId = 0x07`, as `Find-Keyboard` in `tests\engine-check.ps1` does), logs connects and disconnects, and logs every report `TakeOthers` returns, decoded once it has looked up the indexes of `0x1D4B` and `0x1814`. It also reads `0x1814` fn 0 (the current host) after each connect.
- [ ] **Step 2: Session 1, on the charger,** so that this laptop does not sleep. The program is paused on this laptop and runs as usual on the other. The owner does each action once, waiting for the log to settle:
  - (a) switch the keyboard off, wait 5 s, switch it on;
  - (b) leave it untouched for 10 minutes, then press Shift;
  - (c) Easy-Switch to the other laptop, wait 10 s, switch back;
  - (d) Logi Flow to the other laptop and back;
  - (e) Win+L, wait 10 s, press Shift on the lock screen without unlocking, wait 10 s, unlock.
- [ ] **Step 3: Session 2, on battery** (charger unplugged), with the logger running:
  - (f) Win+L and leave it alone for 4 minutes, then wake it and unlock;
  - (g) stay unlocked and leave it alone for 4 minutes, then wake it;
  - (h) close the lid for 30 s, then open it.

  Then on the charger: (i) Win+L, leave it alone for 2 minutes, then wake it.
- [ ] **Step 4: Fill the findings tables:**
  - for (a) to (d): disconnect and connect times, and every report with its feature and bytes, `0x1D4B` decoded as status, request and reason;
  - for (e): whether the input tick changed at the Shift press on the lock screen;
  - for (f) to (i): the time from display off and from the last input to the last heartbeat before a gap, and whether `PowerModeChanged` Suspend came before the gap, and how long before.
- [ ] **Step 5: Decide D1, D2 and D3**, and write them under "Decisions":
  - **D1:** write the connect rule as an ordered list; the first rule that fits decides. Task 8 implements exactly this list.
    1. Arrival, when there is evidence: this program handed the keyboard away with an Easy-Switch press since it last had it, or `LookForLeftover` (Task 6) finds something of the light test left on.
    2. Nothing, when the keyboard is found within 30 s after the PC woke up: Windows connects its keyboards again when it wakes.
    3. If (a) shows a report, received after the interface was open, that (b), (c), (d) and the connects after a wake do not show: hello when that report comes. Without it: arrival, if (b) showed no disconnect.
    4. If there is no such report: hello, if (b) showed no disconnect.
    5. If (b) showed a disconnect and rules 3 and 4 cannot tell a keyboard that woke up from the rest, ask the owner what plays then: hello, arrival or nothing. Their answer is rule 5.
  - **D2** = 10, unless (g) shows the program stopped more than 5 s before the sleep timeout; then use that lead plus 5.
  - **D3** = yes if (f) or (g) show the heartbeat stopping within 10 s after the display went off on battery, before the sleep timeout.
- [ ] **Step 6: Note the other laptop's power settings.** Ask the owner to run these on the other laptop and paste the output: `powercfg /q SCHEME_CURRENT SUB_SLEEP STANDBYIDLE`, `powercfg /q SCHEME_CURRENT SUB_VIDEO VIDEOIDLE`, `powercfg /q SCHEME_CURRENT SUB_VIDEO VIDEOCONLOCK`, `powercfg /q SCHEME_CURRENT SUB_BUTTONS LIDACTION`. Note the values in the findings doc.
- [ ] **Step 7: Commit**

```bash
git add docs/superpowers/specs/2026-12-09-animations-findings.md
git commit -m "Animations: measured connects, lock screen input and standby; D1 to D3"
```

### Task 3: Frames, the built-in animations and the flash rule

**Files:**
- Create: `src/Animations.cs`
- Create: `tests/animation-check.ps1`
- Modify: `build.cmd` (file list), `CLAUDE.md` (both compile lines; "What is where")

**Interfaces:**
- Consumes: D5 and D6 (Task 1).
- Produces (namespace `MxBacklight`, all public):
  - `static class Lights`: `const byte Green = 0x01, Red = 0x02, Orange = 0x03, CapsLock = 0x08, Backlight = 0x10;` and `const byte Switch1 = 0x01, Switch2 = 0x02, Switch3 = 0x04;`.
  - `sealed class Frame { readonly byte First; readonly byte Third; readonly int Ms; Frame(byte first, byte third, int ms); byte[] ToBytes(); bool HasBacklight { get; } }`. `ToBytes()` returns `{ First, 0, Third }`.
  - `sealed class Animation { readonly string Name; readonly bool Loops; readonly Frame[] Frames; Animation(string name, bool loops, params Frame[] frames); int LengthMs { get; } int FrameAt(double elapsedMs); }`. `FrameAt` gives the index of the frame showing at that time: a loop wraps, and a one-shot returns -1 from `LengthMs` on.
  - `static class AnimationLibrary`:
    - `static readonly Animation Pulse, Heartbeat, Wave, Colors, Hello, Goodbye;`
    - `static Animation Arrival(int host)`: named `arrival`; host 0 to 2, and any other value lights all three Easy-Switch lights;
    - `static readonly Animation[] Away`: the cycle order, `{ Pulse, Heartbeat, Wave, Colors }` unless D5 reordered it;
    - `static Animation Find(string name)`: case-insensitive `pulse`, `heartbeat`, `wave`, `colors`, otherwise null;
    - `static Animation[] All()`: the four away animations, Hello, Goodbye and Arrival(0) to Arrival(2).
  - `static class FlashRule`: `const int MinOnGapMs = 400; const double MaxPulsesPerSecond = 2.0; const int MinFrameMs = 100 /* D6 */; const int MaxRedMs = 1000; const int MaxShortMs = 2000; static string Broken(Animation a);`. `Broken` returns null when every rule holds, and otherwise a short text naming the first rule broken and the frame. The rules:
    - each frame lasts at least `MinFrameMs`;
    - only light-map bits are used: `First & ~0x1B` and `Third & ~0x07` are 0;
    - backlight switch-ons (a frame with `0x10` after one without; for a loop, across the wrap too) are at least `MinOnGapMs` apart;
    - a loop has at most `MaxPulsesPerSecond` switch-ons per second, counted over one round (switch-ons × 1000 / `LengthMs`);
    - red alone is lit at most `MaxRedMs` in a row, across the wrap for a loop;
    - a one-shot lasts at most `MaxShortMs`.
  - `sealed class FlashGuard { double EarliestSend(byte[] lights, double nowMs); void Sent(byte[] lights, double nowMs); }`. It starts as "backlight off, no switch-on yet". A switch-on (backlight bit set, after a frame sent without it) may not go out before the last switch-on + 400 ms. Anything else may go now.

- [ ] **Step 1: Write the failing check.** Create `tests/animation-check.ps1` in the style of the top of `engine-check.ps1`:
  - parameters `-Exe` and `-Out` (default `bin\animation-check-log.txt`), with `$binDir` set the same way;
  - the exe copied to `bin\animation-check-copy\` and loaded with `LoadFrom`;
  - `Note`, `Check` and `Hex` as there, and a `try/catch` that counts an exception as a failure;
  - a last line `RESULT: <n> checks, <n> failed`;
  - no keyboard, no idle wait, no check for a running program.

  Then these checks:

```powershell
$lib = [MxBacklight.AnimationLibrary]
foreach ($a in $lib::All()) { Check "library, $($a.Name) keeps the flash rule" ([string][MxBacklight.FlashRule]::Broken($a)) '' }
Check 'library, cycle order' (($lib::Away | ForEach-Object { $_.Name }) -join ',') 'pulse,heartbeat,wave,colors'
Check 'library, find is case-blind' ($lib::Find('WAVE').Name) 'wave'
Check 'library, unknown name' ([string]($null -eq $lib::Find('rainbow'))) 'True'
Check 'library, short ones are short' ([string]@(@($lib::Hello, $lib::Goodbye, $lib::Arrival(1)) | Where-Object { $_.Loops -or $_.LengthMs -gt 2000 }).Count) '0'
Check 'library, arrival on computer 2 blinks its light' ([string](@($lib::Arrival(1).Frames | Where-Object { ($_.Third -band 0x02) -ne 0 }).Count -ge 2)) 'True'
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
$a = A $true @((F 0x10 0 100), (F 0 0 300))
Check 'frames, a loop wraps' ("$($a.FrameAt(0)),$($a.FrameAt(99)),$($a.FrameAt(100)),$($a.FrameAt(450))") '0,0,1,0'
$o = A $false @((F 0x10 0 100), (F 0 0 300))
Check 'frames, a one-shot ends' ("$($o.FrameAt(399)),$($o.FrameAt(400))") '1,-1'
$g = New-Object MxBacklight.FlashGuard
$on = [byte[]](0x10, 0, 0); $off = [byte[]](0x01, 0, 0)
Check 'guard, first switch-on at once' ([string]$g.EarliestSend($on, 1000)) '1000'
$g.Sent($on, 1000); $g.Sent($off, 1100)
Check 'guard, next switch-on waits' ([string]$g.EarliestSend($on, 1200)) '1400'
Check 'guard, a frame without backlight never waits' ([string]$g.EarliestSend($off, 1200)) '1200'
$g.Sent($on, 1400)
Check 'guard, staying on never waits' ([string]$g.EarliestSend($on, 1450)) '1450'
```

- [ ] **Step 2: Run it and see it fail.** Run: `powershell -NoProfile -ExecutionPolicy Bypass -File tests\animation-check.ps1`. Expected: an `ERROR ... Unable to find type [MxBacklight.AnimationLibrary]` line, and `RESULT: ... 1 failed` or more.
- [ ] **Step 3: Implement `src/Animations.cs`** with the interfaces above and the D5 tables. If D5 kept the spec's first set, these are the tables (byte 1, byte 3, ms per frame):
  - `pulse`, loop: `11 00 1000`, `00 00 1000`
  - `heartbeat`, loop: `10 00 150`, `00 00 250`, `10 00 150`, `00 00 1250`
  - `wave`, loop: `08 00 150`, `00 01 150`, `00 02 150`, `00 04 150`, `01 00 150`, `00 04 150`, `00 02 150`, `00 01 150`
  - `colors`, loop: `11 00 1000`, `01 01 250`, `01 02 250`, `01 04 500`, `13 00 1000`, `03 04 250`, `03 02 250`, `03 01 500`, `12 00 800`, `03 00 700`
  - `hello`, once: `08 00 150`, `00 01 150`, `00 02 150`, `00 04 150`, `01 00 150`, `11 00 750`
  - `arrival` for host h, once (S = 1 << h): `00 S 200`, `00 00 200`, `00 S 200`, `00 00 200`, `10 S 700`
  - `goodbye`, once: `03 00 300`, `00 04 150`, `00 02 150`, `00 01 150`, `08 00 150`, `00 00 600`
- [ ] **Step 4: Update the build files.** Add `src\Animations.cs` to the compiler line in `build.cmd` and to both compile lines in `CLAUDE.md`. Under "What is where" in `CLAUDE.md`, add:
  - `src/Animations.cs`: the animations as data, the flash rule, and the rules for when the away animations play. Nothing in it talks to a keyboard.
  - `tests/animation-check.ps1`: the checks that need no keyboard.
- [ ] **Step 5: Build and run the check.** Build with the direct command, then run `tests\animation-check.ps1`. Expected last line: `RESULT: <n> checks, 0 failed`.
- [ ] **Step 6: Commit**

```bash
git add src/Animations.cs tests/animation-check.ps1 build.cmd CLAUDE.md
git commit -m "Animations: frames, the built-in animations and the flash rule"
```

### Task 4: Settings

**Files:**
- Modify: `src/Keeper.cs` (`KeeperSettings`, lines 13-73; the `LowBatteryPercent` const, line 112)
- Modify: `src/Program.cs` (`SettingsFile`: `Template` from line 66, `Load` from line 146; `internal static class SettingsFile` becomes `public static class SettingsFile`)
- Test: `tests/animation-check.ps1`

**Interfaces:**
- Produces, on `KeeperSettings`:
  - `public volatile bool Animations = false; public string AwayAnimation = "cycle"; public double AwayCycleSeconds = 30; public bool AwayWhenLocked = true; public int AwayAfterMinutes = 0; public double AwayMaxMinutes = 15; public bool HelloAnimation = true; public bool ArrivalAnimation = true; public bool GoodbyeAnimation = true;`
  - not in the settings file (the checks change them): `public double WelcomeGraceSeconds = 10; public int LowBatteryPercent = 10;`. The engine's `LowBatteryPercent` const becomes this setting, with the same value.
- `SettingsFile.Load` clamps `AwayCycleSeconds` to 5..600, `AwayAfterMinutes` to 0..1440 and `AwayMaxMinutes` to 1..240. It accepts the six `AwayAnimation` values in any case and stores them lowercased. Anything else is "did not understand" and keeps the default.

- [ ] **Step 1: Write the failing checks** (append to `tests/animation-check.ps1`):

```powershell
$ini = Join-Path $binDir 'animation-check.ini'
$script:said = New-Object System.Collections.Generic.List[string]
$sink = [Action[string]]{ param($m) $script:said.Add($m) }
$created = $false
Set-Content -LiteralPath $ini -Encoding UTF8 -Value @('Animations = yes', 'AwayAnimation = Wave', 'AwayCycleSeconds = 2', 'AwayWhenLocked = no', 'AwayAfterMinutes = 7', 'AwayMaxMinutes = 500', 'HelloAnimation = no', 'ArrivalAnimation = no', 'GoodbyeAnimation = no', 'AwayAnimation2 = x')
$s = [MxBacklight.SettingsFile]::Load($ini, $sink, [ref]$created)
Check 'settings, read and clamped' ("$($s.Animations) $($s.AwayAnimation) $($s.AwayCycleSeconds) $($s.AwayWhenLocked) $($s.AwayAfterMinutes) $($s.AwayMaxMinutes) $($s.HelloAnimation) $($s.ArrivalAnimation) $($s.GoodbyeAnimation)") 'True wave 5 False 7 240 False False False'
Check 'settings, an unknown key is reported' ([string]($script:said.Count -eq 1 -and $script:said[0] -match 'AwayAnimation2')) 'True'
$script:said.Clear()
Set-Content -LiteralPath $ini -Encoding UTF8 -Value 'AwayAnimation = rainbow'
$s = [MxBacklight.SettingsFile]::Load($ini, $sink, [ref]$created)
Check 'settings, an unknown animation keeps the default' ("$($s.AwayAnimation) $($script:said.Count)") 'cycle 1'
Remove-Item -LiteralPath $ini
$s = [MxBacklight.SettingsFile]::Load($ini, $sink, [ref]$created)
$text = Get-Content -LiteralPath $ini -Raw
foreach ($line in 'Animations = no', 'AwayAnimation = cycle', 'AwayCycleSeconds = 30', 'AwayWhenLocked = yes', 'AwayAfterMinutes = 0', 'AwayMaxMinutes = 15', 'HelloAnimation = yes', 'ArrivalAnimation = yes', 'GoodbyeAnimation = yes') {
    Check "settings, a new file has '$line'" ([string]($text -match [regex]::Escape($line))) 'True'
}
Check 'settings, defaults' ("$($s.Animations) $($s.AwayMaxMinutes) $($s.WelcomeGraceSeconds) $($s.LowBatteryPercent)") 'False 15 10 10'
Remove-Item -LiteralPath $ini
```

- [ ] **Step 2: Run the check and see it fail** (`SettingsFile` cannot be reached, and the fields are missing).
- [ ] **Step 3: Implement the settings.**
  - Add the fields, each with a doc comment.
  - `ToString()` appends `, animations {13}, away {14} ({15} s each, at lock {16}, after {17} min, at most {18} min), hello {19}, arrival {20}, goodbye {21}`.
  - Add the `Load` cases.
  - In `Template`, add a block after `PauseWhenDisplayOff` that explains each key in the file's own style, with the prices from the menu dialog in Task 9.
- [ ] **Step 4: Build and run the check.** Expected: `0 failed`.
- [ ] **Step 5: Commit**

```bash
git add src/Keeper.cs src/Program.cs tests/animation-check.ps1
git commit -m "Animations: settings"
```

### Task 5: The away rules

**Files:**
- Modify: `src/Animations.cs`
- Test: `tests/animation-check.ps1`

**Interfaces:**
- Consumes: the `KeeperSettings` fields of Task 4, plus `PauseWhenLocked`, `PauseWhenDisplayOff` and `IdlePauseMinutes`.
- Produces:
  - `public enum Show { Normal, Away, Dark }`.
    - Normal: as today (held, refreshed, or paused by today's rules).
    - Away: the away animations play on every keyboard that may animate, whatever the lock, display and idle rules say.
    - Dark: the light is let go on every keyboard until somebody is back (input, unlock, or the display coming on).
  - `public sealed class ShowFacts { public double NowMs; public bool Locked, DisplayOff, Paused, Asleep, SleepSoon; public int LastInputTick; public double IdleMs; }`
  - `public sealed class AwayRules { public AwayRules(KeeperSettings settings); public void Next(ShowFacts f); public Show Show { get; } public bool GoodbyeNow { get; } public bool Changed { get; } public string Why { get; } }`
    - The engine calls `Next` once per round, and the settings are read at every call.
    - The first call records the facts and changes nothing.
    - `GoodbyeNow` is true only for the call that asks for the goodbye.
    - `Changed` is true when that call changed `Show`.
    - `Why` gives the reason for a change or a goodbye.
    - Input means `LastInputTick` differs from its value when Away started. Ticks are only ever compared for equality.

| In this state | when | it becomes | Why |
|---|---|---|---|
| any | Animations is off | Normal, never a goodbye | `animations switched off` (only when Away or Dark ends) |
| Away or Dark | Paused / Asleep | Normal | `paused` / `the PC is going to sleep` |
| Normal | lock edge, with AwayWhenLocked and AwayAnimation not `none` | Away | `Windows is locked` |
| Normal | AwayAfterMinutes > 0 and IdleMs reaches it, once per stretch without input, AwayAnimation not `none` | Away | `no input for {0} min` |
| Away or Dark | unlock edge | Normal | `Windows is unlocked` |
| Away or Dark | display on edge | Normal | `the display is on again` |
| Away or Dark | input | Normal | `input on this PC` |
| Away | display off | stays Away | |
| Away | SleepSoon | Dark, no goodbye | `Windows is about to sleep` |
| Away | AwayMaxMinutes since it started | Dark, plus a goodbye with GoodbyeAnimation | `after {0} min` (format `0.##`) |
| Dark | anything else, a lock and SleepSoon included | stays Dark | |
| Normal | display off edge, with PauseWhenDisplayOff and GoodbyeAnimation, without SleepSoon, and the light allowed (not Paused, not Asleep, not Locked with PauseWhenLocked, not idle past IdlePauseMinutes) | Normal, plus a goodbye | `the display is off` |

- [ ] **Step 1: Write the failing checks** (append):

```powershell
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
```

- [ ] **Step 2: Run the check and see it fail** (`AwayRules` not found).
- [ ] **Step 3: Implement `AwayRules`.** It keeps the previous facts (for the edges), the tick and time at which Away started, the tick of the last idle start, and `Show`. When one call brings several changes, the order is: Animations off, Paused, Asleep, unlock, display on, input, SleepSoon, time up.
- [ ] **Step 4: Build and run the check.** Expected: `0 failed`.
- [ ] **Step 5: Commit**

```bash
git add src/Animations.cs tests/animation-check.ps1
git commit -m "Animations: the rules for when the away animations play"
```

### Task 6: Light-test frames and leftovers in `BacklightTarget`

**Files:**
- Modify: `src/Backlight.cs` (the light test part, lines 289-532)
- Test: `tests/engine-check.ps1` (new steps right after `Expect-Free '0 before'`)

**Interfaces:**
- Produces, on `BacklightTarget`:
  - `public byte[] LightTestLights { get; private set; }`: the fn 0 reply (3 bytes), recorded by `FindLightTest`; null before that.
  - `public bool HiddenFoundOn { get; private set; }`: `FindLightTest` found the hidden switch on at its first call.
  - `public bool LightTestShow(byte[] lights, out int error)`: sets the test to `lights` ANDed byte by byte with `LightTestLights` (byte 2 always 0), and waits for the answer. On error 5 it rearms and sets `Rearmed`, as `LightTestHold` does today. On success it sets `LightTestOn`. `LightTestHold` becomes `LightTestShow(new byte[] { 0x10, 0, 0 }, out error)`, with the same behaviour as before.
  - `public int LookForLeftover(out bool leftOn, out string why)`: runs `FindLightTest`, then reads fn 1.
    - `leftOn` = `HiddenFoundOn`, or any of the 3 bytes ≠ 0.
    - When something is left on, it leaves the hidden switch on and sets `LightTestOn` when a byte ≠ 0, so that the engine's `Release` ends it.
    - When nothing is left on, it switches the hidden switch off and reads it back as 0; it returns -1 if that read never says 0.
    - Otherwise it returns `FindLightTest`'s 1, 0 or -1.

- [ ] **Step 1: Write the failing checks:**

```powershell
$why = ''; $e = 0; $left = $false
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
Check '0b leftover found' ("$($fresh.LookForLeftover([ref]$left, [ref]$why)) $left") '1 True'
Check '0b leftover ended' ([string]$fresh.LightTestRelease([ref]$e)) 'True'
Expect-Free '0b'
$fresh = [MxBacklight.BacklightTarget]::Probe($script:T.Link, $script:T.Device, 800, 2)
Check '0c nothing left' ("$($fresh.LookForLeftover([ref]$left, [ref]$why)) $left") '1 False'
Check '0c hidden switch off again' (Read-Switch) '0'
```

- [ ] **Step 2: See it fail without the keyboard.** Run: `powershell -NoProfile -Command "[void][Reflection.Assembly]::LoadFrom((Resolve-Path 'bin\MxKeysAlwaysLit.exe')); [string][MxBacklight.BacklightTarget].GetMethod('LightTestShow')"`. Expected: empty output, because the method does not exist yet.
- [ ] **Step 3: Implement** the members above in `src/Backlight.cs`. Extend the notes above `HiddenSwitchFeature` with the light map.
- [ ] **Step 4: Run the engine check with the owner.** Build. Ask the owner to quit the program and leave the PC alone, then run `powershell -NoProfile -ExecutionPolicy Bypass -File tests\engine-check.ps1`. Expected last line of `bin\engine-check-log.txt`: `RESULT: <n> checks, 0 failed, 0 engine complaints`, with every 1.2 check plus 0a to 0c passing.
- [ ] **Step 5: Commit**

```bash
git add src/Backlight.cs tests/engine-check.ps1
git commit -m "Animations: light-test frames and leftovers in BacklightTarget"
```

### Task 7: The engine plays animations at the PC-wide moments

**Files:**
- Modify: `src/Keeper.cs` (`Run`, `NextWaitMs`, `Hold`, `Release`, `EasySwitch`, `ProbeSlot`, `Forget`, `PublishStatus`, `KeyboardStatus`, `Slot`)
- Test: `tests/engine-check.ps1`:
  - a new function `Run-AnimationSteps`, called after step 20;
  - a new switch `-AnimationsOnly` that runs only `Find-Features`, '0 before', 0a to 0c and `Run-AnimationSteps`, with the usual cleanup and `RESULT` line;
  - `[EngineLog]::Poke()` in the C# block: two `SendInput` mouse moves, +1 and -1 pixel, so that Windows counts input.

**Interfaces:**
- Consumes: `AnimationLibrary`, `Animation.FrameAt` and `FlashGuard` (Task 3); the settings (Task 4); `AwayRules`, `Show` and `ShowFacts` (Task 5); `LightTestShow` and `LightTestLights` (Task 6).
- Produces:
  - `public bool Keeper.SleepSoon { get; set; }`: volatile, and setting it wakes the loop. Task 9 sets it every second.
  - `public Show Keeper.Show { get; }`: for the menu.
  - `public string KeyboardStatus.Animation`: the animation playing on that keyboard, or "".
  - Log lines (exact):
    - `{kb}: animation {name} started ({why})` and `{kb}: animation {name} ended ({why})`, with the names `away` (the away animations as a whole), `hello`, `arrival` and `goodbye`. With Verbose, also `{kb}: animation away now {pattern}` at each change of pattern;
    - `away animations: on ({why})`, `away animations: off ({why})`, `away animations: over, the light goes until somebody is back ({why})`;
    - `paused: the away animations are over` (the pause text for Dark);
    - the release reason after an animation without steady light: `animation over`.

Behaviour:
1. Every round, before the pause logic, build `ShowFacts`:
   - `NowMs = HidppLink.NowMs`;
   - the `GetLastInputInfo` tick, and `IdleMs` with the unchecked uint math of `IdleTooLong`;
   - `locked`, `displayOff`, `paused`, `asleep` and `SleepSoon`.

   Then call `away.Next`, log the changes, and start the goodbye if `GoodbyeNow`.
2. `pausedNow = show == Dark || (show == Normal && Cause != None)`. The pause transition releases every keyboard except those playing a short animation, which finish first. A user pause, a sleep or a stop releases those too, at once.
3. A keyboard **may animate** when all of these hold:
   - Animations is on, and `Wanted(s)`;
   - it has the light test (`SteadyCapable` once `SteadyChecked`; if it has not been asked yet, `FindLightTest` asks);
   - it is not on battery with `BatteryPercent` from 1 to `LowBatteryPercent`;
   - `now ≥ HandsOffUntil`.
4. Per keyboard, in this order:
   - A short animation plays to its end, also through the pause it comes before (display off, lock, idle, Dark). A user pause, a sleep or a stop cuts it and releases the keyboard at once.
   - When Show is Away and the keyboard may animate, it plays the away animations: `AwayAnimation`, or for `cycle` the patterns of `AnimationLibrary.Away`, changing after `AwayCycleSeconds` at the end of a loop.
   - When Show is Away and the keyboard may not animate, today's pause rules decide, as if Show were Normal.
   - Otherwise, as today. A keyboard still playing the away animations first ends them with `ended (<Why>)`.
5. Playing a frame:
   - Take the frame due by `FrameAt`; `LightTestShow` masks it.
   - Send it through the keyboard's `FlashGuard` with `LightTestShow`, and repeat it every `SteadyRepeatSeconds` while it shows. The next round is due at the earlier of the next frame and the repeat.
   - With steady light it works as a hold: the own backlight goes off and the keys are taken at the first frame, after a rearm, and every `OwnCheckEveryMs`. `KeepOwnLightOff`'s relight sends the current frame.
   - Without steady light, an own backlight this program switched off is switched back on at the next frame, and the keys are taken only for the away animations.
6. When an animation ends:
   - With steady light the hold goes on: `Hold` sends `10 00 00`, through the guard while Animations is on.
   - Without steady light the keyboard is released with `animation over`, then refreshed.
   - After a goodbye, the pause decides.
   - `Hold` sets `Holding` and logs its usual start line the first time it runs after an animation that started outside a hold.
7. On `GoodbyeNow`, the goodbye starts on every keyboard that shows light now and may animate: one holding, one playing the away animations, or one refreshed and wanted.
8. `Release` ends any animation first (`Playing = null`) and tells the guard the backlight is off. `EasySwitch` ends the animation with `ended (Easy-Switch key N)` before it hands the light back. `Forget` and `ProbeSlot` reset the animation fields.
9. With Animations off, none of this runs and `Hold` sends without the guard.
10. In `NextWaitMs`, a keyboard playing an animation is due at its `NextPulseAt`, also while paused.

- [ ] **Step 1: Write the failing steps** in `Run-AnimationSteps`. Use a new engine, `$sa = New-Settings; $sa.Animations = $true; $sa.AwayAnimation = 'pulse'; $ka = New-Object MxBacklight.Keeper($sa, [EngineLog]::Sink())`: with the pulse the keyboard changes once a second, so reads through the second connection stay rare. `$AWAY = 'animation away started'`, `$AWAYEND = 'animation away ended'`, and a new function `Frames-Change` reads the test four times 500 ms apart and returns `'True'` when it saw at least two different states. Check names begin with the step number.

```powershell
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
Expect-Hold '25 unlock' { $ka.Locked = $false }
$n = Count-Log 'animation goodbye started \(the display is off\)'
Expect-Release '26 display off at the PC' 'paused' { $ka.DisplayOff = $true }
Check '26 goodbye before the light went' ([string]((Count-Log 'animation goodbye started \(the display is off\)') -gt $n)) 'True'
Expect-Hold '26b display on' { $ka.DisplayOff = $false }
```

  Steps 27 to 37 follow the same pattern:
  - **27, sleep during a goodbye.** `$ka.DisplayOff = $true`, then wait for `animation goodbye started`. Then time `$ka.Sleep(1800)`, and check: `27 handed back before the call returned` (the `$END` count grew), `27 within 1.9 s` (`$took -le 1900`), and `Expect-Free '27'`. Then `$ka.DisplayOff = $false`, followed by `Expect-Hold '27b wake up' { $ka.WakeUp() }`.
  - **28, input.** Lock and wait for `$AWAY`. `Expect-Release '28 input' 'paused' { [EngineLog]::Poke() }`, then check that the last `$AWAYEND` line matches `input on this PC`. Finish with `Expect-Hold '28b unlock' { $ka.Locked = $false }`.
  - **29, sleep soon.** Lock and wait for `$AWAY`. `Expect-Release '29 sleep soon' 'paused' { $ka.SleepSoon = $true }`, then check `29 no goodbye` (the goodbye count did not grow) and that the last `$AWAYEND` line matches `Windows is about to sleep`. Then `$ka.SleepSoon = $false`, `Poke`, and `Expect-Hold '29b unlock'`.
  - **30, time up.** `$sa.AwayMaxMinutes = 0.2`. Lock, then wait up to 20 s for `animation goodbye started \(after 0.2 min\)`. Check that `away animations: over` was logged, and `Expect-Free '30'` once `$END` grew. Then `Poke`, `Expect-Hold '30b unlock'`, and `$sa.AwayMaxMinutes = 15`.
  - **31, Animations off during away.** Lock and wait for `$AWAY`. `Expect-Release '31 animations off' 'paused' { $sa.Animations = $false; $ka.SettingsChanged() }`, then check that the last `$AWAYEND` line matches `animations switched off`. Then `$sa.Animations = $true`, `SettingsChanged`, and `Expect-Hold '31b unlock'`.
  - **32, steady light off during away.** Lock and wait for `$AWAY`. `$sa.SteadyLight = $false; $ka.SettingsChanged()`, then wait 4 s and check `32 own backlight back on` (`Read-EnabledSettled` reads `1`), `32 keys still here` (`$ALLIN`) and `32 frames still change` (`Frames-Change`). Unlock, wait for `$END` with reason `(animation over)`, then `Expect-Free '32b'` and `Wait-Log 'offSends='` (the refresh is back). Finish with `$sa.SteadyLight = $true`, `SettingsChanged`, and `Expect-Hold '32c'`.
  - **33, away without steady light, from the start.** `$sa.SteadyLight = $false; SettingsChanged`, then wait for `offSends=`. Lock and wait for `$AWAY`, then check `33 own backlight untouched` (`1`), `33 keys taken` (`$ALLIN`) and `33 hidden switch` (`1`). Unlock, then `Expect-Free '33b'` after `$END` with `(animation over)`. Restore steady light, and `Expect-Hold '33c'`.
  - **34, quick cycles.** Five times: lock, 1 s, unlock, 1 s. Then 3 s, and `Expect-Held '34 quick cycles'`.
  - **35, all the patterns run clean.** `$sa.AwayAnimation = 'cycle'; $sa.AwayCycleSeconds = 5`. Lock, then 25 s with no reads (the patterns change by the clock, so colors starts after about 17 s). `Expect-Release '35 input' 'paused' { [EngineLog]::Poke() }`, check that `animation away now colors` was logged, then `Expect-Hold '35b unlock'` and `$sa.AwayAnimation = 'pulse'`.
  - **36, low battery.** On the cable: an INFO line, and skip the step. On battery: steady light off, then `$sa.LowBatteryPercent = 100; SettingsChanged`. Lock, wait 3 s, and check `36 no away animation at low battery` (the `$AWAY` count did not grow) and `Expect-Free '36'`. Then unlock, restore `10` and steady light, and `Expect-Hold '36b'`.
  - **37, stop during away.** Lock and wait for `$AWAY`. Then `$ka.Stop()`, check `37 stop, handed back` (`$END` grew, reason `(leaving)`) and `Expect-Free '37'`.
- [ ] **Step 2: Confirm the red state without the keyboard.** `[MxBacklight.Keeper].GetProperty('SleepSoon')` prints nothing, so steps 21 to 37 cannot pass yet.
- [ ] **Step 3: Implement** behaviour 1 to 10 in `src/Keeper.cs`.
- [ ] **Step 4: Run the checks.** Build, run `tests\animation-check.ps1` (expected `0 failed`), then run with the owner: `engine-check.ps1 -AnimationsOnly`, and then the full `engine-check.ps1`. Expected for both: `RESULT: <n> checks, 0 failed, 0 engine complaints`.
- [ ] **Step 5: Commit**

```bash
git add src/Keeper.cs tests/engine-check.ps1
git commit -m "Animations: the engine plays the away animations and the goodbye"
```

### Task 8: Leftovers and the welcome when a keyboard connects

**Files:**
- Modify: `src/Keeper.cs` (`LookForLeftovers`, `ProbeSlot`, `EasySwitch`, the per-keyboard order of Task 7)
- Test: `tests/engine-check.ps1` (`Run-AnimationSteps` continues)

**Interfaces:**
- Consumes: `LookForLeftover` (Task 6), the player and "may animate" (Task 7), D1.
- Produces:
  - the log line `{kb}: a light of the light test was left on, by another computer or an earlier run. It is switched off unless the light is held or animated.`;
  - the welcome lines `animation hello started (switched on)` and `animation arrival started (arrived)`.

Behaviour:
1. In `LookForLeftovers`, when Animations or SteadyLight is on, call `LookForLeftover`.
   - Set `SteadyChecked` and `SteadyCapable` from its answer. With no answer, the keyboard is asked again before its first hold or animation.
   - If something was left on, `Mark(p, s, Open.Test)` and log the line above.
   - The 1.2 part (own backlight off, the `as a hold that was not ended leaves it` line, the keys) stays as it is.
2. When `ProbeSlot` finds a keyboard while Animations is on, more than `WelcomeGraceSeconds` after the engine started, D1's list decides what plays. If it is hello or arrival and that animation's setting is on, set `s.Welcome` and `s.ConnectedAt = now`. If D1 uses a `0x1D4B` report:
   - `ProbeSlot` looks the feature up, confirmed by FeatureSet like every index, and calls none of its functions;
   - `ReadNotifications` records the report;
   - the decision waits until the report comes, or until the longest delay seen in (a) plus 500 ms has passed (at most 3 s). Until then the keyboard is neither held nor refreshed.
3. A welcome plays when all of these hold:
   - `s.Welcome` is set, the display is on, the user has not paused, and the PC is not asleep;
   - the keyboard may animate;
   - it is within 120 s of `ConnectedAt`; past that, the welcome is dropped, with a line only with Verbose.

   It plays even while the lock or idle pause holds, and then the light follows the pause. It comes before the away animations. Afterwards, Show and the pause decide.
4. Arrival lights the Easy-Switch light of the computer the keyboard is on now: `CurrentHost`, from `FindEasySwitch` if not known yet, or all three lights if it cannot be read.
5. For D1's evidence rule, `EasySwitch` records the keyboard's `Key(p, s)` in a set that outlives `Drop`. The record is used once, at that keyboard's next find. For D1's wake rule, the engine notes when the PC last woke up (`WakeUp`, or `asleep` cleared by input).

- [ ] **Step 1: Write the failing steps:**
  - **38, an arrival at the start.** Leave a leftover first (`Set-Switch 1`, test `01 00 04`, `Set-Switch 0`), so that D1's evidence rule makes it an arrival whatever the rest of D1 says. `$s6 = New-Settings; $s6.Animations = $true; $s6.WelcomeGraceSeconds = 0`, a new engine `$k6`, and `$n = Count-Log 'animation arrival started'`. Run `Expect-Hold '38 arrival at the start' { $k6.Start() }`, then check `38 arrival played` and `38 arrival ended` (the `animation arrival ended` count grew). Then `$k6.Stop()` and `Expect-Free '38b'`. Hello depends on D1 and is looked at by eye in Task 11.
  - **39, the arrival waits for the display.** The same leftover and settings in `$k7`. `$k7.DisplayOff = $true; $k7.Start()`, wait 4 s, and check `39 no arrival while the display is off` (the count did not grow). Then `Expect-Hold '39 display on' { $k7.DisplayOff = $false }` and check `39 arrival after the display came on`. Finish with `$k7.Stop()` and `Expect-Free '39b'`.
  - **40, a leftover with animations on, paused.** `Set-Switch 1`, test `01 00 04`, `Set-Switch 0`. Then `$s8 = New-Settings; $s8.Animations = $true; $s8.SteadyLight = $false`, a new engine `$k8`, and `$k8.Paused = $true`. `$n = Count-Log $END; $k8.Start()`, wait for `$END`, then check `40 leftover line logged`, `40 reason (paused)` and `Expect-Free '40'`. Finish with `$k8.Stop()`.
  - **40b, the same with steady light instead of animations:** `Animations = $false; SteadyLight = $true`, paused. The leftover is cleared too, with reason `(paused)`.
  - **41, a leftover with animations and steady light off.** The same leftover. A new engine `$k9` with `SteadyLight = $false` and `Animations = $false`. Start it, wait 5 s, and check `41 left alone` (`Read-TestQuietly` reads `01 00 04`). Then `$k9.Stop()`, clear the test as step 19 does, and `Expect-Free '41 end'`.
- [ ] **Step 2: Confirm the red state.** `Select-String -Path src\Keeper.cs -Pattern 'AnimationLibrary\.(Hello|Arrival)'` finds nothing: no code plays hello or arrival yet, so steps 38 and 39 cannot pass. Step 40b fails too: 1.2 does not look at the light test of a keyboard whose own backlight is on.
- [ ] **Step 3: Implement** behaviour 1 to 5.
- [ ] **Step 4: Run the checks with the owner:** `engine-check.ps1 -AnimationsOnly`, then the full run. Expected: `0 failed, 0 engine complaints`.
- [ ] **Step 5: Commit**

```bash
git add src/Keeper.cs tests/engine-check.ps1
git commit -m "Animations: leftovers cleared, hello and arrival when a keyboard connects"
```

### Task 9: Menu, sleep coming, status

**Files:**
- Modify: `src/Program.cs` (`DeviceWatcher`, `TrayApp`, a new `PowerPlan` class)
- Test: `tests/animation-check.ps1`

**Interfaces:**
- Consumes: `Keeper.SleepSoon`, `Keeper.Show` and `KeyboardStatus.Animation` (Task 7); the settings (Task 4); D2 and D3.
- Produces: `public static class PowerPlan { public static int SleepTimeoutSeconds(bool onBattery); public static int LidAction(bool onBattery); public static int DisplayTimeoutSeconds(bool onBattery, bool locked); }`. These read the active scheme through `powrprof.dll` (`PowerGetActiveScheme`, `PowerReadACValueIndex`, `PowerReadDCValueIndex`), and return -1 when a value cannot be read. The GUIDs:

| Setting | Subgroup | Setting GUID |
|---|---|---|
| sleep timeout | `238c9fa8-0aad-41ed-83f4-97be242c8f20` | `29f6c1db-86da-48c5-9fdb-f2b67b1f44da` |
| lid action | `4f971e89-eebd-4455-a8de-9e59040e7347` | `5ca83367-6e45-459f-a27b-476b1d01c936` |
| display timeout | `7516b95f-f776-4464-8c53-06167f40cc99` | `3c0bc021-c8a8-4e07-a973-6b14cbcb2b7e` |
| display timeout when locked | same as above | `8ec4b3a5-6868-48c2-be75-4f3044be88a7` |

Behaviour:
1. A menu item **Animations** sits after the steady light item, with CheckOnClick.
   - Switching it on shows the dialog below every time. Yes sets `settings.Animations = true`, saves `Animations = yes`, logs `animations: yes` and calls `keeper.SettingsChanged()`. No leaves it unchecked.
   - Switching it off saves `no`, logs it and calls `SettingsChanged`.
   - `UpdateStatus` keeps the check mark in step with the setting.
2. `DeviceWatcher` also registers `GUID_LIDSWITCH_STATE_CHANGE` (`ba3e0f4d-b817-4094-a2d1-d56379e6a0f3`; data 0 means closed) and raises `LidChanged(bool open)`.
3. A 1-second timer sets `keeper.SleepSoon` to true when any of these holds, each value read for the current power source:
   - the lid is closed and the lid action is above 0;
   - the sleep timeout is above 0 and the idle time reaches it minus `SleepMarginSeconds`;
   - only if D3 is yes: on battery, the display timeout (the locked one while locked) is above 0 and the idle time reaches it minus `SleepMarginSeconds`.

   On battery means `SystemInformation.PowerStatus.PowerLineStatus == PowerLineStatus.Offline`. The idle time comes from `GetLastInputInfo`. `private const int SleepMarginSeconds` = D2. With Verbose, log each change of `SleepSoon`.
4. Status:
   - while `keeper.Show == Show.Away`, the first menu line reads `Away animations playing`, with the reason (`Windows is locked`, or `no input`);
   - a keyboard playing hello, arrival or goodbye shows `<keyboard>: animation <name>`;
   - Dark shows `Paused: the away animations are over`;
   - the tray icon counts as lit while an animation plays.

Dialog text (the line about the keys only with `HandleEasySwitchKeys`):

```
Animations play the keyboard's lights in patterns: while you are away (when Windows is locked), when the keyboard is switched on or arrives from another computer, and before the light goes out.

  -  They use the keyboard's factory light test, a command that Logitech does not document, also when steady light is off. It is not stored in the keyboard, and switching the keyboard off and on ends it.
  -  On battery they empty the keyboard sooner.
  -  They flash: the whole backlight switches on and off, at most twice a second.
  -  While the away animations play, the Easy-Switch keys (1, 2, 3) come to this program, which hands the light back before it changes computers. Pairing a new device needs a pause first.

Switch animations on?
```

- [ ] **Step 1: Write the failing checks** (append; `powercfg`'s last two hex values are the AC and DC index, in any Windows language):

```powershell
function Powercfg-Value([string]$sub, [string]$setting, [bool]$dc) {
    $vals = @(powercfg /q SCHEME_CURRENT $sub $setting | Select-String '0x[0-9a-fA-F]+\s*$' | ForEach-Object { $_.Matches[0].Value.Trim() })
    return [Convert]::ToInt32($vals[$(if ($dc) { -1 } else { -2 })], 16)
}
$pp = [MxBacklight.PowerPlan]
Check 'power plan, sleep on battery' ([string]$pp::SleepTimeoutSeconds($true)) ([string](Powercfg-Value 'SUB_SLEEP' 'STANDBYIDLE' $true))
Check 'power plan, sleep on the charger' ([string]$pp::SleepTimeoutSeconds($false)) ([string](Powercfg-Value 'SUB_SLEEP' 'STANDBYIDLE' $false))
Check 'power plan, lid on battery' ([string]$pp::LidAction($true)) ([string](Powercfg-Value 'SUB_BUTTONS' 'LIDACTION' $true))
Check 'power plan, display when locked, on battery' ([string]$pp::DisplayTimeoutSeconds($true, $true)) ([string](Powercfg-Value 'SUB_VIDEO' 'VIDEOCONLOCK' $true))
Check 'power plan, display, on the charger' ([string]$pp::DisplayTimeoutSeconds($false, $false)) ([string](Powercfg-Value 'SUB_VIDEO' 'VIDEOIDLE' $false))
```

- [ ] **Step 2: Run the check and see it fail** (`PowerPlan` not found).
- [ ] **Step 3: Implement** behaviour 1 to 4.
- [ ] **Step 4: Build and run the check.** Expected: `0 failed`.
- [ ] **Step 5: Check the menu by eye, with the owner.**
  - Ask them to Exit the program, copy `bin\MxKeysAlwaysLit.ini` from the main folder to the worktree's `bin`, and start the worktree's `bin\MxKeysAlwaysLit.exe`.
  - Have them click Animations: the dialog shows. No leaves it unchecked; Yes checks it, and the log has `animations: yes`.
  - Have them lock with Win+L for 10 s: the keyboard animates, and after the unlock the menu line is back to normal.
  - Then they Exit it and start their usual copy again.
- [ ] **Step 6: Commit**

```bash
git add src/Program.cs tests/animation-check.ps1
git commit -m "Animations: menu switch, sleep coming, status"
```

### Task 10: Documents and version

**Files:**
- Modify: `README.md`, `CLAUDE.md`, `src/Program.cs` (lines 21-22), `tests/engine-check.ps1` (header comment)

- [ ] **Step 1: Update `README.md`.**
  - Add a section `### Animations` under "What to expect", saying:
    - what plays and when, in plain words: locking starts the away animations until you are back, for up to 15 minutes, also with the screen off, and stopping a few seconds before the laptop sleeps; the screen going off at the PC plays the goodbye; a keyboard switched on or arriving plays hello or arrival;
    - that the only colors are the battery light's green, red and orange;
    - the prices, as in the dialog.
  - Add the nine new rows to the settings table.
  - Add `### How animations work` under "How it works": the light map table, the flash rule, how the frames are sent, the keys during the away animations, the leftover clearing, why red stays short, and how arrival is recognised (D1, with its limits).
  - Add a 1.3 line under Versions.
  - Add a Troubleshooting entry: "A light stays on after a switch to a computer without the program: switch the keyboard off and on."
  - If D4 is yes, say under How animations work that, without steady light, the battery light can change the keyboard's own brightness while it is lit.
- [ ] **Step 2: Update `CLAUDE.md`.**
  - Add the light map next to the rules for talking to the keyboard.
  - Add: "Animations use the light test as steady light does, and the same rules apply: every frame through `LightTestShow`, every ending through `Release` and read back."
  - Under Testing, add `tests\animation-check.ps1` (no keyboard, a few seconds, ends with `0 failed`) and `engine-check.ps1 -AnimationsOnly`.
- [ ] **Step 3: Version and header.** Set `AssemblyVersion` and `AssemblyFileVersion` to `1.3.0.0`. In the header of `engine-check.ps1`, give the new check count and explain `-AnimationsOnly`.
- [ ] **Step 4: Build and run `tests\animation-check.ps1`.** Expected: `0 failed`.
- [ ] **Step 5: Commit**

```bash
git add README.md CLAUDE.md src/Program.cs tests/engine-check.ps1
git commit -m "Animations: README, CLAUDE.md, version 1.3"
```

### Task 11: Verification with the owner

**Files:**
- Modify: `README.md` ("Tested and not tested")

- [ ] **Step 1: Run the no-keyboard check.** Build, then run `tests\animation-check.ps1`. Expected: `0 failed`.
- [ ] **Step 2: Run the keyboard checks with the owner.** With the program quit and the PC left alone, run the full `engine-check.ps1`, then `-Stress 10`, then `-Noise 6`. Each must end with `0 failed, 0 engine complaints`.
- [ ] **Step 3: Look at it with the owner,** in short guided steps. The worktree's exe runs with their settings and Animations switched on:
  - (a) Win+L: the away animations start. When the screen goes off after 30 s, they keep going. A key press stops them, and the password is typed in the keyboard's own light. After the unlock, the steady light comes back without a dip.
  - (b) `AwayCycleSeconds = 10`, restart, lock: each pattern looks as in the try-out.
  - (c) Screen off at the PC (close the lid on the charger): the goodbye, then dark.
  - (d) Switch the keyboard off and on: what D1 says plays, and the steady light after it comes without a dip.
  - (e) Easy-Switch to the other laptop and back: arrival here, with this laptop's Easy-Switch light, and no dip when it ends. Then the same with Logi Flow. If the other laptop runs 1.3 too, the arrival plays there as well; otherwise note it as untested.
  - (f) On battery, Win+L, and leave it alone for 4 minutes: the animations stop a few seconds before the laptop sleeps. After waking and unlocking, no light was left on.
- [ ] **Step 4: Record the results.** Write what passed, with the check counts, into "Tested and not tested" in `README.md`. Commit and push:

```bash
git add README.md
git commit -m "Animations: tested and not tested"
git push
```

- [ ] **Step 5: Report to the owner:** the results, the branch, and how to install. Merging to `main` is theirs to do; after that, `build.cmd` in their usual folder installs 1.3. The other laptop needs the same build.
