# MX Keys Always Lit

A small Windows tray program that keeps the backlight of a Logitech MX Keys keyboard on.

The keyboard switches its backlight off by itself: about 5 seconds after you stop typing when it runs on battery, and 5 minutes after the last key press when it is plugged into its charging cable. The original MX Keys has no setting for this, in Logi Options+ or anywhere else. This program restarts the keyboard's timer before it runs out.

It works over Bluetooth, and it is written for the Logi Bolt and Unifying USB receivers too (see [Tested and not tested](#tested-and-not-tested)). There is no installer and nothing to download besides this folder: the program builds itself with the C# compiler that is part of Windows.

## What to expect

There is one limit, and it comes from the keyboard, not from this program:

**The only thing that restarts the keyboard's timer is switching the backlight off and straight back on, and that shows as a short blink.** On the original MX Keys nothing else works and no setting removes it. What this program can do is make the blink as short as the radio link allows, and as rare as possible.

| The keyboard is | Its own timer | What the program does | What you see |
|---|---|---|---|
| on its charging cable | 5 minutes | one refresh every 4 minutes | the light stays on, with one short blink every 4 minutes |
| on battery | 5 seconds | nothing | the keyboard behaves as it always did |
| on battery, with **Keep lit on battery too** switched on | 5 seconds | one refresh every 4 seconds | the light stays on, with a short blink every 4 seconds |

Keeping the light on while on battery is switched off at first, for three reasons:

- A blink every 4 seconds is hard to ignore.
- A backlight that never goes out empties the battery quickly. Logitech's own figures are 6 to 10 days per charge with the backlight on, against five months with it off.
- It may wear out the keyboard's memory. The keyboard remembers whether its backlight is enabled even after it has been switched off, so that setting is kept in permanent (flash) memory, and every refresh changes it twice. Whether the keyboard really writes to that memory on every change is not known. If it does, 900 refreshes an hour add up to millions of writes a year, which is the range where flash memory can start to wear out. The 15 refreshes an hour on the cable are far too few to matter.

So the comfortable way to an always-lit keyboard is to leave it plugged into its charging cable.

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

- The first line says what is going on, for example "MX Keys: kept lit, on the cable, refreshed every 4 min".
- **Keep lit on battery too** switches the 4-second refresh on battery on or off. The choice is remembered.
- **Pause** stops all refreshing until you switch it off again. The light then goes out by itself, as it would without the program.
- **Start with Windows** adds or removes the start-up entry.
- **Open settings** and **Open log** open the two files in Notepad.
- **Exit** stops the program and leaves the backlight enabled.

The program notices by itself when the keyboard is plugged in or unplugged, switched to another computer and back, or when the PC wakes from sleep.

## Settings

The settings live in `bin\MxKeysAlwaysLit.ini`, which is created at the first start and explains every line. A change takes effect the next time the program starts.

| Setting | Default | Meaning |
|---|---|---|
| `KeepLitOnCable` | `yes` | Keep the light on while the keyboard is on its charging cable. |
| `PoweredIntervalSeconds` | `240` | Seconds between two refreshes on the cable. Has to stay below the keyboard's 5 minutes. |
| `KeepLitOnBattery` | `no` | Keep the light on while the keyboard runs on battery. The menu has a switch for it. |
| `BatteryIntervalSeconds` | `4` | Seconds between two refreshes on battery, from 1 to 4.3. |
| `Mode` | `auto` | How a refresh is sent: `tight`, `careful` or `auto`. See [How it works](#how-it-works). |
| `GapMs` | `0` | Milliseconds between OFF and ON in the tight mode. 0 means measured on the link. |
| `Effect` | `255` | Effect sent when the light is switched back on. 255 leaves it as it is. |
| `IdlePauseMinutes` | `0` | Stop refreshing after this many minutes without any input on the PC. 0 means never. |
| `Verbose` | `no` | Write every single refresh to the log. For troubleshooting. |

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

## Tested and not tested

- **Tested:** the original MX Keys over Bluetooth on Windows 11, on battery and on the charging cable. In a first 80-minute run on the cable, 2 of 21 refreshes lost their OFF command and were repeated at once, as described above.
- **Not tested yet:** a backlit keyboard connected through a Logi Bolt or Unifying receiver. The program has run next to both kinds of receiver and sorts out the devices paired with them correctly, but none of those was a backlit keyboard. Through a receiver the careful mode is used.
- **Other keyboards** with the same backlight feature (MX Keys Mini, MX Keys S, MX Mechanical and others) should be found too, but none has been tried. Their timers may differ from the numbers above.
- Logi Options+ can run at the same time.

If you try one of the untested combinations, the log file (`bin\MxKeysAlwaysLit.log`, with `Verbose = yes`) shows what the program found and how each refresh went.

## Troubleshooting

- **"No backlit keyboard connected."** The keyboard is asleep, switched off, or switched to another computer. Press a key. The program finds it again within a few seconds.
- **The light still goes out on the cable.** Your keyboard's timer may be shorter than 5 minutes. Lower `PoweredIntervalSeconds`.
- **The blink bothers you.** On the cable you can raise `PoweredIntervalSeconds` to make it rarer, as long as it stays under the keyboard's 5 minutes. On battery there is no way around it.

## Thanks

- [Solaar](https://github.com/pwr-Solaar/Solaar), whose source code is the best public description of HID++.
- [MXLights](https://github.com/rompom777/MXLights), [Backlighter](https://github.com/crsten/backlighter) and [MXLightkeeper](https://github.com/CasualDeveloper/MXLightkeeper), which keep the light on in the same way and whose notes were a great help.

## Licence

MIT. See [LICENSE](LICENSE).

This project is not affiliated with or endorsed by Logitech.
