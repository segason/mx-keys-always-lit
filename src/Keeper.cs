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

        /// <summary>Stop refreshing after this many minutes without input on this PC. 0 = never stop.</summary>
        public int IdlePauseMinutes = 0;

        /// <summary>Let the light go while Windows is locked, and take it back at the unlock.</summary>
        public bool PauseWhenLocked = true;

        /// <summary>Let the light go while the display of the PC is off, and take it back when it comes on.</summary>
        public bool PauseWhenDisplayOff = true;

        /// <summary>Write every refresh to the log.</summary>
        public bool Verbose = false;

        public override string ToString()
        {
            return string.Format(CultureInfo.InvariantCulture,
                "on cable {0} every {1} s, on battery {2} every {3} s, steady light {4} repeated every {5} s, mode {6}, gap {7} ms, effect {8}, idle pause {9} min, pause when locked {10}, pause when the display is off {11}",
                KeepLitOnCable ? "yes" : "no", PoweredIntervalSeconds, KeepLitOnBattery ? "yes" : "no", BatteryIntervalSeconds,
                SteadyLight ? "yes" : "no", SteadyRepeatSeconds, Mode, GapMs, Effect, IdlePauseMinutes, PauseWhenLocked ? "yes" : "no",
                PauseWhenDisplayOff ? "yes" : "no");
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
        public bool BatteryLow;         // steady light gave way to a nearly empty battery
        public double IntervalSeconds;
        public bool Careful;
        public long Refreshes;
        public long Failures;
        public DateTime LastRefresh = DateTime.MinValue;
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
        private const int LowBatteryPercent = 10;           // steady light stops here, see BatteryLow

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

        // Keyboards that were sent a light test command and have not confirmed its end since. An entry
        // outlives the slot and the link, so that a keyboard that went away with its light test on
        // has it ended when it is seen again.
        private readonly HashSet<string> testOpen = new HashSet<string>();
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

        public Keeper(KeeperSettings settings, Action<string> log)
        {
            this.settings = settings ?? new KeeperSettings();
            this.log = log;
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

        /// <summary>Stops, and leaves every keyboard with its backlight enabled and its light test ended.</summary>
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
            set { displayOff = value; wake.Set(); }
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
            wake.Set();
            released.WaitOne(waitMs);
        }

        /// <summary>Call when the PC wakes up.</summary>
        public void WakeUp()
        {
            asleep = false;
            RescanSoon();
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
            double nextScan = 0;
            nextStatsAt = HidppLink.NowMs + StatsEveryMs;
            try
            {
                while (!stopping)
                {
                    try
                    {
                        double now = HidppLink.NowMs;
                        if (rescan || now >= nextScan)
                        {
                            bool forced = rescan;
                            rescan = false;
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
                            Log("the PC is in use again");
                        }
                        PauseCause cause = Cause;
                        bool pausedNow = cause != PauseCause.None;
                        if (pausedNow != wasPaused)
                        {
                            wasPaused = pausedNow;
                            Log(pausedNow ? PauseText(cause) : "resumed");
                            foreach (Port p in ports)
                            {
                                foreach (Slot s in p.Slots)
                                {
                                    if (pausedNow) Release(p, s, "paused");
                                    else s.NextPulseAt = 0;
                                }
                            }
                        }
                        if (asleep) released.Set();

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
                                else if (pausedNow)
                                {
                                    // A light test whose end the keyboard has not confirmed must not stay on through the pause.
                                    if (NeedsRelease(p, s)) Release(p, s, "paused");
                                }
                                else
                                {
                                    // The power source decides whether and how often to refresh: ask it first.
                                    if (!s.PowerKnown && now >= s.NextPowerCheckAt) CheckPower(p, s);
                                    if (s.Target == null || p.Link.Broken) continue;
                                    bool wanted = Wanted(s);
                                    if (NeedsRelease(p, s) && !HoldWanted(s))
                                    {
                                        Release(p, s, BatteryLow(s) ? "the battery is low"
                                            : (!wanted ? "this power source is left to the keyboard"
                                            : (settings.SteadyLight ? "this keyboard is refreshed instead" : "steady light was switched off")));
                                        // Not confirmed yet: nothing else is sent to this keyboard until it is.
                                        if (s.Target == null || p.Link.Broken || NeedsRelease(p, s)) continue;
                                    }
                                    now = HidppLink.NowMs;
                                    if (wanted && now >= s.NextPulseAt)
                                    {
                                        int steady = SteadyChoice(p, s);
                                        if (steady > 0) Hold(p, s);
                                        else if (steady == 0) Refresh(p, s);
                                    }
                                    else if (PowerCheckDue(s, now)) CheckPower(p, s);
                                }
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

        // How long the engine can sleep before something is due.
        private int NextWaitMs(double nextScan)
        {
            double due = Math.Min(nextScan, nextStatsAt);
            bool pausedNow = PausedNow();
            foreach (Port p in ports)
            {
                foreach (Slot s in p.Slots)
                {
                    if (s.Target == null) due = Math.Min(due, s.NextProbeAt);
                    else if (!pausedNow)
                    {
                        if (!Wanted(s)) due = Math.Min(due, s.NextPowerCheckAt);
                        else if (s.Holding) due = Math.Min(due, s.NextPulseAt);     // a hold asks for the power source itself
                        else if (s.NextPowerCheckAt < s.NextPulseAt - PowerCheckRoomMs) due = Math.Min(due, s.NextPowerCheckAt);
                        else due = Math.Min(due, s.NextPulseAt);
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
            return Cause != PauseCause.None;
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
                    // A hold that is a moment late does no harm: only a refresh has to be on time.
                    if (s.Target != null && !s.Holding && Wanted(s) && s.NextPulseAt <= limit) return true;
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
                s.NextPowerCheckAt = 0;             // first find out whether it is on the cable
                s.NextPulseAt = 0;                  // then refresh right away, if that power source is to be kept lit
                Log(string.Format(CultureInfo.InvariantCulture,
                    "found {0} via {1} (backlight feature version {2})", Label(s), t.Transport, t.Version));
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
                s.NextProbeAt = now + NotAKeyboardRetryMs;
            }
            else
            {
                // No answer, or the receiver says the device is not reachable: paired but asleep or elsewhere.
                s.State = SlotState.Offline;
                if (s.OfflineSince < 0) s.OfflineSince = now;
                s.NextProbeAt = now + (now - s.OfflineSince > OfflineSlowAfterMs ? OfflineRetrySlowMs : OfflineRetryMs);
            }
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
            s.State = SlotState.Offline;
            s.OfflineSince = HidppLink.NowMs;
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
                && s.BatteryPercent > 0 && s.BatteryPercent <= LowBatteryPercent;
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
            if (!s.SteadyChecked)
            {
                string why;
                testOpen.Add(Key(p, s));        // looking for the test already switches the hidden features on
                int found = s.Target.FindLightTest(out why);
                if (found < 0)
                {
                    Trouble(p, s, "no answer about the factory light test", HidppLink.ErrTimeout);
                    return -1;
                }
                if (found == 0) testOpen.Remove(Key(p, s));
                s.SteadyChecked = true;
                s.SteadyCapable = found == 1;
                Log(Label(s) + (s.SteadyCapable
                    ? ": has the factory light test, so its light can be held steadily"
                    : ": steady light is not possible (" + why + "), refreshing instead"));
                if (settings.Verbose && s.Target.LightTestFound != null)
                {
                    Log(Label(s) + ": it came with " + s.Target.LightTestFound);
                }
            }
            if (!s.SteadyCapable) return 0;
            return BatteryLow(s) ? -1 : 1;      // battery low: the next round finds this keyboard not wanted
        }

        // Keeps the light on through the factory light test. The first command switches the light on.
        // Each repeat changes nothing while the light is on, and brings it back if the keyboard has
        // switched it off, which it does once when its own timer was running as the hold began.
        private void Hold(Port p, Slot s)
        {
            BacklightTarget t = s.Target;
            int error;
            if (!s.Holding)
            {
                // A refresh that was cut short may have left the backlight disabled. The light test does
                // not need it, but the keyboard should be its usual self once the hold ends.
                byte[] config = t.GetConfig(700, 2, out error);
                if (config == null || config.Length < 3)
                {
                    Trouble(p, s, "no answer", error);
                    return;
                }
                s.Config = config;
                if (config[0] == 0 && t.SetConfig(BacklightTarget.BuildSet(config, true, 0xFF), out error))
                {
                    Log(Label(s) + ": the backlight was switched off, switched it back on");
                }
            }
            testOpen.Add(Key(p, s));
            if (!t.LightTestHold(out error))
            {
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
            double now = HidppLink.NowMs;
            s.Failures = 0;
            s.HoldCommands++;
            s.LastOk = DateTime.Now;
            if (!s.Holding)
            {
                s.Holding = true;
                Log(Label(s) + ": holding the light on with the factory light test");
                PublishStatus();
            }
            else if (settings.Verbose && s.HoldCommands % 300 == 0)
            {
                Log(string.Format(CultureInfo.InvariantCulture, "{0}: still holding the light, {1} commands confirmed", Label(s), s.HoldCommands));
            }
            s.NextPulseAt = now + settings.SteadyRepeatSeconds * 1000.0;
            if (now >= s.NextPowerCheckAt) CheckPower(p, s);
        }

        private static string Key(Port p, Slot s)
        {
            return p.Interface + "#" + s.Device.ToString(CultureInfo.InvariantCulture);
        }

        // True while this keyboard has, or may have, something of the light test switched on.
        private bool NeedsRelease(Port p, Slot s)
        {
            return s.Target != null && (s.Holding || s.Target.LightTestArmed || testOpen.Contains(Key(p, s)));
        }

        // Ends the light test on this keyboard, which hands the backlight back to it. A light must not
        // stay on because an answer got lost, so only the keyboard's confirmation counts: until then
        // the main loop calls this again, and a keyboard that went away is asked when it is back.
        private void Release(Port p, Slot s, string why)
        {
            BacklightTarget t = s.Target;
            if (t == null || !NeedsRelease(p, s)) return;
            if (s.Holding)
            {
                s.Holding = false;
                PublishStatus();
            }
            s.NextPulseAt = 0;
            if (p.Link.Broken || HidppLink.NowMs < s.NextReleaseAt) return;
            int error = 0;
            bool ended;
            if (t.LightTestArmed)
            {
                ended = t.LightTestRelease(out error);
            }
            else
            {
                // Left over from before this keyboard was last lost: find its light test again to end it.
                string ignoredWhy;
                int found = t.FindLightTest(out ignoredWhy);
                if (found < 0) error = HidppLink.ErrTimeout;
                ended = found == 0 || (found > 0 && t.LightTestRelease(out error));
            }
            if (ended)
            {
                testOpen.Remove(Key(p, s));
                s.ReleaseFailures = 0;
                Log(error == 0 ? Label(s) + ": light test ended (" + why + ")"
                    : string.Format(CultureInfo.InvariantCulture,
                        "{0}: the keyboard refused to end the light test ({1}, error {2}). Switching the keyboard off and on ends it.",
                        Label(s), why, error));
                return;
            }
            s.ReleaseFailures++;
            s.NextReleaseAt = HidppLink.NowMs + 2000;
            if (p.Link.Broken) return;      // the main loop drops the whole link
            if (s.ReleaseFailures == 1)
            {
                Log(string.Format(CultureInfo.InvariantCulture,
                    "{0}: the keyboard did not confirm the end of the light test ({1}, error {2}), trying again. Switching the keyboard off and on also ends it.",
                    Label(s), why, error));
            }
            else if (s.ReleaseFailures >= 3)
            {
                Log(Label(s) + " stopped answering, looking for it again. Its light test is ended as soon as it is back.");
                Forget(s);
                PublishStatus();
            }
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
                        else if (t.GetConfig(700, 2, out error) != null)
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

        // Battery notifications of the keyboards, and "a device connected" notifications of receivers.
        private void ReadNotifications(Port p)
        {
            p.Link.StashPending();
            HidReport[] reports = p.Link.TakeOthers();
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
                }
            }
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
                }
            }
        }

        private void PublishStatus()
        {
            List<KeyboardStatus> list = new List<KeyboardStatus>();
            foreach (Port p in ports)
            {
                foreach (Slot s in p.Slots)
                {
                    if (s.Target == null) continue;
                    KeyboardStatus k = new KeyboardStatus();
                    k.Name = Label(s);
                    k.Transport = s.Target.Transport;
                    k.PowerKnown = s.PowerKnown;
                    k.ExternalPower = s.External;
                    k.Refreshing = Wanted(s);
                    k.Holding = s.Holding;
                    k.BatteryLow = BatteryLow(s);
                    k.IntervalSeconds = IntervalMs(s) / 1000.0;
                    k.Careful = s.Careful;
                    k.Refreshes = s.Refreshes;
                    k.Failures = s.TotalFailures;
                    k.LastRefresh = s.LastOk;
                    list.Add(k);
                }
            }
            lock (statusLock) { status = list.ToArray(); }
        }

        // Leaves every keyboard with its backlight enabled and its light test ended, then lets go of the devices.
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
            if (testOpen.Count > 0)
            {
                Log("a keyboard may still have its light test on. Switching that keyboard off and on ends it.");
                testOpen.Clear();
            }
            lock (statusLock) { status = new KeyboardStatus[0]; }
            Log("engine stopped");
        }
    }
}
