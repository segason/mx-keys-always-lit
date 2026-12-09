// Backlight keep-alive primitives on top of Hidpp.cs.
// Written in C# 5 so that the compiler that ships with Windows (and PowerShell's Add-Type) can build it.
using System;
using System.Text;
using System.Threading;

namespace MxBacklight
{
    /// <summary>What happened during one OFF -> ON pulse.</summary>
    public sealed class PulseResult
    {
        public bool WakeOk;             // the keyboard answered the wake-up call
        public double WakeMs;           // how long that took
        public bool OffAcked;           // the keyboard confirmed the OFF command
        public bool OnAcked;            // the keyboard confirmed the ON command
        public double GapMs = -1;       // time between writing OFF and writing ON
        public double OffReplyMs = -1;  // OFF confirmation, counted from the OFF write
        public double OnReplyMs = -1;   // ON confirmation, counted from the OFF write
        public int OffSends;            // how many times OFF was written
        public int OnSends;             // how many times ON had to be written
        public int Error;               // 0, HidppLink.ErrTimeout, HidppLink.ErrWrite or a HID++ error code
        public string Note = "";

        /// <summary>The light was refreshed and is confirmed enabled again.</summary>
        public bool Ok { get { return OffAcked && OnAcked; } }

        public override string ToString()
        {
            return string.Format(System.Globalization.CultureInfo.InvariantCulture,
                "wake={0}({1:0}ms) gap={2:0.0}ms off@{3:0} on@{4:0} offSends={5} onSends={6} err={7}{8}",
                WakeOk ? "ok" : "FAIL", WakeMs, GapMs, OffReplyMs, OnReplyMs, OffSends, OnSends, Error,
                Note.Length > 0 ? " " + Note : "");
        }
    }

    /// <summary>A keyboard that has the BACKLIGHT2 (0x1982) feature, reachable through one link.</summary>
    public sealed class BacklightTarget
    {
        /// <summary>Probe error: the device speaks HID++ 2.0 but has no backlight feature.</summary>
        public const int NoBacklight = -3;

        private const int SwOff = 0x6;
        private const int SwOn = 0x7;

        public readonly HidppLink Link;
        public readonly int Device;     // 0xFF for Bluetooth, 1..6 for a receiver slot
        public int Index;               // feature index of BACKLIGHT2 on this keyboard
        public int Version;             // feature version
        public int BatteryIndex;        // feature index of the battery feature, 0 if absent
        public int BatteryFeature;      // 0x1000 (BATTERY_STATUS), 0x1004 (UNIFIED_BATTERY) or 0
        public string Name = "";
        private int mark;

        private BacklightTarget(HidppLink link, int device)
        {
            Link = link;
            Device = device;
        }

        public string Transport
        {
            get
            {
                if (Link.UsagePage == 0xFF43) return "Bluetooth";
                if (Link.ProductId == 0xC548) return "Bolt receiver, slot " + Device;
                if (Device == 0xFF) return "direct";
                return "Unifying receiver, slot " + Device;
            }
        }

        private static int FeatureIndex(HidppLink link, int device, int feature, int timeoutMs, int tries, out int version, out int error)
        {
            version = 0;
            error = HidppLink.ErrTimeout;
            for (int i = 0; i < tries; i++)
            {
                byte[] r = link.Request(device, 0x00, 0, new byte[] { (byte)(feature >> 8), (byte)feature, 0 }, timeoutMs, out error);
                if (r != null && r.Length >= 3) { version = r[2]; error = 0; return r[0]; }
                if (error != HidppLink.ErrTimeout) return -1;   // HID++ error: not a HID++ 2.0 device, or nothing in this slot
            }
            return -1;
        }

        /// <summary>Returns the keyboard at this device index if it has a backlight, else null.</summary>
        public static BacklightTarget Probe(HidppLink link, int device, int timeoutMs, int tries)
        {
            int error;
            return Probe(link, device, timeoutMs, tries, out error);
        }

        /// <summary>
        /// Returns the keyboard at this device index if it has a backlight. Otherwise null, and error says why:
        /// NoBacklight, HidppLink.ErrTimeout, HidppLink.ErrWrite, a HID++ 2.0 error code,
        /// or a HID++ 1.0 error code + 0x100 (0x108 = nothing paired in this slot, 0x109 = paired but not reachable).
        /// </summary>
        public static BacklightTarget Probe(HidppLink link, int device, int timeoutMs, int tries, out int error)
        {
            int version;
            int index = FeatureIndex(link, device, 0x1982, timeoutMs, tries, out version, out error);
            if (index < 0) return null;
            if (index == 0) { error = NoBacklight; return null; }
            BacklightTarget t = new BacklightTarget(link, device);
            t.Index = index;
            t.Version = version;
            int v, e;
            int battery = FeatureIndex(link, device, 0x1000, timeoutMs, 2, out v, out e);
            if (battery > 0)
            {
                t.BatteryIndex = battery;
                t.BatteryFeature = 0x1000;
            }
            else
            {
                battery = FeatureIndex(link, device, 0x1004, timeoutMs, 2, out v, out e);
                if (battery > 0)
                {
                    t.BatteryIndex = battery;
                    t.BatteryFeature = 0x1004;
                }
            }
            int nameIndex = FeatureIndex(link, device, 0x0005, timeoutMs, 2, out v, out e);
            if (nameIndex > 0) t.Name = ReadName(link, device, nameIndex, timeoutMs);
            error = 0;
            return t;
        }

        private static string ReadName(HidppLink link, int device, int nameIndex, int timeoutMs)
        {
            int err;
            byte[] r = link.Request(device, nameIndex, 0, null, timeoutMs, out err);
            if (r == null || r.Length < 1) return "";
            int length = r[0];
            StringBuilder sb = new StringBuilder();
            while (sb.Length < length)
            {
                r = link.Request(device, nameIndex, 1, new byte[] { (byte)sb.Length }, timeoutMs, out err);
                if (r == null) break;
                int before = sb.Length;
                for (int i = 0; i < r.Length && sb.Length < length; i++)
                {
                    if (r[i] == 0) break;
                    sb.Append((char)r[i]);
                }
                if (sb.Length == before) break;
            }
            return sb.ToString();
        }

        /// <summary>Calls a function of the backlight feature and waits for the reply.</summary>
        public byte[] Call(int function, byte[] args, int timeoutMs, int tries, out int error)
        {
            error = HidppLink.ErrTimeout;
            for (int i = 0; i < tries; i++)
            {
                byte[] r = Link.Request(Device, Index, function, args, timeoutMs, out error);
                if (r != null) return r;
                if (error == HidppLink.ErrWrite || Link.Broken) break;
            }
            return null;
        }

        /// <summary>enabled, options, supportedOptions, ... or null.</summary>
        public byte[] GetConfig(out int error) { return Call(0, null, 800, 3, out error); }

        /// <summary>The same with a chosen patience. Over Bluetooth this also wakes the link up.</summary>
        public byte[] GetConfig(int timeoutMs, int tries, out int error) { return Call(0, null, timeoutMs, tries, out error); }

        /// <summary>numberOfLevels, currentLevel, status, ... or null.</summary>
        public byte[] GetInfo(out int error) { return Call(2, null, 800, 3, out error); }

        /// <summary>Writes enabled/options/effect and waits for the confirmation.</summary>
        public bool SetConfig(byte[] args, out int error) { return Call(1, args, 800, 4, out error) != null; }

        /// <summary>
        /// setConfig arguments that change only "enabled" (and the effect, if not 0xFF) and repeat every
        /// other setting exactly as the keyboard reported it in getConfig. Newer keyboards keep a level and
        /// three durations in there, which must not be wiped.
        /// </summary>
        public static byte[] BuildSet(byte[] config, bool enabled, int effect)
        {
            byte[] a = new byte[10];
            a[0] = (byte)(enabled ? 1 : 0);
            a[1] = config != null && config.Length > 1 ? config[1] : (byte)0;
            a[2] = (byte)effect;
            if (config != null && config.Length >= 12)
            {
                int mode = (config[1] >> 3) & 0x03;
                a[3] = mode == 3 ? config[5] : (byte)0;     // the level only counts in the permanent manual mode
                Buffer.BlockCopy(config, 6, a, 4, 6);       // the three durations
            }
            for (int i = 3; i < a.Length; i++)
            {
                if (a[i] != 0) return a;
            }
            return new byte[] { a[0], a[1], a[2] };
        }

        /// <summary>
        /// Battery reply: level, nextLevel, status for BATTERY_STATUS; charge, level, status, external power
        /// for UNIFIED_BATTERY. The status byte sits at index 2 in both. Null if there is no answer.
        /// </summary>
        public byte[] GetBattery(out int error)
        {
            error = HidppLink.ErrTimeout;
            if (BatteryIndex == 0) return null;
            int function = BatteryFeature == 0x1004 ? 1 : 0;
            for (int i = 0; i < 3; i++)
            {
                byte[] r = Link.Request(Device, BatteryIndex, function, null, 800, out error);
                if (r != null) return r;
                if (error == HidppLink.ErrWrite || Link.Broken) break;
            }
            return null;
        }

        /// <summary>Battery status byte: 1..4 are the charging states, so the cable is plugged in.</summary>
        public static bool IsExternalPower(int status) { return status >= 1 && status <= 4; }

        /// <summary>
        /// True when the keyboard reports that it is on its charging cable.
        /// known = false when it has no battery feature or did not answer.
        /// </summary>
        public bool ReadExternalPower(out bool known)
        {
            int error;
            byte[] r = GetBattery(out error);
            known = r != null && r.Length >= 3;
            return known && IsExternalPower(r[2]);
        }

        public bool Ping(int timeoutMs)
        {
            mark = (mark % 250) + 1;
            if (Link.Send(Device, 0x00, 1, new byte[] { 0, 0, (byte)mark }, Link.SoftwareId, timeoutMs) != 0) return false;
            double deadline = HidppLink.NowMs + timeoutMs;
            while (true)
            {
                double left = deadline - HidppLink.NowMs;
                if (left <= 0) return false;
                int err;
                byte[] r = Link.Receive(Device, 0x00, 1, Link.SoftwareId, (int)Math.Ceiling(left), out err);
                if (r == null || r.Length < 3) return false;
                if (r[2] == (byte)mark) return true;   // an older ping's late answer has another mark
            }
        }

        // Sorts an incoming report into the pulse result. Anything else is kept for TakeOthers().
        private void Classify(HidReport r, PulseResult res, double t0, byte fsOff, byte fsOn)
        {
            byte[] b = r.Data;
            if (b.Length >= 7 && (b[0] == 0x10 || b[0] == 0x11) && (b[1] == (byte)Device || b[1] == (byte)(Device ^ 0xFF)))
            {
                if (b[2] == (byte)Index && b[3] == fsOff) { res.OffAcked = true; res.OffReplyMs = r.Ms - t0; return; }
                if (b[2] == (byte)Index && b[3] == fsOn) { res.OnAcked = true; res.OnReplyMs = r.Ms - t0; return; }
                if (b[2] == 0xFF && b[3] == (byte)Index && (b[4] == fsOff || b[4] == fsOn)) { res.Error = b[5]; return; }
                if (b[2] == 0x8F && b[3] == (byte)Index && (b[4] == fsOff || b[4] == fsOn)) { res.Error = 0x100 + b[5]; return; }
            }
            Link.Stash(r);
        }

        /// <summary>
        /// Switches the backlight off and straight back on, which restarts the keyboard's own timer.
        /// Wakes the link up first, see PulseNow for the rest.
        /// </summary>
        public PulseResult Pulse(byte[] off, byte[] on, double gapMs, bool waitOffReply)
        {
            // A Bluetooth keyboard only listens about twice a second while idle. A ping wakes the
            // link up so that OFF and ON travel in consecutive radio slots.
            double a = HidppLink.NowMs;
            bool awake = Ping(700) || Ping(900);
            double wakeMs = HidppLink.NowMs - a;
            PulseResult res;
            if (awake)
            {
                res = PulseNow(off, on, gapMs, waitOffReply);
            }
            else
            {
                res = new PulseResult();
                res.Error = HidppLink.ErrTimeout;
                res.Note = "no answer to ping";
            }
            res.WakeOk = awake;
            res.WakeMs = wakeMs;
            return res;
        }

        /// <summary>
        /// The tight pulse. Call it right after a reply from the keyboard, while the link is awake.
        /// ON is written when gapMs has passed since OFF, or (if waitOffReply) as soon as the keyboard
        /// confirms OFF, whichever comes first. ON is repeated until the keyboard confirms it.
        ///
        /// Measured on an MX Keys over Bluetooth: when two commands reach the keyboard in the same radio
        /// slot, it handles the second one only. So when the radio has to send OFF twice, OFF arrives
        /// together with ON and is dropped: nothing blinks and the timer is not restarted. The result
        /// then has OnAcked without OffAcked, and the caller repeats the refresh with PulseConfirmed.
        /// </summary>
        public PulseResult PulseNow(byte[] off, byte[] on, double gapMs, bool waitOffReply)
        {
            PulseResult res = new PulseResult();
            res.WakeOk = true;
            Thread th = Thread.CurrentThread;
            ThreadPriority old = th.Priority;
            byte fsOff = (byte)((1 << 4) | SwOff);
            byte fsOn = (byte)((1 << 4) | SwOn);
            try
            {
                th.Priority = ThreadPriority.Highest;
                Link.StashPending();
                double t0 = HidppLink.NowMs;
                if (Link.Send(Device, Index, 1, off, SwOff, 250) != 0)
                {
                    res.Error = HidppLink.ErrWrite;
                    res.Note = "could not write OFF";
                    return res;
                }
                res.OffSends = 1;
                while (true)
                {
                    double left = gapMs - (HidppLink.NowMs - t0);
                    if (left <= 0) break;
                    // Waiting for the confirmation can sleep. A fixed gap is timed by spinning, which is exact.
                    HidReport r = waitOffReply ? Link.Take((int)Math.Ceiling(left)) : Link.Take(0);
                    if (r != null)
                    {
                        Classify(r, res, t0, fsOff, fsOn);
                        if (waitOffReply && res.OffAcked) break;
                        continue;
                    }
                    if (Link.Broken) break;
                    if (!waitOffReply) Thread.SpinWait(30);
                }

                res.GapMs = HidppLink.NowMs - t0;
                Link.Send(Device, Index, 1, on, SwOn, 250);
                res.OnSends = 1;
                th.Priority = old;
                AwaitOn(res, on, t0, fsOff, fsOn);
                if (!res.OnAcked) return res;
                // The keyboard answers in the order it worked, so the OFF confirmation comes first. The
                // wait only covers two reports that were read at the same moment, and it has to be short:
                // the keyboard stops listening soon after its last answer, and a repeat should get in before.
                double grace = HidppLink.NowMs + 3;
                while (!res.OffAcked)
                {
                    double left = grace - HidppLink.NowMs;
                    if (left <= 0) break;
                    HidReport r = Link.Take((int)Math.Ceiling(left));
                    if (r == null) break;
                    Classify(r, res, t0, fsOff, fsOn);
                }
                if (!res.OffAcked) res.Note = "OFF was dropped";
                else res.Error = 0;
                return res;
            }
            finally
            {
                th.Priority = old;
            }
        }

        /// <summary>
        /// The careful pulse: ON is only written once the keyboard has confirmed OFF, so the two can
        /// never reach it together. If no confirmation comes, the keyboard is asked whether it is off,
        /// and OFF is written once more if it is not. ON is written in every case, so the light is
        /// never left off. OffAcked says whether the keyboard went through OFF, which is what restarts
        /// its timer. Call it right after a reply from the keyboard, while the link is awake.
        /// </summary>
        public PulseResult PulseConfirmed(byte[] off, byte[] on, int offWaitMs)
        {
            PulseResult res = new PulseResult();
            res.WakeOk = true;
            Thread th = Thread.CurrentThread;
            ThreadPriority old = th.Priority;
            byte fsOff = (byte)((1 << 4) | SwOff);
            byte fsOn = (byte)((1 << 4) | SwOn);
            string trouble = "";
            try
            {
                th.Priority = ThreadPriority.Highest;   // so that ON follows the OFF confirmation without delay
                Link.StashPending();
                double t0 = HidppLink.NowMs;
                for (int attempt = 0; attempt < 2 && !res.OffAcked && !Link.Broken; attempt++)
                {
                    if (Link.Send(Device, Index, 1, off, SwOff, 250) != 0)
                    {
                        trouble = "could not write OFF";
                        break;
                    }
                    res.OffSends++;
                    res.Error = 0;
                    double deadline = HidppLink.NowMs + offWaitMs;
                    while (!res.OffAcked && res.Error == 0)
                    {
                        double left = deadline - HidppLink.NowMs;
                        if (left <= 0) break;
                        HidReport r = Link.Take((int)Math.Ceiling(left));
                        if (r == null) break;
                        Classify(r, res, t0, fsOff, fsOn);
                    }
                    if (res.OffAcked || Link.Broken) break;
                    trouble = res.Error != 0 ? "OFF was refused, error " + res.Error : "OFF was not confirmed";

                    // No confirmation. Asking for the settings wakes a sleeping link, and the answer
                    // shows whether OFF arrived after all.
                    int error;
                    byte[] config = GetConfig(700, 2, out error);
                    if (config == null || config.Length < 1)
                    {
                        trouble = "no answer after OFF";
                        break;
                    }
                    if (config[0] == 0)
                    {
                        res.OffAcked = true;
                        res.OffReplyMs = HidppLink.NowMs - t0;
                    }
                }

                res.Error = 0;
                res.GapMs = HidppLink.NowMs - t0;
                Link.Send(Device, Index, 1, on, SwOn, 250);
                res.OnSends = 1;
                th.Priority = old;
                AwaitOn(res, on, t0, fsOff, fsOn);
                if (res.OnAcked)
                {
                    res.Error = 0;
                    if (!res.OffAcked) res.Note = trouble.Length > 0 ? trouble : "OFF was not confirmed";
                }
                return res;
            }
            finally
            {
                th.Priority = old;
            }
        }

        // ON has been written once. Waits for the keyboard to confirm it, and writes it again while it does not.
        private void AwaitOn(PulseResult res, byte[] on, double t0, byte fsOff, byte fsOn)
        {
            int[] waits = { 80, 200, 500, 1000, 1500 };
            for (int i = 0; i < waits.Length && !res.OnAcked && !Link.Broken; i++)
            {
                if (i > 0)
                {
                    Link.Send(Device, Index, 1, on, SwOn, 250);
                    res.OnSends++;
                }
                double deadline = HidppLink.NowMs + waits[i];
                while (!res.OnAcked)
                {
                    double left = deadline - HidppLink.NowMs;
                    if (left <= 0) break;
                    HidReport r = Link.Take((int)Math.Ceiling(left));
                    if (r == null) break;
                    Classify(r, res, t0, fsOff, fsOn);
                }
            }
            if (!res.OnAcked)
            {
                if (res.Error == 0) res.Error = HidppLink.ErrTimeout;
                res.Note = "ON was not confirmed";
            }
        }
    }
}
