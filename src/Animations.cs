// The animations as data, the flash rule, and the rules for when the away animations play.
// Nothing in this file talks to a keyboard: the engine (Keeper.cs) plays these frames through the light test.
using System;
using System.Collections.Generic;
using System.Globalization;

namespace MxBacklight
{
    // What the light test (0x18A1 function 2) can light, measured 2026-12-09. A frame is three bytes: byte 1
    // holds the battery light, Caps Lock and the backlight, byte 2 is always 0, byte 3 the Easy-Switch lights.
    // A 0 bit leaves that light to the keyboard.
    public static class Lights
    {
        public const byte Green = 0x01, Red = 0x02, Orange = 0x03, CapsLock = 0x08, Backlight = 0x10;
        public const byte Switch1 = 0x01, Switch2 = 0x02, Switch3 = 0x04;

        internal const int FirstBits = Green | Red | CapsLock | Backlight;
        internal const int ThirdBits = Switch1 | Switch2 | Switch3;
    }

    public sealed class Frame
    {
        public readonly byte First;
        public readonly byte Third;
        public readonly int Ms;

        public Frame(byte first, byte third, int ms)
        {
            First = first;
            Third = third;
            Ms = ms;
        }

        public byte[] ToBytes() { return new byte[] { First, 0, Third }; }

        public bool HasBacklight { get { return (First & Lights.Backlight) != 0; } }

        // Red without green: the one colour the flash rule limits.
        internal bool RedAlone { get { return (First & Lights.Orange) == Lights.Red; } }

        public override string ToString()
        {
            return First.ToString("x2") + " 00 " + Third.ToString("x2") + ", " + Ms + " ms";
        }
    }

    public sealed class Animation
    {
        public readonly string Name;
        public readonly bool Loops;
        public readonly Frame[] Frames;
        private readonly int lengthMs;

        public Animation(string name, bool loops, params Frame[] frames)
        {
            if (frames == null || frames.Length == 0) throw new ArgumentException("An animation needs at least one frame.");
            Name = name;
            Loops = loops;
            Frames = (Frame[])frames.Clone();
            int sum = 0;
            foreach (Frame f in Frames) sum += Math.Max(0, f.Ms);
            lengthMs = sum;
        }

        public int LengthMs { get { return lengthMs; } }

        // The index of the frame that shows at this time after the start. A loop wraps; a one-shot gives -1 from
        // its end on.
        public int FrameAt(double elapsedMs)
        {
            if (double.IsNaN(elapsedMs) || elapsedMs < 0) elapsedMs = 0;
            if (Loops)
            {
                if (lengthMs <= 0) return 0;
                elapsedMs = elapsedMs % lengthMs;
            }
            else if (elapsedMs >= lengthMs)
            {
                return -1;
            }
            double end = 0;
            for (int i = 0; i < Frames.Length; i++)
            {
                end += Math.Max(0, Frames[i].Ms);
                if (elapsedMs < end) return i;
            }
            return Loops ? Frames.Length - 1 : -1;
        }
    }

    public static class AnimationLibrary
    {
        // D5: the tables the owner chose in the try-out, 2026-12-11 (docs/superpowers/specs/2026-12-09-animations-findings.md).
        // Each frame is byte 1, byte 3, milliseconds.
        public static readonly Animation Pulse = Make("pulse", true,
            0x11, 0, 1250,
            0x00, 0, 1250);

        public static readonly Animation Heartbeat = Make("heartbeat", true,
            0x10, 0, 190,
            0x00, 0, 310,
            0x10, 0, 190,
            0x00, 0, 1560);

        // A light runs from Caps Lock over the three Easy-Switch lights to the battery light and back, each light
        // staying on one step after the head (the trail).
        public static readonly Animation Wave = Make("wave", true,
            0x08, 0x00, 190,
            0x08, 0x01, 190,
            0x00, 0x03, 190,
            0x00, 0x06, 190,
            0x01, 0x04, 190,
            0x01, 0x00, 190,
            0x01, 0x04, 190,
            0x00, 0x06, 190,
            0x00, 0x03, 190,
            0x08, 0x01, 190);

        public static readonly Animation Colors = Make("colors", true,
            0x11, 0x00, 1250,
            0x01, 0x01, 310,
            0x01, 0x02, 310,
            0x01, 0x04, 625,
            0x13, 0x00, 1250,
            0x03, 0x04, 310,
            0x03, 0x02, 310,
            0x03, 0x01, 625,
            0x12, 0x00, 1000,
            0x03, 0x00, 875);

        // The sweep from left to right, then the backlight on.
        public static readonly Animation Hello = Make("hello", false,
            0x08, 0x00, 190,
            0x08, 0x01, 190,
            0x00, 0x03, 190,
            0x00, 0x06, 190,
            0x01, 0x04, 190,
            0x11, 0x00, 940);

        // Orange, the sweep from right to left, then dark.
        public static readonly Animation Goodbye = Make("goodbye", false,
            0x03, 0x00, 375,
            0x03, 0x04, 190,
            0x00, 0x06, 190,
            0x00, 0x03, 190,
            0x08, 0x01, 190,
            0x08, 0x00, 190,
            0x00, 0x00, 560);

        // The order of the away cycle.
        public static readonly Animation[] Away = { Pulse, Heartbeat, Wave, Colors };

        // The Easy-Switch light of the computer the keyboard landed on (host 0 to 2) blinks twice, then the
        // backlight comes on. Any other host lights all three.
        public static Animation Arrival(int host)
        {
            byte s = (host >= 0 && host <= 2) ? (byte)(1 << host) : (byte)(Lights.Switch1 | Lights.Switch2 | Lights.Switch3);
            return Make("arrival", false,
                0x00, s, 250,
                0x00, 0, 250,
                0x00, s, 250,
                0x00, 0, 250,
                0x10, s, 875);
        }

        // One of the away animations by its name in the settings, any case; null for any other name.
        public static Animation Find(string name)
        {
            if (name == null) return null;
            string n = name.Trim();
            foreach (Animation a in Away)
            {
                if (string.Equals(a.Name, n, StringComparison.OrdinalIgnoreCase)) return a;
            }
            return null;
        }

        public static Animation[] All()
        {
            List<Animation> all = new List<Animation>(Away);
            all.Add(Hello);
            all.Add(Goodbye);
            for (int h = 0; h < 3; h++) all.Add(Arrival(h));
            return all.ToArray();
        }

        private static Animation Make(string name, bool loops, params int[] t)
        {
            Frame[] frames = new Frame[t.Length / 3];
            for (int i = 0; i < frames.Length; i++) frames[i] = new Frame((byte)t[3 * i], (byte)t[3 * i + 1], t[3 * i + 2]);
            return new Animation(name, loops, frames);
        }
    }

    // What an animation may do, so that it never flashes hard: the backlight pulses at most twice a second, red
    // never burns long, and the short animations stay short.
    public static class FlashRule
    {
        public const int MinOnGapMs = 400;
        public const double MaxPulsesPerSecond = 2.0;
        public const int MinFrameMs = 100;   // D6
        public const int MaxRedMs = 1000;
        public const int MaxShortMs = 2000;

        // Null when every rule holds; otherwise the first rule broken, and where.
        public static string Broken(Animation a)
        {
            if (a == null) return "no animation";
            Frame[] f = a.Frames;
            int n = f.Length;

            for (int i = 0; i < n; i++)
            {
                if (f[i].Ms < MinFrameMs) return "frame " + (i + 1) + " (" + f[i] + ") is shorter than " + MinFrameMs + " ms";
                if ((f[i].First & ~Lights.FirstBits) != 0 || (f[i].Third & ~Lights.ThirdBits) != 0)
                    return "frame " + (i + 1) + " (" + f[i] + ") lights a bit outside the light map";
            }

            // Backlight switch-ons: a frame with the backlight after one without. A one-shot starts dark; a loop
            // follows its own last frame.
            List<int> onAt = new List<int>();
            List<int> onFrame = new List<int>();
            int t = 0;
            for (int i = 0; i < n; i++)
            {
                bool before = i > 0 ? f[i - 1].HasBacklight : (a.Loops && f[n - 1].HasBacklight);
                if (f[i].HasBacklight && !before)
                {
                    onAt.Add(t);
                    onFrame.Add(i);
                }
                t += f[i].Ms;
            }
            for (int k = 1; k < onAt.Count; k++)
            {
                int gap = onAt[k] - onAt[k - 1];
                if (gap < MinOnGapMs) return "frame " + (onFrame[k] + 1) + " switches the backlight on " + gap + " ms after the last switch-on, under " + MinOnGapMs + " ms";
            }
            if (a.Loops && onAt.Count > 0)
            {
                int wrapGap = onAt[0] + a.LengthMs - onAt[onAt.Count - 1];
                if (wrapGap < MinOnGapMs) return "frame " + (onFrame[0] + 1) + " switches the backlight on " + wrapGap + " ms after the last switch-on of the round before, under " + MinOnGapMs + " ms";
                double perSecond = onAt.Count * 1000.0 / a.LengthMs;
                if (perSecond > MaxPulsesPerSecond) return "the backlight pulses " + perSecond.ToString("0.##", System.Globalization.CultureInfo.InvariantCulture) + " times a second, over " + MaxPulsesPerSecond.ToString(System.Globalization.CultureInfo.InvariantCulture);
            }

            // Red alone, in a row; for a loop across the wrap too.
            int start = 0;
            if (a.Loops)
            {
                start = -1;
                for (int i = 0; i < n; i++)
                {
                    if (!f[i].RedAlone) { start = (i + 1) % n; break; }
                }
                if (start < 0) return "red alone burns without end";
            }
            int run = 0;
            int runFrom = start;
            for (int k = 0; k < n; k++)
            {
                int i = (start + k) % n;
                if (!f[i].RedAlone) { run = 0; continue; }
                if (run == 0) runFrom = i;
                run += f[i].Ms;
                if (run > MaxRedMs) return "red alone burns " + run + " ms from frame " + (runFrom + 1) + ", over " + MaxRedMs + " ms";
            }

            if (!a.Loops && a.LengthMs > MaxShortMs) return "the animation lasts " + a.LengthMs + " ms, over " + MaxShortMs + " ms";
            return null;
        }
    }

    // Keeps two backlight switch-ons at least MinOnGapMs apart while playing, whatever the tables and the timing
    // do. The engine tells it each frame it sent, with the time of the keyboard's answer.
    public sealed class FlashGuard
    {
        private bool lit;
        private double lastOnMs = double.NaN;

        // When these lights may go out: now, unless they switch the backlight on too soon after the last switch-on.
        public double EarliestSend(byte[] lights, double nowMs)
        {
            if (!IsOn(lights) || lit || double.IsNaN(lastOnMs)) return nowMs;
            return Math.Max(nowMs, lastOnMs + FlashRule.MinOnGapMs);
        }

        public void Sent(byte[] lights, double nowMs)
        {
            bool on = IsOn(lights);
            if (on && !lit) lastOnMs = nowMs;
            lit = on;
        }

        private static bool IsOn(byte[] lights)
        {
            return lights != null && lights.Length > 0 && (lights[0] & Lights.Backlight) != 0;
        }
    }

    /// <summary>What the keyboards show, as the away rules see it.</summary>
    public enum Show
    {
        /// <summary>As without animations: held, refreshed, or paused by the usual rules.</summary>
        Normal,
        /// <summary>The away animations play on every keyboard that may animate, whatever the lock, display and idle rules say.</summary>
        Away,
        /// <summary>The light is let go on every keyboard until somebody is back: input, the unlock, or the display coming on.</summary>
        Dark
    }

    /// <summary>What the engine knows about the PC in one round.</summary>
    public sealed class ShowFacts
    {
        public double NowMs;
        public bool Locked, DisplayOff, Paused, Asleep, SleepSoon;
        public bool DisplaySoon;            // the display goes off within SleepComing.MarginSeconds, on battery (D3)
        public bool StandbyAtDisplayOff;    // modern standby: the display going off may be the start of a sleep
        public int LastInputTick;   // GetLastInputInfo; only ever compared for equality, so a wrapped tick does no harm
        public double IdleMs;
        public double SecondsSinceWake = -1;   // since the PC last woke up; below 0 when it did not since the engine started
    }

    /// <summary>
    /// When the away animations play, and when the goodbye plays. The engine calls Next once per round with the
    /// facts of that round; the settings are read at every call. Starts and ends follow edges (a lock, an unlock,
    /// the display coming on), so a PC that wakes up still locked does not start the away animations again.
    /// </summary>
    public sealed class AwayRules
    {
        /// <summary>No start within this many seconds after the PC woke up: Windows may report the lock it took at
        /// the sleep only after the wake, while somebody signs in again.</summary>
        public const double WakeQuietSeconds = 30;

        private readonly KeeperSettings settings;
        private ShowFacts last;
        private Show show = Show.Normal;
        private double awayStartMs;
        private int awayStartTick;
        private bool idleStarted;
        private int idleStartTick;
        private bool goodbyeNow;
        private bool changed;
        private string why = "";

        public AwayRules(KeeperSettings settings)
        {
            if (settings == null) throw new ArgumentNullException("settings");
            this.settings = settings;
        }

        public Show Show { get { return show; } }

        /// <summary>True only for the call that asks for the goodbye.</summary>
        public bool GoodbyeNow { get { return goodbyeNow; } }

        /// <summary>True when the last call changed Show.</summary>
        public bool Changed { get { return changed; } }

        /// <summary>The reason for the last change or goodbye.</summary>
        public string Why { get { return why; } }

        public void Next(ShowFacts f)
        {
            if (f == null) return;
            goodbyeNow = false;
            changed = false;
            ShowFacts before = last;
            last = Copy(f);
            if (before == null) return;   // the first call only records the facts

            bool lockEdge = f.Locked && !before.Locked;
            bool unlockEdge = !f.Locked && before.Locked;
            bool displayOnEdge = !f.DisplayOff && before.DisplayOff;
            bool displayOffEdge = f.DisplayOff && !before.DisplayOff;

            if (!settings.Animations)
            {
                if (show != Show.Normal) Become(Show.Normal, "animations switched off");
                return;
            }

            if (show != Show.Normal)
            {
                if (f.Paused) Become(Show.Normal, "paused");
                else if (f.Asleep) Become(Show.Normal, "the PC is going to sleep");
                else if (unlockEdge) Become(Show.Normal, "Windows is unlocked");
                else if (displayOnEdge) Become(Show.Normal, "the display is on again");
                else if (f.LastInputTick != awayStartTick) Become(Show.Normal, "input on this PC");
                else if (show == Show.Away && f.SleepSoon) Become(Show.Dark, "Windows is about to sleep");
                // At a sleep a PC with modern standby stops the program within half a second: no time for a goodbye.
                else if (show == Show.Away && f.DisplayOff && f.StandbyAtDisplayOff) Become(Show.Dark, "the display is off, and the PC sleeps with it");
                else if (show == Show.Away && f.DisplaySoon)
                {
                    Become(Show.Dark, "the display goes off soon");
                    goodbyeNow = settings.GoodbyeAnimation;
                }
                else if (show == Show.Away && f.NowMs - awayStartMs >= settings.AwayMaxMinutes * 60000.0)
                {
                    Become(Show.Dark, "after " + settings.AwayMaxMinutes.ToString("0.##", CultureInfo.InvariantCulture) + " min");
                    goodbyeNow = settings.GoodbyeAnimation;
                }
                return;
            }

            // Normal. The away animations start at an edge, never in the middle of a lock or a sleep.
            bool justWoke = f.SecondsSinceWake >= 0 && f.SecondsSinceWake < WakeQuietSeconds;
            bool mayStart = !f.Paused && !f.Asleep && !f.SleepSoon && !justWoke && !f.DisplaySoon
                && !(f.DisplayOff && f.StandbyAtDisplayOff)
                && !string.Equals(settings.AwayAnimation, "none", StringComparison.OrdinalIgnoreCase);
            if (mayStart && lockEdge && settings.AwayWhenLocked)
            {
                StartAway(f, "Windows is locked");
                return;
            }
            if (mayStart && settings.AwayAfterMinutes > 0 && f.IdleMs >= settings.AwayAfterMinutes * 60000.0
                && !(idleStarted && idleStartTick == f.LastInputTick))
            {
                idleStarted = true;
                idleStartTick = f.LastInputTick;
                StartAway(f, "no input for " + settings.AwayAfterMinutes.ToString(CultureInfo.InvariantCulture) + " min");
                return;
            }

            // The display goes off while somebody may still be there: the goodbye, then the usual pause. Not on a PC with
            // modern standby: if this is a sleep, the program is stopped in the middle of the goodbye.
            if (displayOffEdge && settings.PauseWhenDisplayOff && settings.GoodbyeAnimation && !f.SleepSoon && !f.DisplaySoon
                && !f.StandbyAtDisplayOff && LightAllowed(f))
            {
                goodbyeNow = true;
                why = "the display is off";
            }
        }

        // Whether the usual rules let the light stay on, apart from the display.
        private bool LightAllowed(ShowFacts f)
        {
            if (f.Paused || f.Asleep) return false;
            if (f.Locked && settings.PauseWhenLocked) return false;
            if (settings.IdlePauseMinutes > 0 && f.IdleMs >= settings.IdlePauseMinutes * 60000.0) return false;
            return true;
        }

        private void StartAway(ShowFacts f, string reason)
        {
            awayStartMs = f.NowMs;
            awayStartTick = f.LastInputTick;
            Become(Show.Away, reason);
        }

        private void Become(Show next, string reason)
        {
            if (next == show) return;
            show = next;
            changed = true;
            why = reason;
        }

        private static ShowFacts Copy(ShowFacts f)
        {
            ShowFacts c = new ShowFacts();
            c.NowMs = f.NowMs;
            c.Locked = f.Locked;
            c.DisplayOff = f.DisplayOff;
            c.Paused = f.Paused;
            c.Asleep = f.Asleep;
            c.SleepSoon = f.SleepSoon;
            c.DisplaySoon = f.DisplaySoon;
            c.StandbyAtDisplayOff = f.StandbyAtDisplayOff;
            c.LastInputTick = f.LastInputTick;
            c.IdleMs = f.IdleMs;
            c.SecondsSinceWake = f.SecondsSinceWake;
            return c;
        }
    }

    /// <summary>What plays when a keyboard is found.</summary>
    public enum Welcome { None, Hello, Arrival }

    /// <summary>
    /// D1 (docs/superpowers/specs/2026-12-09-animations-findings.md): what plays when a keyboard is found.
    /// The keyboard sends no report when it is switched on, so this goes by evidence; the first rule that fits decides.
    /// </summary>
    public static class ConnectRule
    {
        /// <summary>No welcome within this many seconds after the PC woke up: it connects its devices again.</summary>
        public const double WakeQuietSeconds = 30;

        /// <summary>Logi Flow moves the mouse and the keyboard together: listed less than this many seconds apart.</summary>
        public const double TogetherSeconds = 2;

        /// <param name="handedAway">This program sent the keyboard to another computer with an Easy-Switch key since it last had it.</param>
        /// <param name="leftover">A light of the light test was left on (LookForLeftover).</param>
        /// <param name="secondsSinceWake">Since the PC last woke up; below 0 when it did not since the engine started.</param>
        /// <param name="secondsToOther">Between the first listing of the keyboard's interface and the nearest first listing
        /// of another HID++ interface that is not a backlit keyboard; below 0 when there is none or it is not known.</param>
        public static Welcome Decide(bool handedAway, bool leftover, double secondsSinceWake, double secondsToOther, out string why)
        {
            if (handedAway)
            {
                why = "it was sent to another computer with an Easy-Switch key";
                return Welcome.Arrival;
            }
            if (leftover)
            {
                why = "a light of the light test was left on";
                return Welcome.Arrival;
            }
            if (secondsSinceWake >= 0 && secondsSinceWake < WakeQuietSeconds)
            {
                why = "the PC woke up less than 30 s ago";
                return Welcome.None;
            }
            if (secondsToOther >= 0 && secondsToOther < TogetherSeconds)
            {
                why = "another device connected with it, as Logi Flow does";
                return Welcome.Arrival;
            }
            why = "no sign that it comes from another computer";
            return Welcome.Hello;
        }

        /// <summary>A keyboard found again after at least this long away has connected; a shorter gap is a hiccup.</summary>
        public const double QuietMs = 5000;

        /// <summary>
        /// Whether a keyboard that was just found has connected, so that D1 decides what plays. Over Bluetooth the
        /// interface comes and goes with the keyboard: a first find on a new interface is a connect, but not on one
        /// listed when the engine started, where the keyboard was already there. A receiver stays listed, so there,
        /// and on a Bluetooth interface that stayed listed, only a find after QuietMs away counts.
        /// </summary>
        /// <param name="bluetooth">The keyboard is on its own Bluetooth interface, not behind a receiver.</param>
        /// <param name="listedAtStart">Its interface was listed in the engine's first scan.</param>
        /// <param name="foundBefore">This program had found the keyboard on this interface or receiver slot before.</param>
        /// <param name="goneMs">How long it was away: since it was lost, or since the first probe that did not find it;
        /// below 0 when it was not away.</param>
        public static bool IsConnect(bool bluetooth, bool listedAtStart, bool foundBefore, double goneMs)
        {
            if (foundBefore || !bluetooth) return goneMs >= QuietMs;
            return !listedAtStart;
        }
    }

    // D2 and D3: the away animations end shortly before Windows sleeps, and on battery before the display goes off, so
    // that nothing plays into a sleep. On the charger a display that times out stops no program, also on a PC with modern
    // standby (Microsoft's documentation of the idle timers); only a sleep does.
    public static class SleepComing
    {
        /// <summary>How long before the sleep or the display timeout the away animations end.</summary>
        public const double MarginSeconds = 10;

        /// <summary>A lid closed for longer than this without a sleep belongs to a laptop that works closed, on a dock.</summary>
        public const double LidWindowSeconds = 60;

        /// <summary>
        /// Why Windows is about to sleep, or null when it is not.
        /// </summary>
        /// <param name="lidClosedFor">Seconds since the lid was closed; below 0 when it is open, or was closed before the
        /// program started.</param>
        /// <param name="lidAction">What closing the lid does on the power source in use: 0 nothing, above 0 sleep, hibernate
        /// or shut down; below 0 not known.</param>
        /// <param name="sleepSeconds">Windows' sleep timeout on the power source in use: 0 never, below 0 not known.</param>
        /// <param name="idleSeconds">Since the last input on this PC.</param>
        public static string Why(double lidClosedFor, int lidAction, int sleepSeconds, double idleSeconds)
        {
            if (lidClosedFor >= 0 && lidClosedFor < LidWindowSeconds && lidAction > 0) return "the lid is closed";
            if (sleepSeconds > 0 && idleSeconds >= sleepSeconds - MarginSeconds)
            {
                return "Windows sleeps in " + Math.Max(0, (int)(sleepSeconds - idleSeconds)).ToString(CultureInfo.InvariantCulture) + " s";
            }
            return null;
        }

        /// <summary>A round of the engine never takes this long, unless Windows stopped the program.</summary>
        public const double StoppedMs = 10000;

        /// <summary>
        /// Whether the PC was asleep since the engine's last round. At a sleep a PC with modern standby stops the program
        /// and tells it neither about the sleep nor about the wake (seen on 2026-12-29).
        /// </summary>
        public static bool WasStopped(double roundMs, bool modernStandby)
        {
            return modernStandby && roundMs >= StoppedMs;
        }

        /// <summary>
        /// Why the away animations should end before the display does, or null: on battery, when the display goes off within
        /// MarginSeconds. They then end with the goodbye, which has time before the display goes.
        /// </summary>
        /// <param name="displaySeconds">The display timeout that applies now (the locked one while locked): 0 never,
        /// below 0 not known.</param>
        /// <param name="idleSeconds">Since the last input on this PC. Input on the lock screen does not count, so while
        /// locked this runs ahead of Windows' own count, never behind it.</param>
        /// <param name="onBattery">Whether the PC runs on battery; on the charger the answer is always null.</param>
        public static string DisplayWhy(int displaySeconds, double idleSeconds, bool onBattery)
        {
            if (!onBattery || displaySeconds <= 0 || idleSeconds < displaySeconds - MarginSeconds) return null;
            return "the display goes off in " + Math.Max(0, (int)(displaySeconds - idleSeconds)).ToString(CultureInfo.InvariantCulture)
                + " s, on battery";
        }
    }
}
