# Animations: findings of the try-out

Dates: 2026-12-09 to 2026-12-11. With the owner, on their MX Keys (Bluetooth, BACKLIGHT2 version 1), the program paused. This answers Unknowns 2 and 3 of the design (`2026-12-09-animations-design.md`) and gives the frame tables the engine uses.

In short:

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

All seven keep the flash rule, checked by the script's rule checker, which first checks itself on 8 examples: backlight switch-ons at least 400 ms apart and at most 2 a second over a round, frames at least 100 ms, red alone at most 1000 ms in a row, one-shots at most 2000 ms, only bits of the light map.

## D6: the shortest frame is 100 ms

The plan's rule: keep 100 ms unless more than 1 frame in 20 is answered more than 50 ms after its planned time. With the player of run 3, none of its 96 frames was that late (worst 48 ms), so D6 stays 100 ms, as the design's "about 10 frames per second at most" says. Frame length was not what made frames late in runs 1 and 2 (see below). The built-in tables' shortest frame is now 190 ms.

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
