# Working on MX Keys Always Lit

Notes for Claude Code, and for anyone else who changes this program. Read `README.md` first: its "How it works" part holds the facts about the keyboard that the design rests on, all measured on a real keyboard.

## What is where

- `src/Hidpp.cs`: finding the keyboard's HID interfaces, and the HID++ 2.0 link (requests, software id, setting late answers aside).
- `src/Backlight.cs`: one keyboard. Feature lookup, the backlight refresh, the light test, the Easy-Switch keys.
- `src/Keeper.cs`: the engine. Finds keyboards, refreshes or holds the light, pauses and lets go.
- `src/Program.cs`: the tray program, the settings file, the log, and the Windows events (lock, display, sleep).
- `src/Animations.cs`: the animations as data, the flash rule, and the rules for when the away animations play. Nothing in it talks to a keyboard.
- `tests/engine-check.ps1`: drives the real engine against a real keyboard (see Testing).
- `tests/animation-check.ps1`: the checks that need no keyboard.
- `.github/workflows/checks-and-review.yml` and `.github/scripts/push-fix.sh`: what GitHub does with pull requests (see Pull requests).

## Building

- `build.cmd` builds `bin\MxKeysAlwaysLit.exe` with the C# compiler that ships with Windows. That compiler only knows C# 5: no `$"..."` strings, no `?.`, no expression-bodied members.
- `build.cmd` first runs `bin\MxKeysAlwaysLit.exe --quit`, which stops every running copy of the program, wherever it was started from. To build without touching a running copy, call the compiler directly:

  ```
  %WINDIR%\Microsoft.NET\Framework64\v4.0.30319\csc.exe /nologo /target:winexe /optimize+ /out:bin\MxKeysAlwaysLit.exe /r:System.dll /r:System.Core.dll /r:System.Drawing.dll /r:System.Windows.Forms.dll src\Hidpp.cs src\Backlight.cs src\Keeper.cs src\Program.cs src\Animations.cs
  ```

- Without Windows, for example in a cloud session, Mono's compiler can check that the code still compiles as C# 5 (on Ubuntu: `apt-get install mono-mcs libmono-system-windows-forms4.0-cil`). This does not replace the build on Windows, and nothing there can reach a keyboard:

  ```
  mcs -langversion:5 -target:winexe -out:/tmp/MxKeysAlwaysLit.exe -r:System.dll -r:System.Core.dll -r:System.Drawing.dll -r:System.Windows.Forms.dll src/Hidpp.cs src/Backlight.cs src/Keeper.cs src/Program.cs src/Animations.cs
  ```

- Only one copy of the program runs at a time. Its settings (`MxKeysAlwaysLit.ini`) and its log (`MxKeysAlwaysLit.log`) sit next to the exe.

## Rules for talking to the keyboard

Steady light and the animations use two engineering features that Logitech does not document: `0x1E00` switches the hidden features on and off, and `0x18A1` is the light test. Keep to these rules:

- Use only commands that the keyboard forgets when it is switched off. The one stored setting the program writes is the backlight's "enabled" flag (`0x1982` setConfig), and it must always be put back to enabled.
- Never call these features, not even functions that look like reads: `0x1802` (resets the keyboard), `0x1805` (wipes its pairings), `0x1806`, `0x1830` (power modes), `0x00C2` (firmware update), `0x1861`, `0x18B0` (stops normal key reports), `0x1803` (GPIO). Do not write to `0x1EB0` or `0x1A20`: they store settings.
- Divert the Easy-Switch keys (controls `0xD1` to `0xD3` of `0x1B04`) only the temporary way, never the persistent way.
- Send one command at a time and wait for its answer. Of the commands that reach the keyboard in one radio slot only the last one counts, so a quick series with `HidppLink.Write` loses most of its commands. A series that cannot wait for answers goes through `HidppLink.HandOver`.
- Look feature indexes up every time, and have each index confirmed by FeatureSet (`0x0001` function 1). Otherwise a late answer to an earlier question can be taken for the next one.
- A set command answers with zeros whatever it did, so only reads tell what the keyboard did. After any experiment, put the keyboard back and read each step back: the light test cleared (`0x18A1` function 2 with zeros) before the hidden features are switched off (`0x1E00` function 1 with 0), the own backlight enabled, the Easy-Switch keys given back.
- Animations use the light test as steady light does, and the same rules apply: every frame through `LightTestShow`, every ending through `Release` and read back.

The light map: the three bytes of the light test (`0x18A1` function 2), measured on the MX Keys on 2026-12-09. Function 0 lists `1b 00 07`.

| Byte | Bit | Light |
|---|---|---|
| 1 | `0x01` | battery light, green |
| 1 | `0x02` | battery light, red (`0x03`, both: orange) |
| 1 | `0x08` | Caps Lock light |
| 1 | `0x10` | backlight |
| 2 | | always 0 |
| 3 | `0x01`, `0x02`, `0x04` | Easy-Switch lights 1, 2, 3 |

A 0 bit does not switch a light off: it leaves that light to the keyboard. Each light is on or off, at one brightness. The built-in animations in `src/Animations.cs` keep the flash rule (`FlashRule`): backlight switch-ons at least 400 ms apart and at most two a second, frames at least 100 ms, red without green at most 1000 ms at a time, hello, arrival and goodbye at most 2 s. A new or changed animation has to pass it in `tests\animation-check.ps1`.

## Testing

- `tests\engine-check.ps1` runs the engine against the keyboard, and reads the keyboard back through a second connection after every step: about 750 checks, plus `-Stress 10` and `-Noise 6` (see the top of the script). Quit the program first, have the keyboard connected to this PC, and leave the PC alone for two minutes: the check refuses to start otherwise. It switches the keyboard's light on and off for about ten minutes, seven and a half of them for the animation and the sleep steps. Every run has to end with `0 failed, 0 engine complaints` on the last line of its log in `bin\`. A single complaint "did not confirm that it has its light back ... trying again", with the hand-back a few seconds later, was the radio each of the three times it came up (2026-12-18 and 2026-12-29): run that part again.
- `tests\engine-check.ps1 -AnimationsOnly` runs step 0, the light test steps 0a to 0d, the animation steps 21 to 42 and the sleep steps 43 to 47: about eight minutes, log `bin\engine-animations-log.txt`. The animation steps move the mouse pointer by one pixel and back, so that Windows counts input.
- `tests\engine-check.ps1 -SleepOnly` runs step 0 and the sleep steps 43 to 47 alone: about three minutes, log `bin\engine-sleep-log.txt`. They stop the engine's thread where Windows stops the program at a sleep, step 47 a whole process with the engine in it, and check that everything is given back all the same.
- `tests\animation-check.ps1` checks what needs no keyboard: the animations against the flash rule, the settings, the rules for when the away animations play, the rule for hello or arrival, and the power plan values read for "sleep coming" (against `powercfg`). It takes a few seconds, may run while the program runs and the PC is in use, and has to end with `0 failed` on the last line of its log in `bin\`.
- The check recognises the engine's log lines by their text, so a log sentence that changes may need the same change in the script.
- What the eye sees cannot be measured from the PC: a blink, a dip, the brightness. Ask a person to look, and give them short, guided steps.

## Pull requests

GitHub builds every pull request on Windows and runs `tests\animation-check.ps1`, and does the same for every push to `main`. It has no keyboard, so `tests\engine-check.ps1` still has to be run by hand.

After that, Claude reviews the pull request, comments on the lines, and pushes one commit if something is clearly broken:

- This happens at every push, except while the pull request is a draft. Keep it a draft while you push often: each review counts towards the owner's Claude plan.
- After a fix by Claude, pull before you push again.
- The label `run the keyboard check before merging` means that Claude's fix changed keyboard code, and nothing has tested it yet. Run `tests\engine-check.ps1`, then take the label off.
- There is no review for a pull request from a fork, and none for one that changes the workflow file. A pull request that conflicts with `main` gets no build either, until the conflict is solved.
- The secret `CLAUDE_CODE_OAUTH_TOKEN` holds the token for the owner's Claude plan, and it lasts one year (the first one until the end of December 2027). When the review job fails without a reason, it has probably run out: make a new one with `claude setup-token` and store it with `gh secret set CLAUDE_CODE_OAUTH_TOKEN`.

Claude can push only with `.github/scripts/push-fix.sh`. The reasons behind all this are in `docs/superpowers/specs/2026-12-29-auto-review-and-fix-design.md`.

## Not known yet

Receivers (Logi Bolt, Unifying) with a backlit keyboard, other keyboards, how long a charge lasts with steady light, a keyboard that goes out of range while the light is held, and a keyboard moved by Logi Flow to a computer that does not run the program. Flow between two computers that both run it works: Flow changes computers without the program seeing it, and the program where the keyboard arrives takes the hold over. See "Tested and not tested" in the README.

A PC with modern standby stops the program at a sleep: on 2026-12-29 Windows froze it 0.3 to 0.8 s after the display went off for Start > Sleep, before the keyboard had answered the first question (its radio naps for up to 0.9 s between commands). So `Keeper.DisplayOff` and `Keeper.Sleep` call `BacklightTarget.LetGoNow` on the caller's thread. It gives everything back in one series, handed over to Windows in about 15 ms (`HidppLink.HandOver`) and delivered also while the program is stopped. `HandOver` uses `IOCTL_HID_SET_OUTPUT_REPORT`, with which the keyboard confirms each report before the next one goes out; the call blocks until then, hence a thread for each report. The usual `Release` follows, right away or after the wake, and confirms. Windows tells the program neither about such a sleep nor about the wake: the engine notices it by a round that took more than 10 s (`SleepComing.WasStopped`).

A display that goes off on its timeout does not stop programs, also on a PC with modern standby (Microsoft's documentation of the idle timers; an earlier note here said otherwise, from a display that a command had switched off, which Windows treats as a sleep). The program cannot tell the two apart when the display goes off, so with modern standby the away animations end with it. On battery they end 10 s before the display timeout (D3 in `docs/superpowers/specs/2026-12-09-animations-findings.md`); how the program runs on battery after the display went off was never measured. Keys pressed on the lock screen do not count as input.
