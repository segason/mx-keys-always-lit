# MX Keys Always Lit

A small Windows tray program that keeps the backlight of a Logitech MX Keys keyboard on.

The keyboard switches its backlight off by itself: about 5 seconds after you stop typing when it runs on battery, and 5 minutes after the last key press when it is plugged into its charging cable. The original MX Keys has no setting for this, in Logi Options+ or anywhere else. This program restarts the keyboard's timer before it runs out. Since version 1.1 it can also hold the light on without any blink, with the keyboard's factory light test (see [Steady light](#steady-light-no-blink)). Version 1.2 takes away the short dip that steady light still had after every pause in typing. Version 1.3 adds [animations](#animations): the keyboard's lights can play patterns while you are away, when the keyboard connects, and before the light goes out.

It works over Bluetooth, and it is written for the Logi Bolt and Unifying USB receivers too (see [Tested and not tested](#tested-and-not-tested)). There is no installer and nothing to download besides this folder: the program builds itself with the C# compiler that is part of Windows.

## What to expect

The program has two ways to keep the light on. Each has a price, and both prices come from the keyboard, not from this program.

### Refreshing (the default)

**The only documented thing that restarts the keyboard's timer is switching the backlight off and straight back on, and that shows as a short blink.** On the original MX Keys no setting removes it. What this program can do is make the blink as short as the radio link allows, and as rare as possible.

| The keyboard is | Its own timer | What the program does | What you see |
|---|---|---|---|
| on its charging cable | 5 minutes | one refresh every 4 minutes | the light stays on, with one short blink every 4 minutes |
| on battery | 5 seconds | nothing | the keyboard behaves as it always did |
| on battery, with **Keep lit on battery too** switched on | 5 seconds | one refresh every 4 seconds | the light stays on, with a short blink every 4 seconds |

Keeping the light on while on battery is switched off at first, for three reasons:

- A blink every 4 seconds is hard to ignore.
- A backlight that never goes out empties the battery quickly. Logitech's own figures are 6 to 10 days per charge with the backlight on, against five months with it off.
- It may wear out the keyboard's memory. The keyboard remembers whether its backlight is enabled even after it has been switched off, so that setting is kept in permanent (flash) memory, and every refresh changes it twice. Whether the keyboard really writes to that memory on every change is not known. If it does, 900 refreshes an hour add up to millions of writes a year, which is the range where flash memory can start to wear out. The 15 refreshes an hour on the cable are far too few to matter.

So without steady light, the comfortable way to an always-lit keyboard is to leave it plugged into its charging cable.

### Steady light (no blink)

The keyboard has a light test that is meant for the factory. It switches the backlight on directly, past the timer, so the light stays on and nothing blinks. **Steady light** in the menu makes the program use that test instead of refreshing. It is switched off at first, because it has prices of its own:

- **One fixed brightness.** The test knows only on and off. The light it gives is clearly brighter than the low levels of the brightness keys, and the program cannot dim it. While the light is held, the brightness keys do nothing.
- **The keyboard's own backlight is switched off while the light is held.** Otherwise the keyboard's timer would switch the light off at the end of every pause in typing, and the light would dip for a moment each time. With its own backlight off, the timer has nothing to switch off. The program switches it back on whenever it lets go. The keyboard remembers this setting even when it is switched off and on, so if the program is killed while it holds the light, the keyboard's backlight stays off, also on other computers, until the program runs again. It switches it back on at its next start.
- **Battery.** A light that is on for hours at that brightness empties the keyboard much sooner than the 10 days Logitech gives, which assume a light that is off most of the time. How long a charge lasts has not been measured yet. Plan on the cable, or on charging often.
- **A command that Logitech does not document.** The program switches on the keyboard's hidden engineering features to reach the test, and switches them off again when it lets go. The keyboard does not store them: switching it off and on ends a running test. Apart from the keyboard's own backlight setting, which changes twice per hold (at the start and at the end), steady light changes no stored setting, so it does not have the wear question that refreshing on battery has.
- **The keyboard does not end the test by itself.** The program ends it whenever it stops keeping the light on: when you pause or exit, when Windows locks, when the display goes off, when the PC goes to sleep, and when the keyboard's battery is nearly empty. Most recent laptops have modern standby, and there Windows stops the program within half a second of the display going off for a sleep, before the keyboard has answered anything. So on such a PC the program hands Windows all its commands the moment the display goes off: the light out, the Easy-Switch keys back. Windows delivers them also while the program is stopped, and the program checks them when the PC is awake again. If the program cannot do that, because it was killed or the PC lost power, the light stays on until the keyboard is switched off and on, or the program runs again. [Troubleshooting](#troubleshooting) has the details.
- **The Easy-Switch keys come to the program while the light is held.** A keyboard that went over to another computer with the test on and its own backlight off would stay like that over there. So while the light is held, a press on Easy-Switch key 1, 2 or 3 goes to the program instead: it hands the light back, then tells the keyboard to change over to that computer, as the key would have done. The keyboard arrives over there as it would without the program. Two things change while the light is held: pairing a new computer (holding an Easy-Switch key for 3 seconds) does not work, so choose **Pause** first; and if the program is killed, those keys do nothing until the keyboard is switched off and on, or the program runs again. Set `HandleEasySwitchKeys = no` to leave the keys alone. A keyboard that changes computers while the light is held then stays lit at full brightness over there, with its own backlight disabled, until it is back with the program or is switched off and on.
- **Logi Flow cannot hand the light back first.** Flow changes computers by itself, so the program does not see the move coming, and the keyboard arrives over there with the light test still on. A computer that runs the program too takes the hold over about half a second after it finds the keyboard. What happens on a computer without the program has not been tested yet, so for now run the program on every computer that Flow moves the keyboard to.

Keyboards that do not have the light test are refreshed as described above.

### Animations

**Animations** in the menu make the keyboard's lights play patterns, with the same factory light test that steady light uses. They are switched off at first. While you sit at the PC nothing changes: the light is refreshed or held as described above. The animations play at three other moments:

- **While you are away.** Locking Windows starts the away animations, instead of letting the light go. They end when you are back: at the unlock, at any input on the PC, or when the display comes back on. Windows does not count the keys pressed on the lock screen as input (seen on 2026-12-18), so the away animations go on while you type the password, until the unlock. In the first 30 seconds after the PC wakes up nothing starts them, because Windows may report the lock it took when it went to sleep only then. If Windows is still locked when you are back, the light follows `PauseWhenLocked` until the unlock, so the password is typed in the keyboard's own light. The away animations go on when the display goes off, except on battery and on a PC with modern standby (see below). After 15 minutes (`AwayMaxMinutes`) they end with the goodbye, and the light goes until you are back. With `AwayAfterMinutes` they also start after a time without any input on the PC.
- **Before the light goes out.** When the display goes off while you are at the PC, the goodbye plays, then the light goes as before. Not on a PC with modern standby (see below), where the display going off may be the start of a sleep: there the light just goes.
- **When a keyboard connects.** A keyboard that was switched on plays hello, and one that arrives from another computer plays arrival. The program has to guess which of the two it is, and sometimes guesses wrong: see [How animations work](#how-animations-work). Nothing plays while the display is off: a keyboard that connects then plays its animation when the display comes on, if that is within 2 minutes. Nothing plays in the first 10 seconds after the program starts either. In the first 30 seconds after the PC wakes up, when Windows connects its devices again, only a keyboard that shows it comes from another computer plays arrival.

The program never keeps the PC awake for an animation, and a laptop that is about to sleep comes first:

- The away animations stop, without the goodbye, 10 seconds before Windows sleeps on its timer, and as soon as the lid is closed when closing the lid makes the laptop sleep, hibernate or shut down. A laptop that is still awake a minute after its lid was closed works closed, on a dock, and the animations may play again. So does one whose lid was already closed when the program started.
- While a laptop runs on battery, the away animations end with the goodbye 10 seconds before the display goes off. On a laptop whose display goes off 30 seconds after a lock, they then play for about 20 seconds.
- On a PC with modern standby (most recent laptops) a sleep starts with the display going off, and Windows stops the program right after. A program stopped in the middle of an animation would leave that frame lit while the PC sleeps. So on such a PC the away animations never play while the display is off: when it goes off, for a sleep or on its timer, they stop at once, without the goodbye. The log says at the start when the program finds modern standby.
- How long the display stays on after a lock is a hidden Windows setting. To give the away animations more time, raise it, for example to 5 minutes on the charger: `powercfg /setacvalueindex SCHEME_CURRENT SUB_VIDEO VIDEOCONLOCK 300`, then `powercfg /setactive SCHEME_CURRENT` (`/setdcvalueindex` for battery).

The seven animations:

| Animation | When | What plays |
|---|---|---|
| pulse | away | The backlight and the green battery light, on for 1.25 seconds, off for 1.25 seconds. |
| heartbeat | away | Two short flashes of the backlight, half a second apart, then 1.6 seconds dark. |
| wave | away | A light runs from Caps Lock over the Easy-Switch lights 1, 2 and 3 to the battery light (green) and back, each light staying on one step behind it. |
| colors | away | The battery light green, orange, red, orange. The backlight comes on with the first three, and the Easy-Switch lights sweep in between. |
| hello | a keyboard was switched on | A sweep from Caps Lock to the battery light, then the backlight. |
| arrival | a keyboard came from another computer | The Easy-Switch light of this computer blinks twice, then the backlight. |
| goodbye | before the light goes out | The battery light orange, a sweep back from the battery light to Caps Lock, then dark. |

The away animations take turns, 30 seconds each (`AwayCycleSeconds`), or only the one named in `AwayAnimation` plays. Hello and arrival last about 1.9 seconds, goodbye about 1.4 seconds.

**The only colors are the green, red and orange of the battery light.** Orange is green and red together. The backlight is white, one light for the whole keyboard, and every light is either on or off, at one brightness. Nothing else on the keyboard has a color that a program could switch on (see [How animations work](#how-animations-work)).

A keyboard plays animations only on a power source it is kept lit on (`KeepLitOnCable`, `KeepLitOnBattery`), only if it has the light test, and not while its battery is at 10 % or below. With the default settings that means on its charging cable only. **Pause** stops the animations too.

The prices. The program explains them, and asks every time before it switches the animations on:

- **A command that Logitech does not document.** The animations use the keyboard's factory light test, also when steady light is off. The keyboard does not store it: switching it off and on ends it. An animation ends as a hold does, with every step read back from the keyboard.
- **Battery.** On battery the animations empty the keyboard sooner.
- **They flash.** The whole backlight switches on and off, at most twice a second. A rule keeps every animation below the limits for flashing light (see [How animations work](#how-animations-work)).
- **The Easy-Switch keys come to the program while the away animations play,** also when steady light is off, as described under [Steady light](#steady-light-no-blink): a press hands the light back, then changes computers. Pairing a new computer needs **Pause** first. With `HandleEasySwitchKeys = no` the keys stay with the keyboard. Hello, arrival and goodbye leave the keys alone when steady light is off.
- **A keyboard can leave in the middle of an animation** and arrive over there with a light still on: moved by Logi Flow, or with its own Easy-Switch key during hello, arrival or goodbye. A computer that runs the program with steady light or animations switched on puts that light out when it finds the keyboard. Anywhere else it stays on until the keyboard is switched off and on. So use the same settings on every computer the keyboard goes to.

## Install

You need Windows 10 or 11. Nothing else.

1. Download this repository (**Code**, then **Download ZIP**) and unpack it to a folder where it can stay, for example `C:\Tools\mx-keys-always-lit`.
2. Double-click `install.cmd`. It builds `bin\MxKeysAlwaysLit.exe`, makes it start with Windows, and starts it.
3. Look for the key icon near the clock. Windows may tuck it behind the `^` arrow; drag it onto the taskbar to keep it in view.

Windows may warn about a script that came from the internet. Choose **More info**, then **Run anyway**. The scripts are short and plain text, so you can read them first.

To try the program without making it start with Windows, run `build.cmd` and then start `bin\MxKeysAlwaysLit.exe` yourself.

To remove it, double-click `uninstall.cmd`, then delete the folder. Apart from the one "start with Windows" entry, the program writes nothing outside its own folder.

## Using it

The icon is a key cap with the letter A. It is yellow while a keyboard is being kept lit, and grey otherwise.

Right-click it for the menu:

- The first line says what is going on, for example "MX Keys Wireless Keyboard: kept lit, on the cable, refreshed every 4 min" or "MX Keys Wireless Keyboard: kept lit steadily, on battery, Easy-Switch keys handled here".
- **Keep lit on battery too** keeps the light on while the keyboard runs on battery as well. The choice is remembered.
- **Steady light (no blink, full brightness)** holds the light with the factory light test instead of refreshing it. The program explains the prices and asks every time before it switches this on. The choice is remembered.
- **Animations** plays the keyboard's lights in patterns while you are away, when a keyboard connects, and before the light goes out (see [Animations](#animations)). The program explains the prices and asks every time before it switches this on. The choice is remembered.
- **Pause** stops everything until you switch it off again. The light then goes out by itself, as it would without the program.
- **Start with Windows** adds or removes the start-up entry.
- **Open settings** and **Open log** open the two files in Notepad.
- **Exit** stops the program and leaves the backlight enabled.

The program notices by itself when the keyboard is plugged in or unplugged, switched to another computer and back, or when the PC wakes from sleep.

It lets the light go while nobody can be using the keyboard: while Windows is locked, while the display is off, and while the PC sleeps. It takes the light back when you return. With `IdlePauseMinutes` it also lets go after a time without any input, and comes back at the next key press or mouse move. The first line of the menu says so, for example "Paused: Windows is locked". With **Animations** on, locking Windows starts the away animations instead, and the first line says "Away animations playing (Windows is locked)".

## Settings

The settings live in `bin\MxKeysAlwaysLit.ini`, which is created at the first start and explains every line. A file from an older version gets the settings it lacks added at its end, each with its explanation and default value; its own lines stay as they are. A change takes effect the next time the program starts.

| Setting | Default | Meaning |
|---|---|---|
| `KeepLitOnCable` | `yes` | Keep the light on while the keyboard is on its charging cable. |
| `PoweredIntervalSeconds` | `240` | Seconds between two refreshes on the cable. Has to stay below the keyboard's 5 minutes. |
| `KeepLitOnBattery` | `no` | Keep the light on while the keyboard runs on battery. The menu has a switch for it. |
| `BatteryIntervalSeconds` | `4` | Seconds between two refreshes on battery, from 1 to 4.3. |
| `SteadyLight` | `no` | Hold the light with the factory light test instead of refreshing it. The menu has a switch for it. See [Steady light](#steady-light-no-blink). |
| `SteadyRepeatSeconds` | `1` | Seconds between two repeats of the steady light command, from 0.3 to 30. |
| `HandleEasySwitchKeys` | `yes` | While the light is held, the Easy-Switch keys come to the program, which hands the light back before the keyboard changes computers. See [Steady light](#steady-light-no-blink). |
| `Mode` | `auto` | How a refresh is sent: `tight`, `careful` or `auto`. See [How it works](#how-it-works). |
| `GapMs` | `0` | Milliseconds between OFF and ON in the tight mode. 0 means measured on the link. |
| `Effect` | `255` | Effect sent when the light is switched back on. 255 leaves it as it is. |
| `IdlePauseMinutes` | `0` | Let the light go after this many minutes without any input on the PC, and take it back at the next input. 0 means never. |
| `PauseWhenLocked` | `yes` | Let the light go while Windows is locked. |
| `PauseWhenDisplayOff` | `yes` | Let the light go while the display of the PC is off, which is also what a laptop does first when it goes to sleep. With `no`, a PC with modern standby leaves the light on while it sleeps. |
| `Animations` | `no` | Play the keyboard's lights in patterns while you are away, when a keyboard connects, and before the light goes out. The menu has a switch for it. See [Animations](#animations). |
| `AwayAnimation` | `cycle` | What plays while you are away: `cycle` (pulse, heartbeat, wave and colors, one after the other), `pulse`, `heartbeat`, `wave`, `colors` or `none`. |
| `AwayCycleSeconds` | `30` | Seconds each animation plays in the cycle, from 5 to 600. |
| `AwayWhenLocked` | `yes` | Start the away animations when Windows locks, and end them at the unlock. |
| `AwayAfterMinutes` | `0` | Also start the away animations after this many minutes without any input on the PC, up to 1440, and end them at the next input. 0 means never. |
| `AwayMaxMinutes` | `15` | End the away animations after this many minutes, from 1 to 240, with the goodbye. |
| `HelloAnimation` | `yes` | Play hello when a keyboard was switched on. |
| `ArrivalAnimation` | `yes` | Play arrival when a keyboard comes from another computer. |
| `GoodbyeAnimation` | `yes` | Play the goodbye before the light goes out. |
| `Verbose` | `no` | Write every single refresh to the log, and add "Note a flicker in the log" to the menu. For troubleshooting. |

## How it works

The program talks to the keyboard in Logitech's HID++ 2.0 protocol, the same one Logi Options+ uses. The backlight is feature `0x1982` (BACKLIGHT2). A refresh is two `setConfig` commands: backlight disabled, then backlight enabled.

These are the facts the design rests on. They were measured on an original MX Keys (backlight feature version 1) over Bluetooth:

- **Only OFF then ON restarts the timer.** Sending "enabled" again, or changing the options or the effect, does nothing to it. Simulated key presses on the PC never reach the keyboard, so they cannot help either.
- **The blink is always visible.** Even with OFF and ON only 22 ms apart, the closest a Bluetooth link allows, it was clearly seen.
- **An idle keyboard is slow to answer.** Over Bluetooth it listens about twice a second when idle, and every 22 ms once it is talking. So the program first wakes the link with a harmless read, and sends the refresh right after the answer.
- **Two commands at once lose the first.** When two commands reach the keyboard in the same radio slot, it handles only the second one (16 times out of 18 in a test). If that happens to OFF and ON, nothing blinks and nothing is restarted. The program sees that the OFF confirmation is missing and repeats the refresh, waiting for the keyboard's confirmation after each step.
- **A whole series arrives when Windows waits for the keyboard.** Of seven commands written at once the keyboard handled three. Sent as reports that it has to confirm one by one, all seven arrived, in order, in 10 of 10 tries. That takes up to a second or so, and Windows goes on with it also while the program is stopped. The program uses this for the one moment when it cannot wait for answers: when the PC goes to sleep.
- **A late answer can look like the answer to the next question.** When an answer is slow and the program asks again, the first answer can still arrive after the next question has gone out. The answer to a feature lookup does not say which feature it is about, so a late one can be taken for the next lookup. Version 1.2 as first written once read the battery status as the keyboard's name at a start, and it failed 6 of 20 checks in a test that makes answers arrive late on purpose. Now the program has every feature number it is given confirmed by the keyboard (feature `0x0001` answers with the feature that sits at a number), waits for late answers and sets them aside before it asks again, and when the answers stay unclear it treats the keyboard as not found yet and asks again a few seconds later.
- **A refresh that arrives just as the timer runs out can make the light flicker for a few seconds.** This was seen once, on battery, and its cause is not proven. As a precaution the program refreshes well before the 5 seconds are up, and if it is ever late, it lets the light go out and switches it back on rather than refresh in that moment.
- **The keyboard remembers the setting.** A backlight that was disabled by a command is still disabled after the keyboard has been switched off and on again. So the program never leaves it disabled: it enables the backlight again when it exits, and whenever it finds it disabled.

The two refresh modes follow from this. `tight` sends ON a fixed, measured moment after OFF, so that the two travel in neighbouring radio slots. That is the shortest blink. `careful` sends ON only after the keyboard has confirmed OFF, which takes one slot longer but can never lose a command. `auto` uses tight over Bluetooth and careful through a USB receiver, and it changes to careful by itself on a link where tight keeps losing commands.

The program reads the keyboard's battery status to learn whether the charging cable is plugged in. When it exits, it makes sure the backlight is left enabled.

### How steady light works

Two more HID++ features are involved. Logitech does not describe either of them in its public documents, as far as could be found.

- `0x1E00` switches the keyboard's hidden engineering features on and off. While it is off, those features answer "not allowed".
- `0x18A1` is the light test. What its functions do was worked out on the keyboard: function 0 tells which lights the test can drive, function 1 reads which ones it is driving, function 2 sets them. On the MX Keys the backlight is bit `0x10` of the first byte, next to the battery, Caps Lock and Easy-Switch lights.

To hold the light, the program switches the hidden features on and sets the backlight bit. To let go, it clears the bit and switches the hidden features off. These are the facts behind the details, measured on the same keyboard:

- **The test lights the backlight at once and it stays lit.** From a dark keyboard, one command switched the light on, and it was still on half a minute later.
- **The keyboard's own timer keeps running.** While its own backlight is enabled, the keyboard switches the light off 5 seconds after the last key press, also while the test holds it. The next test command brings it back, but that moment of dark showed after every pause in typing, even with a command every quarter of a second. That was the dip of version 1.1.
- **With its own backlight disabled, the test still lights the backlight, and nothing switches it off.** (`0x1982` setConfig with "enabled" 0.) So the program disables the keyboard's own backlight right after the first test command, and sends the test command again right after that write, in case the write took the light down for a moment. By eye, no dip showed at the start of a hold (checked when Windows was unlocked and the program took the light again). To let go, it enables the keyboard's own backlight first and ends the test after, so that the light never goes dark in between. Every 10 seconds during a hold it checks that the keyboard's own backlight is still disabled, in case another program enabled it. The test command is still repeated every second: a repeat changes nothing while the light is on, and brings it back if it went out.
- **The test outlives the hidden-features switch.** Switching `0x1E00` off does not end a running test. So the program always clears the test first.
- **The answer to a set command says nothing.** It is the same for every set command, so a late answer to an earlier command looks exactly like the answer to this one. Together with the lost first command described above, that is the most likely reason why the program once believed a test had ended when it had not. Now the program reads the test state back after clearing it, and the switch after switching it off, and only believes what the keyboard reports. An end that is not confirmed is tried again every two seconds, and a keyboard that went away with its test on has it ended as soon as it is back.
- **Switched off and on, the keyboard forgets the test and the hidden-features switch.** After a trip to another computer and back, it has forgotten the switch but still reports the test as on. The program notices the "not allowed" answer, switches the hidden features on again and holds on.
- **A nearly empty battery.** Logitech's setup guide says that the keyboard switches its backlight off when its battery is down to 10 %. The light test is not part of that, so the program lets go at 10 %.

The Easy-Switch keys are handled with two documented features. `0x1B04` (REPROG_CONTROLS_V4) can send a key to the program instead of the keyboard ("divert"). On the MX Keys the Easy-Switch keys are controls `0xD1`, `0xD2` and `0xD3`, and all three can be diverted. The program only uses the temporary kind, which the keyboard forgets when it is switched off, never the kind it would remember. `0x1814` (CHANGE_HOST) tells the keyboard to change over to another computer, as the key does. Each time the program finds a keyboard, at its start or when the keyboard comes back, it asks whether the Easy-Switch keys are still diverted from an earlier run, and gives them back unless it is about to hold the light. It asks whenever steady light is switched on, and also when it finds the keyboard's own backlight disabled.

### How animations work

An animation is a list of frames, and a frame is one command of the light test (`0x18A1` function 2) with a time. The command has three bytes and sets all the lights of the test at once. On the MX Keys the test lists seven lights (function 0 answers `1b 00 07`). Each was switched on alone and looked at:

| Byte | Bit | Light | Seen |
|---|---|---|---|
| 1 | `0x01` | battery light, green part | green |
| 1 | `0x02` | battery light, red part | red |
| 1 | `0x01` + `0x02` | both parts | orange |
| 1 | `0x08` | Caps Lock light | lit |
| 1 | `0x10` | backlight | white, the whole keyboard at once |
| 3 | `0x01`, `0x02`, `0x04` | Easy-Switch lights 1, 2, 3 (on F1, F2, F3) | lit, in that order |

Byte 2 is always 0. These are the facts behind the details, measured on the same keyboard unless said otherwise:

- **Each light is on or off, at one fixed brightness.** Nothing on the keyboard sets the brightness of the small lights, and faking a dim light by switching fast would need far more than one change per radio exchange, so it would flicker. A light cannot fade out. Instead, the wave and the sweeps of hello and goodbye leave each light on for one step after the moving light has passed it.
- **A 0 bit does not switch a light off: it leaves that light to the keyboard.** The Caps Lock light still shows Caps Lock. Without steady light the keyboard's own backlight stays enabled, so a frame without the backlight bit shows the keyboard's own light while its timer runs, for example just after a key press: such a frame looks dim rather than dark.
- **There is no other color.** The backlight is one chain of white LEDs behind a light guide. None of the keyboard's 29 features is a color feature, its backlight feature reports no built-in effects, and it has no HID LampArray, so Windows Dynamic Lighting cannot drive it. Logi Options+, G HUB and the RGB programs (OpenRGB, SignalRGB, Artemis, Aurora) cannot either, and a firmware update has to be signed by Logitech. Mixing red and green into other hues would need far faster switching than Bluetooth allows. This part comes from reading what the keyboard reports and from web research.
- **One command at a time.** The program sends a frame, masked to the lights the keyboard lists, and waits for the keyboard's answer before it sends anything else. The frames are played by a clock that starts at the keyboard's answer to the first frame, and each frame goes out about 40 ms, one exchange, before its time, so that it lands on time. When an answer comes late, the frames whose time has passed meanwhile are skipped, never sent late in a hurry. The frame that shows is sent again every second (`SteadyRepeatSeconds`), as a hold is, so a light that went out comes back.
- **The radio dozes about 20 ms after each answer.** A command sent sooner was answered within 15 to 45 ms, 62 times out of 62. A command sent later was answered 0.35 to 1.4 seconds after it went out, 50 times out of 50. So while an animation plays, the program keeps the radio awake: between the frames it reads the state of the light test, which changes nothing, over and over, some 25 times a second. Before the first frame it reads until an answer comes within a tenth of a second, for at most 2 seconds, because the radio is usually in its slow rhythm then. In the try-out, without these reads 94 of 96 frames came more than 50 ms late (554 ms at the median); with them none did (15 ms at the median). The reads cost some battery while an animation plays, which has not been measured but is small next to the lit LEDs. After each animation the log says how it went, as in this line from the check script, after all four away animations: `animation away played: 55 frames, 0 skipped, 4 more than 50 ms late, 455 reads to keep the radio awake, first frame answered after 561 ms; latest frame 60 ms after its time, slowest frame answer 68 ms, slowest read 69 ms`. With two keyboards playing at the same time, only one is kept awake at any moment, so the other can lose frames.
- **The flash rule.** All the lit letters together come close to the area at which flashing light can trigger seizures in people with photosensitive epilepsy (WCAG 2.3.1, ITU-R BT.1702: no more than three flashes in any second). So two moments at which the backlight switches on are at least 400 ms apart, which keeps it under three a second even when the radio is late, and the backlight pulses at most twice a second. Every frame lasts at least 100 ms, and hello, arrival and goodbye last at most 2 seconds. The small lights are about a thousand times below any area limit. `tests\animation-check.ps1` checks every built-in animation against the rule, and while playing the program holds back a switch-on that would come too soon, counted from the keyboard's answer to the last one.
- **Red stays short.** Logitech's setup guide says that the battery light turns red when the battery is at 10 % or below. So red without green is never lit for more than a second at a time, and no animation plays at 10 % or below, so the keyboard's own warning is never covered.
- **With and without steady light.** With steady light an animation is a hold whose frames change: the keyboard's own backlight stays disabled, the Easy-Switch keys stay with the program, and when the animation ends the hold goes on with the backlight alone. Without steady light the program switches the hidden features on for the animation, and at its end clears the test and switches them off again, reading both back, before it refreshes again. Anything that lets the light go also ends a running animation first, with the same reads.
- **The Easy-Switch keys during the away animations.** The away animations can run for a quarter of an hour, long enough for someone to change computers. So while they play the keys come to the program, also when steady light is off, in the temporary way that the keyboard forgets when it is switched off. A press ends the animation, hands the light back with every step read back, then tells the keyboard to change over, as during a hold. The program remembers the press, so that the keyboard plays arrival when it comes back. Hello, arrival and goodbye are short and leave the keys alone when steady light is off.
- **Lights left on.** A keyboard can leave in the middle of an animation and arrive over there with a frame still lit, because the light test stays on until something ends it. So whenever steady light or animations are on, the program reads the light test of every keyboard it finds, and switches off whatever is left on, unless it is about to hold or animate that keyboard anyway. With both off it leaves the light test alone, as version 1.2 did.

#### Hello or arrival

The keyboard sends nothing that tells why it connected. A logger that only listened ran for four days on one computer, while the keyboard was used with two computers as usual. The wireless status feature (`0x1D4B`) sent nothing, and every connect sent the same two reports, also a drop of a fifth of a second that nobody caused. So the program goes by evidence, and the first rule that fits decides:

1. **Arrival**, when this program sent the keyboard to another computer with an Easy-Switch key since it last had it, or when a light of the light test was left on.
2. **Nothing**, within 30 seconds after the PC woke up: Windows connects the mouse and the keyboard again at about the same time.
3. **Arrival**, when another Logitech device that is not a backlit keyboard, the mouse, was listed less than 2 seconds before or after the keyboard. Logi Flow moves both: in the log, the mouse was listed within half a second of the keyboard six times, and never came with it otherwise. Over Bluetooth only: through a receiver the program sees the receiver, which was listed long before.
4. **Hello** otherwise. A keyboard that is not touched stays connected, so one that connects without any of the signs above was most likely switched on.

Over Bluetooth the keyboard connects as a new interface, which Windows lists when it comes and removes when it goes; one that was listed when the program started was there already. Through a receiver, which stays listed, a keyboard found again after at least 5 seconds away counts as connected, and a shorter gap as a hiccup.

Arrival blinks the Easy-Switch light of the computer the keyboard landed on, which the program asks the keyboard for (`0x1814`). When the keyboard does not say within 5 seconds, all three blink.

What these rules get wrong:

- A change of computers made with an Easy-Switch key plays hello on the computer the keyboard lands on, also when the program on the computer it leaves handled the key: that program hands the light back before the keyboard goes, so the keyboard arrives with nothing lit and alone, like one that was switched on. Only the computer whose program sent the keyboard away knows, so the way back to it plays arrival.
- A drop of a moment plays hello. The log saw one in four days.
- A keyboard switched on less than 2 seconds after the mouse connected plays arrival.

## Tested and not tested

- **Tested:** the original MX Keys over Bluetooth on Windows 11, on battery and on the charging cable. In a first 80-minute run on the cable, 2 of 21 refreshes lost their OFF command and were repeated at once, as described above.
- **Steady light 1.1, tested:** the same keyboard over Bluetooth, on battery. A check script drove the program through lock, display off, sleep, pause, the battery switch, the steady light switch and exit, and read the keyboard's own state after every step through a second connection: 65 checks, then 10 more rounds with both connections talking at once on purpose. In a 15-minute hold the keyboard confirmed every one of more than 600 commands. By eye: no blink, but a short dip after every pause in typing and at every start of a hold, both with a command every second and every quarter of a second. Switching the keyboard off and on ends the test. After a trip to another computer with Easy-Switch, the light went out there at the first pause in typing, and the program ended the test when the keyboard came back.
- **Steady light 1.2, tested:** the same keyboard over Bluetooth, on battery. A check script (`tests\engine-check.ps1`) drove the whole program with the light through lock, display off, sleep, pause, the power switches, the steady light and Easy-Switch settings, changes made from outside, a reset of the hidden features, stop and four kinds of leftovers, and read the keyboard back through a second connection after every step: 177 checks, all passed. Then 10 quick lock and unlock cycles while the second connection kept talking to the keyboard. A third test asks the keyboard questions in the program's name while the program starts, so that answers arrive late on purpose: 20 of 20 checks passed, three times in a row (version 1.2 as first written failed 6 of 20, see [How it works](#how-it-works)). By eye, with a test script: a hold with the keyboard's own backlight disabled gave no dip after pauses in typing. The Easy-Switch keys: found, diverted, still diverted 30 seconds later with Logi Options+ running, and given back, each step read back through a second connection. Then by eye, with the whole program running: no dip after pauses in typing, none when Windows was unlocked and the program took the light again, and a trip to another computer with an Easy-Switch key and back was normal. Over there the light behaved as it does without the program, and back here the program held it again about 2 seconds after the key was pressed, most of it spent by Bluetooth and Windows reconnecting the keyboard (the program took the light half a second after Windows reported it). Plugging the charging cable in during a hold and pulling it out again: no blink and no dip, and the program kept holding the light through both changes.
- **Logi Flow, tested with 1.2:** the same keyboard, moved by Logi Flow between two computers that both run the program. Flow changes computers by itself, so the program does not see the move coming and cannot hand the light back first: the keyboard arrives with the light test still on, sometimes with its own backlight still disabled. The program over there takes the hold over about half a second after it finds the keyboard.
- **Steady light, not tested yet:** through a receiver. What happens when the keyboard goes out of range during a hold, or is moved by Logi Flow to a computer that does not run the program. How long a charge lasts.
- **Not tested yet:** a backlit keyboard connected through a Logi Bolt or Unifying receiver. The program has run next to both kinds of receiver and sorts out the devices paired with them correctly, but none of those was a backlit keyboard. Through a receiver the careful mode is used.
- **Other keyboards** with the same backlight feature (MX Keys Mini, MX Keys S, MX Mechanical and others) should be found too, but none has been tried. Their timers may differ from the numbers above.
- **Animations 1.3, tested:** the same keyboard over Bluetooth, on a laptop with modern standby, on its charger. The check script with the animation steps: 511 checks, all passed; the quick lock cycles and the late answers passed too. Through all four away animations, 55 frames played with no frame 100 ms late. Then by eye: the menu switch with its explanation, hello after switching the keyboard off and on, arrival after a trip to another computer with an Easy-Switch key and back, and the away animations at a lock. Keys pressed on the lock screen do not end the away animations. The hello and the arrival come within 2 seconds of a connect, when the radio is still slow: some of their frames come up to a second late, and a late frame is skipped, without it showing to the eye.
- **1.3.1, tested:** the same keyboard and the same laptop. The check script now also stops the program the way a sleep does, first only its engine, then the whole process, and reads whether the keyboard got everything back all the same: 750 checks, all passed; the quick lock cycles and the late answers passed three times each. Then by eye, in a real sleep: the keys went dark and stayed dark, an Easy-Switch key moved the keyboard to the other computer while the laptop slept, and nothing played before the sign-in.
- **1.3.1, not tested yet:** the sleep of a PC without modern standby, and any sleep with the keyboard on a receiver. Through a receiver the program sends only the two commands that put the light out, and the Easy-Switch keys come back when the PC is awake.
- **Animations, not tested yet:** a laptop on battery, and how long a laptop without modern standby keeps the program running once its display is off.
- Logi Options+ can run at the same time.

If you try one of the untested combinations, the log file (`bin\MxKeysAlwaysLit.log`, with `Verbose = yes`) shows what the program found and how each refresh went.

## Troubleshooting

- **"No backlit keyboard connected."** The keyboard is asleep, switched off, or switched to another computer. Press a key. The program finds it again within a few seconds.
- **The light still goes out on the cable.** Your keyboard's timer may be shorter than 5 minutes. Lower `PoweredIntervalSeconds`.
- **The blink bothers you.** Try **Steady light**. Without it, you can raise `PoweredIntervalSeconds` on the cable to make the blink rarer, as long as it stays under the keyboard's 5 minutes. On battery a refresh has to come every 4 seconds.
- **The light stays on although the program is not running, or on another computer.** A steady light was not ended, for one of the reasons under [Steady light](#steady-light-no-blink). Switch the keyboard off and on, which ends the test. Or start the program again with steady light still switched on: it takes the light over and ends the test properly the next time it pauses or exits.
- **The backlight does not come on at all, not even while you type, and the brightness keys do nothing.** The program was stopped hard while it held the light, and the keyboard remembers that its own backlight is disabled, also after it was switched off and on. Start the program once, on the computer the keyboard is connected to. Whatever its settings, it enables the backlight again: at once, or when it lets go of a light it is holding.
- **The Easy-Switch keys do nothing.** The program was stopped hard while it held the light. Switch the keyboard off and on, or start the program again: it gives the keys back.
- **Pairing a new computer.** Choose **Pause** first. While the light is held, a long press on an Easy-Switch key goes to the program and does not reach the keyboard.
- **Steady light is too bright.** The test has only this one brightness. Switch steady light off to get the keyboard's own brightness back.
- **The menu says "kept lit" with a refresh interval although steady light is on.** This keyboard has no light test, or refused it. The log says which.
- **A light stays on after a switch to a computer without the program.** The keyboard left in the middle of an animation, and the light test kept that frame lit. Switch the keyboard off and on, which ends the test. A computer that runs the program with steady light or animations switched on puts the light out by itself when it finds the keyboard.
- **The away animations stop soon after a lock, on a laptop.** On battery they end 10 seconds before the display goes off, and on a laptop with modern standby on its charger when the display goes off, see [Animations](#animations). Raising the time the display stays on after a lock gives them longer.
- **No animation plays at all.** A keyboard plays them only on a power source it is kept lit on, so on battery only with **Keep lit on battery too**, and not at 10 % battery or below. The log says when a keyboard has no light test.

## Versions

- **1.3.1** On a PC with modern standby the light goes out when the PC goes to sleep; before, it could stay on through the whole sleep. The Easy-Switch keys are given back at that moment too. On the charger the away animations no longer end 10 seconds before the display's timeout, and none start while you sign in after a sleep. Late answers from the keyboard can no longer make the program take one of its features for another.
- **1.3** Animations, switched off at first: the keyboard's lights play patterns while you are away, a hello or an arrival when a keyboard connects, and a goodbye before the light goes out. With steady light or animations on, a light of the light test left on is switched off when a keyboard is found.
- **1.2** Steady light without the dip after pauses in typing: the keyboard's own backlight is disabled while the light is held. The Easy-Switch keys come to the program during a hold, so the keyboard changes computers with its light handed back.
- **1.1** Steady light. The light is let go while Windows is locked, while the display is off and while the PC sleeps.
- **1.0** First version: refreshing on the cable and, as an option, on battery.

## Thanks

- [Solaar](https://github.com/pwr-Solaar/Solaar), whose source code is the best public description of HID++.
- [MXLights](https://github.com/rompom777/MXLights), [Backlighter](https://github.com/crsten/backlighter) and [MXLightkeeper](https://github.com/CasualDeveloper/MXLightkeeper), which keep the light on in the same way and whose notes were a great help.

## Licence

MIT. See [LICENSE](LICENSE).

This project is not affiliated with or endorsed by Logitech.
