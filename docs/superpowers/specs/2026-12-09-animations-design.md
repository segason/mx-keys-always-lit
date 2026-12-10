# Animations: design

Date: 2026-12-09. Target: version 1.3. Status: draft, written with the owner, for review.

## Intent

The owner wants the feel of an RGB gaming keyboard on an original MX Keys: light that moves, and color where the keyboard allows it. They use the program on two Windows 11 laptops and move the keyboard between them with Easy-Switch and with Logi Flow. They asked for:

- animations that cycle (waves, pulsing) while they are away from the PC;
- an animation when the keyboard is switched on, and one when it is switched off;
- an animation when the keyboard moves from one laptop to the other, by Easy-Switch or by Logi Flow.

While they sit at the PC, the light stays as it is today (refreshed, or held with steady light).

## What the keyboard can show

Measured on the owner's MX Keys (Bluetooth, BACKLIGHT2 version 1) on 2026-12-09, and checked against web research:

- The factory light test (`0x18A1` function 2, three bytes) can switch seven lights on. Function 0 lists them as `1b 00 07`:

  | Byte | Bit | Light | Seen by eye |
  |---|---|---|---|
  | 1 | `0x01` | battery light, green part | green |
  | 1 | `0x02` | battery light, red part | red |
  | 1 | `0x01` + `0x02` | both parts | orange |
  | 1 | `0x08` | Caps Lock light | lit |
  | 1 | `0x10` | backlight | white, the whole keyboard at once |
  | 3 | `0x01`, `0x02`, `0x04` | Easy-Switch lights 1, 2, 3 (on F1, F2, F3) | lit, in that order |

- Each light is on or off, at one fixed brightness. A bit set to 0 does not switch a light off: it leaves that light to the keyboard (the Caps Lock light still shows Caps Lock, and the backlight shows the keyboard's own backlight if that is enabled and its timer is running).
- One command sets all seven lights at once. A change of the picture is therefore one command, called a frame below.
- No color anywhere else. The backlight is one chain of white LEDs behind a light guide, so one zone. None of the keyboard's 29 features is a color feature; BACKLIGHT2 reports no built-in effects (effect list 0) and no brightness mode the PC could set; the keyboard has no HID LampArray, so Windows Dynamic Lighting cannot drive it. Logi Options+, G HUB, OpenRGB, SignalRGB, Artemis and Aurora cannot drive it either. Firmware updates must be signed by Logitech. Mixing red and green into other hues would need switching faster than Bluetooth allows. The full research is summed up in the conversation of 2026-12-09; the conclusion is: green, red and orange on the battery light are all the color there is.
- The battery light shares its window with the ambient light sensor.

## Goals

1. While the owner is away, the keyboard cycles through animations.
2. When the keyboard connects to a laptop that runs the program, it plays a short animation: a hello when it was switched on, an arrival when it came from the other laptop (see Unknowns: telling these apart is to be measured).
3. When the PC's display goes off, the keyboard plays a short goodbye, then goes dark as today.
4. The battery light's green, red and orange are the color accent of the animations.
5. With animations switched off, the program behaves exactly as version 1.2.

## Non-goals

- More colors than the battery light's: proven impossible by software, and the owner wants no hardware changes and no opening of the keyboard.
- An animation when the keyboard is switched off: the switch cuts its power at once. The goodbye at display off takes its place.
- Animations when the keyboard leaves a laptop. Both laptops run the program, so every move shows the arrival animation on the laptop it lands on. Logi Flow gives no warning anyway, and an Easy-Switch departure animation would need the program to take over the Easy-Switch keys all the time.
- Smooth fades or dimming: the lights only know on and off.
- Animations the owner writes in the settings file. Not in this version, but the animations are kept as data so a later version can read them from the settings file (approach 2 below).
- Reacting to typing, sound or notifications.

## Anti-goals

These would make it a failure even if it worked:

- A keyboard left changed after an animation: light test on, hidden features on, own backlight off, Easy-Switch keys diverted, on this laptop or on the other one. Every ending is read back, as releases are today.
- Flashing that breaks the safety rule below.
- Any change to what version 1.2 does while animations are off. All of `tests\engine-check.ps1` keeps passing.
- More writes to settings the keyboard stores. Animations write only the light test, which the keyboard forgets when it is switched off.
- Animations running all night, or on a power source the owner does not keep lit.
- A steady red battery light that looks like the low-battery warning (the keyboard shows red at 10 % and below).

## Constraints

- The rules for talking to the keyboard in `CLAUDE.md` apply in full: forbidden features, every feature index confirmed by FeatureSet, the end of a test read back, never trust the content of a set answer.
- The C# 5 compiler that ships with Windows; `build.cmd`; one exe.
- Radio: about 22 ms between radio slots while the keyboard is talking, about half a second while it is idle; two commands in one slot lose the first. So frames need time between them: about 10 frames per second at most, each waiting for the keyboard's answer.
- **Flash safety.** All the lit letters together come close to the area at which flashing can trigger seizures in people with photosensitive epilepsy (WCAG 2.3.1, ITU-R BT.1702). Rule: two moments at which the backlight switches on are at least 400 ms apart, which keeps it below 3 flashes in any second even with radio jitter; steady pulsing of the backlight at 2 per second or slower. The small lights (battery, Caps Lock, Easy-Switch) are about a thousand times below any area limit and are not restricted beyond the radio.
- The check script recognises the engine's log lines by their text.

## Approaches

1. **In the engine, a fixed set of animations, chosen in the settings file.** Picked by the owner. The engine already owns the light test, the pause rules and the connect events; an animation player goes into it. Simplest to keep safe, tested like the rest; a new animation means a code change.
2. **In the engine, animations written by the owner in the settings file** as step lists. More flexible, more to validate and explain. Left for later; approach 1 keeps the steps as data so this can be added without redesign.
3. **A separate animation program.** Rejected: two programs would fight over the same light test and hidden switch, which the program's rules about one owner and late answers exist to prevent.

## The design

### What happens when

| Moment | With animations on |
|---|---|
| At the PC | As today: refreshed or held, per the existing settings. |
| Windows locks (`AwayWhenLocked`), or no input for `AwayAfterMinutes` | The away cycle starts, instead of the pause that `PauseWhenLocked` or `IdlePauseMinutes` would cause. |
| Input again, or unlock | The away cycle ends at once. If Windows is still locked (input on the lock screen), the light then does what `PauseWhenLocked` says, so the password is typed in the keyboard's own light; while it stays locked, the away cycle comes back after a minute without input. At unlock, the normal light. |
| Display goes off | The goodbye plays (if `GoodbyeAnimation`), then the light goes as today. The away cycle always ends here, whatever `PauseWhenDisplayOff` says: nobody is watching. |
| PC goes to sleep, shuts down, signs out; program exits | No goodbye. The release keeps its full time budget, as today. A laptop turns its display off before it sleeps, so the goodbye has usually played already. |
| A keyboard connects while the program runs | Hello or arrival (see Unknowns), then the normal light. Not for keyboards found in the program's first scan after it starts. |
| Battery at 10 % or below, power source not kept lit, Pause | No animations, as no light is kept today. |

The away cycle rotates through the away animations, `AwayCycleSeconds` each, or plays the one named in `AwayAnimation`.

### The animations

A first set, to be shaped by eye before it is written into the engine (see the try-out below). Frames last at least 100 ms.

- **Away, pulse:** backlight on for 1 s, off for 1 s; battery light green while it is on.
- **Away, heartbeat:** two short backlight flashes whose starts are 400 ms apart, then about 1.2 s dark.
- **Away, wave:** a light running across the top: Caps Lock, Easy-Switch 1, 2, 3, battery light green, and back, about 150 ms a step.
- **Away, colors:** the battery light green, orange, red (briefly), orange, with a slow backlight pulse and an Easy-Switch sweep.
- **Hello:** a sweep from left to right (Caps Lock, Easy-Switch 1, 2, 3, battery light green), then the backlight on. About 1.5 s.
- **Arrival:** the Easy-Switch light of the computer it landed on blinks twice (the current host from `0x1814`), then the backlight on. About 1.5 s.
- **Goodbye:** backlight off, battery light orange, a sweep from right to left, then dark. About 1.5 s.

Color rules: red never lit for more than about a second at a time, so it does not read as the low-battery warning; no animation at 10 % or below, so the keyboard's own red warning is never covered.

### How it runs in the engine

- Each animation is a named list of frames: which lights, for how long. Built in, in this version.
- The engine's loop plays the frames of a keyboard in place of `Hold` or `Refresh` while an animation runs, scheduled the way `NextPulseAt` schedules today. One owner of the keyboard, as now.
- Frame bits are masked to the lights the keyboard's light test lists (function 0), so a keyboard with fewer lights is safe. `BacklightTarget` gets a way to set any allowed bitmap, next to `LightTestHold`.
- The player enforces the flash rule for the backlight bit (it delays a frame that would switch the backlight on too soon); the built-in tables are written to satisfy it, and a check proves that.
- With steady light, an animation is the hold with changing frames; the own backlight stays off and the Easy-Switch keys stay with the program, exactly as in a hold. When the animation ends, the hold goes on with the backlight bit alone.
- Without steady light (refreshing), an animation switches the hidden features on for its duration and ends with the same release as a hold: test cleared and read back, hidden features off and read back. No own-backlight change and no key diversion. A keyboard that leaves in the middle (Easy-Switch, Logi Flow) arrives over there with a frame still lit; the program on the other laptop takes over about half a second after it finds it, as it already does after Logi Flow.
- Everything that lets the light go today also ends a running animation first, with the same read-back rules.
- In refresh mode the keyboard's own backlight is enabled, so a frame without the backlight bit shows the keyboard's own light if its timer is running (for example right after a key press woke it): such frames look dim rather than dark. Accepted.

### Settings and menu

New lines in the settings file, each explained in the file the program writes:

| Setting | Default | Meaning |
|---|---|---|
| `Animations` | `no` | The animations as a whole. The menu has a switch for it. |
| `AwayAnimation` | `cycle` | `cycle`, `pulse`, `heartbeat`, `wave`, `colors` or `none`. |
| `AwayCycleSeconds` | `30` | Seconds per animation in the cycle. |
| `AwayWhenLocked` | `yes` | Start the away cycle when Windows locks. |
| `AwayAfterMinutes` | `0` | Start it after this many minutes without input. 0 = never. |
| `HelloAnimation`, `ArrivalAnimation`, `GoodbyeAnimation` | `yes` | Each of the three short animations. |

The menu switch **Animations** explains, every time before it switches them on, as steady light does: they use the keyboard's undocumented light test even without steady light, they cost battery, and they flash.

### Logging and checks

- One log line when an animation starts and when it ends, with its name and the reason. The check script reads these lines.
- `tests\engine-check.ps1` gains checks, each read back through its second connection: with animations off, everything as before; the away cycle starts at lock and ends at unlock, with the right state after, with and without steady light; the goodbye at display off, then the light let go; hello or arrival when a keyboard is found; no animations at low battery; the built-in tables keep the flash rule. Every run still ends with `0 failed, 0 engine complaints`.
- By eye, with short guided steps for the owner: each animation's look; the end of an animation into a hold (no dip); arrival on both laptops, by Easy-Switch and by Logi Flow; the goodbye at display off.

### Documents

README: a section on animations (what to expect, prices, the settings rows), the light map and the flash rule under How it works, Tested and not tested, and 1.3 under Versions. CLAUDE.md: the light map, and that animations follow the same rules as steady light.

## Unknowns to measure first

With the owner, before the engine work:

1. **Can the program tell why a keyboard connected?** Switched on, woken from its own sleep, back from the other laptop by Easy-Switch, back by Logi Flow, after the PC slept. Candidates: the reconnect notification of `0x1D4B` (wireless device status, which the engine does not read today; its reason byte may say "power switch"), and the state the keyboard comes back with (a keyboard switched off and on has forgotten the hidden switch and the light test; one back from another computer still reports a test that was on). Also whether the keyboard disconnects at all when it merely goes to sleep. If switched on and arrived cannot be told from woke up, the owner decides what plays then.
2. Whether lighting the battery light changes the keyboard's own brightness through the light sensor next to it.
3. How many frames per second hold up over Bluetooth with an answer for each, and how late the first frame is when the keyboard was idle.
4. Whether Windows reports input on the lock screen to `GetLastInputInfo`.

## Try-out before the engine

A throwaway script, like the look test of 2026-12-09 (a second connection, with the program paused), plays the candidate animations on the keyboard so the owner can pick the looks and timings by eye. The chosen frame tables go into the engine.

## Left to the builder

The code structure inside the engine, names, log texts, menu texts, the exact frame tables (from the try-out), the cycle order, how the check script makes a keyboard "connect" for the hello and arrival checks, and how `0x1D4B` is read.

## Calls made in writing this, for the owner to check

- With animations on, being away replaces the pause at lock and idle; input on the lock screen brings back the plain locked behaviour so the password is typed in the keyboard's own light.
- The away cycle always ends when the display goes off.
- No goodbye at sleep, shutdown, sign-out or exit; no hello when the program itself starts.
- Red is lit for at most about a second at a time.
- The Animations switch asks before it switches on, every time, like steady light.
- Defaults: animations off; 30 seconds per animation in the cycle.
- The flash rule: backlight switch-ons at least 400 ms apart; pulsing at 2 per second or slower.
