# MX Keys Always Lit

A small Windows tray program that keeps the backlight of a Logitech MX Keys keyboard on.

The keyboard switches its backlight off by itself: about 5 seconds after you stop typing when it runs on battery, and 5 minutes after the last key press when it is plugged into its charging cable. The original MX Keys has no setting for this, in Logi Options+ or anywhere else. This program restarts the keyboard's timer before it runs out. Since version 1.1 it can also hold the light on without any blink, with the keyboard's factory light test (see [Steady light](#steady-light-no-blink)). Version 1.2 takes away the short dip that steady light still had after every pause in typing.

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
- **The keyboard does not end the test by itself.** The program ends it whenever it stops keeping the light on: when you pause or exit, when Windows locks, when the display goes off, when the PC goes to sleep, and when the keyboard's battery is nearly empty. If the program cannot do that, because it was killed or the PC lost power, the light stays on until the keyboard is switched off and on, or the program runs again. [Troubleshooting](#troubleshooting) has the details.
- **The Easy-Switch keys come to the program while the light is held.** A keyboard that went over to another computer with the test on and its own backlight off would stay like that over there. So while the light is held, a press on Easy-Switch key 1, 2 or 3 goes to the program instead: it hands the light back, then tells the keyboard to change over to that computer, as the key would have done. The keyboard arrives over there as it would without the program. Two things change while the light is held: pairing a new computer (holding an Easy-Switch key for 3 seconds) does not work, so choose **Pause** first; and if the program is killed, those keys do nothing until the keyboard is switched off and on, or the program runs again. Set `HandleEasySwitchKeys = no` to leave the keys alone. A keyboard that changes computers while the light is held then stays lit at full brightness over there, with its own backlight disabled, until it is back with the program or is switched off and on.
- **Logi Flow cannot hand the light back first.** Flow changes computers by itself, so the program does not see the move coming, and the keyboard arrives over there with the light test still on. A computer that runs the program too takes the hold over about half a second after it finds the keyboard. What happens on a computer without the program has not been tested yet, so for now run the program on every computer that Flow moves the keyboard to.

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

- The first line says what is going on, for example "MX Keys Wireless Keyboard: kept lit, on the cable, refreshed every 4 min" or "MX Keys Wireless Keyboard: kept lit steadily, on battery, Easy-Switch keys handled here".
- **Keep lit on battery too** keeps the light on while the keyboard runs on battery as well. The choice is remembered.
- **Steady light (no blink, full brightness)** holds the light with the factory light test instead of refreshing it. The program explains the prices and asks every time before it switches this on. The choice is remembered.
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
| `HandleEasySwitchKeys` | `yes` | While the light is held, the Easy-Switch keys come to the program, which hands the light back before the keyboard changes computers. See [Steady light](#steady-light-no-blink). |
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

## Tested and not tested

- **Tested:** the original MX Keys over Bluetooth on Windows 11, on battery and on the charging cable. In a first 80-minute run on the cable, 2 of 21 refreshes lost their OFF command and were repeated at once, as described above.
- **Steady light 1.1, tested:** the same keyboard over Bluetooth, on battery. A check script drove the program through lock, display off, sleep, pause, the battery switch, the steady light switch and exit, and read the keyboard's own state after every step through a second connection: 65 checks, then 10 more rounds with both connections talking at once on purpose. In a 15-minute hold the keyboard confirmed every one of more than 600 commands. By eye: no blink, but a short dip after every pause in typing and at every start of a hold, both with a command every second and every quarter of a second. Switching the keyboard off and on ends the test. After a trip to another computer with Easy-Switch, the light went out there at the first pause in typing, and the program ended the test when the keyboard came back.
- **Steady light 1.2, tested:** the same keyboard over Bluetooth, on battery. A check script (`tests\engine-check.ps1`) drove the whole program with the light through lock, display off, sleep, pause, the power switches, the steady light and Easy-Switch settings, changes made from outside, a reset of the hidden features, stop and four kinds of leftovers, and read the keyboard back through a second connection after every step: 177 checks, all passed. Then 10 quick lock and unlock cycles while the second connection kept talking to the keyboard. A third test asks the keyboard questions in the program's name while the program starts, so that answers arrive late on purpose: 20 of 20 checks passed, three times in a row (version 1.2 as first written failed 6 of 20, see [How it works](#how-it-works)). By eye, with a test script: a hold with the keyboard's own backlight disabled gave no dip after pauses in typing. The Easy-Switch keys: found, diverted, still diverted 30 seconds later with Logi Options+ running, and given back, each step read back through a second connection. Then by eye, with the whole program running: no dip after pauses in typing, none when Windows was unlocked and the program took the light again, and a trip to another computer with an Easy-Switch key and back was normal. Over there the light behaved as it does without the program, and back here the program held it again about 2 seconds after the key was pressed, most of it spent by Bluetooth and Windows reconnecting the keyboard (the program took the light half a second after Windows reported it). Plugging the charging cable in during a hold and pulling it out again: no blink and no dip, and the program kept holding the light through both changes.
- **Logi Flow, tested with 1.2:** the same keyboard, moved by Logi Flow between two computers that both run the program. Flow changes computers by itself, so the program does not see the move coming and cannot hand the light back first: the keyboard arrives with the light test still on, sometimes with its own backlight still disabled. The program over there takes the hold over about half a second after it finds the keyboard.
- **Steady light, not tested yet:** through a receiver. What happens when the keyboard goes out of range during a hold, or is moved by Logi Flow to a computer that does not run the program. How long a charge lasts.
- **Not tested yet:** a backlit keyboard connected through a Logi Bolt or Unifying receiver. The program has run next to both kinds of receiver and sorts out the devices paired with them correctly, but none of those was a backlit keyboard. Through a receiver the careful mode is used.
- **Other keyboards** with the same backlight feature (MX Keys Mini, MX Keys S, MX Mechanical and others) should be found too, but none has been tried. Their timers may differ from the numbers above.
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

## Versions

- **1.2** Steady light without the dip after pauses in typing: the keyboard's own backlight is disabled while the light is held. The Easy-Switch keys come to the program during a hold, so the keyboard changes computers with its light handed back.
- **1.1** Steady light. The light is let go while Windows is locked, while the display is off and while the PC sleeps.
- **1.0** First version: refreshing on the cable and, as an option, on battery.

## Thanks

- [Solaar](https://github.com/pwr-Solaar/Solaar), whose source code is the best public description of HID++.
- [MXLights](https://github.com/rompom777/MXLights), [Backlighter](https://github.com/crsten/backlighter) and [MXLightkeeper](https://github.com/CasualDeveloper/MXLightkeeper), which keep the light on in the same way and whose notes were a great help.

## Licence

MIT. See [LICENSE](LICENSE).

This project is not affiliated with or endorsed by Logitech.
