// The keep-alive engine: finds backlit keyboards and keeps their light on, either by restarting the
// backlight timer on a schedule or, where the keyboard has it, by holding the light with the factory
// light test. Recovers when a keyboard goes away, comes back, or moves between battery and cable power.
// Written in C# 5 so that the compiler that ships with Windows can build it.
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Runtime.InteropServices;
using System.Threading;

namespace MxBacklight
{
    public sealed class KeeperSettings
    {
        /// <summary>Keep the light on while the keyboard is plugged into its charging cable.</summary>
        public volatile bool KeepLitOnCable = true;

        /// <summary>Seconds between refreshes on the charging cable, where the keyboard's own timer is 5 minutes.</summary>
        public double PoweredIntervalSeconds = 240.0;

        /// <summary>Keep the light on while the keyboard runs on battery. Every refresh shows as a short blink.</summary>
        public volatile bool KeepLitOnBattery = false;

        /// <summary>Seconds between refreshes on battery, where the keyboard's own timer is 5 seconds.</summary>
        public double BatteryIntervalSeconds = 4.0;

        /// <summary>auto, tight or careful. See RefreshStyle in Keeper.</summary>
        public string Mode = "auto";

        /// <summary>Milliseconds between OFF and ON in the tight style. 0 = measured.</summary>
        public double GapMs = 0;

        /// <summary>Effect byte sent with ON. 255 = leave unchanged, 0 = static.</summary>
        public int Effect = 0xFF;

        /// <summary>
        /// Hold the light on with the keyboard's factory light test instead of refreshing it: no blink,
        /// one fixed brightness. Used on keyboards that have that test; the others are refreshed.
        /// </summary>
        public volatile bool SteadyLight = false;

        /// <summary>Seconds between two repeats of the hold command. A light the keyboard switched off is back within this time.</summary>
        public double SteadyRepeatSeconds = 1.0;

        /// <summary>
        /// While the light is held, the Easy-Switch keys come to this program, which hands the light back
        /// to the keyboard before it changes computers. No: the keys stay with the keyboard, and a keyboard
        /// that changes computers while the light is held stays lit over there.
        /// </summary>
        public bool HandleEasySwitchKeys = true;

        /// <summary>Let the light go after this many minutes without input on this PC, and take it back at the next input. 0 = never.</summary>
        public int IdlePauseMinutes = 0;

        /// <summary>Let the light go while Windows is locked, and take it back at the unlock.</summary>
        public bool PauseWhenLocked = true;

        /// <summary>Let the light go while the display of the PC is off, and take it back when it comes on.</summary>
        public bool PauseWhenDisplayOff = true;

        /// <summary>Write every refresh to the log.</summary>
        public bool Verbose = false;

        /// <summary>
        /// Play the keyboard's lights in patterns: while the owner is away, when a keyboard is switched on or
        /// arrives from another computer, and before the light goes out. Uses the factory light test, also
        /// when SteadyLight is off.
        /// </summary>
        public volatile bool Animations = false;

        /// <summary>What plays while the owner is away: cycle, pulse, heartbeat, wave, colors or none.</summary>
        public string AwayAnimation = "cycle";

        /// <summary>Seconds each animation plays in the away cycle.</summary>
        public double AwayCycleSeconds = 30;

        /// <summary>Start the away animations when Windows locks.</summary>
        public bool AwayWhenLocked = true;

        /// <summary>Start the away animations after this many minutes without input on this PC. 0 = never.</summary>
        public int AwayAfterMinutes = 0;

        /// <summary>End the away animations after this many minutes, with the goodbye.</summary>
        public double AwayMaxMinutes = 15;

        /// <summary>The sweep when a keyboard is switched on.</summary>
        public bool HelloAnimation = true;

        /// <summary>The Easy-Switch light blinking when a keyboard arrives from another computer.</summary>
        public bool ArrivalAnimation = true;

        /// <summary>The goodbye before the light goes out.</summary>
        public bool GoodbyeAnimation = true;

        /// <summary>Not in the settings file: no hello or arrival for keyboards found this soon after the engine starts.</summary>
        public double WelcomeGraceSeconds = 10;

        /// <summary>Not in the settings file: steady light and animations stop at this battery level, see BatteryLow.</summary>
        public int LowBatteryPercent = 10;

        public override string ToString()
        {
            return string.Format(CultureInfo.InvariantCulture,
                "on cable {0} every {1} s, on battery {2} every {3} s, steady light {4} repeated every {5} s, Easy-Switch keys handled {6}, mode {7}, gap {8} ms, effect {9}, idle pause {10} min, pause when locked {11}, pause when the display is off {12}" +
                ", animations {13}, away {14} ({15} s each, at lock {16}, after {17} min, at most {18} min), hello {19}, arrival {20}, goodbye {21}",
                KeepLitOnCable ? "yes" : "no", PoweredIntervalSeconds, KeepLitOnBattery ? "yes" : "no", BatteryIntervalSeconds,
                SteadyLight ? "yes" : "no", SteadyRepeatSeconds, HandleEasySwitchKeys ? "yes" : "no", Mode, GapMs, Effect, IdlePauseMinutes,
                PauseWhenLocked ? "yes" : "no", PauseWhenDisplayOff ? "yes" : "no",
                Animations ? "yes" : "no", AwayAnimation, AwayCycleSeconds, AwayWhenLocked ? "yes" : "no", AwayAfterMinutes, AwayMaxMinutes,
                HelloAnimation ? "yes" : "no", ArrivalAnimation ? "yes" : "no", GoodbyeAnimation ? "yes" : "no");
        }
    }

    /// <summary>Why the engine is leaving the keyboards alone right now.</summary>
    public enum PauseCause { None, User, Sleep, DisplayOff, Locked, Idle }

    /// <summary>What the engine knows about one keyboard. A copy for the user interface.</summary>
    public sealed class KeyboardStatus
    {
        public string Name = "";
        public string Transport = "";
        public bool PowerKnown;
        public bool ExternalPower;
        public bool Refreshing;         // false: the settings leave this keyboard alone on its current power source
        public bool Holding;            // kept lit by the factory light test, not by refreshes
        public bool SwitchKeys;         // its Easy-Switch keys come to this program right now
        public bool BatteryLow;         // steady light gave way to a nearly empty battery
        public double IntervalSeconds;
        public bool Careful;
        public long Refreshes;
        public long Failures;
        public DateTime LastRefresh = DateTime.MinValue;
        public string Animation = "";   // playing right now: away, hello, arrival or goodbye; "" for none
    }

    public sealed class Keeper
    {
        private const double ScanEveryMs = 5000;            // look for devices that appeared or vanished
        private const double OfflineRetryMs = 3000;         // a paired keyboard that is not reachable right now
        private const double OfflineRetrySlowMs = 15000;    // the same after it has been away for a while
        private const double OfflineSlowAfterMs = 120000;
        private const double NotAKeyboardRetryMs = 600000;  // a mouse stays a mouse
        private const double IgnoreInterfaceMs = 600000;
        private const double StatsEveryMs = 3600000;
        private const int OffWaitMs = 700;                  // careful refresh: longest wait for the OFF confirmation
        private const double WakeLeadMs = 600;              // on battery, start this long before a refresh is due
        private const double PowerCheckRoomMs = 3000;       // a power check must not make the next refresh late
        private const double OwnCheckEveryMs = 10000;       // during a hold: is the own backlight still off, are the keys still here
        private const double HandsOffMs = 10000;            // after an Easy-Switch press: the keyboard is on its way out
        private const int ChangesLogged = 3;                // "another program changed it back" is logged this often per keyboard

        // Seen once on an MX Keys on battery: refreshes that arrived just as the keyboard's own 5-second
        // timer ran out made the light flicker for seconds. The cause is not proven, so as a precaution a
        // refresh that is running late is not sent into that moment. It waits until the light is certainly
        // out and switches it back on from dark. Both times count from the last confirmed ON.
        private const double FadeFromMs = 4700;
        private const double FadeToMs = 8000;

        private enum SlotState { Unknown, Keyboard, Offline, NotAKeyboard }

        // One device index on a link: slot 1..6 of a receiver, or 0xFF for a Bluetooth or cabled device.
        private sealed class Slot
        {
            public int Device;
            public SlotState State = SlotState.Unknown;
            public BacklightTarget Target;
            public double NextProbeAt;
            public double OfflineSince = -1;
            public bool EverFound;          // a keyboard was found in this slot before (D1)
            public double GoneSince = -1;   // since when it was lost, or not found; -1 while found or never looked for (D1)

            public byte[] Config;           // the last getConfig reply
            public bool PowerKnown;
            public bool External;
            public double NextPulseAt;
            public double NextPowerCheckAt;
            public int ContactFailures;     // power checks in a row without an answer
            public double LastOnAt = -1;    // when the keyboard last confirmed ON
            public long Postponed;          // late refreshes that waited for the light to go out
            public bool Careful;            // wait for the OFF confirmation before sending ON
            public bool Measured;           // the first refresh on a link is a careful one that measures it
            public double OffLatency;       // usual time from writing OFF to its confirmation, ms
            public double[] OffSamples = new double[5];     // the last few measurements of it
            public int OffSampleCount;
            public int TightTroubles;
            public int CleanRun;
            public bool GaveUpTight;        // to be logged once the refresh at hand is over
            public int Failures;            // refreshes in a row that did not work
            public int NotRestarted;        // refreshes in a row in which the keyboard never took OFF
            public long Refreshes;
            public long Repeated;           // refreshes that had to be done again because OFF got lost
            public long TotalFailures;
            public double LastOffWarningAt = -1e12;
            public DateTime LastOk = DateTime.MinValue;

            public bool SteadyChecked;      // asked this keyboard whether it has the factory light test
            public bool SteadyCapable;      // it has, and the test can switch the backlight
            public bool Holding;            // the light is on through the light test right now
            public long HoldCommands;       // light test commands the keyboard confirmed
            public int ReleaseFailures;     // tries in a row to end the light test that the keyboard did not confirm
            public double NextReleaseAt;    // when the next such try may be made
            public int BatteryPercent;      // 0 = not known

            public double NextOwnCheckAt;   // during a hold: when to check the own backlight and the keys again
            public bool OwnLightRefused;    // the keyboard would not switch its own backlight off
            public long OwnLightChanges;    // times the own backlight was found switched on again during a hold
            public bool SwitchKeysChecked;  // asked this keyboard whether its Easy-Switch keys can come to us
            public bool SwitchKeysCapable;  // they can
            public long SwitchKeysChanges;  // times the keys were found back with the keyboard during a hold
            public long SwitchPresses;      // Easy-Switch presses handled
            public bool OwnLightLogged;     // "its own backlight is off while the light is held" was logged
            public bool KeysLogged;         // "its Easy-Switch keys come to this app" was logged
            public double HandsOffUntil;    // no hold before this: an Easy-Switch press sent the keyboard away
            public bool ExpectChanges;      // the settings changed: what the next check changes is no surprise
            public List<string> ReleaseDone = new List<string>();  // what the release at hand has confirmed so far

            public Animation Playing;       // the animation on this keyboard right now; for away, its current pattern
            public string PlayingName;      // away, hello, arrival or goodbye
            public double PlayStartAt;      // when the animation, or for away its current pattern, started
            public long FrameStep = -1;     // the frame last sent, counted over the loops
            public bool FirstFrame;         // the next frame sent is the first of the animation
            public byte[] FrameShown;       // the lights of the frame last sent
            public double NextRepeatAt;     // when the frame that shows is sent again
            public FlashGuard Guard = new FlashGuard();
            public double ShownAt;          // the answer to the frame that shows now
            public double PlayAskedAt;      // when the animation was started, for the time to its first frame
            public double FirstAnswerMs;    // how long its first frame took, from the start
            public int PlayFrames, PlaySkipped, PlayLate, PlayReads;   // since the first frame of this play
            public double PlaySlowestReadMs, PlaySlowestFrameMs, PlayLatestMs;   // the same, for the log line
            public bool RadioAwake;         // the reads before the first frame have woken the radio
            public bool AfterAnimation;     // an animation ended, and the light was neither held nor handed back since
            public bool Lit;                // the last thing sent left light on: a hold, a refresh or a frame

            public bool WelcomePending;     // just found: what plays is not decided yet (D1), so nothing is held or refreshed
            public double WelcomeDecideAt;  // when to decide at the latest, once the scan has had its chance to list the mouse
            public Welcome Welcome;         // decided, and waits to play: hello or arrival
            public double ConnectedAt;      // when it was found; a welcome that cannot play within WelcomeWithinMs is dropped
            public double WelcomeRetryAt;   // when to look again whether the welcome can play
            public bool WelcomeHandedAway;  // D1 facts, taken when it was found
            public bool WelcomeLeftover;
            public bool Leftover;           // a light of the light test was left on when it was found, not taken over or ended since
        }

        // One HID++ interface: a receiver, or one Bluetooth device.
        private sealed class Port
        {
            public string Interface;
            public HidppLink Link;
            public List<Slot> Slots = new List<Slot>();
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct LASTINPUTINFO
        {
            public uint cbSize;
            public uint dwTime;
        }

        [DllImport("user32.dll")]
        [return: MarshalAs(UnmanagedType.Bool)]
        private static extern bool GetLastInputInfo(ref LASTINPUTINFO info);

        private readonly KeeperSettings settings;
        private readonly Action<string> log;
        private readonly List<Port> ports = new List<Port>();
        private readonly Dictionary<string, double> ignored = new Dictionary<string, double>();

        // What a hold may have left switched in a keyboard, until the keyboard has confirmed it undone.
        [Flags]
        private enum Open { None = 0, Test = 1, OwnLight = 2, Keys = 4 }

        // By keyboard (see Key). An entry outlives the slot and the link, so that a keyboard that went
        // away in the middle of a hold has it undone when it is seen again.
        private readonly Dictionary<string, Open> open = new Dictionary<string, Open>();
        private readonly AutoResetEvent wake = new AutoResetEvent(false);
        private readonly object statusLock = new object();
        private KeyboardStatus[] status = new KeyboardStatus[0];
        private Thread thread;
        private volatile bool stopping;
        private volatile bool rescan;
        private volatile bool reconsider;
        private volatile bool paused;
        private volatile bool idle;
        private volatile bool locked;
        private volatile bool displayOff;
        private volatile bool asleep;
        private int asleepSince;        // Environment.TickCount when the PC announced its sleep
        private readonly ManualResetEvent released = new ManualResetEvent(false);
        private bool wasPaused;
        private double nextStatsAt;
        private volatile bool sleepSoon;
        private volatile bool displaySoon;
        private volatile bool standbyAtDisplayOff;
        private volatile bool lettingGo;        // the PC goes to sleep: LetGoNow was called, and the light may not be taken
        private volatile bool letGoSent;        // and it sent something
        private volatile BacklightTarget[] targets = new BacklightTarget[0];    // the keyboards found, for LetGoNow
        private readonly AwayRules away;
        private volatile Show show = Show.Normal;
        private string awayWhy = "";        // why the away animations started, for keyboards that join them
        private int lastInputTick;
        private static readonly byte[] NoLights = new byte[3];
        private static readonly byte[] BacklightOnly = new byte[] { Lights.Backlight, 0, 0 };

        // For D1 (what plays when a keyboard is found).
        private const double WelcomeWithinMs = 120000;     // a welcome that cannot play by then is dropped
        private const double ListingsKeptMs = 30000;
        private readonly Dictionary<string, double> listedAt = new Dictionary<string, double>();   // while listed: when first listed
        private readonly List<KeyValuePair<string, double>> listings = new List<KeyValuePair<string, double>>();  // first listings, latest 30 s
        private readonly HashSet<string> handedAway = new HashSet<string>();   // by Key: sent away with an Easy-Switch key, until found again
        private bool scannedOnce;
        private bool keepAwakeNow;          // a player came back before its keyboard's radio may doze: no wait
        private double lastScanAt = double.NegativeInfinity;
        private volatile bool scanSoon;
        private long wokeAtMs = long.MinValue;              // when the PC last woke up (HidppLink.NowMs), read and written with Interlocked
        private double startedAt;

        public Keeper(KeeperSettings settings, Action<string> log)
        {
            this.settings = settings ?? new KeeperSettings();
            this.log = log;
            away = new AwayRules(this.settings);
        }

        /// <summary>
        /// Windows is about to sleep: the away animations stop and the light goes, without a goodbye.
        /// Meant to be set every second; a change wakes the engine.
        /// </summary>
        public bool SleepSoon
        {
            get { return sleepSoon; }
            set
            {
                if (sleepSoon == value) return;
                sleepSoon = value;
                wake.Set();
            }
        }

        /// <summary>
        /// The display goes off within SleepComing.MarginSeconds, on battery (D3): the away animations end with the goodbye.
        /// Meant to be set every second.
        /// </summary>
        public bool DisplaySoon
        {
            get { return displaySoon; }
            set
            {
                if (displaySoon == value) return;
                displaySoon = value;
                wake.Set();
            }
        }

        /// <summary>
        /// The PC has modern standby: its display going off may be the start of a sleep, and Windows then stops this program
        /// within half a second. So the light is let go at once, the away animations do not play with the display off, and
        /// no goodbye plays when it goes off.
        /// </summary>
        public bool StandbyAtDisplayOff
        {
            get { return standbyAtDisplayOff; }
            set
            {
                standbyAtDisplayOff = value;
                wake.Set();
            }
        }

        /// <summary>Why the away animations play, such as "Windows is locked"; meaningful while Show is Away.</summary>
        public string AwayWhy
        {
            get { return awayWhy; }
        }

        /// <summary>What the keyboards show by the away rules: as usual, the away animations, or dark until somebody is back.</summary>
        public Show Show
        {
            get { return show; }
        }

        public void Start()
        {
            if (thread != null) return;
            stopping = false;
            thread = new Thread(Run);
            thread.IsBackground = true;
            thread.Name = "backlight-keeper";
            thread.Start();
        }

        /// <summary>Stops, and leaves every keyboard with its backlight enabled, its light test ended and its keys its own.</summary>
        public void Stop()
        {
            Thread t = thread;
            if (t == null) return;
            stopping = true;
            wake.Set();
            if (!t.Join(10000)) Log("the engine did not stop in time");
            thread = null;
        }

        /// <summary>Paused by the user. The light then goes out by itself, as it would without this program.</summary>
        public bool Paused
        {
            get { return paused; }
            set { paused = value; wake.Set(); }
        }

        /// <summary>Why the keyboards are left alone right now. None while the engine is at work.</summary>
        public PauseCause Cause
        {
            get
            {
                if (paused) return PauseCause.User;
                if (asleep) return PauseCause.Sleep;
                if (displayOff && settings.PauseWhenDisplayOff) return PauseCause.DisplayOff;
                if (locked && settings.PauseWhenLocked) return PauseCause.Locked;
                if (idle) return PauseCause.Idle;
                return PauseCause.None;
            }
        }

        /// <summary>
        /// Windows is locked. With PauseWhenLocked the light is let go until the unlock: a key press
        /// still lights the keyboard the usual way.
        /// </summary>
        public bool Locked
        {
            get { return locked; }
            set { locked = value; wake.Set(); }
        }

        /// <summary>
        /// The display of the PC is off: nobody is looking, and a PC with modern standby is about to
        /// sleep. With PauseWhenDisplayOff the light is let go until the display comes back on.
        /// </summary>
        public bool DisplayOff
        {
            get { return displayOff; }
            set
            {
                displayOff = value;
                if (!value) MayTakeAgain();
                // Only where a release follows or is under way: not when the settings keep the light on without the display.
                else if (standbyAtDisplayOff && (Cause != PauseCause.None || show != Show.Normal)) LetGoNow("the display went off", false);
                wake.Set();
            }
        }

        /// <summary>
        /// Call when the PC is about to sleep. Ends the light test, so that the keyboard does not stay
        /// lit next to a sleeping PC, and waits up to waitMs for the keyboard to confirm.
        /// </summary>
        public void Sleep(int waitMs)
        {
            if (thread == null) return;
            released.Reset();
            asleepSince = Environment.TickCount;
            asleep = true;
            double start = HidppLink.NowMs;
            LetGoNow("the PC goes to sleep", true);     // the release has the time to follow: Windows waits for this call
            wake.Set();
            released.WaitOne(Math.Max(0, waitMs - (int)(HidppLink.NowMs - start)));
        }

        /// <summary>Call when the PC wakes up.</summary>
        public void WakeUp()
        {
            asleep = false;
            if (!displayOff) MayTakeAgain();
            Interlocked.Exchange(ref wokeAtMs, (long)HidppLink.NowMs);
            RescanSoon();
        }

        // The light is let go on every keyboard at once, on the caller's thread, without waiting for the engine or for an
        // answer: at a sleep Windows may stop the program within half a second. The engine's release follows and confirms.
        private void LetGoNow(string why, bool onlyLight)
        {
            lettingGo = true;
            double start = HidppLink.NowMs;
            int sent = 0;
            foreach (BacklightTarget t in targets)
            {
                try { sent += t.LetGoNow(onlyLight); } catch { }
            }
            if (sent > 0)
            {
                letGoSent = true;
                Log(string.Format(CultureInfo.InvariantCulture, "let go of the light at once ({0}): {1} commands sent in {2:F0} ms",
                    why, sent, HidppLink.NowMs - start));
            }
            // While the window's thread waits in here, "the display is on" can still get through to it. Then it came
            // before the end of the let-go, which would keep the light away until the display goes off once more.
            if (!displayOff && !asleep) MayTakeAgain();
        }

        private void MayTakeAgain()
        {
            lettingGo = false;
            foreach (BacklightTarget t in targets) t.TakeAgain();
            if (!letGoSent) return;
            // The engine may not have seen the pause at all: it looks at the own backlight and the keys again at once.
            letGoSent = false;
            reconsider = true;
        }

        /// <summary>Call when devices were plugged in or removed, or when the PC wakes up.</summary>
        public void RescanSoon()
        {
            rescan = true;
            wake.Set();
        }

        /// <summary>Call after KeepLitOnCable or KeepLitOnBattery was changed while the engine runs.</summary>
        public void SettingsChanged()
        {
            reconsider = true;
            wake.Set();
        }

        public KeyboardStatus[] GetStatus()
        {
            lock (statusLock) { return status; }
        }

        private void Log(string message)
        {
            if (log == null) return;
            try { log(message); } catch { }
        }

        private static string Label(Slot s)
        {
            if (s.Target == null) return "keyboard";
            string name = s.Target.Name;
            return string.IsNullOrEmpty(name) ? "keyboard" : name;
        }

        private bool IdleTooLong()
        {
            if (settings.IdlePauseMinutes <= 0) return false;
            LASTINPUTINFO info = new LASTINPUTINFO();
            info.cbSize = (uint)Marshal.SizeOf(typeof(LASTINPUTINFO));
            if (!GetLastInputInfo(ref info)) return false;
            uint idleMs = unchecked((uint)Environment.TickCount - info.dwTime);
            return idleMs >= (uint)settings.IdlePauseMinutes * 60000u;
        }

        // True when somebody used the PC after the given tick count. Tick counts wrap around, hence the unchecked math.
        private static bool InputAfter(int tick)
        {
            LASTINPUTINFO info = new LASTINPUTINFO();
            info.cbSize = (uint)Marshal.SizeOf(typeof(LASTINPUTINFO));
            if (!GetLastInputInfo(ref info)) return false;
            return unchecked((int)info.dwTime - tick) > 0;
        }

        private void Run()
        {
            Log("engine started: " + settings);
            startedAt = HidppLink.NowMs;
            double lastRoundAt = startedAt;
            double nextScan = 0;
            nextStatsAt = HidppLink.NowMs + StatsEveryMs;
            try
            {
                while (!stopping)
                {
                    try
                    {
                        double now = HidppLink.NowMs;
                        if (SleepComing.WasStopped(now - lastRoundAt, standbyAtDisplayOff))
                        {
                            Interlocked.Exchange(ref wokeAtMs, (long)now);
                            Log(string.Format(CultureInfo.InvariantCulture, "the program stood still for {0:F0} s, most likely a sleep of the PC", (now - lastRoundAt) / 1000));
                        }
                        lastRoundAt = now;
                        if (rescan || scanSoon || now >= nextScan)
                        {
                            bool forced = rescan;
                            rescan = false;
                            scanSoon = false;
                            Scan(forced);
                            nextScan = HidppLink.NowMs + ScanEveryMs;
                        }

                        if (reconsider)
                        {
                            reconsider = false;
                            foreach (Port p in ports)
                            {
                                foreach (Slot s in p.Slots)
                                {
                                    if (s.Target == null) continue;
                                    s.NextPulseAt = 0;
                                    s.NextOwnCheckAt = 0;
                                    s.ExpectChanges = true;
                                    Log(Label(s) + ": " + Plan(s));
                                }
                            }
                            PublishStatus();
                        }

                        idle = IdleTooLong();
                        if (asleep && InputAfter(unchecked(asleepSince + 5000)))
                        {
                            // The sleep was called off, or its wake-up call got lost: somebody is using the PC.
                            asleep = false;
                            if (!displayOff) MayTakeAgain();
                            Interlocked.Exchange(ref wokeAtMs, (long)HidppLink.NowMs);
                            Log("the PC is in use again");
                        }
                        UpdateShow();
                        PauseCause cause = Cause;
                        bool pausedNow = PausedNow(cause);
                        // A user pause or a sleep also cuts a short animation; the other pauses let it finish first.
                        bool cutShort = cause == PauseCause.User || cause == PauseCause.Sleep || (lettingGo && pausedNow);
                        if (pausedNow != wasPaused)
                        {
                            wasPaused = pausedNow;
                            Log(pausedNow ? (show == Show.Dark ? "paused: the away animations are over" : PauseText(cause)) : "resumed");
                            foreach (Port p in ports)
                            {
                                foreach (Slot s in p.Slots)
                                {
                                    if (!pausedNow) s.NextPulseAt = 0;
                                    else if (cutShort || !PlaysShort(s)) Release(p, s, "paused");
                                }
                            }
                        }
                        if (cutShort)
                        {
                            foreach (Port p in ports)
                            {
                                foreach (Slot s in p.Slots)
                                {
                                    if (s.Target != null && s.Playing != null) Release(p, s, "paused");
                                }
                            }
                        }
                        // Only once this round has seen the sleep and cut what played: Sleep() may come in the middle of a round.
                        if (asleep && cutShort) released.Set();

                        foreach (Port p in ports.ToArray())
                        {
                            if (stopping) break;
                            if (p.Link.Broken)
                            {
                                Drop(p, "disconnected");
                                continue;
                            }
                            ReadNotifications(p);
                            foreach (Slot s in p.Slots)
                            {
                                if (stopping || p.Link.Broken) break;
                                now = HidppLink.NowMs;
                                if (s.Target == null)
                                {
                                    if (now >= s.NextProbeAt && !RefreshDueWithin(1200)) ProbeSlot(p, s);
                                }
                                else Tend(p, s, cause, pausedNow);
                            }
                            if (!p.Link.Broken) CloseIfUseless(p);
                        }

                        if (HidppLink.NowMs >= nextStatsAt) LogStats();
                    }
                    catch (Exception ex)
                    {
                        // One bad cycle must never end the engine.
                        Log("engine error: " + ex);
                        wake.WaitOne(1000);
                    }
                    if (!stopping) wake.WaitOne(NextWaitMs(nextScan));
                }
            }
            finally
            {
                Shutdown();
            }
        }

        // One keyboard, once a round: an animation, the pause, or the hold or refresh as the settings say.
        private void Tend(Port p, Slot s, PauseCause cause, bool pausedNow)
        {
            double now = HidppLink.NowMs;
            if (s.Playing != null && !settings.Animations) EndAnimation(p, s, "animations switched off");
            if (!settings.Animations)
            {
                s.WelcomePending = false;
                s.Welcome = Welcome.None;
            }

            // Just found: D1 decides what plays, and the welcome comes before anything else, also through a lock
            // or idle pause. The light follows the pause after it.
            if (s.WelcomePending) DecideWelcome(p, s, now);
            if (!s.WelcomePending && s.Welcome != Welcome.None && s.Playing == null) TryWelcome(p, s);
            if (s.Target == null || p.Link.Broken) return;

            // A short animation plays to its end, also through the pause it comes before.
            if (PlaysShort(s))
            {
                PlayStep(p, s);
                if (s.Target == null || p.Link.Broken || s.Playing != null) return;
            }

            if (show == Show.Away && settings.Animations && !s.WelcomePending)
            {
                if (!s.PowerKnown && now >= s.NextPowerCheckAt) CheckPower(p, s);
                if (s.Target == null || p.Link.Broken) return;
                if (MayAnimate(p, s))
                {
                    if (s.Playing == null) StartAway(p, s);
                    if (s.Playing != null)
                    {
                        PlayStep(p, s);
                        return;
                    }
                }
                if (s.Target == null || p.Link.Broken) return;
            }
            // Away animations this keyboard may no longer play.
            if (s.Playing != null) EndAnimation(p, s, NoAnimationWhy(s));

            // A keyboard that does not play the away animations follows the usual pause rules.
            if (pausedNow || (show == Show.Away && cause != PauseCause.None))
            {
                s.Lit = false;
                // A light test whose end the keyboard has not confirmed must not stay on through the pause.
                if (NeedsRelease(p, s)) Release(p, s, "paused");
                return;
            }

            if (s.WelcomePending)
            {
                // Neither held nor refreshed until D1 has decided: a hold now would come before the arrival.
                s.NextPulseAt = Math.Max(s.NextPulseAt, s.WelcomeDecideAt);
                return;
            }

            // The power source decides whether and how often to refresh: ask it first.
            if (!s.PowerKnown && now >= s.NextPowerCheckAt) CheckPower(p, s);
            if (s.Target == null || p.Link.Broken) return;
            bool wanted = Wanted(s);
            if (!wanted) s.Lit = false;
            if (NeedsRelease(p, s) && !HoldWanted(s))
            {
                Release(p, s, BatteryLow(s) ? "the battery is low"
                    : (!wanted ? "this power source is left to the keyboard"
                    : (s.AfterAnimation ? "animation over"
                    : (s.Leftover ? "it was left on"
                    : (settings.SteadyLight ? "this keyboard is refreshed instead" : "steady light was switched off")))));
                // Not confirmed yet: nothing else is sent to this keyboard until it is.
                if (s.Target == null || p.Link.Broken || NeedsRelease(p, s)) return;
            }
            now = HidppLink.NowMs;
            if (wanted && now >= s.NextPulseAt && now >= s.HandsOffUntil)
            {
                int steady = SteadyChoice(p, s);
                if (steady > 0) Hold(p, s);
                else if (steady == 0) Refresh(p, s);
            }
            else if (PowerCheckDue(s, now)) CheckPower(p, s);
        }

        // How long the engine can sleep before something is due.
        private int NextWaitMs(double nextScan)
        {
            if (keepAwakeNow)
            {
                // A player handed the engine back between two reads: it must be back within some 20 ms.
                keepAwakeNow = false;
                return 0;
            }
            double due = Math.Min(nextScan, nextStatsAt);
            PauseCause cause = Cause;
            bool pausedNow = PausedNow(cause);
            // In the away animations, a keyboard that does not play them follows the usual pause rules.
            bool awayPause = show == Show.Away && cause != PauseCause.None;
            foreach (Port p in ports)
            {
                foreach (Slot s in p.Slots)
                {
                    if (s.Target != null && s.WelcomePending) due = Math.Min(due, s.WelcomeDecideAt);
                    if (s.Target != null && s.Welcome != Welcome.None && s.Playing == null && !displayOff && !paused && !asleep) due = Math.Min(due, s.WelcomeRetryAt);
                    if (s.Target == null) due = Math.Min(due, s.NextProbeAt);
                    else if (s.Playing != null) due = Math.Min(due, s.NextPulseAt);   // also while paused
                    else if (!pausedNow && !awayPause && !s.WelcomePending)     // a pending one waits for WelcomeDecideAt alone
                    {
                        double next = Math.Max(s.NextPulseAt, s.HandsOffUntil);
                        if (!Wanted(s)) due = Math.Min(due, s.NextPowerCheckAt);
                        else if (s.Holding) due = Math.Min(due, next);     // a hold asks for the power source itself
                        else if (s.NextPowerCheckAt < next - PowerCheckRoomMs) due = Math.Min(due, s.NextPowerCheckAt);
                        else due = Math.Min(due, next);
                    }
                }
            }
            double wait = due - HidppLink.NowMs;
            if (wait < 10) wait = 10;
            if (wait > 1000) wait = 1000;   // also the longest a notification waits to be read
            return (int)wait;
        }

        private bool PausedNow()
        {
            return PausedNow(Cause);
        }

        // Dark pauses every keyboard; the away animations pause none of them as a whole (see Tend).
        private bool PausedNow(PauseCause cause)
        {
            Show now = show;
            return now == Show.Dark || (now == Show.Normal && cause != PauseCause.None);
        }

        private static string PauseText(PauseCause cause)
        {
            switch (cause)
            {
                case PauseCause.Sleep: return "paused: the PC is going to sleep";
                case PauseCause.DisplayOff: return "paused: the display is off";
                case PauseCause.Locked: return "paused: Windows is locked";
                case PauseCause.Idle: return "paused: no input on this PC";
                default: return "paused";
            }
        }

        private bool RefreshDueWithin(double ms)
        {
            if (PausedNow()) return false;
            double limit = HidppLink.NowMs + ms;
            foreach (Port p in ports)
            {
                foreach (Slot s in p.Slots)
                {
                    // A hold or an animation that is a moment late does no harm: only a refresh has to be on time.
                    if (s.Target != null && !s.Holding && s.Playing == null && Wanted(s) && s.NextPulseAt <= limit) return true;
                }
            }
            return false;
        }

        // ---- finding keyboards ------------------------------------------------------------

        private void Scan(bool forced)
        {
            HidCollection[] found = HidFinder.Find();
            Dictionary<string, List<HidCollection>> groups = new Dictionary<string, List<HidCollection>>();
            foreach (HidCollection c in found)
            {
                if (!c.CanShort && !c.CanLong) continue;
                List<HidCollection> list;
                if (!groups.TryGetValue(c.Interface, out list))
                {
                    list = new List<HidCollection>();
                    groups[c.Interface] = list;
                }
                list.Add(c);
            }

            foreach (Port p in ports.ToArray())
            {
                if (!groups.ContainsKey(p.Interface)) Drop(p, "disconnected");
            }

            double now = HidppLink.NowMs;
            NoteListings(groups.Keys, now);
            if (forced)
            {
                // Something was plugged in, or the PC woke up: forget what was ruled out and look again.
                ignored.Clear();
                foreach (Port p in ports)
                {
                    foreach (Slot s in p.Slots)
                    {
                        if (s.Target != null) continue;
                        s.NextProbeAt = 0;
                        s.OfflineSince = -1;
                    }
                }
            }

            foreach (KeyValuePair<string, List<HidCollection>> g in groups)
            {
                if (FindPort(g.Key) != null) continue;
                double until;
                if (ignored.TryGetValue(g.Key, out until))
                {
                    if (now < until) continue;
                    ignored.Remove(g.Key);
                }
                HidppLink link = HidppLink.Open(g.Value.ToArray());
                if (link == null)
                {
                    ignored[g.Key] = now + 60000;   // cannot be opened: try again in a minute
                    continue;
                }
                Port port = new Port();
                port.Interface = g.Key;
                port.Link = link;
                link.Notified = WakeForNotification;    // an Easy-Switch press is answered at once, not at the next round
                if (link.UsagePage == 0xFF43)
                {
                    port.Slots.Add(NewSlot(0xFF));
                }
                else
                {
                    for (int d = 1; d <= 6; d++) port.Slots.Add(NewSlot(d));
                    port.Slots.Add(NewSlot(0xFF));
                }
                ports.Add(port);
            }

            // Forget ruled-out interfaces that no longer exist, so the list cannot grow forever.
            List<string> stale = new List<string>();
            foreach (string key in ignored.Keys)
            {
                if (!groups.ContainsKey(key)) stale.Add(key);
            }
            foreach (string key in stale) ignored.Remove(key);
        }

        // Records when the scan first listed each interface, for D1's rule on Logi Flow: the mouse and the keyboard
        // are listed together when Flow moves them. What was there at the engine's first scan did not connect while
        // the engine looked, so its time is unknown.
        private void NoteListings(ICollection<string> keys, double now)
        {
            foreach (string key in keys)
            {
                if (listedAt.ContainsKey(key)) continue;
                if (!scannedOnce)
                {
                    listedAt[key] = double.NegativeInfinity;
                    continue;
                }
                listedAt[key] = now;
                listings.Add(new KeyValuePair<string, double>(key, now));
            }
            List<string> gone = new List<string>();
            foreach (string key in listedAt.Keys)
            {
                if (!keys.Contains(key)) gone.Add(key);
            }
            foreach (string key in gone) listedAt.Remove(key);
            listings.RemoveAll(delegate(KeyValuePair<string, double> e) { return now - e.Value > ListingsKeptMs; });
            scannedOnce = true;
            lastScanAt = now;
        }

        private void WakeForNotification()
        {
            wake.Set();
        }

        private static Slot NewSlot(int device)
        {
            Slot s = new Slot();
            s.Device = device;
            return s;
        }

        private Port FindPort(string iface)
        {
            foreach (Port p in ports)
            {
                if (p.Interface == iface) return p;
            }
            return null;
        }

        private void ProbeSlot(Port p, Slot s)
        {
            // An idle Bluetooth keyboard listens about twice a second, so its answer can take longer than
            // one wait. The second try is still in time for it. A receiver answers for its slots at once.
            int error;
            BacklightTarget t = BacklightTarget.Probe(p.Link, s.Device, 500, p.Link.UsagePage == 0xFF43 ? 2 : 1, out error);
            double now = HidppLink.NowMs;
            if (t != null)
            {
                double goneFor = s.GoneSince >= 0 ? now - s.GoneSince : -1;
                bool foundBefore = s.EverFound;
                s.EverFound = true;
                s.GoneSince = -1;
                s.Target = t;
                s.State = SlotState.Keyboard;
                s.OfflineSince = -1;
                s.Config = null;
                s.PowerKnown = false;
                s.External = false;
                s.Failures = 0;
                s.Measured = false;
                s.OffLatency = 0;
                s.OffSampleCount = 0;
                s.TightTroubles = 0;
                s.CleanRun = 0;
                s.GaveUpTight = false;
                s.Careful = StartsCareful(p);
                s.NotRestarted = 0;
                s.ContactFailures = 0;
                s.LastOnAt = -1;
                s.SteadyChecked = false;
                s.SteadyCapable = false;
                s.Holding = false;
                s.ReleaseFailures = 0;
                s.NextReleaseAt = 0;
                s.BatteryPercent = 0;
                s.NextOwnCheckAt = 0;
                s.OwnLightRefused = false;
                s.SwitchKeysChecked = false;
                s.SwitchKeysCapable = false;
                s.OwnLightLogged = false;
                s.KeysLogged = false;
                s.HandsOffUntil = 0;
                ResetAnimation(s);
                s.NextPowerCheckAt = 0;             // first find out whether it is on the cable
                s.NextPulseAt = 0;                  // then refresh right away, if that power source is to be kept lit
                Log(string.Format(CultureInfo.InvariantCulture,
                    "found {0} via {1} (backlight feature version {2})", Label(s), t.Transport, t.Version));
                bool leftOn = LookForLeftovers(p, s);
                // D1: whether this find is a connect (ConnectRule.IsConnect).
                bool handed = handedAway.Remove(Key(p, s));
                double listed;
                if (!listedAt.TryGetValue(p.Interface, out listed)) listed = double.NegativeInfinity;
                bool connect = ConnectRule.IsConnect(p.Link.UsagePage == 0xFF43, double.IsNegativeInfinity(listed), foundBefore, goneFor);
                if (connect && settings.Animations && HidppLink.NowMs - startedAt >= settings.WelcomeGraceSeconds * 1000.0)
                {
                    s.WelcomePending = true;
                    s.ConnectedAt = HidppLink.NowMs;
                    s.WelcomeDecideAt = s.ConnectedAt;
                    s.WelcomeHandedAway = handed;
                    s.WelcomeLeftover = leftOn;
                }
                PublishStatus();
                return;
            }

            // 0x101: a HID++ 1.0 device or the receiver itself. 0x102/0x103: not a valid request for it.
            // 0x108: nothing is paired in this slot.
            bool notAKeyboard = error == BacklightTarget.NoBacklight
                || error == 0x101 || error == 0x102 || error == 0x103 || error == 0x108;
            if (notAKeyboard)
            {
                s.State = SlotState.NotAKeyboard;
                s.OfflineSince = -1;
                if (s.GoneSince < 0) s.GoneSince = now;      // nothing here yet: a keyboard paired later connects
                s.NextProbeAt = now + NotAKeyboardRetryMs;
            }
            else
            {
                // No answer, or the receiver says the device is not reachable: paired but asleep or elsewhere.
                s.State = SlotState.Offline;
                if (s.OfflineSince < 0) s.OfflineSince = now;
                if (s.GoneSince < 0) s.GoneSince = now;
                s.NextProbeAt = now + (now - s.OfflineSince > OfflineSlowAfterMs ? OfflineRetrySlowMs : OfflineRetryMs);
            }
        }

        // A keyboard whose own backlight is switched off comes from a hold that was not ended: this
        // program was stopped hard, or the keyboard went away in the middle of it. A light of the light test
        // can also be left on by another computer: an Easy-Switch visit leaves it lit. Whatever is not held or
        // animated right away is undone by the main loop (see Release). Changing nothing here, apart from the
        // hidden switch, which looking for the light test switches on and off again.
        // Returns whether a light of the light test was left on.
        private bool LookForLeftovers(Port p, Slot s)
        {
            // Easy-Switch keys left with this program would do nothing until the keyboard is switched off
            // and on, and a hold that is ended switches the own backlight on before it gives the keys
            // back. So for someone who uses steady light the keys are asked about on every keyboard found,
            // whatever its own backlight says, and so for someone who uses animations: the away animations take the
            // keys too. Asking needs no hidden feature.
            if (settings.SteadyLight || settings.Animations) Mark(p, s, Open.Keys);
            bool leftOn = false;
            // The light test only for someone who uses steady light or animations: the others never had it touched.
            if (settings.SteadyLight || settings.Animations)
            {
                // Looking switches the hidden features on: marked first, so that a keyboard that stops answering
                // in the middle is put right when it is seen again.
                Mark(p, s, Open.Test);
                string why;
                int found = s.Target.LookForLeftover(out leftOn, out why);
                if (found >= 0)
                {
                    s.SteadyChecked = true;
                    s.SteadyCapable = found == 1;
                    LogLightTestFound(s, why);
                }
                if (leftOn)
                {
                    s.Leftover = true;
                    Log(Label(s) + ": a light of the light test was left on, by another computer or an earlier run. It is switched off unless the light is held or animated.");
                }
                else if (found >= 0)
                {
                    Unmark(p, s, Open.Test);        // read back: nothing on, the hidden switch off
                }
            }
            int error;
            byte[] config = s.Target.GetConfig(500, 2, out error);
            if (config == null || config.Length < 3) return leftOn;    // asked again at the first refresh or hold
            s.Config = config;
            if (config[0] != 0) return leftOn;
            Mark(p, s, Open.OwnLight | Open.Keys);
            // The light test only for someone who uses steady light: looking for it switches the hidden
            // features on, and the others never had it touched.
            if (settings.SteadyLight) Mark(p, s, Open.Test);
            Log(Label(s) + ": its own backlight is switched off, as a hold that was not ended leaves it. It is switched back on unless the light is held.");
            return leftOn;
        }

        private bool StartsCareful(Port p)
        {
            string mode = (settings.Mode ?? "auto").Trim().ToLowerInvariant();
            if (mode == "careful") return true;
            if (mode == "tight") return false;
            return p.Link.UsagePage != 0xFF43;      // auto: tight over Bluetooth, careful through a receiver
        }

        // A link with nothing on it that could ever be a backlit keyboard is closed again.
        private void CloseIfUseless(Port p)
        {
            foreach (Slot s in p.Slots)
            {
                if (s.State != SlotState.NotAKeyboard) return;
            }
            ignored[p.Interface] = HidppLink.NowMs + IgnoreInterfaceMs;
            Drop(p, null);
        }

        private void Drop(Port p, string why)
        {
            bool had = false;
            foreach (Slot s in p.Slots)
            {
                if (s.Target == null) continue;
                had = true;
                if (why != null) Log(Label(s) + " " + why + " (" + s.Target.Transport + ")");
            }
            ports.Remove(p);
            try { p.Link.Dispose(); } catch { }
            if (had) PublishStatus();
        }

        private void Forget(Slot s)
        {
            s.Target = null;
            s.Holding = false;
            s.SteadyChecked = false;
            s.SteadyCapable = false;
            ResetAnimation(s);
            s.State = SlotState.Offline;
            s.OfflineSince = HidppLink.NowMs;
            if (s.GoneSince < 0) s.GoneSince = HidppLink.NowMs;
            s.NextProbeAt = HidppLink.NowMs + 1000;
        }

        // ---- keeping the light on ---------------------------------------------------------

        private static bool OnCable(Slot s)
        {
            return s.PowerKnown && s.External;
        }

        // Whether this keyboard is to be kept lit right now. One that cannot tell its power source counts as on battery.
        private bool Wanted(Slot s)
        {
            if (BatteryLow(s)) return false;
            return OnCable(s) ? settings.KeepLitOnCable : settings.KeepLitOnBattery;
        }

        // A keyboard switches its backlight off by itself when its battery is nearly empty. The light
        // test is not part of that, so the engine lets go in time: typing matters more than light.
        private bool BatteryLow(Slot s)
        {
            return settings.SteadyLight && s.SteadyCapable && !OnCable(s)
                && s.BatteryPercent > 0 && s.BatteryPercent <= settings.LowBatteryPercent;
        }

        private double IntervalMs(Slot s)
        {
            return (OnCable(s) ? settings.PoweredIntervalSeconds : settings.BatteryIntervalSeconds) * 1000.0;
        }

        // A power check on its own is only started when it cannot delay a refresh. Otherwise it
        // rides along with the next refresh, when the link is awake and it takes a moment.
        private bool PowerCheckDue(Slot s, double now)
        {
            if (now < s.NextPowerCheckAt) return false;
            return !Wanted(s) || s.NextPulseAt - now > PowerCheckRoomMs;
        }

        // Whether this keyboard is to be held lit with the factory light test right now.
        private bool HoldWanted(Slot s)
        {
            return Wanted(s) && settings.SteadyLight && (s.SteadyCapable || !s.SteadyChecked);
        }

        private string Plan(Slot s)
        {
            if (BatteryLow(s)) return "battery low, leaving the backlight to the keyboard";
            if (!Wanted(s)) return "leaving the backlight to the keyboard";
            if (HoldWanted(s)) return "holding the light on";
            return string.Format(CultureInfo.InvariantCulture, "refreshing every {0:0.#} s", IntervalMs(s) / 1000.0);
        }

        // ---- steady light: holding the light with the factory light test -------------------

        // 1 = hold the light with the factory light test, 0 = refresh as usual, -1 = not now, ask again
        private int SteadyChoice(Port p, Slot s)
        {
            if (!settings.SteadyLight) return 0;
            if (AskLightTest(p, s) < 0) return -1;
            if (!s.SteadyCapable) return 0;
            return BatteryLow(s) ? -1 : 1;      // battery low: the next round finds this keyboard not wanted
        }

        // Whether this keyboard has the factory light test: 1 = yes, 0 = no, -1 = no answer, ask again.
        // Asked once per keyboard found; steady light and the animations both need it.
        private int AskLightTest(Port p, Slot s)
        {
            if (s.SteadyChecked) return s.SteadyCapable ? 1 : 0;
            string why;
            Mark(p, s, Open.Test);          // looking for the test already switches the hidden features on
            int found = s.Target.FindLightTest(out why);
            if (found < 0)
            {
                Trouble(p, s, "no answer about the factory light test", HidppLink.ErrTimeout);
                return -1;
            }
            if (found == 0) Unmark(p, s, Open.Test);
            s.SteadyChecked = true;
            s.SteadyCapable = found == 1;
            LogLightTestFound(s, why);
            return found;
        }

        private void LogLightTestFound(Slot s, string why)
        {
            if (settings.SteadyLight)
            {
                Log(Label(s) + (s.SteadyCapable
                    ? ": has the factory light test, so its light can be held steadily"
                    : ": steady light is not possible (" + why + "), refreshing instead"));
            }
            else
            {
                Log(Label(s) + (s.SteadyCapable
                    ? ": has the factory light test, so it can play animations"
                    : ": animations are not possible (" + why + ")"));
            }
            if (settings.Verbose && s.Target.LightTestFound != null)
            {
                Log(Label(s) + ": it came with " + s.Target.LightTestFound);
            }
        }

        // Keeps the light on through the factory light test. The first command switches the light on.
        // Then the keyboard's own backlight is switched off, so that its timer has nothing to switch off
        // at the end of a typing pause, and the Easy-Switch keys come to this program (see the notes in
        // BacklightTarget). Each repeat changes nothing while the light is on, and brings it back if it
        // went out anyway. Every OwnCheckEveryMs, and whenever the keyboard turns out to have forgotten
        // the hidden switch, the own backlight and the keys are looked at again: the keyboard may have
        // been switched off and on, and another program may have changed them back.
        private void Hold(Port p, Slot s)
        {
            BacklightTarget t = s.Target;
            int error;
            bool starting = !s.Holding;
            if (settings.Animations)
            {
                // Right after an animation the backlight may have just come on: no new switch-on too soon after it.
                double earliest = s.Guard.EarliestSend(BacklightOnly, HidppLink.NowMs);
                if (earliest > HidppLink.NowMs)
                {
                    s.NextPulseAt = earliest;
                    return;
                }
            }
            Mark(p, s, Open.Test);
            if (!t.LightTestHold(out error))
            {
                if (t.LetGo) return;        // the PC goes to sleep: the next round hands the light back
                if (BacklightTarget.Refused(error))
                {
                    // The keyboard answered, with a refusal. Asking again would not change that.
                    // The main loop ends what was switched on and refreshes this keyboard from now on.
                    Log(string.Format(CultureInfo.InvariantCulture,
                        "{0}: the keyboard refused the light test command (error {1}), refreshing instead", Label(s), error));
                    s.SteadyCapable = false;
                    s.Holding = false;
                    s.NextPulseAt = 0;
                    PublishStatus();
                    return;
                }
                Trouble(p, s, "the keyboard did not confirm the light test command", error);
                return;
            }
            bool rearmed = t.Rearmed;
            double now = HidppLink.NowMs;
            s.Guard.Sent(BacklightOnly, now);
            s.Lit = true;
            s.AfterAnimation = false;
            s.Leftover = false;
            s.Failures = 0;
            s.HoldCommands++;
            s.LastOk = DateTime.Now;
            if (starting)
            {
                s.Holding = true;
                Log(Label(s) + ": holding the light on with the factory light test");
                PublishStatus();
            }
            else if (settings.Verbose && s.HoldCommands % 300 == 0)
            {
                Log(string.Format(CultureInfo.InvariantCulture, "{0}: still holding the light, {1} commands confirmed", Label(s), s.HoldCommands));
            }
            if (rearmed && !starting)
            {
                Log(Label(s) + ": the keyboard had forgotten the hold (switched off and on, or back from another computer), holding it again");
            }
            if (starting) s.ReleaseDone.Clear();
            if (starting || rearmed || now >= s.NextOwnCheckAt)
            {
                // At the start, after the keyboard forgot the hold, and after the settings changed,
                // changes are expected. Otherwise a change means that another program was at work.
                bool expected = starting || rearmed || s.ExpectChanges;
                s.ExpectChanges = false;
                s.NextOwnCheckAt = now + OwnCheckEveryMs;
                KeepOwnLightOff(p, s, expected);
                if (s.Target == null || p.Link.Broken) return;
                TakeSwitchKeys(p, s, expected);
                if (s.Target == null || p.Link.Broken) return;
                now = HidppLink.NowMs;
            }
            s.NextPulseAt = now + settings.SteadyRepeatSeconds * 1000.0;
            if (now >= s.NextPowerCheckAt) CheckPower(p, s);
        }

        // The keyboard's own backlight stays off while the light is held, see Hold.
        private void KeepOwnLightOff(Port p, Slot s, bool expected)
        {
            if (s.OwnLightRefused) return;
            BacklightTarget t = s.Target;
            bool changed;
            int error;
            Mark(p, s, Open.OwnLight);
            // The own backlight going off may take the light down for a moment: the light test command
            // right after the write brings it straight back. During an animation that is the frame that shows.
            Action relight = delegate
            {
                int ignored;
                byte[] frame = s.Playing != null ? s.FrameShown : null;
                if (frame != null) t.LightTestShow(frame, out ignored);
                else t.LightTestHold(out ignored);
            };
            if (!t.SetOwnLight(false, relight, out changed, out error))
            {
                s.NextOwnCheckAt = HidppLink.NowMs + 1000;     // no answer: again soon
                return;
            }
            if (error != 0)
            {
                s.OwnLightRefused = true;
                if (!t.OwnLightOff) Unmark(p, s, Open.OwnLight);
                Log(string.Format(CultureInfo.InvariantCulture,
                    "{0}: the keyboard refused to switch its own backlight off (error {1}), so the light may dip after typing pauses", Label(s), error));
                return;
            }
            if (!changed) return;
            if (expected)
            {
                if (!s.OwnLightLogged || settings.Verbose)
                {
                    s.OwnLightLogged = true;
                    Log(Label(s) + ": its own backlight is off while the light is held, so that its timer has nothing to switch off");
                }
                return;
            }
            s.OwnLightChanges++;
            if (s.OwnLightChanges <= ChangesLogged)
            {
                Log(Label(s) + ": something switched its own backlight on again during the hold, switched it off"
                    + (s.OwnLightChanges == ChangesLogged ? " (counted from now on, not logged)" : ""));
            }
        }

        // The Easy-Switch keys come to this program while the light is held, see BacklightTarget.
        // Whether the Easy-Switch keys can come to this program: 1 = yes, 0 = no, -1 = no answer, ask again.
        // Asked once per keyboard found; the keys and the arrival's light both need it.
        private int AskEasySwitch(Slot s)
        {
            if (s.SwitchKeysChecked) return s.SwitchKeysCapable ? 1 : 0;
            string why;
            int found = s.Target.FindEasySwitch(out why);
            if (found < 0) return -1;
            s.SwitchKeysChecked = true;
            s.SwitchKeysCapable = found == 1;
            if (!s.SwitchKeysCapable && settings.HandleEasySwitchKeys)
            {
                Log(Label(s) + ": its Easy-Switch keys stay with the keyboard (" + why
                    + "). If it changes computers while the light is held, the light stays on over there.");
            }
            return found;
        }

        private void TakeSwitchKeys(Port p, Slot s, bool expected)
        {
            BacklightTarget t = s.Target;
            int error;
            bool changed;
            if (!settings.HandleEasySwitchKeys)
            {
                // Keys left with this program by an earlier run that handled them go back at once.
                if (t.SwitchKeysDiverted || IsOpen(p, s, Open.Keys))
                {
                    if (!GiveSwitchKeysBack(p, s, out changed, out error))
                    {
                        s.NextOwnCheckAt = HidppLink.NowMs + 1000;
                        return;
                    }
                    if (changed) Log(Label(s) + ": its Easy-Switch keys are back with the keyboard, as the settings say");
                    PublishStatus();
                }
                return;
            }
            int able = AskEasySwitch(s);
            if (able < 0)
            {
                s.NextOwnCheckAt = HidppLink.NowMs + 1000;
                return;
            }
            if (able == 0) return;
            Mark(p, s, Open.Keys);
            if (!t.DivertSwitchKeys(true, out changed, out error))
            {
                s.NextOwnCheckAt = HidppLink.NowMs + 1000;
                return;
            }
            if (error != 0)
            {
                s.SwitchKeysCapable = false;
                int ignored;
                if (t.DivertSwitchKeys(false, out changed, out ignored) && !t.SwitchKeysDiverted) Unmark(p, s, Open.Keys);
                Log(string.Format(CultureInfo.InvariantCulture,
                    "{0}: the keyboard refused to hand over its Easy-Switch keys (error {1}), they stay with the keyboard", Label(s), error));
                PublishStatus();
                return;
            }
            if (!changed) return;
            PublishStatus();
            if (expected)
            {
                if (!s.KeysLogged || settings.Verbose)
                {
                    s.KeysLogged = true;
                    Log(Label(s) + ": its Easy-Switch keys come to this app while the light is held");
                }
                return;
            }
            s.SwitchKeysChanges++;
            if (s.SwitchKeysChanges <= ChangesLogged)
            {
                Log(Label(s) + ": something gave the Easy-Switch keys back to the keyboard during the hold, took them again"
                    + (s.SwitchKeysChanges == ChangesLogged ? " (counted from now on, not logged)" : ""));
            }
        }

        // An Easy-Switch key was pressed while the keys were with this program. The light is handed back
        // and the keys given back first, so that the keyboard arrives over there as it would without
        // this program. Then it is told to change over, as the key would have done.
        private void EasySwitch(Port p, Slot s, int host)
        {
            BacklightTarget t = s.Target;
            s.SwitchPresses++;
            Log(string.Format(CultureInfo.InvariantCulture,
                "{0}: Easy-Switch key {1} pressed, handing the light back and changing over to computer {1}", Label(s), host + 1));
            s.HandsOffUntil = HidppLink.NowMs + HandsOffMs;
            for (int i = 0; i < 2 && s.Target != null && !p.Link.Broken && NeedsRelease(p, s); i++)
            {
                s.NextReleaseAt = 0;
                Release(p, s, "Easy-Switch key " + (host + 1));
            }
            if (p.Link.Broken) return;
            int error;
            bool changed;
            // Whatever did not work above, the keys have to work over there.
            if (t.SwitchKeysDiverted) t.DivertSwitchKeys(false, out changed, out error);
            if (!t.SwitchHost(host))
            {
                Log(Label(s) + ": could not tell the keyboard to change computers. Pressing the key again works: it is the keyboard's own again for a few seconds.");
            }
            else
            {
                handedAway.Add(Key(p, s));      // D1: when it is found again, it arrives
            }
            s.NextPulseAt = s.HandsOffUntil;
            PublishStatus();
        }

        // ---- animations ---------------------------------------------------------------------
        //
        // The animations play frames of the light map through the factory light test (see Animations.cs and
        // BacklightTarget.LightTestShow). The away rules decide, once a round and for the whole PC, whether the
        // away animations play, whether the light goes dark until somebody is back, and when the goodbye plays.
        // Each keyboard then plays what it may: one that may not animate follows the usual rules.

        // The away rules, once a round, before the pause rules: they decide whether the pause applies at all.
        private void UpdateShow()
        {
            ShowFacts f = new ShowFacts();
            f.NowMs = HidppLink.NowMs;
            LASTINPUTINFO info = new LASTINPUTINFO();
            info.cbSize = (uint)Marshal.SizeOf(typeof(LASTINPUTINFO));
            if (GetLastInputInfo(ref info))
            {
                lastInputTick = unchecked((int)info.dwTime);
                f.IdleMs = unchecked((uint)Environment.TickCount - info.dwTime);
            }
            f.LastInputTick = lastInputTick;
            f.Locked = locked;
            f.DisplayOff = displayOff;
            f.Paused = paused;
            f.Asleep = asleep;
            f.SleepSoon = sleepSoon;
            f.DisplaySoon = displaySoon;
            f.StandbyAtDisplayOff = standbyAtDisplayOff;
            long woke = Interlocked.Read(ref wokeAtMs);
            f.SecondsSinceWake = woke == long.MinValue ? -1 : Math.Max(0, (f.NowMs - woke) / 1000.0);
            away.Next(f);
            Show next = away.Show;

            // Who shows light now, before the away animations end: the goodbye plays on those.
            List<KeyValuePair<Port, Slot>> goodbye = null;
            if (away.GoodbyeNow)
            {
                goodbye = new List<KeyValuePair<Port, Slot>>();
                foreach (Port p in ports)
                {
                    foreach (Slot s in p.Slots)
                    {
                        if (s.Target != null && (s.Playing != null || s.Holding || s.Lit)) goodbye.Add(new KeyValuePair<Port, Slot>(p, s));
                    }
                }
            }

            if (away.Changed)
            {
                if (next == Show.Away)
                {
                    awayWhy = away.Why;
                    Log("away animations: on (" + away.Why + ")");
                }
                else if (next == Show.Dark) Log("away animations: over, the light goes until somebody is back (" + away.Why + ")");
                else Log("away animations: off (" + away.Why + ")");
            }
            show = next;
            if (away.Changed && next != Show.Away)
            {
                foreach (Port p in ports)
                {
                    foreach (Slot s in p.Slots)
                    {
                        if (s.Target != null && s.Playing != null && s.Playing.Loops) EndAnimation(p, s, away.Why);
                    }
                }
            }

            if (goodbye == null) return;
            foreach (KeyValuePair<Port, Slot> g in goodbye)
            {
                Port p = g.Key;
                Slot s = g.Value;
                if (s.Target == null || p.Link.Broken || PlaysShort(s)) continue;
                if (!MayAnimate(p, s)) continue;
                if (s.Playing != null) EndAnimation(p, s, away.Why);
                StartAnimation(s, AnimationLibrary.Goodbye, "goodbye", away.Why);
            }
        }

        private static bool PlaysShort(Slot s)
        {
            return s.Target != null && s.Playing != null && !s.Playing.Loops;
        }

        // Whether this keyboard may play an animation now. Asks the keyboard for its light test if that was never asked.
        private bool MayAnimate(Port p, Slot s)
        {
            if (!settings.Animations || !Wanted(s)) return false;
            if (AnimationBatteryLow(s)) return false;
            if (HidppLink.NowMs < s.HandsOffUntil) return false;
            return AskLightTest(p, s) == 1;
        }

        // On battery the animations stop where steady light would: typing matters more than light.
        private bool AnimationBatteryLow(Slot s)
        {
            return !OnCable(s) && s.BatteryPercent >= 1 && s.BatteryPercent <= settings.LowBatteryPercent;
        }

        // Why a keyboard stops the away animations while they go on elsewhere.
        private string NoAnimationWhy(Slot s)
        {
            if (!settings.Animations) return "animations switched off";
            if (show != Show.Away) return "the away animations are over";
            if (BatteryLow(s) || AnimationBatteryLow(s)) return "the battery is low";
            if (!Wanted(s)) return "this power source is left to the keyboard";
            if (HidppLink.NowMs < s.HandsOffUntil) return "the keyboard is on its way to another computer";
            if (s.SteadyChecked && !s.SteadyCapable) return "the keyboard has no light test";
            return "the keyboard did not answer";
        }

        private void StartAway(Port p, Slot s)
        {
            Animation a = AwayPattern(s, false);
            if (a == null) return;      // no away animation chosen
            StartAnimation(s, a, "away", awayWhy);
            if (settings.Verbose) Log(Label(s) + ": animation away now " + a.Name);
        }

        // The pattern of the away animations: the one chosen, or for the cycle the current one, or the next
        // once the cycle time is over. Null when none is chosen.
        private Animation AwayPattern(Slot s, bool cycleOver)
        {
            string name = (settings.AwayAnimation ?? "cycle").Trim();
            if (!string.Equals(name, "cycle", StringComparison.OrdinalIgnoreCase)) return AnimationLibrary.Find(name);
            Animation[] list = AnimationLibrary.Away;
            int i = s.Playing != null && s.Playing.Loops ? Array.IndexOf(list, s.Playing) : -1;
            if (i < 0) return list[0];
            return cycleOver ? list[(i + 1) % list.Length] : list[i];
        }

        private void StartAnimation(Slot s, Animation a, string name, string why)
        {
            s.Playing = a;
            s.PlayingName = name;
            s.PlayStartAt = HidppLink.NowMs;
            s.FrameStep = -1;
            s.FirstFrame = true;
            s.FrameShown = null;
            s.NextRepeatAt = 0;
            s.NextPulseAt = 0;
            s.ShownAt = 0;
            s.PlayAskedAt = HidppLink.NowMs;
            s.FirstAnswerMs = 0;
            s.PlayFrames = 0;
            s.PlaySkipped = 0;
            s.PlayLate = 0;
            s.PlayReads = 0;
            s.PlaySlowestReadMs = 0;
            s.PlaySlowestFrameMs = 0;
            s.PlayLatestMs = 0;
            s.RadioAwake = false;
            Log(Label(s) + ": animation " + name + " started (" + why + ")");
            PublishStatus();
        }

        // The player. The keyboard's radio dozes off some 20 ms after an exchange and then takes 0.35 to 1.4 s to hear
        // the next command (findings, "Frame timing"). So while an animation plays, reads of the light test's state
        // keep it awake between the frames; each frame goes out one exchange before its time, by a clock that starts
        // at the answer to the first frame; a frame whose time has passed is skipped, never sent late in a hurry; no
        // frame shows for less than FlashRule.MinFrameMs, and the flash guard keeps the switch-ons apart. One command
        // at a time, each waiting for its answer. The player keeps the engine for SliceMs at most, or until something
        // else needs it; the main loop then calls it again at once.
        private const double LeadMs = 40;           // a frame goes out this long before its time, so that it lands on time
        private const double KeepStopMs = 10;       // no read is started this close to a send
        private const double SliceMs = 250;         // the longest the player keeps the engine at a time
        private const double LateMs = 50;           // a frame answered later than this after its time counts as late
        private const double AwakeAnswerMs = 100;   // a read answered this fast: the radio is awake
        private const double WakeTryMs = 2000;      // the longest the player tries to wake the radio before a first frame
        private const int FirstFrameWaitMs = 1600;  // a first frame waits this long for its answer before it is sent again
        private const int ReadWaitMs = 700;         // a read waits this long for its answer
        private const double PlayPowerRoomMs = 100;    // a power check between two frames needs this much room

        // Plays the animation: the frame that is due goes out, the one that shows is repeated, a short animation ends
        // at its end, and in between the radio is kept awake.
        private void PlayStep(Port p, Slot s)
        {
            double sliceEnd = HidppLink.NowMs + SliceMs;
            double actAt = 0;       // a time on the clock the player was let to act at, a few ms early
            while (true)
            {
                if (stopping || p.Link.Broken || s.Target == null || s.Playing == null) return;
                if (s.FirstFrame && !s.RadioAwake)
                {
                    if (!WakeRadio(p, s)) return;
                    s.RadioAwake = true;
                }

                double now = HidppLink.NowMs;
                double clock = Math.Max(now, actAt);
                Animation a = s.Playing;
                // Where on the animation's clock the frame sent now lands. The first frame starts the clock.
                double at = s.FirstFrame ? 0 : clock - s.PlayStartAt + LeadMs;
                if (!s.FirstFrame && a.Loops && a.LengthMs > 0 && at >= a.LengthMs)
                {
                    // At the end of a loop the away animations may change their pattern.
                    double boundary = Math.Floor(at / a.LengthMs) * a.LengthMs;
                    Animation next = AwayPattern(s, boundary >= settings.AwayCycleSeconds * 1000.0);
                    if (next == null)
                    {
                        EndAnimation(p, s, "no away animation chosen");
                        return;
                    }
                    if (next != a)
                    {
                        s.Playing = next;
                        s.PlayStartAt += boundary;
                        if (clock - s.PlayStartAt + LeadMs >= next.LengthMs) s.PlayStartAt = clock + LeadMs;   // far behind: start it now
                        s.FrameStep = -1;
                        a = next;
                        at = clock - s.PlayStartAt + LeadMs;
                        if (settings.Verbose) Log(Label(s) + ": animation away now " + a.Name);
                    }
                }
                int i = a.FrameAt(at);
                bool last = false;
                if (i < 0)
                {
                    // Past the last frame's time: it shows to the end, which comes on time, not a lead early.
                    i = a.FrameAt(clock - s.PlayStartAt);
                    last = true;
                }
                if (i < 0)
                {
                    EndAnimation(p, s, "played to its end");
                    return;
                }
                double loops = a.Loops && a.LengthMs > 0 ? Math.Floor(at / a.LengthMs) : 0;
                double frameStart = s.PlayStartAt + loops * a.LengthMs;
                for (int k = 0; k < i; k++) frameStart += Math.Max(0, a.Frames[k].Ms);
                double frameEnd = frameStart + Math.Max(0, a.Frames[i].Ms);
                if (!a.Loops && i == a.Frames.Length - 1) last = true;
                long step = (long)loops * a.Frames.Length + i;

                bool newFrame = step != s.FrameStep;
                double nextFrameAt = last ? frameEnd : frameEnd - LeadMs;
                double nextAt = newFrame ? nextFrameAt : Math.Min(nextFrameAt, s.NextRepeatAt);
                bool hard = false;
                if (newFrame || clock >= s.NextRepeatAt)
                {
                    byte[] lights = a.Frames[i].ToBytes();
                    double earliest = s.Guard.EarliestSend(lights, now);
                    if (newFrame && s.FrameStep >= 0) earliest = Math.Max(earliest, s.ShownAt + FlashRule.MinFrameMs);
                    if (earliest <= now)
                    {
                        if (!SendFrame(p, s, i, step, lights, frameStart, newFrame)) return;
                        actAt = 0;
                        continue;
                    }
                    // Too soon after the last switch-on or the last frame: wait for it, or let this frame go if its
                    // time runs out first. A first frame is always waited for.
                    if (s.FirstFrame || earliest < nextAt)
                    {
                        nextAt = earliest;
                        hard = true;
                    }
                }
                if (!KeepAwake(p, s, nextAt, hard, sliceEnd)) return;
                actAt = nextAt + 1;     // just past it, so that the frame due then is taken
            }
        }

        // Sends one frame and keeps the books. False when the animation or the keyboard is gone.
        private bool SendFrame(Port p, Slot s, int i, long step, byte[] lights, double planned, bool newFrame)
        {
            BacklightTarget t = s.Target;
            bool first = s.FirstFrame;
            int error;
            Mark(p, s, Open.Test);
            double sentAt = HidppLink.NowMs;
            if (!t.LightTestShow(lights, first ? FirstFrameWaitMs : ReadWaitMs, out error))
            {
                if (t.LetGo) return false;  // the PC goes to sleep: the next round ends the animation
                if (BacklightTarget.Refused(error))
                {
                    Log(string.Format(CultureInfo.InvariantCulture,
                        "{0}: the keyboard refused the light test command (error {1}), so it plays no animations", Label(s), error));
                    s.SteadyCapable = false;
                    EndAnimation(p, s, "the keyboard refused the light test");
                    return false;
                }
                Trouble(p, s, "the keyboard did not confirm an animation frame", error);
                return false;
            }
            double answeredAt = HidppLink.NowMs;
            bool rearmed = t.Rearmed;
            s.Guard.Sent(lights, answeredAt);
            if (first)
            {
                s.PlayStartAt = answeredAt;         // the clock starts at the answer to the first frame
                s.FirstAnswerMs = answeredAt - s.PlayAskedAt;
            }
            else if (newFrame)
            {
                s.PlayFrames++;
                if (s.FrameStep >= 0 && step > s.FrameStep + 1) s.PlaySkipped += (int)(step - s.FrameStep - 1);
                if (answeredAt - planned > LateMs) s.PlayLate++;
                s.PlayLatestMs = Math.Max(s.PlayLatestMs, answeredAt - planned);
                s.PlaySlowestFrameMs = Math.Max(s.PlaySlowestFrameMs, answeredAt - sentAt);
            }
            s.FirstFrame = false;
            s.FrameStep = step;
            s.FrameShown = lights;
            if (newFrame) s.ShownAt = answeredAt;
            s.NextRepeatAt = answeredAt + settings.SteadyRepeatSeconds * 1000.0;
            s.Lit = true;
            s.Failures = 0;
            s.HoldCommands++;
            s.LastOk = DateTime.Now;
            if (first) s.ReleaseDone.Clear();
            if (rearmed && !first)
            {
                Log(Label(s) + ": the keyboard had forgotten the light test (switched off and on, or back from another computer), the animation goes on");
            }
            if (first || rearmed || answeredAt >= s.NextOwnCheckAt)
            {
                bool expected = first || rearmed || s.ExpectChanges;
                s.ExpectChanges = false;
                s.NextOwnCheckAt = answeredAt + OwnCheckEveryMs;
                double before = HidppLink.NowMs;
                OwnLightAndKeysWhilePlaying(p, s, expected);
                if (s.Target == null || p.Link.Broken || s.Playing == null) return false;
                // These exchanges are not in the frame's time: the clock waits for them, so that no frame is skipped
                // or late because of them. The frame that shows shows that much longer.
                s.PlayStartAt += HidppLink.NowMs - before;
            }
            else if (!settings.SteadyLight) OwnLightBackOn(p, s);
            return s.Target != null && !p.Link.Broken && s.Playing != null;
        }

        // Before the first frame of a play the radio is usually in its slow rhythm: reads wake it, until one is
        // answered within AwakeAnswerMs or WakeTryMs have passed. False when the engine is wanted elsewhere first, or
        // the keyboard went away; the main loop calls again.
        private bool WakeRadio(Port p, Slot s)
        {
            double start = HidppLink.NowMs;
            while (true)
            {
                if (stopping || p.Link.Broken || s.Target == null) return false;
                if (WantedElsewhere())
                {
                    HandBack(s);
                    return false;
                }
                double sent = HidppLink.NowMs;
                if (sent - start >= WakeTryMs) return true;
                int error;
                bool answered = s.Target.LightTestPing(ReadWaitMs, out error);
                s.PlayReads++;
                if (answered && HidppLink.NowMs - sent <= AwakeAnswerMs) return true;
                // Only a missing answer is worth another read; anything else is for the frame to find out.
                if (!answered && error != HidppLink.ErrTimeout) return true;
            }
        }

        // Keeps the radio awake until `until`: a read whenever there is room for one before it, a power check when one
        // is due and there is room for it. A time that only the animation's clock sets may be met up to KeepStopMs
        // early; a hold of the flash rule (hard) is waited out to the millisecond. False when the engine is wanted
        // elsewhere, the slice is used up, or the animation or the keyboard is gone.
        private bool KeepAwake(Port p, Slot s, double until, bool hard, double sliceEnd)
        {
            bool reads = true;
            while (true)
            {
                if (stopping || p.Link.Broken || s.Target == null || s.Playing == null) return false;
                double now = HidppLink.NowMs;
                if (now >= until) return true;
                double room = until - now;
                if (room <= KeepStopMs)
                {
                    if (!hard) return true;
                    Thread.Sleep(0);        // the last few milliseconds of a hold
                    continue;
                }
                if (now >= sliceEnd || WantedElsewhere())
                {
                    HandBack(s);
                    return false;
                }
                if (now >= s.NextPowerCheckAt && room >= PlayPowerRoomMs)
                {
                    CheckPower(p, s);       // an exchange too
                    continue;
                }
                if (!reads)
                {
                    Thread.Sleep((int)Math.Min(15, room - KeepStopMs));
                    continue;
                }
                int error;
                double readAt = HidppLink.NowMs;
                bool answered = s.Target.LightTestPing(ReadWaitMs, out error);
                s.PlayReads++;
                if (!s.FirstFrame) s.PlaySlowestReadMs = Math.Max(s.PlaySlowestReadMs, HidppLink.NowMs - readAt);
                // A read that fails at once (a receiver that has lost the keyboard) is not tried again in this slice.
                if (!answered && error != HidppLink.ErrTimeout) reads = false;
            }
        }

        // Something else needs the engine: a pause, a sleep, a notification, a setting, the end.
        private bool WantedElsewhere()
        {
            if (stopping) return true;
            if (!wake.WaitOne(0)) return false;
            wake.Set();             // for the main loop, which runs at once
            return true;
        }

        // Back to the main loop, which calls the player again at once: the radio must not doze.
        private void HandBack(Slot s)
        {
            s.NextPulseAt = HidppLink.NowMs;
            keepAwakeNow = true;
        }

        // How the play went, once it is over: the frames after the first, the ones skipped and the late ones (more than
        // LateMs after their time), and the reads that kept the radio awake.
        private void LogPlayed(Slot s)
        {
            if (s.Playing == null || s.FirstFrame) return;
            Log(string.Format(CultureInfo.InvariantCulture,
                "{0}: animation {1} played: {2} frames, {3} skipped, {4} more than 50 ms late, {5} reads to keep the radio awake, first frame answered after {6:F0} ms; latest frame {7:F0} ms after its time, slowest frame answer {8:F0} ms, slowest read {9:F0} ms",
                Label(s), s.PlayingName, s.PlayFrames, s.PlaySkipped, s.PlayLate, s.PlayReads, s.FirstAnswerMs,
                s.PlayLatestMs, s.PlaySlowestFrameMs, s.PlaySlowestReadMs));
        }

        // With steady light an animation works as a hold: the own backlight off, the Easy-Switch keys here.
        // Without it, the own backlight is the keyboard's, and the keys come here only for the away animations,
        // which may last long enough for someone to change computers.
        private void OwnLightAndKeysWhilePlaying(Port p, Slot s, bool expected)
        {
            if (settings.SteadyLight)
            {
                KeepOwnLightOff(p, s, expected);
                if (s.Target == null || p.Link.Broken) return;
                TakeSwitchKeys(p, s, expected);
                return;
            }
            OwnLightBackOn(p, s);
            if (s.Target == null || p.Link.Broken) return;
            if (s.Playing != null && s.Playing.Loops) TakeSwitchKeys(p, s, expected);
        }

        // An own backlight this program switched off goes back on when steady light is off. No answer: at the next frame.
        private void OwnLightBackOn(Port p, Slot s)
        {
            BacklightTarget t = s.Target;
            if (!t.OwnLightOff && !IsOpen(p, s, Open.OwnLight)) return;
            bool changed;
            int error;
            if (!t.SetOwnLight(true, null, out changed, out error)) return;
            Unmark(p, s, Open.OwnLight);
            if (changed) Log(Label(s) + ": its own backlight is on again, steady light is off");
        }

        // The animation is over. With steady light the hold goes on; without it, the main loop hands the light back
        // ("animation over") and refreshes. After a goodbye the pause decides.
        private void EndAnimation(Port p, Slot s, string why)
        {
            if (s.Playing == null) return;
            Log(Label(s) + ": animation " + s.PlayingName + " ended (" + why + ")");
            LogPlayed(s);
            StopPlaying(s);
            s.AfterAnimation = true;
            s.NextPulseAt = 0;
            PublishStatus();
        }

        private static void StopPlaying(Slot s)
        {
            s.Playing = null;
            s.PlayingName = null;
            s.FrameStep = -1;
            s.FirstFrame = false;
            s.FrameShown = null;
            s.NextRepeatAt = 0;
        }

        private static void ResetAnimation(Slot s)
        {
            StopPlaying(s);
            s.Guard = new FlashGuard();
            s.AfterAnimation = false;
            s.Lit = false;
            s.WelcomePending = false;
            s.Welcome = Welcome.None;
            s.Leftover = false;
        }

        // ---- the welcome when a keyboard connects (D1) ------------------------------------

        // Decides what plays for a keyboard just found. Rule 3 needs the scan to have had its chance to list the
        // mouse, up to 2 s after the keyboard: until then nothing is decided (see Tend).
        private void DecideWelcome(Port p, Slot s, double now)
        {
            long woke = Interlocked.Read(ref wokeAtMs);
            double sinceWake = woke == long.MinValue ? -1 : Math.Max(0, (now - woke) / 1000.0);
            bool settled = s.WelcomeHandedAway || s.WelcomeLeftover
                || (sinceWake >= 0 && sinceWake < ConnectRule.WakeQuietSeconds);
            double listed;
            if (!listedAt.TryGetValue(p.Interface, out listed)) listed = double.NegativeInfinity;
            double toOther = -1;
            if (!settled && !double.IsNegativeInfinity(listed))
            {
                double waitUntil = listed + ConnectRule.TogetherSeconds * 1000.0;
                if (lastScanAt < waitUntil)
                {
                    // Not yet: a scan after the 2 s tells whether the mouse came too.
                    if (now >= waitUntil) scanSoon = true;
                    s.WelcomeDecideAt = Math.Max(waitUntil, now + 50);
                    return;
                }
                toOther = SecondsToOther(p, listed);
            }
            string why;
            Welcome w = ConnectRule.Decide(s.WelcomeHandedAway, s.WelcomeLeftover, sinceWake, toOther, out why);
            s.WelcomePending = false;
            s.WelcomeRetryAt = 0;
            if (w == Welcome.Hello && !settings.HelloAnimation) w = Welcome.None;
            if (w == Welcome.Arrival && !settings.ArrivalAnimation) w = Welcome.None;
            s.Welcome = w;
            if (w != Welcome.None)
            {
                Log(Label(s) + ": connected, " + (w == Welcome.Hello ? "hello" : "arrival") + " plays (" + why + ")");
            }
            else if (settings.Verbose)
            {
                Log(Label(s) + ": connected, nothing plays (" + why + ")");
            }
        }

        // Seconds between the first listing of this interface and the nearest first listing of another interface
        // that holds no keyboard, such as the mouse; -1 when there is none. Bluetooth only: through a receiver the
        // interface is the receiver's, listed long before.
        private double SecondsToOther(Port p, double listed)
        {
            if (p.Link.UsagePage != 0xFF43) return -1;
            HashSet<string> keyboards = new HashSet<string>();
            foreach (Port q in ports)
            {
                foreach (Slot k in q.Slots)
                {
                    if (k.Target != null) keyboards.Add(q.Interface);
                }
            }
            double best = -1;
            foreach (KeyValuePair<string, double> e in listings)
            {
                if (e.Key == p.Interface || keyboards.Contains(e.Key)) continue;
                double d = Math.Abs(e.Value - listed) / 1000.0;
                if (best < 0 || d < best) best = d;
            }
            return best;
        }

        // Plays the welcome that was decided, once the display is on, nothing pauses and the keyboard may
        // animate. One that cannot play within two minutes of the connect is dropped.
        private void TryWelcome(Port p, Slot s)
        {
            double now = HidppLink.NowMs;
            if (now - s.ConnectedAt > WelcomeWithinMs)
            {
                if (settings.Verbose) Log(Label(s) + ": the welcome did not get its chance, dropped");
                s.Welcome = Welcome.None;
                return;
            }
            if (displayOff || paused || asleep || now < s.WelcomeRetryAt) return;
            if (!s.PowerKnown && now >= s.NextPowerCheckAt) CheckPower(p, s);
            if (s.Target == null || p.Link.Broken) return;
            if (!MayAnimate(p, s))
            {
                s.WelcomeRetryAt = now + 1000;
                return;
            }
            if (s.Welcome == Welcome.Hello)
            {
                StartAnimation(s, AnimationLibrary.Hello, "hello", "switched on");
            }
            else
            {
                int host = -1;
                int able = AskEasySwitch(s);
                if (able < 0 && s.Target != null && !p.Link.Broken)
                {
                    s.WelcomeRetryAt = now + 1000;      // no answer: asked again, the arrival waits a little
                    if (now - s.ConnectedAt < 5000) return;
                }
                if (able == 1) host = s.Target.CurrentHost;
                StartAnimation(s, AnimationLibrary.Arrival(host), "arrival", "arrived");
            }
            s.Welcome = Welcome.None;
            s.Leftover = false;         // the light test is this program's now
        }

        private static string Key(Port p, Slot s)
        {
            return p.Interface + "#" + s.Device.ToString(CultureInfo.InvariantCulture);
        }

        private void Mark(Port p, Slot s, Open what)
        {
            string key = Key(p, s);
            Open was;
            open.TryGetValue(key, out was);
            open[key] = was | what;
        }

        private void Unmark(Port p, Slot s, Open what)
        {
            string key = Key(p, s);
            Open was;
            if (!open.TryGetValue(key, out was)) return;
            was &= ~what;
            if (was == Open.None) open.Remove(key);
            else open[key] = was;
        }

        private bool IsOpen(Port p, Slot s, Open what)
        {
            Open was;
            return open.TryGetValue(Key(p, s), out was) && (was & what) != 0;
        }

        // True while this keyboard has, or may have, something of a hold switched in it.
        private bool NeedsRelease(Port p, Slot s)
        {
            BacklightTarget t = s.Target;
            return t != null && (s.Holding || t.LightTestArmed || t.OwnLightOff || t.SwitchKeysDiverted || open.ContainsKey(Key(p, s)));
        }

        // Hands the backlight back to the keyboard: its own backlight on again, then the light test
        // ended, so that the test holds the light until the keyboard's own light is back and nothing goes
        // dark in between. And the Easy-Switch keys given back. Nothing may stay switched because an
        // answer got lost, so only the keyboard's confirmation counts: until then the main loop calls
        // this again, and a keyboard that went away is asked when it is back.
        private void Release(Port p, Slot s, string why)
        {
            BacklightTarget t = s.Target;
            if (t == null) return;
            if (s.Playing != null)
            {
                Log(Label(s) + ": animation " + s.PlayingName + " ended (" + why + ")");
                LogPlayed(s);
                StopPlaying(s);
                PublishStatus();
            }
            s.Lit = false;
            s.Guard.Sent(NoLights, HidppLink.NowMs);
            if (!NeedsRelease(p, s))
            {
                s.AfterAnimation = false;
                s.Leftover = false;
                return;
            }
            if (s.Holding)
            {
                s.Holding = false;
                PublishStatus();
            }
            s.NextPulseAt = 0;
            if (p.Link.Broken || HidppLink.NowMs < s.NextReleaseAt) return;
            int error = 0;
            bool done = true;
            // Kept over the tries, so that the line logged at the end names everything that was undone.
            List<string> did = s.ReleaseDone;

            if (t.OwnLightOff || IsOpen(p, s, Open.OwnLight))
            {
                bool changed;
                int ownError;
                if (t.SetOwnLight(true, null, out changed, out ownError))
                {
                    Unmark(p, s, Open.OwnLight);
                    if (ownError != 0)
                    {
                        Log(string.Format(CultureInfo.InvariantCulture,
                            "{0}: the keyboard refused to switch its own backlight back on ({1}, error {2})", Label(s), why, ownError));
                    }
                    else if (changed) did.Add("own backlight on again");
                }
                else
                {
                    done = false;
                    error = ownError;
                }
            }

            if (done && (t.LightTestArmed || IsOpen(p, s, Open.Test)))
            {
                bool ended;
                bool had = true;
                int testError = 0;
                if (t.LightTestArmed)
                {
                    ended = t.LightTestRelease(out testError);
                }
                else
                {
                    // Left over from before this keyboard was last lost: find its light test again to end it.
                    string ignoredWhy;
                    int found = t.FindLightTest(out ignoredWhy);
                    if (found < 0) testError = HidppLink.ErrTimeout;
                    had = found > 0;
                    ended = found == 0 || (found > 0 && t.LightTestRelease(out testError));
                }
                if (ended)
                {
                    Unmark(p, s, Open.Test);
                    if (testError != 0)
                    {
                        Log(string.Format(CultureInfo.InvariantCulture,
                            "{0}: the keyboard refused to end the light test ({1}, error {2}). Switching the keyboard off and on ends it.",
                            Label(s), why, testError));
                    }
                    else if (had) did.Add("light test ended");
                }
                else
                {
                    done = false;
                    error = testError;
                }
            }

            // The keys whatever happened above: they must work in any case.
            if (t.SwitchKeysDiverted || IsOpen(p, s, Open.Keys))
            {
                bool changed;
                int keysError;
                if (GiveSwitchKeysBack(p, s, out changed, out keysError))
                {
                    if (changed) did.Add("Easy-Switch keys back with the keyboard");
                    PublishStatus();
                }
                else
                {
                    done = false;
                    if (error == 0) error = keysError;
                }
            }

            if (done)
            {
                s.ReleaseFailures = 0;
                s.AfterAnimation = false;
                s.Leftover = false;
                if (did.Count > 0) Log(Label(s) + ": " + string.Join(", ", did.ToArray()) + " (" + why + ")");
                did.Clear();
                return;
            }
            s.ReleaseFailures++;
            s.NextReleaseAt = HidppLink.NowMs + 2000;
            if (p.Link.Broken) return;      // the main loop drops the whole link
            if (s.ReleaseFailures == 1)
            {
                Log(string.Format(CultureInfo.InvariantCulture,
                    "{0}: the keyboard did not confirm that it has its light back ({1}, error {2}), trying again. Switching the keyboard off and on ends the light test.",
                    Label(s), why, error));
            }
            else if (s.ReleaseFailures >= 3)
            {
                Log(Label(s) + " stopped answering, looking for it again. Its light is handed back as soon as it is back.");
                Forget(s);
                PublishStatus();
            }
        }

        // Gives the Easy-Switch keys back to the keyboard, first looking for them on a keyboard found
        // again. True once the keyboard confirmed it, or has no such keys; false with no answer.
        private bool GiveSwitchKeysBack(Port p, Slot s, out bool changed, out int error)
        {
            BacklightTarget t = s.Target;
            bool given;
            changed = false;
            error = 0;
            if (t.SwitchKeysKnown)
            {
                given = t.DivertSwitchKeys(false, out changed, out error);
            }
            else
            {
                string ignoredWhy;
                int found = t.FindEasySwitch(out ignoredWhy);
                if (found < 0) error = HidppLink.ErrTimeout;
                given = found == 0 || (found > 0 && t.DivertSwitchKeys(false, out changed, out error));
            }
            if (given) Unmark(p, s, Open.Keys);
            return given;
        }

        // Time between writing OFF and writing ON in the tight style. Over Bluetooth a command only
        // travels at fixed moments, and the keyboard confirms OFF two such moments after it was written.
        // Three quarters of that puts ON safely into the moment right after the one that carried OFF.
        private double GapFor(Slot s)
        {
            if (settings.GapMs > 0) return settings.GapMs;
            if (s.OffLatency > 0) return Math.Min(60.0, Math.Max(5.0, 0.75 * s.OffLatency));
            return 33.0;
        }

        private void Refresh(Port p, Slot s)
        {
            BacklightTarget t = s.Target;
            if (settings.Animations)
            {
                // Right after an animation the backlight may have just come on, and the release put it out again:
                // no new switch-on too soon after it, as in Hold.
                double earliest = s.Guard.EarliestSend(BacklightOnly, HidppLink.NowMs);
                if (earliest > HidppLink.NowMs)
                {
                    s.NextPulseAt = earliest;
                    return;
                }
            }
            bool battery = !OnCable(s);
            int error;
            double wakeStart = HidppLink.NowMs;
            byte[] config = t.GetConfig(700, 2, out error);     // over Bluetooth this also wakes the link up
            double wakeMs = HidppLink.NowMs - wakeStart;
            if (config == null || config.Length < 3)
            {
                Trouble(p, s, "no answer", error);
                return;
            }
            s.Config = config;

            double age = s.LastOnAt > 0 ? HidppLink.NowMs - s.LastOnAt : -1;
            if (battery && config[0] != 0 && age >= FadeFromMs && age < FadeToMs)
            {
                // Running late, see FadeFromMs: let the light go out, then switch it back on.
                s.Postponed++;
                s.NextPulseAt = s.LastOnAt + FadeToMs;
                if (settings.Verbose)
                {
                    Log(string.Format(CultureInfo.InvariantCulture,
                        "{0}: {1:0.00} s since the last refresh, waiting for the light to go out first", Label(s), age / 1000.0));
                }
                return;
            }

            bool ok;
            bool restarted;     // the keyboard went through OFF, which is what restarts its timer
            string detail;
            if (config[0] == 0)
            {
                // Something left the backlight switched off. Switching it on restarts the timer by itself.
                ok = t.SetConfig(BacklightTarget.BuildSet(config, true, settings.Effect), out error);
                restarted = ok;
                detail = "was switched off, switched on";
                if (ok) Log(Label(s) + ": the backlight was switched off, switched it back on");
            }
            else
            {
                byte[] off = BacklightTarget.BuildSet(config, false, 0xFF);
                byte[] on = BacklightTarget.BuildSet(config, true, settings.Effect);
                if (t.LetGo) return;    // the PC goes to sleep: Windows could stop the program between OFF and ON
                PulseResult r;
                if (s.Careful || !s.Measured)
                {
                    r = t.PulseConfirmed(off, on, OffWaitMs);
                    r.WakeMs = wakeMs;
                    Learn(s, r, true);
                    detail = "careful " + r;
                }
                else
                {
                    r = t.PulseNow(off, on, GapFor(s), false);
                    r.WakeMs = wakeMs;
                    Learn(s, r, false);
                    detail = "tight " + r;
                    if (r.OnAcked && !r.OffAcked)
                    {
                        // OFF reached the keyboard together with ON and was dropped: nothing blinked and
                        // nothing was restarted. Do it again one step at a time, on a link that is awake,
                        // unless it has become too late for that (see FadeFromMs).
                        s.Repeated++;
                        double again = HidppLink.NowMs;
                        bool late = battery && s.LastOnAt > 0 && again - s.LastOnAt >= FadeFromMs;
                        if (late)
                        {
                            detail += " | too late to do it again now";
                        }
                        else if (t.GetConfig(700, 2, out error) != null && !t.LetGo)
                        {
                            double wakeAgain = HidppLink.NowMs - again;
                            r = t.PulseConfirmed(off, on, OffWaitMs);
                            r.WakeMs = wakeAgain;
                            detail += " | again: careful " + r;
                        }
                    }
                }
                restarted = r.OffAcked;
                ok = r.OnAcked;
                if (!ok)
                {
                    // The keyboard may be sitting there with its backlight off: insist on ON.
                    ok = t.SetConfig(on, out error);
                    detail += ok ? " | ON confirmed on a later try" : " | ON still not confirmed";
                }
            }

            if (settings.Verbose)
            {
                string since = age < 0 ? "" : string.Format(CultureInfo.InvariantCulture, ", {0:0.00} s after the last one", age / 1000.0);
                Log(Label(s) + ": " + detail + since);
            }
            if (s.GaveUpTight)
            {
                s.GaveUpTight = false;
                Log(Label(s) + ": the tight refresh loses its OFF command too often on this link, switching to the careful one");
                PublishStatus();
            }
            if (!ok)
            {
                Trouble(p, s, "the keyboard did not confirm ON", error);
                return;
            }
            s.Failures = 0;
            if (!restarted)
            {
                // The light is on, but the keyboard never took OFF, so its timer is still running down.
                // Try again shortly. If that keeps happening, say so once and go back to the usual pace.
                s.Repeated++;
                if (++s.NotRestarted < 3)
                {
                    s.NextPulseAt = HidppLink.NowMs + 300;
                    return;
                }
                s.NotRestarted = 0;
                WarnOff(s);
                s.NextPulseAt = HidppLink.NowMs + IntervalMs(s);
                return;
            }
            s.NotRestarted = 0;
            bool first = s.Refreshes == 0;
            s.Refreshes++;
            s.LastOk = DateTime.Now;
            s.LastOnAt = HidppLink.NowMs;
            s.Guard.Sent(BacklightOnly, s.LastOnAt);
            s.Lit = true;
            s.AfterAnimation = false;
            s.NextPulseAt = Math.Max(s.LastOnAt + IntervalMs(s) - (battery ? WakeLeadMs : 0), s.LastOnAt + 500);
            if (first) PublishStatus();
            if (HidppLink.NowMs >= s.NextPowerCheckAt) CheckPower(p, s);
        }

        // Keeps the link timing up to date and gives up on the tight style where it does not work.
        private void Learn(Slot s, PulseResult r, bool careful)
        {
            if (r.OffAcked && r.OffSends == 1 && r.OffReplyMs > 0 && r.OffReplyMs < 150)
            {
                // The middle one of the last five measurements: a confirmation that took a radio slot
                // longer than usual must not stretch the gap.
                s.OffSamples[s.OffSampleCount % s.OffSamples.Length] = r.OffReplyMs;
                s.OffSampleCount++;
                int n = Math.Min(s.OffSampleCount, s.OffSamples.Length);
                double[] sorted = new double[n];
                Array.Copy(s.OffSamples, sorted, n);
                Array.Sort(sorted);
                s.OffLatency = sorted[n / 2];
                s.Measured = true;
            }
            if (careful) return;
            if (r.OnAcked && r.OffAcked)
            {
                // Four clean refreshes make up for one that lost its OFF.
                if (s.TightTroubles > 0 && ++s.CleanRun >= 4)
                {
                    s.CleanRun = 0;
                    s.TightTroubles--;
                }
                return;
            }
            s.CleanRun = 0;
            if (++s.TightTroubles >= 4 && !s.Careful)
            {
                // Said in the log later: right now a repeat has to get in while the keyboard still listens.
                s.Careful = true;
                s.GaveUpTight = true;
            }
        }

        private void WarnOff(Slot s)
        {
            double now = HidppLink.NowMs;
            if (now - s.LastOffWarningAt < 600000) return;
            s.LastOffWarningAt = now;
            Log(Label(s) + ": the keyboard does not confirm OFF, so the light may time out");
        }

        private void Trouble(Port p, Slot s, string why, int error)
        {
            s.Failures++;
            s.TotalFailures++;
            if (p.Link.Broken) return;      // the main loop drops the whole link
            if (s.Failures >= 3)
            {
                Log(string.Format(CultureInfo.InvariantCulture,
                    "{0} stopped answering ({1}, error {2}), looking for it again", Label(s), why, error));
                Forget(s);
                PublishStatus();
            }
            else
            {
                s.NextPulseAt = HidppLink.NowMs + 700;
            }
        }

        // Reads the power source. While a keyboard is not being refreshed this is also the only contact
        // with it, so it is what notices that the keyboard went away.
        private void CheckPower(Port p, Slot s)
        {
            BacklightTarget t = s.Target;
            bool answered;
            if (t.BatteryIndex != 0)
            {
                int error;
                byte[] battery = t.GetBattery(out error);
                answered = battery != null && battery.Length >= 3;
                if (answered)
                {
                    SetPower(s, BacklightTarget.IsExternalPower(battery[2]));
                    SetBattery(s, BacklightTarget.BatteryPercent(t.BatteryFeature, battery[0], battery[1]));
                }
            }
            else
            {
                answered = t.Ping(700);     // this keyboard cannot tell its power source
            }

            double now = HidppLink.NowMs;
            if (answered)
            {
                s.ContactFailures = 0;
                s.NextPowerCheckAt = now + (OnCable(s) ? 20000 : 60000);
                return;
            }
            s.NextPowerCheckAt = now + 3000;
            if (p.Link.Broken || Wanted(s)) return;     // a keyboard that is being refreshed is watched by Refresh
            if (++s.ContactFailures >= 3)
            {
                Log(Label(s) + " stopped answering, looking for it again");
                Forget(s);
                PublishStatus();
            }
        }

        private void SetPower(Slot s, bool external)
        {
            bool changed = !s.PowerKnown || s.External != external;
            s.PowerKnown = true;
            s.External = external;
            if (!changed) return;
            Log(Label(s) + " is " + (external ? "on its charging cable" : "on battery") + ": " + Plan(s));
            // The keyboard's own timer changes with the power source, so restart it now, not at the old pace.
            s.NextPulseAt = 0;
            PublishStatus();
        }

        private void SetBattery(Slot s, int percent)
        {
            if (percent <= 0) return;       // the keyboard does not say right now
            bool wasLow = BatteryLow(s);
            s.BatteryPercent = percent;
            bool low = BatteryLow(s);
            if (low == wasLow) return;
            Log(string.Format(CultureInfo.InvariantCulture, low
                ? "{0}: battery at {1} %, letting the light go until the keyboard is charged"
                : "{0}: battery at {1} %, keeping the light on again", Label(s), percent));
            s.NextPulseAt = 0;
            PublishStatus();
        }

        // Battery notifications and Easy-Switch presses of the keyboards, and "a device connected"
        // notifications of receivers.
        private void ReadNotifications(Port p)
        {
            p.Link.StashPending();
            HidReport[] reports = p.Link.TakeOthers();
            Slot pressedOn = null;
            int pressedHost = -1;
            foreach (HidReport report in reports)
            {
                byte[] b = report.Data;
                if (b.Length < 7 || (b[0] != 0x10 && b[0] != 0x11)) continue;
                foreach (Slot s in p.Slots)
                {
                    bool mine = b[1] == (byte)s.Device || (s.Device == 0xFF && b[1] == 0x00);
                    if (!mine) continue;
                    if (s.Target == null)
                    {
                        // Receiver: 0x41 = device connection. Bit 6 of the flags = the radio link is down.
                        if (b[2] == 0x41 && (b[4] & 0x40) == 0 && s.State != SlotState.Keyboard)
                        {
                            s.NextProbeAt = 0;
                            s.OfflineSince = -1;
                        }
                    }
                    else if (s.Target.BatteryIndex != 0 && b[2] == (byte)s.Target.BatteryIndex && b[3] == 0x00)
                    {
                        SetPower(s, BacklightTarget.IsExternalPower(b[6]));
                        SetBattery(s, BacklightTarget.BatteryPercent(s.Target.BatteryFeature, b[4], b[5]));
                    }
                    else if (pressedOn == null && (s.Target.SwitchKeysDiverted || IsOpen(p, s, Open.Keys)))
                    {
                        // Only one press is acted on: the keyboard is leaving.
                        int host = s.Target.SwitchKeyPressed(b);
                        if (host >= 0)
                        {
                            pressedOn = s;
                            pressedHost = host;
                        }
                    }
                }
            }
            if (pressedOn != null && pressedOn.Target != null && !p.Link.Broken) EasySwitch(p, pressedOn, pressedHost);
        }

        private void LogStats()
        {
            nextStatsAt = HidppLink.NowMs + StatsEveryMs;
            foreach (Port p in ports)
            {
                foreach (Slot s in p.Slots)
                {
                    if (s.Target == null) continue;
                    Log(string.Format(CultureInfo.InvariantCulture,
                        "{0}: {1} refreshes so far, {2} repeated, {3} postponed, {4} light test commands, {5} failed, {6} style, {7}",
                        Label(s), s.Refreshes, s.Repeated, s.Postponed, s.HoldCommands, s.TotalFailures, s.Careful ? "careful" : "tight", Plan(s)));
                    if (s.SwitchPresses + s.OwnLightChanges + s.SwitchKeysChanges > 0)
                    {
                        Log(string.Format(CultureInfo.InvariantCulture,
                            "{0}: {1} Easy-Switch presses handed over; changed back by something else during a hold: own backlight {2} times, Easy-Switch keys {3} times",
                            Label(s), s.SwitchPresses, s.OwnLightChanges, s.SwitchKeysChanges));
                    }
                }
            }
        }

        private void PublishStatus()
        {
            List<KeyboardStatus> list = new List<KeyboardStatus>();
            List<BacklightTarget> found = new List<BacklightTarget>();
            foreach (Port p in ports)
            {
                foreach (Slot s in p.Slots)
                {
                    if (s.Target == null) continue;
                    found.Add(s.Target);
                    KeyboardStatus k = new KeyboardStatus();
                    k.Name = Label(s);
                    k.Transport = s.Target.Transport;
                    k.PowerKnown = s.PowerKnown;
                    k.ExternalPower = s.External;
                    k.Refreshing = Wanted(s);
                    k.Holding = s.Holding;
                    k.SwitchKeys = s.Target.SwitchKeysDiverted;
                    k.BatteryLow = BatteryLow(s);
                    k.IntervalSeconds = IntervalMs(s) / 1000.0;
                    k.Careful = s.Careful;
                    k.Refreshes = s.Refreshes;
                    k.Failures = s.TotalFailures;
                    k.LastRefresh = s.LastOk;
                    k.Animation = s.Playing != null ? (s.PlayingName ?? "") : "";
                    list.Add(k);
                }
            }
            targets = found.ToArray();
            lock (statusLock) { status = list.ToArray(); }
        }

        // Leaves every keyboard with its backlight enabled, its light test ended and its keys its own,
        // then lets go of the devices.
        private void Shutdown()
        {
            foreach (Port p in ports.ToArray())
            {
                foreach (Slot s in p.Slots)
                {
                    if (s.Target == null || p.Link.Broken) continue;
                    try
                    {
                        s.NextReleaseAt = 0;
                        Release(p, s, "leaving");
                        if (s.Target == null || p.Link.Broken) continue;
                        int error;
                        byte[] config = s.Target.GetConfig(700, 2, out error);
                        if (config != null && config.Length >= 3 && config[0] == 0)
                        {
                            bool ok = s.Target.SetConfig(BacklightTarget.BuildSet(config, true, 0xFF), out error);
                            Log(Label(s) + (ok ? ": backlight enabled again before leaving" : ": could not enable the backlight before leaving"));
                        }
                    }
                    catch (Exception ex)
                    {
                        Log("error while leaving: " + ex.Message);
                    }
                }
                try { p.Link.Dispose(); } catch { }
            }
            ports.Clear();
            if (open.Count > 0)
            {
                Log("a keyboard may still have its light test on, its own backlight off or its Easy-Switch keys with this app. "
                    + "Switching that keyboard off and on ends the test and gives the keys back; the next start of this app puts its backlight and keys right.");
                open.Clear();
            }
            lock (statusLock) { status = new KeyboardStatus[0]; }
            Log("engine stopped");
        }
    }
}
