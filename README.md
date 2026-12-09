# MX Keys Always Lit

A small Windows tray program that keeps the backlight of a Logitech MX Keys keyboard on.

The keyboard switches its backlight off by itself: about 5 seconds after you stop typing when it runs on battery, and 5 minutes after the last key press when it is plugged into its charging cable. The original MX Keys has no setting for this, in Logi Options+ or anywhere else. This program restarts the keyboard's timer before it runs out. Since version 1.1 it can also hold the light on without any blink, with the keyboard's factory light test (see [Steady light](#steady-light-no-blink)).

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

- **One fixed brightness.** The test knows only on and off. The light it gives is clearly brighter than the low levels of the brightness keys, and the program cannot dim it.
- **Battery.** A light that is on for hours at that brightness empties the keyboard much sooner than the 10 days Logitech gives, which assume a light that is off most of the time. How long a charge lasts has not been measured yet. Plan on the cable, or on charging often.
- **A command that Logitech does not document.** The program switches on the keyboard's hidden engineering features to reach the test, and switches them off again when it lets go. It changes no stored setting for this, so steady light does not have the wear question that refreshing on battery has. A running test is expected to be gone when the keyboard is switched off and on. That has not been confirmed yet.
- **The keyboard does not end the test by itself.** The program ends it whenever it stops keeping the light on: when you pause or exit, when Windows locks, when the display goes off, when the PC goes to sleep, and when the keyboard's battery is nearly empty. If the program cannot do that, because it was killed or the PC lost power, the light stays on. The same has to be expected when you move the keyboard to another computer with its Easy-Switch keys while the light is held. [Troubleshooting](#troubleshooting) says how to end it then.
- **One dip at the start.** If the light is already on from a key press when the hold begins, the keyboard switches it off once when its own timer runs out, and the program brings it back within a second. After that it stays on.

Keyboards that do not have the light test are refreshed as described above.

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

- The first line says what is going on, for example "MX Keys: kept lit, on the cable, refreshed every 4 min" or "MX Keys: kept lit steadily, on battery".
- **Keep lit on battery too** keeps the light on while the keyboard runs on battery as well. The choice is remembered.
- **Steady light (no blink, full brightness)** holds the light with the factory light test instead of refreshing it. The program explains the prices and asks once before it switches this on. The choice is remembered.
- **Pause** stops everything until you switch it off again. The light then goes out by itself, as it would without the program.
- **Start with Windows** adds or removes the start-up entry.
- **Open settings** and **Open log** open the two files in Notepad.
- **Exit** stops the program and leaves the backlight enabled.

The program notices by itself when the keyboard is plugged in or unplugged, switched to another computer and back, or when the PC wakes from sleep.

It lets the light go while nobody can be using the keyboard: while Windows is locked, while the display is off, and while the PC sleeps. It takes the light back when you return. With `IdlePauseMinutes` it also lets go after a time without any input, and comes back at the next key press or mouse move. The first line of the menu says so, for example "Paused: Windows is locked".

## Settings

The settings live in `bin\MxKeysAlwaysLit.ini`, which is created at the first start and explains every line. A change takes effect the next time the program starts.

| Setting | Default | Meaning |
|---|---|---|
| `KeepLitOnCable` | `yes` | Keep the light on while the keyboard is on its charging cable. |
| `PoweredIntervalSeconds` | `240` | Seconds between two refreshes on the cable. Has to stay below the keyboard's 5 minutes. |
| `KeepLitOnBattery` | `no` | Keep the light on while the keyboard runs on battery. The menu has a switch for it. |
| `BatteryIntervalSeconds` | `4` | Seconds between two refreshes on battery, from 1 to 4.3. |
| `SteadyLight` | `no` | Hold the light with the factory light test instead of refreshing it. The menu has a switch for it. See [Steady light](#steady-light-no-blink). |
| `SteadyRepeatSeconds` | `1` | Seconds between two repeats of the steady light command, from 0.3 to 30. |
| `Mode` | `auto` | How a refresh is sent: `tight`, `careful` or `auto`. See [How it works](#how-it-works). |
| `GapMs` | `0` | Milliseconds between OFF and ON in the tight mode. 0 means measured on the link. |
| `Effect` | `255` | Effect sent when the light is switched back on. 255 leaves it as it is. |
| `IdlePauseMinutes` | `0` | Let the light go after this many minutes without any input on the PC, and take it back at the next input. 0 means never. |
| `PauseWhenLocked` | `yes` | Let the light go while Windows is locked. |
| `PauseWhenDisplayOff` | `yes` | Let the light go while the display of the PC is off, which is also what a laptop does first when it goes to sleep. |
| `Verbose` | `no` | Write every single refresh to the log, and add "Note a flicker in the log" to the menu. For troubleshooting. |

## How it works

The program talks to the keyboard in Logitech's HID++ 2.0 protocol, the same one Logi Options+ uses. The backlight is feature `0x1982` (BACKLIGHT2). A refresh is two `setConfig` commands: backlight disabled, then backlight enabled.

These are the facts the design rests on. They were measured on an original MX Keys (backlight feature version 1) over Bluetooth:

- **Only OFF then ON restarts the timer.** Sending "enabled" again, or changing the options or the effect, does nothing to it. Simulated key presses on the PC never reach the keyboard, so they cannot help either.
- **The blink is always visible.** Even with OFF and ON only 22 ms apart, the closest a Bluetooth link allows, it was clearly seen.
- **An idle keyboard is slow to answer.** Over Bluetooth it listens about twice a second when idle, and every 22 ms once it is talking. So the program first wakes the link with a harmless read, and sends the refresh right after the answer.
- **Two commands at once lose the first.** When two commands reach the keyboard in the same radio slot, it handles only the second one (16 times out of 18 in a test). If that happens to OFF and ON, nothing blinks and nothing is restarted. The program sees that the OFF confirmation is missing and repeats the refresh, waiting for the keyboard's confirmation after each step.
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
- **The keyboard's own timer keeps running.** If a key press had lit the backlight before the hold began, the keyboard switches the light off once when that timer runs out. The next test command brings it back. That is why the program repeats the command every second: a repeat changes nothing while the light is on.
- **The test outlives the hidden-features switch.** Switching `0x1E00` off does not end a running test. So the program always clears the test first.
- **The answer to a set command says nothing.** It is the same for every set command, so a late answer to an earlier command looks exactly like the answer to this one. Together with the lost first command described above, that is the most likely reason why the program once believed a test had ended when it had not. Now the program reads the test state back after clearing it, and the switch after switching it off, and only believes what the keyboard reports. An end that is not confirmed is tried again every two seconds, and a keyboard that went away with its test on has it ended as soon as it is back.
- **A nearly empty battery.** Logitech's setup guide says that the keyboard switches its backlight off when its battery is down to 10 %. The light test is not part of that, so the program lets go at 10 %.

## Tested and not tested

- **Tested:** the original MX Keys over Bluetooth on Windows 11, on battery and on the charging cable. In a first 80-minute run on the cable, 2 of 21 refreshes lost their OFF command and were repeated at once, as described above.
- **Steady light, tested:** the same keyboard over Bluetooth, on battery. A check script drove the program through lock, display off, sleep, pause, the battery switch, the steady light switch and exit, and read the keyboard's own state after every step through a second connection: 65 checks, then 10 more rounds with both connections talking at once on purpose. In a 15-minute hold the keyboard confirmed every one of more than 600 commands. By eye it has had one short test so far: the light dipped once at the start and then stayed on, also after a few key presses.
- **Steady light, not tested yet:** on the charging cable, and through a receiver. What the keyboard does with a running test when it is switched off and on (it is expected to end it), when it moves to another computer with Easy-Switch, or when it goes out of range. Whether the brightness keys do anything during the hold. How long a charge lasts.
- **Not tested yet:** a backlit keyboard connected through a Logi Bolt or Unifying receiver. The program has run next to both kinds of receiver and sorts out the devices paired with them correctly, but none of those was a backlit keyboard. Through a receiver the careful mode is used.
- **Other keyboards** with the same backlight feature (MX Keys Mini, MX Keys S, MX Mechanical and others) should be found too, but none has been tried. Their timers may differ from the numbers above.
- Logi Options+ can run at the same time.

If you try one of the untested combinations, the log file (`bin\MxKeysAlwaysLit.log`, with `Verbose = yes`) shows what the program found and how each refresh went.

## Troubleshooting

- **"No backlit keyboard connected."** The keyboard is asleep, switched off, or switched to another computer. Press a key. The program finds it again within a few seconds.
- **The light still goes out on the cable.** Your keyboard's timer may be shorter than 5 minutes. Lower `PoweredIntervalSeconds`.
- **The blink bothers you.** Try **Steady light**. Without it, you can raise `PoweredIntervalSeconds` on the cable to make the blink rarer, as long as it stays under the keyboard's 5 minutes. On battery a refresh has to come every 4 seconds.
- **The light stays on although the program is not running, or on another computer.** A steady light was not ended, for one of the reasons under [Steady light](#steady-light-no-blink). Switch the keyboard off and on, which is expected to end the test. Or start the program again with steady light still switched on: it takes the light over and ends the test properly the next time it pauses or exits.
- **Steady light is too bright.** The test has only this one brightness. Switch steady light off to get the keyboard's own brightness back.
- **The menu says "kept lit" with a refresh interval although steady light is on.** This keyboard has no light test, or refused it. The log says which.

## Versions

- **1.1** Steady light. The light is let go while Windows is locked, while the display is off and while the PC sleeps.
- **1.0** First version: refreshing on the cable and, as an option, on battery.

## Thanks

- [Solaar](https://github.com/pwr-Solaar/Solaar), whose source code is the best public description of HID++.
- [MXLights](https://github.com/rompom777/MXLights), [Backlighter](https://github.com/crsten/backlighter) and [MXLightkeeper](https://github.com/CasualDeveloper/MXLightkeeper), which keep the light on in the same way and whose notes were a great help.

## Licence

MIT. See [LICENSE](LICENSE).

This project is not affiliated with or endorsed by Logitech.
