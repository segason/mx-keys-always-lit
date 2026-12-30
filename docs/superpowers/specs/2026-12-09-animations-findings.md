# Animations: findings of the try-out and the measurements

Dates: 2026-12-09 to 2026-12-11. With the owner, on their MX Keys (Bluetooth, BACKLIGHT2 version 1), the program paused. This answers Unknowns 2 and 3 of the design (`2026-12-09-animations-design.md`) and gives the frame tables the engine uses. The last part, from a logger that ran 2026-12-11 to 12-15, answers what it can of Unknowns 1, 4 and 5 and sets D1 to D3.

In short:

- **D1:** arrival when the keyboard shows it comes from another computer, or when the mouse came with it (Logi Flow); nothing within 30 s of a wake; hello otherwise. No report from the keyboard tells that it was switched on.
- **D2:** 10 s, not measured. **D3:** yes, not measured.
- **D4:** lighting the battery light does not change the keys' brightness.
- **D5:** the seven tables below: every frame 25 % longer than in the first draft, and a trail on the wave and on the sweeps of hello and goodbye.
- **D6:** 100 ms.
- The keyboard's radio dozes about 20 ms after each answer. Kept awake by reads while an animation plays, it answers a frame in about 45 ms, and frames land on time: 0 of 96 more than 50 ms late, median 15 ms. Up to about 10 frames a second hold up; the tables use at most about 5.
- A first frame after a pause is answered 0.36 to 0.94 s after it goes out, and 1.4 s after 15 s of quiet.

## How it was done

A throwaway script (`tryout.ps1`, kept outside the repo) opened a second connection with software id `0x07`, looked the feature indexes up through root `0x0000` and had them confirmed by FeatureSet (hidden switch `0x1E00` at index 25, light test `0x18A1` at index 24), switched the hidden features on, and played every animation through the light test (`0x18A1` function 2): each loop 3 times, each one-shot twice, with 3 s dark between animations and 2 s between the two plays of a one-shot. Before sending anything it checked every table against the flash rule. While playing, every frame waited for its answer, and a backlight switch-on waited until 400 ms after the answer to the last one. Per frame it logged the planned, sent and answered times. At the end it cleared the test, switched the hidden features off and checked the own backlight's enabled flag, reading each back.

| Run | When | What changed |
|---|---|---|
| 1 | 2026-12-09 22:29 | First tables, each frame sent when it was due. 15 s of quiet before the last animation. Battery light check at the end. |
| 2 | 2026-12-10 12:31 | The radio kept awake; frames sent 20 ms early. |
| 3 | 2026-12-10 12:45 | Every frame 25 % longer; frames sent 40 ms early. |
| 4 | 2026-12-11 11:30 | The wave as it was, then the wave with a trail, 4 rounds each. A first attempt at 11:26 lost the keyboard: its Bluetooth link dropped for 5 s before anything was switched on. |

After each run, and after the failed attempt, the keyboard read back as it was: light test `00 00 00`, hidden switch `0`, own backlight enabled `1`. The hidden switch never had to be switched on again during a run.

## D4: the battery light does not change the keys' brightness

No. At the end of run 1 the battery light went green for 2 s, off for 2 s, red for 1 s, off for 2 s, green for 2 s, then off, without the backlight bit. The owner watched the keys during the check and saw no change in their brightness: the light sensor that shares the battery light's window does not react to it. The README reports this (Task 10).

## The owner's choices

Run 2 showed the animations as designed. The owner kept all seven and asked to "make every animation a little slower". Every frame became 25 % longer, rounded to 5 ms. That is as far as the rules go: hello, arrival and goodbye stay under the 2 s limit for one-shots (1875 to 1890 ms), and the red in colors reaches its 1 s limit. Run 3 played the slower tables, and the owner found them right, speed included.

The owner then asked whether a light of the wave could dim slowly when it goes off, instead of all at once. It cannot: the light test only switches each light on or off, nothing on the keyboard sets the brightness of the small lights, and faking a dim light by switching it on and off fast would need far more than one change per exchange of about 40 ms, so it would flicker. The closest is a trail: each light stays on one step after the moving light has passed it, so two lights are lit together and the one behind goes off a step later. Run 4 showed the wave with and without it. The owner chose the trail, and asked for it on the sweeps of hello and goodbye too, without seeing those again. Hello and goodbye keep their length: hello's trail fits in its frames, and goodbye's last trail step (Caps Lock alone) takes 190 ms from the dark at its end. The Easy-Switch sweeps of colors stay without a trail.

## D5: the frame tables

One line per frame: byte 1 and byte 3 of the light test in hex, then the time in ms. Byte 1: `01` green, `02` red, `03` orange (green and red), `08` Caps Lock, `10` backlight, added together when several are lit. Byte 3: `01`, `02`, `04` for Easy-Switch 1, 2, 3, added together the same way (`03` is 1 and 2, `06` is 2 and 3).

**pulse** (loop, 2500 ms a round)

```
11 00 1250
00 00 1250
```

**heartbeat** (loop, 2250 ms a round)

```
10 00 190
00 00 310
10 00 190
00 00 1560
```

**wave** (loop, 1900 ms a round), with the trail: the light runs from Caps Lock to the battery light and back, and at each end the trail catches up.

```
08 00 190
08 01 190
00 03 190
00 06 190
01 04 190
01 00 190
01 04 190
00 06 190
00 03 190
08 01 190
```

**colors** (loop, 6865 ms a round)

```
11 00 1250
01 01 310
01 02 310
01 04 625
13 00 1250
03 04 310
03 02 310
03 01 625
12 00 1000
03 00 875
```

**hello** (once, 1890 ms), with the trail

```
08 00 190
08 01 190
00 03 190
00 06 190
01 04 190
11 00 940
```

**arrival** (once, 1875 ms). `S` is the Easy-Switch light of the computer the keyboard arrived at: `01`, `02` or `04`.

```
00 S  250
00 00 250
00 S  250
00 00 250
10 S  875
```

**goodbye** (once, 1885 ms), with the trail

```
03 00 375
03 04 190
00 06 190
00 03 190
08 01 190
08 00 190
00 00 560
```

On 2026-12-30 the owner found the goodbye slow, and it became quicker: `03 00` for 300 ms, the five sweep frames 100 ms each (the shortest frame the flash rule allows, D6), then `00 00` for 560 ms, 1360 ms in all. `src/Animations.cs` holds the current table.

All seven keep the flash rule, checked by the script's rule checker, which first checks itself on 8 examples: backlight switch-ons at least 400 ms apart and at most 2 a second over a round, frames at least 100 ms, red alone at most 1000 ms in a row, one-shots at most 2000 ms, only bits of the light map.

## D6: the shortest frame is 100 ms

The plan's rule: keep 100 ms unless more than 1 frame in 20 is answered more than 50 ms after its planned time. With the player of run 3, none of its 96 frames was that late (worst 48 ms), so D6 stays 100 ms, as the design's "about 10 frames per second at most" says. Frame length was not what made frames late in runs 1 and 2 (see below). The built-in tables' shortest frame was then 190 ms; since the quicker goodbye of 2026-12-30 it is 100 ms.

A frame close to 100 ms would not show shorter but longer: the player holds a frame at least 100 ms from its answer, and the next frame then takes one exchange, about 40 ms. Such a frame would show about 140 ms, and the next one would land up to about 55 ms late.

## Frame timing (Unknown 3)

### The radio dozes 20 ms after an answer

In run 1 each frame went out when it was due. The keyboard answered fast only when a frame went out less than 20 ms after the previous answer: 62 of 62 such frames were answered within 15 to 45 ms, 30 ms on average. Every frame sent 20 ms or more after the previous answer was slow, 50 of 50: 350 to 1400 ms, often with no answer to the first send within 0.7 s and an answer to the resend. The keyboard's radio seems to fall back to its slow idle rhythm about 20 ms after the last exchange.

So longer frames cannot help: any pause between two commands longer than 20 ms lets the radio doze. In run 1, 94 of 96 frames were more than 50 ms late (median 554 ms, worst 1625 ms). Sending the overdue frames back to back also showed some frames for only about 20 ms, among them a backlight blink in heartbeat.

### A player that keeps the radio awake

Runs 2 to 4 used a different player:

- While an animation plays, it reads the light test's state (`0x18A1` function 1, a read that changes nothing) 5 ms after each answer, and starts no read in the last 10 ms before a frame goes out. This keeps the radio in its fast rhythm, at about 20 reads a second.
- Frames are played by the clock, which starts at the answer to the first frame. Each frame goes out a little before its time (20 ms in run 2, 40 ms in runs 3 and 4), so that it lands on time. A frame whose time has passed is skipped, never sent late in a hurry.
- No frame shows for less than 100 ms, counted from its answer.
- Backlight switch-ons stay at least 400 ms apart, counted from the answer to the last switch-on.
- One command at a time, each waiting for its answer.

### Numbers

| | Run 1 | Run 2 | Run 3 |
|---|---|---|---|
| Radio kept awake | no | yes | yes |
| Frames sent early by | 0 | 20 ms | 40 ms |
| Frames after the first of each play | 96 | 96 | 96 |
| More than 50 ms late | 94 (98 %) | 19 (20 %) | 0 |
| Lateness, median and worst | 554 and 1625 ms | 31 and 486 ms | 15 and 48 ms |
| Frames skipped | none (sent late instead) | 0 | 0 |
| Answer time, median and worst | 44 and 1395 ms | 44 and 931 ms | 45 and 922 ms |
| Reads to keep the radio awake | none | 771 | 1005 |
| Their answer time, median and worst | | 40 and 489 ms | 40 and 492 ms |

In run 2 a frame often waited behind a read still on its way, then took its own exchange: that is about the 31 ms median. Sending 40 ms early, one exchange, took that out in run 3. The worst answer times are all first frames. Of the 1776 reads of runs 2 and 3, 2 took longer than 100 ms.

Run 4 played 66 frames after the first of each play, with a lateness of 14 ms at the median. It had one hiccup: right after the first frame of the wave as it was, one read took 718 ms, so 3 frames were skipped, the next was answered 253 ms late, and the one after was skipped too. The trail's 40 frames were all on time. Of its 215 reads, only that one took longer than 100 ms.

### The first frame after quiet

The first frame of each play goes out while the radio is in its idle rhythm, so it is answered late:

- after a pause of 0.5 to 3 s: 358 to 939 ms (31 plays over runs 1 to 4);
- after 15 s of quiet (run 1, before the first goodbye): 1395 ms. The first send got no answer within 0.7 s; the resend was answered.

So a hello, an arrival or a goodbye shows its first frame 0.4 to 1.4 s after it is sent. Because the clock starts at that answer, the rest still plays whole.

The radio is not always awake once the first frame is answered: in two cases the next exchange was still slow (run 2: the second frame of pulse took 497 ms; run 4: a read took 718 ms and 4 frames of the wave were skipped).

## For the engine (Tasks 7 and 10)

- Play as runs 3 and 4 did: reads of `0x18A1` function 1 keep the radio awake while an animation plays; frames by the clock from the first frame's answer, each sent about one exchange (40 ms) early, skipped when its time has passed, shown at least 100 ms; switch-ons counted from the answer to the last switch-on; one command at a time.
- Before the first frame of a play, wake the radio: send reads until one is answered within 100 ms (for at most about 2 s), then send the first frame and start the clock at its answer.
- The first frame waits up to 1.6 s for its answer before it is sent again. With 0.7 s the resend can share a radio slot with the first send, and the keyboard acts only on the second of two commands in one slot.
- The reads cost battery while an animation plays, about 20 a second. Not measured; small next to the lit LEDs. The README's note on the radio says so (Task 10).

## Connects, the lock screen and standby (Task 2)

The guided sessions were not run: on 2026-12-18 the owner chose to stop the hands-on tests. What is known comes from a read-only logger (`measure.cs`, kept outside the repo, software id `0x07`, no set command). It ran on this laptop from 2026-12-11 11:54 until Windows shut down on 2026-12-15 02:39, on the charger, while the owner used both laptops as usual and the program (1.2) ran on both. It wrote 612,248 heartbeats, 500 ms apart, and none came more than 3 s after the one before. So in those four days this laptop never slept, its display never went off, and it was never locked. The log speaks to the connects only.

### Connects

Besides the start of the log, the keyboard's interface was listed 9 times:

| When | Before | The mouse's interface | Found |
|---|---|---|---|
| 12-11 13:57:42 | gone 0.2 s earlier; nothing touched for 2.4 h | not listed | 1.9 s after it was listed |
| 12-11 16:16:29 | gone 8 min | 13.7 s later, with the first input | 2.8 s |
| 12-11 19:00:57 | gone 2 h 44 min | 0.11 s before | 1.3 s |
| 12-11 22:46:34 | gone 3 h 45 min | 0.44 s before | 4.3 s |
| 12-11 22:49:49 | gone 3 min | 0.43 s before | 2.7 s |
| 12-14 22:31:46 | gone almost 3 days | 0.11 s after | 5.4 s |
| 12-14 22:50:45 | gone 18 min | the same moment | 10.4 s |
| 12-15 00:42:58 | gone 1 h 51 min | 0.45 s before | 1.1 s |
| 12-15 02:36:27 | gone 1 h 53 min; then listed, gone and listed again three times in 2.6 s | 4.3 s after the third listing | 0.65 s after the third |

"Found" is the probe the engine uses too (`BacklightTarget.Probe`); the slow ones got no answer at first and tried again 3 s later.

- **Logi Flow is easy to see.** Six times the mouse's interface (`046D:B042`, the same usage page `FF43`) was listed within 0.45 s of the keyboard's, and the stay was short, 8 to 77 s. Five of the six ended the same way: the mouse's interface went 0.6 to 1.6 s before the keyboard's. The pointer crosses to this screen, the mouse follows it and the keyboard follows the mouse. The mouse never came with the keyboard otherwise.
- **No `0x1D4B` report** came in the four days, on any connect.
- **Every connect sends the same two reports.** When the logger had the interface open in time (13:57, 16:16, 19:00, 02:36: open within 3 ms of the listing), the keyboard sent two reports 0.18 to 0.42 s after it was listed, before anything asked it: a battery event (`0x1000`) and an event of the feature at index 14 (function 0, first byte `01`; a feature the program does not use). The connect at 13:57, which nobody caused, sent the same two. On the other connects the logger opened the interface 0.5 to 9.5 s late, after those reports. So no report singles out a keyboard that was switched on.
- **An untouched keyboard stays connected** while the program runs: from 11:54 to 16:08 with no input at all on this laptop, apart from the drop of 0.2 s at 13:57. At 16:08 it left for 8 minutes with no input here; the owner was probably at the other laptop.

### The lock screen and standby

Not measured. Whether Windows counts input on the lock screen (step e) stays open; the design's fallback covers both answers. How long the program runs after the display goes off on battery (steps f to h) is not known on either laptop: this laptop's battery reads 0 % and does not charge, so it cannot run on battery. The other laptop's power settings were not read.

Seen in the guided session of 2026-12-18 (build 7516d5b, this laptop, on its charger):

- **Input on the lock screen does not count.** Keys pressed on the lock screen did not end the away animations; they went on until the unlock (16:42:05 to 16:44:25).
- **This laptop has modern standby, and it slept when its display was switched off, on the charger too.** (Corrected on 2026-12-29, see below: that was the switching off, not the display.) The display was switched off at 16:46:28 (`SC_MONITORPOWER`). The System log has Kernel-Power 506 "entering Modern Standby" at 16:46:28, a short exit at 16:46:30 during which Windows locked, entry again at 16:46:30, and exit (507) at 16:46:44 at the next input. The program logged the lock at 16:46:30.116 and started the away animations, then nothing until 16:46:44: no first frame in 14 s, so Windows had stopped it. The keyboard kept the light test it had, the hold's backlight. `powercfg /a` lists "Standby (S0 Low Power Idle)", and `GetPwrCapabilities` reports AoAc. The power button is set to sleep on both power sources, which on this laptop is the same standby.
- **The hello and the arrival come while the radio is slow.** They start within 2 s of a connect; their frames came up to 1 s late and 1 or 2 of 4 were skipped. The owner saw nothing wrong.

### A sleep, measured on 2026-12-29

Same laptop, on its charger, program 1.3.0 holding the light, a logger writing two lines a second.

- **A display that times out does not put this PC to sleep.** The note of 2026-12-18 above took the wrong conclusion from `SC_MONITORPOWER`: Windows treats a display that a command switches off as a sleep. When a timeout switches it off, "the system continues to run and all applications continue to operate normally", on a PC with modern standby too (Microsoft, "Display, sleep, and hibernate idle timers"). The owner also reports that on the charger the lock screen stays on, although `VIDEOCONLOCK` reads 30 s.
- **A sleep stops the program within half a second or so.** Start > Sleep: display off 13:46:54.438, engine "paused: the display is off" .461, last line of the logger .717, the next one due at 13:46:55.2 never came. Both went on at 13:48:08.8, with the wake.
- **The keys stayed lit through the sleep** (seen by the owner). The engine's first question of the hand-back was answered only after the wake, and the light test ended at 13:48:09.8.
- **Commands are written fast and answered late.** After a pause of 1.1 to 1.5 s a write took 1 to 10 ms, its answer 47 to 941 ms (median about 0.6 s; 3 of 14 never came).
- **Of commands written at once, only the last one in each radio slot counts.** Of seven questions written within 25 ms the third, the sixth and the seventh were answered, now and then the fourth or the fifth too (10 tries). Three first and four more 250 ms later: also only three to five answers. `WriteFile` does not wait for the keyboard to confirm.
- **`IOCTL_HID_SET_OUTPUT_REPORT` does wait.** Seven of seven were answered, in order, in 10 of 10 tries. The first call waits for the radio (0.05 to 0.9 s), each further one takes about 45 ms. The call blocks until then, also on a handle opened for overlapped use.
- **Windows delivers what was handed over while the program is stopped.** Six such calls from six threads, and the whole process stopped 8 to 15 ms after the first (`NtSuspendProcess`): all six were answered, in order, in 8 of 9 tries. In the first try the first two got no answer.

So the light is let go with a series of commands that nobody waits for (`BacklightTarget.LetGoNow` and `HidppLink.HandOver`), on the thread that hears of the display: the light test ended and the own backlight on, both twice, then the hidden features off and the Easy-Switch keys back.

A frame that is under way at that moment can undo a part of it. The keyboard answered a dark frame with "not allowed", because the series had just switched the hidden features off, and the engine switched them on again (step 44.1 of the check at 15:28, once that day; it lights nothing). Since then nothing that is to show a light or a frame does that after the let-go. Only a release still may, because it cannot reach the test without them (step 0d).

In a real sleep of the same day (Start > Sleep, build of 15:05) the owner saw the keys go dark and stay dark, an Easy-Switch key worked while the laptop slept, and nothing pulsed before the sign-in. The log: display off 15:12:39.539, the eight commands handed over by .610, then nothing for 52 s. After the wake the keyboard came back with the light test and the hidden features off.

### The late answers, measured on 2026-12-29

`tests\engine-check.ps1 -Noise 6` failed 3 of its 20 checks: the engine had the backlight and the name at wrong indexes. The code was that of 1.2, and the test had passed until then. The noise asks Root under the engine's software id for two other features. `FindFeatureSet` took FeatureSet for missing after the same foreign answer three times, and without FeatureSet no index is confirmed. With the noise on and 28 lookups, 3 went wrong like that. Since Root is asked for FeatureSet under a software id of its own, none of 63 did.

## Decisions D1 to D3

**D1, what plays when a keyboard is found** (Task 8). The first rule that fits decides:

1. **Arrival**, when there is evidence that the keyboard comes from another computer: this program handed it away with an Easy-Switch press since it last had it, or `LookForLeftover` (Task 6) finds something of the light test left on.
2. **Nothing**, when the keyboard is found within 30 s after the PC woke up.
3. **Arrival**, when the engine's scan first listed another Logitech HID++ interface that is not a backlit keyboard (the mouse) less than 2 s before or after it first listed the keyboard's. Logi Flow moves both.
4. **Hello** otherwise.

Rule 3 is new, from the log. Rule 2 comes before it because a PC that wakes up connects its mouse and keyboard again at about the same time. The plan's rule on a report of switching on falls away: there is none. Its rule 4 holds: the keyboard does not disconnect when it is merely untouched, so a keyboard that connects without evidence was most likely switched on.

What this gets wrong:

- An Easy-Switch move made with the keyboard's own key, while no away cycle holds the keys, from a computer that left nothing lit, plays hello: the keyboard arrives alone, like one switched on.
- A drop of a moment, like the one at 13:57, plays hello. It happened once in four days, while nobody was there.
- A keyboard switched on less than 2 s from the mouse connecting plays arrival.

Task 8 can write D1 as a function of these facts (handed away, a leftover, seconds since the wake, seconds between the two listings), so that `tests\animation-check.ps1` checks it without a keyboard or a mouse.

**D2** = 10 (`SleepMarginSeconds`). Not measured; the plan's default.

**D3** = yes, on battery only, since 2026-12-29: the measurement above showed that a display timeout on the charger stops nothing, so there the away animations no longer end before it. With modern standby they still end when the display goes off, because the program cannot tell a timeout from a sleep at that moment. What follows is the version of 2026-12-18, now withdrawn, then the first one, which holds again except that the goodbye plays.

Widened on 2026-12-18 after the guided session showed this laptop sleeping with its display on the charger: the display timeout now counts on battery and on every PC with modern standby (`PowerPlan.ModernStandby`), and the away animations then end with the goodbye 10 s before it (`SleepComing.DisplayWhy`, the goodbye fits the 10 s). On a PC with modern standby the away animations do not play with the display off at all, and no goodbye plays when it goes off, because Windows may stop the program within 2 s. On this laptop, on the charger, the away animations then play for about 20 s after a lock (the locked display timeout is 30 s). The first version of D3 follows. Not measured; yes is the safe side. On battery the away cycle then also ends before the display timeout, without the goodbye (as before a sleep: the program treats it as "sleep coming"), so that Windows cannot stop the program in the middle of a frame and leave the light test lit while the PC sleeps. What it costs: on battery, while locked, the display goes off after 30 s, so the away cycle ends after about 20 s. On the charger nothing changes. Measuring steps f to h on the laptop that runs on battery can lift this.
