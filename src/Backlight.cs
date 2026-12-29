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
        private int featureSetIndex = -1;       // see FeatureIndex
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

        // Looks a feature up. Root answers with an index only, not with the feature it answers for, so
        // when a lookup had to be sent twice, the late answer to the first send can pass for the answer to
        // the next lookup. That happened on Dec 9 2026 (the keyboard's name came out as its battery data),
        // and a wrong index sends commands to the wrong feature. So answers that came in before are put
        // aside, an index found is confirmed through FeatureSet, whose answer names the feature at that
        // index, and an index that does not check out is looked up again. featureSet is FeatureSet's
        // index once confirmed (1), 0 when this keyboard has none to use, -1 while not known: kept by the caller.
        private static int FeatureIndex(HidppLink link, int device, int feature, int timeoutMs, int tries,
            ref int featureSet, out int version, out int error)
        {
            version = 0;
            error = HidppLink.ErrTimeout;
            int zeros = 0;
            for (int round = 0; round < 3; round++)
            {
                if (round > 0) Thread.Sleep(timeoutMs);     // lets a late answer arrive, to be put aside
                link.StashPending();
                int index = AskRoot(link, device, feature, link.SoftwareId, timeoutMs, tries, out version, out error);
                if (index < 0) return -1;
                if (featureSet < 0)
                {
                    featureSet = FindFeatureSet(link, device, timeoutMs);
                    if (featureSet < 0) break;              // not clear yet: no answer for now
                }
                if (featureSet == 0) return index;          // nothing to confirm with: as before
                if (index == 0)
                {
                    // "Not there" cannot be confirmed through FeatureSet, and a late answer about a missing
                    // feature says 0 too. So it counts once Root has said it twice.
                    if (++zeros < 2) continue;
                    return 0;
                }
                int atVersion;
                int at = FeatureAt(link, device, featureSet, index, timeoutMs, out atVersion);
                if (at == feature) { version = atVersion; return index; }
            }
            version = 0;
            error = HidppLink.ErrTimeout;
            return -1;
        }

        private static int AskRoot(HidppLink link, int device, int feature, int swId, int timeoutMs, int tries, out int version, out int error)
        {
            version = 0;
            error = HidppLink.ErrTimeout;
            for (int i = 0; i < tries; i++)
            {
                byte[] r = link.Request(device, 0x00, 0, new byte[] { (byte)(feature >> 8), (byte)feature, 0 }, swId, timeoutMs, out error);
                if (r != null && r.Length >= 3) { version = r[2]; error = 0; return r[0]; }
                if (error != HidppLink.ErrTimeout) return -1;   // HID++ error: not a HID++ 2.0 device, or nothing in this slot
            }
            return -1;
        }

        private const int FeatureSetFeature = 0x0001;
        private const int FeatureSetRefused = -2;
        private const int FeatureSetAskId = 0x6;        // software id of the question where FeatureSet is, and of no other

        // FeatureSet sits at index 1. That index is used only once Root has said so and FeatureSet itself,
        // asked what is at index 1, has named itself: no command goes to an index that could hold another
        // feature. Without FeatureSet no index can be confirmed, so it must not count as missing because of answers
        // to other questions: Root is asked under a software id of its own, and FeatureSet counts as missing only
        // after the same other answer three times. (Under the engine's usual id, foreign answers of only two kinds
        // were three times the same soon enough: the check with late answers on purpose, 2026-12-29.)
        // 1 = confirmed, 0 = cannot be used, -1 = not clear yet.
        private static int FindFeatureSet(HidppLink link, int device, int timeoutMs)
        {
            int last = int.MinValue;
            int same = 0;
            for (int i = 0; i < 3; i++)
            {
                if (i > 0) Thread.Sleep(timeoutMs);
                link.StashPending();
                int version, error;
                int index = AskRoot(link, device, FeatureSetFeature, FeatureSetAskId, timeoutMs, 2, out version, out error);
                if (index < 0) return -1;
                if (index == 1)
                {
                    int atVersion;
                    int at = FeatureAt(link, device, 1, 1, timeoutMs, out atVersion);
                    if (at == FeatureSetFeature) return 1;
                    if (at == -1) return -1;
                    index = -1;     // Root says 1, but what is there does not call itself FeatureSet
                }
                if (index == last) same++;
                else { last = index; same = 1; }
            }
            return same >= 3 ? 0 : -1;
        }

        // The feature at an index, as FeatureSet names it, with its version. -1 = no answer,
        // FeatureSetRefused = an error answer.
        private static int FeatureAt(HidppLink link, int device, int featureSet, int index, int timeoutMs, out int version)
        {
            version = 0;
            int error = HidppLink.ErrTimeout;
            for (int i = 0; i < 2; i++)
            {
                byte[] r = link.Request(device, featureSet, 1, new byte[] { (byte)index }, timeoutMs, out error);
                if (r != null && r.Length >= 2) { version = r.Length >= 4 ? r[3] : 0; return (r[0] << 8) | r[1]; }
                if (error != HidppLink.ErrTimeout) break;
            }
            return error == HidppLink.ErrTimeout || error == HidppLink.ErrWrite || error == Busy ? -1 : FeatureSetRefused;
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
            int featureSet = -1;
            int index = FeatureIndex(link, device, 0x1982, timeoutMs, tries, ref featureSet, out version, out error);
            if (index < 0) return null;
            if (index == 0) { error = NoBacklight; return null; }
            BacklightTarget t = new BacklightTarget(link, device);
            t.Index = index;
            t.Version = version;
            int v, e;
            // No clear answer about the battery or the name: the whole keyboard is looked at again later,
            // rather than kept without them.
            int battery = FeatureIndex(link, device, 0x1000, timeoutMs, 2, ref featureSet, out v, out e);
            if (battery < 0) { error = HidppLink.ErrTimeout; return null; }
            if (battery > 0)
            {
                t.BatteryIndex = battery;
                t.BatteryFeature = 0x1000;
            }
            else
            {
                battery = FeatureIndex(link, device, 0x1004, timeoutMs, 2, ref featureSet, out v, out e);
                if (battery < 0) { error = HidppLink.ErrTimeout; return null; }
                if (battery > 0)
                {
                    t.BatteryIndex = battery;
                    t.BatteryFeature = 0x1004;
                }
            }
            int nameIndex = FeatureIndex(link, device, 0x0005, timeoutMs, 2, ref featureSet, out v, out e);
            if (nameIndex < 0) { error = HidppLink.ErrTimeout; return null; }
            if (nameIndex > 0) t.Name = ReadName(link, device, nameIndex, timeoutMs);
            t.featureSetIndex = featureSet;
            error = 0;
            return t;
        }

        private static string ReadName(HidppLink link, int device, int nameIndex, int timeoutMs)
        {
            int err;
            byte[] r = AskSettled(link, device, nameIndex, 0, null, timeoutMs, out err);
            if (r == null || r.Length < 1) return "";
            int length = r[0];
            StringBuilder sb = new StringBuilder();
            while (sb.Length < length)
            {
                r = AskSettled(link, device, nameIndex, 1, new byte[] { (byte)sb.Length }, timeoutMs, out err);
                if (r == null) break;
                int before = sb.Length;
                for (int i = 0; i < r.Length && sb.Length < length; i++)
                {
                    if (r[i] < 0x20) break;         // the end of the name, or not a name at all
                    sb.Append((char)r[i]);
                }
                if (sb.Length == before) break;
            }
            return sb.ToString();
        }

        // One question, asked up to four times while it gets no answer: another program's command in the same
        // radio slot pushes it out, and without an answer the keyboard would have no name. After a second time,
        // the answer to the first may still come: it is waited for and put aside, so that the next question
        // cannot take it.
        private static byte[] AskSettled(HidppLink link, int device, int feature, int function, byte[] args, int timeoutMs, out int error)
        {
            error = HidppLink.ErrTimeout;
            link.StashPending();
            for (int i = 0; i < 4; i++)
            {
                byte[] r = link.Request(device, feature, function, args, timeoutMs, out error);
                if (r != null)
                {
                    if (i > 0)
                    {
                        Thread.Sleep(timeoutMs);
                        link.StashPending();
                    }
                    return r;
                }
                if (error != HidppLink.ErrTimeout) return null;
            }
            return null;
        }

        /// <summary>Calls a function of the backlight feature and waits for the reply.</summary>
        public byte[] Call(int function, byte[] args, int timeoutMs, int tries, out int error)
        {
            return CallFeature(Index, function, args, timeoutMs, tries, true, out error);
        }

        // Calls a function of the feature at this index and waits for the reply. A missing answer is
        // tried again. An error code from the keyboard is tried again only when retryErrors says so.
        private byte[] CallFeature(int index, int function, byte[] args, int timeoutMs, int tries, bool retryErrors, out int error)
        {
            return CallFeature(index, function, args, timeoutMs, tries, retryErrors, TakesTheLight(index, function, args), out error);
        }

        // takes: the command takes the light or the keys from the keyboard, so it does not go out after LetGoNow.
        private byte[] CallFeature(int index, int function, byte[] args, int timeoutMs, int tries, bool retryErrors, bool takes, out int error)
        {
            error = HidppLink.ErrTimeout;
            for (int i = 0; i < tries; i++)
            {
                byte[] r = null;
                if (!takes) r = Link.Request(Device, index, function, args, timeoutMs, out error);
                else
                {
                    int written;
                    Link.AwaitHandedOver();     // here, so that nobody waits for it inside the lock
                    lock (takeLock)     // with LetGoNow: no such command goes out after its commands
                    {
                        if (letGo) return null;
                        written = Link.Send(Device, index, function, args, Link.SoftwareId, timeoutMs);
                    }
                    if (written != 0) error = HidppLink.ErrWrite;
                    else r = Link.Receive(Device, index, function, Link.SoftwareId, timeoutMs, out error);
                }
                if (r != null) return r;
                if (error == HidppLink.ErrWrite || Link.Broken) break;
                if (!retryErrors && error != HidppLink.ErrTimeout) break;
            }
            return null;
        }

        // ---- the factory light test -------------------------------------------------------
        //
        // Logitech keyboards carry a light test for the production line: feature 0x18A1, which answers
        // once the "hidden features" switch 0x1E00 is on. It can switch each light of the keyboard on,
        // the backlight among them. A backlight that was switched on this way is not on the keyboard's
        // own timer: it stays on until the test is ended or the keyboard is switched off. This is what
        // the steady light of the engine uses. The test only lives in the keyboard's working memory;
        // nothing is stored.
        //
        // Measured on an MX Keys (Bluetooth, backlight feature version 1):
        //   0x1E00 function 0 reads the switch, function 1 sets it (one byte, 1 = on).
        //   0x18A1 function 0 lists the lights the keyboard has, function 1 reads which ones the test
        //   has switched on, function 2 sets them. Three bytes each. In the first byte 0x10 is the
        //   backlight (0x01 and 0x02 the battery light, 0x08 Caps Lock); a light whose bit is 0 is
        //   left to the keyboard.
        //   Without the switch the test answers with error 5.
        //   The test brightness is fixed and brighter than the levels the keys of the keyboard choose.
        //   While the keyboard's own backlight is enabled, its timer still switches the light off 5 s
        //   after the last key press, also while the test holds it: a dip at the end of every typing
        //   pause, however often the test command is repeated (seen at every 0.25 s). The next command
        //   brings the light back, but the dark moment shows.
        //   With the keyboard's own backlight switched off (BACKLIGHT2 setConfig, enabled 0) the test
        //   still lights the backlight, and the timer has nothing left to switch off: no dip. The
        //   brightness keys do nothing meanwhile. That switch is a documented setting, but the keyboard
        //   keeps it across power off, so whoever switches it off has to switch it back on: see
        //   SetOwnLight and the engine.
        //   Switching the hidden features off does not end the test: the light stays on.
        //   Switching the keyboard off and on ends the test and switches the hidden features off.
        //   After a visit to another computer over Easy-Switch the hidden features are off, but the test
        //   is still on.
        //   The answers to "set" (0x18A1 function 2, 0x1E00 function 1) carry no content, so an answer
        //   cannot be told from the late answer to an earlier "set". And a keyboard that gets two
        //   commands in one Bluetooth radio slot only acts on the second. Together that once left a
        //   test on that had been "ended": the end of a test is therefore read back, not assumed.
        //
        // The light map, measured 2026-12-09 on the same keyboard. Byte 1: 0x01 battery light green,
        // 0x02 red, both together orange, 0x08 Caps Lock, 0x10 the backlight. Byte 2 is always 0.
        // Byte 3: 0x01, 0x02, 0x04 the lights of Easy-Switch 1, 2 and 3. The animations play frames of
        // these bits (Animations.cs); every frame is masked with the list of function 0, so that a bit
        // the keyboard does not list is never sent. Lighting the battery light does not change the
        // brightness of the keys.

        private const int HiddenSwitchFeature = 0x1E00;
        private const int LightTestFeature = 0x18A1;
        private const byte LightTestBacklight = 0x10;
        private const int NotAllowed = 5;       // HID++ error: this feature needs the hidden switch
        private const int Busy = 8;             // HID++ error: ask again later

        private int hiddenIndex;
        private int lightTestIndex;
        private bool hiddenOn;                  // the switch is on because of us

        /// <summary>Lights were switched on through the factory light test (the backlight or a frame) and not released since.</summary>
        public bool LightTestOn { get; private set; }

        /// <summary>The lights the light test lists (function 0, three bytes), recorded by FindLightTest; null before that.</summary>
        public byte[] LightTestLights { get; private set; }

        /// <summary>The first FindLightTest found the hidden switch on: something else switched it on, here or on another computer.</summary>
        public bool HiddenFoundOn { get; private set; }

        /// <summary>
        /// The last LightTestHold found that the keyboard had forgotten the hidden switch: it was switched
        /// off and on, or came back from another computer, so it may have forgotten more than that.
        /// </summary>
        public bool Rearmed { get; private set; }

        /// <summary>Something of the light test is still switched on in the keyboard because of us.</summary>
        public bool LightTestArmed { get { return hiddenOn || LightTestOn; } }

        /// <summary>
        /// What the keyboard reported about the light test before this program touched it, for the log.
        /// A keyboard can come back from another computer, from being switched off, or from a crash
        /// of this program, and this tells what it kept.
        /// </summary>
        public string LightTestFound { get; private set; }

        /// <summary>
        /// Looks for the factory light test. 1 = the keyboard has it and it can switch the backlight,
        /// 0 = it cannot be used here (why says what is missing), -1 = the keyboard did not answer.
        /// Leaves the hidden switch on when the answer is 1, because the hold needs it.
        /// </summary>
        public int FindLightTest(out string why)
        {
            why = "";
            int version, error;
            int hidden = FeatureIndex(Link, Device, HiddenSwitchFeature, 700, 2, ref featureSetIndex, out version, out error);
            if (hidden < 0) { why = "no answer"; return -1; }
            if (hidden == 0) { why = "the keyboard has no switch for hidden features"; return 0; }
            int test = FeatureIndex(Link, Device, LightTestFeature, 700, 2, ref featureSetIndex, out version, out error);
            if (test < 0) { why = "no answer"; return -1; }
            if (test == 0) { why = "the keyboard has no factory light test"; return 0; }
            hiddenIndex = hidden;
            lightTestIndex = test;
            bool first = LightTestFound == null;
            if (first)
            {
                byte[] was = CallFeature(hiddenIndex, 0, null, 700, 2, false, out error);
                LightTestFound = was == null || was.Length < 1 ? "hidden features unknown"
                    : (was[0] != 0 ? "hidden features on" : "hidden features off");
                HiddenFoundOn = was != null && was.Length >= 1 && was[0] != 0;
            }
            if (!SwitchHidden(true, out error))
            {
                why = "the hidden features could not be switched on (error " + error + ")";
                return error == HidppLink.ErrTimeout || error == HidppLink.ErrWrite ? -1 : 0;
            }
            byte[] lights = CallFeature(lightTestIndex, 0, null, 700, 2, false, out error);
            if (lights == null && error == NotAllowed && SwitchHidden(true, out error))
            {
                // The switch did not take: its answer was that of an earlier command. Once more.
                lights = CallFeature(lightTestIndex, 0, null, 700, 2, false, out error);
            }
            if (lights != null)
            {
                LightTestLights = new byte[] { lights.Length > 0 ? lights[0] : (byte)0, lights.Length > 1 ? lights[1] : (byte)0, lights.Length > 2 ? lights[2] : (byte)0 };
            }
            if (lights == null)
            {
                why = "the light test did not list its lights (error " + error + ")";
                bool silent = error == HidppLink.ErrTimeout || error == HidppLink.ErrWrite;
                int ignored;
                SwitchHidden(false, out ignored);
                return silent ? -1 : 0;
            }
            if (lights.Length < 1 || (lights[0] & LightTestBacklight) == 0)
            {
                why = "the light test of this keyboard has no backlight";
                int ignored;
                SwitchHidden(false, out ignored);
                return 0;
            }
            if (first)
            {
                byte[] state = CallFeature(lightTestIndex, 1, null, 700, 2, false, out error);
                LightTestFound += state == null || state.Length < 3 ? ", light test unknown"
                    : ((state[0] & LightTestBacklight) != 0 ? ", light test on" : ", light test off");
            }
            return 1;
        }

        private bool SwitchHidden(bool on, out int error)
        {
            return SwitchHidden(on, false, out error);
        }

        // toShow: a light or a frame is to follow. After LetGoNow the hidden features stay off then, also for a dark
        // frame, which itself takes nothing. A release is never held back: it needs them on to reach the test.
        private bool SwitchHidden(bool on, bool toShow, out int error)
        {
            byte[] r = CallFeature(hiddenIndex, 1, new byte[] { (byte)(on ? 1 : 0) }, 700, 3, false, toShow, out error);
            if (r == null) return false;
            hiddenOn = on;
            return true;
        }

        /// <summary>
        /// Switches the backlight on through the factory light test, or confirms that it is.
        /// Meant to be repeated: see the notes above. Call FindLightTest first.
        /// </summary>
        public bool LightTestHold(out int error)
        {
            return LightTestShow(new byte[] { LightTestBacklight, 0, 0 }, out error);
        }

        /// <summary>
        /// Sets the light test to these lights, masked with the lights it lists (byte 2 always 0), and waits
        /// for the answer: one frame of an animation, or the backlight alone for a hold. Rearms the hidden
        /// switch when the keyboard has forgotten it, as LightTestHold always did. Call FindLightTest first.
        /// </summary>
        public bool LightTestShow(byte[] lights, out int error)
        {
            return LightTestShow(lights, 700, out error);
        }

        /// <summary>
        /// LightTestShow with a longer wait for the answer: the first frame of an animation goes out while the radio
        /// may still be in its slow rhythm, and a resend after 0.7 s can share a radio slot with the first send.
        /// </summary>
        public bool LightTestShow(byte[] lights, int waitMs, out int error)
        {
            error = NoBacklight;
            Rearmed = false;
            if (hiddenIndex <= 0 || lightTestIndex <= 0) return false;
            byte[] frame = Masked(lights);
            if (!hiddenOn && !SwitchHidden(true, true, out error)) return false;
            byte[] r = CallFeature(lightTestIndex, 2, frame, waitMs, 2, false, out error);
            if (r == null && error == NotAllowed)
            {
                // The keyboard has forgotten the switch, as it does when it is switched off and on,
                // or when it comes back from another computer. Or LetGoNow has just switched it off.
                hiddenOn = false;
                Rearmed = true;
                if (!SwitchHidden(true, true, out error)) return false;
                r = CallFeature(lightTestIndex, 2, frame, waitMs, 2, false, out error);
            }
            if (r == null) return false;
            LightTestOn = true;
            return true;
        }

        /// <summary>
        /// Reads the light test's state (function 1), which changes nothing, once. The keyboard's radio dozes off some
        /// 20 ms after an exchange and then takes 0.35 to 1.4 s to hear the next command; while an animation plays,
        /// these reads keep it awake between the frames. True when the keyboard answered, also with an error code
        /// (with the hidden switch off it answers 5): an answer is an exchange all the same.
        /// </summary>
        public bool LightTestPing(int waitMs, out int error)
        {
            error = NoBacklight;
            if (lightTestIndex <= 0) return false;
            Link.StashPending();
            byte[] r = CallFeature(lightTestIndex, 1, null, waitMs, 1, false, out error);
            return r != null || (error > 0 && error < 0x100);
        }

        // Only the lights the keyboard listed; before the list is known, only the light map.
        private byte[] Masked(byte[] lights)
        {
            byte[] list = LightTestLights ?? new byte[] { 0x1B, 0, 0x07 };
            byte[] frame = new byte[3];
            if (lights == null) return frame;
            if (lights.Length > 0) frame[0] = (byte)(lights[0] & list[0]);
            if (lights.Length > 2) frame[2] = (byte)(lights[2] & list[2]);
            return frame;
        }

        /// <summary>
        /// Whether a keyboard that was just found carries something of the light test: from another computer
        /// that runs this program, from a run of this program that ended hard, or from an animation cut off.
        /// leftOn: the hidden switch was on, or the test has a light on. Then the hidden switch stays on and
        /// LightTestArmed is true, so that a release ends it. With nothing left on, the hidden switch is
        /// switched off again and read back. Returns FindLightTest's 1, 0 or -1, and -1 when the switch does
        /// not read back as off or the state cannot be read.
        /// </summary>
        public int LookForLeftover(out bool leftOn, out string why)
        {
            leftOn = false;
            int found = FindLightTest(out why);
            if (found != 1) return found;
            int error;
            byte[] state = CallFeature(lightTestIndex, 1, null, 700, 2, false, out error);
            bool testOn = state != null && state.Length >= 3 && (state[0] != 0 || state[1] != 0 || state[2] != 0);
            if (HiddenFoundOn || testOn)
            {
                leftOn = true;
                // A state that could not be read may hide a light: the release reads it back anyway.
                if (testOn || state == null || state.Length < 3) LightTestOn = true;
                return 1;
            }
            if (state == null || state.Length < 3)
            {
                why = "the state of the light test could not be read (error " + error + ")";
                int ignored;
                SwitchHidden(false, out ignored);     // as it was found
                return -1;
            }
            // Nothing left on: the hidden switch goes off again, as it was found, and is read back.
            for (int round = 0; round < 5; round++)
            {
                Link.StashPending();
                byte[] r = CallFeature(hiddenIndex, 1, new byte[] { 0 }, 700, 2, false, out error);
                if (r == null) continue;
                Link.StashPending();
                byte[] check = CallFeature(hiddenIndex, 0, null, 700, 2, false, out error);
                if (check != null && check.Length >= 1 && check[0] == 0)
                {
                    hiddenOn = false;
                    return 1;
                }
            }
            why = "the hidden switch did not read back as off";
            return -1;
        }

        /// <summary>
        /// Ends the factory light test and switches the hidden features off again, which hands the
        /// backlight back to the keyboard. True once the keyboard has shown both when asked for its
        /// state; until then LightTestArmed stays true, and the call can be repeated. Also true, with
        /// its error code, when the keyboard refused: then there is nothing left to try.
        /// </summary>
        public bool LightTestRelease(out int error)
        {
            error = 0;
            if (hiddenIndex <= 0 || lightTestIndex <= 0) return true;
            if (!hiddenOn && !LightTestOn) return true;

            // The test is ended even if no hold was ever confirmed: the keyboard may have taken one
            // whose answer got lost. And the answer to "end the test" is not taken as proof, see the
            // notes above: the keyboard is asked for the state of the test until it reads "all off".
            byte[] off = new byte[] { 0, 0, 0 };
            bool ended = false;
            bool cannotAsk = false;
            for (int round = 0; round < 5 && !ended; round++)
            {
                Link.StashPending();
                byte[] r = CallFeature(lightTestIndex, 2, off, 700, 2, false, out error);
                if (r == null && error == NotAllowed)
                {
                    // The switch is off: the keyboard was switched off and on, or it took an earlier
                    // "switch off". The test can only be reached with the switch on.
                    if (SwitchHidden(true, out error)) continue;
                }
                if (r == null)
                {
                    if (Refused(error)) return GaveUp(error, out error);
                    return false;       // no answer: to be asked again
                }
                Link.StashPending();
                byte[] state = CallFeature(lightTestIndex, 1, null, 700, 2, false, out error);
                if (state == null)
                {
                    if (error == NotAllowed) continue;
                    if (!Refused(error)) return false;
                    cannotAsk = true;       // a keyboard that cannot be asked: the answer above has to do
                    break;
                }
                ended = state.Length >= 3 && state[0] == 0 && state[1] == 0 && state[2] == 0;
            }
            if (!ended && !cannotAsk)
            {
                error = HidppLink.ErrTimeout;
                return false;
            }
            LightTestOn = false;

            for (int round = 0; round < 5; round++)
            {
                Link.StashPending();
                byte[] r = CallFeature(hiddenIndex, 1, new byte[] { 0 }, 700, 2, false, out error);
                if (r == null)
                {
                    if (Refused(error)) return GaveUp(error, out error);
                    return false;
                }
                Link.StashPending();
                byte[] state = CallFeature(hiddenIndex, 0, null, 700, 2, false, out error);
                if (state == null)
                {
                    if (Refused(error)) return GaveUp(error, out error);
                    return false;
                }
                if (state.Length >= 1 && state[0] == 0)
                {
                    hiddenOn = false;
                    error = 0;
                    return true;
                }
            }
            error = HidppLink.ErrTimeout;
            return false;
        }

        // ---- letting go at once -------------------------------------------------------------
        //
        // When a PC with modern standby goes to sleep, Windows stops this program within about half a second of
        // the display going off (measured on 2026-12-29). Handing the light back takes a dozen questions, and the
        // keyboard's radio naps for up to 0.9 s before it hears the first: the light stayed on through the sleep.
        // So everything is given back in one series of commands, which Windows delivers also while the program is
        // stopped (HidppLink.HandOver). The two that put the light out go first, and then once more, because the
        // first two of a series once got no answer. The release that follows, right away or after the wake, confirms.

        private const int LetGoId = 0x5;        // software id of these commands: nobody waits for their answers

        private readonly object takeLock = new object();
        private volatile bool letGo;
        private volatile bool ownLightSentOn;   // LetGoNow sent the own backlight on, and no release has seen it yet
        private volatile byte[] configSeen;     // what the keyboard reported when its own backlight was last to go off

        /// <summary>LetGoNow was called: no command that takes the light goes out until TakeAgain.</summary>
        public bool LetGo { get { return letGo; } }

        /// <summary>
        /// Gives everything back without waiting for an answer: the light test ended, the own backlight on, the hidden
        /// features off, the Easy-Switch keys with the keyboard. For the moment the PC goes to sleep; may be called from
        /// any thread. With onlyLight just the two commands that put the light out, for when there is time for a release
        /// before the sleep. Until TakeAgain nothing that takes the light or the keys goes out, not even the second try
        /// of a command under way, or the next step of a hold that is just starting. What was switched still counts as
        /// switched, so the usual release has to follow. Returns the number of commands sent.
        /// </summary>
        public int LetGoNow(bool onlyLight)
        {
            lock (takeLock) { letGo = true; }
            bool test = LightTestArmed && hiddenIndex > 0 && lightTestIndex > 0;
            byte[] config = configSeen;
            bool own = OwnLightOff && config != null;
            int[] keys = SwitchKeysDiverted && reprogIndex > 0 ? switchKeys : null;
            System.Collections.Generic.List<byte[]> series = new System.Collections.Generic.List<byte[]>();
            // Through a receiver or a cable nobody has measured which commands of a quick series arrive. There only the
            // two that put the light out are sent, and either of them is enough for that; the rest is up to the release.
            bool all = !onlyLight && Link.CanHandOver;
            for (int i = 0; i < (all ? 2 : 1); i++)
            {
                if (test) series.Add(Link.BuildRequest(Device, lightTestIndex, 2, new byte[] { 0, 0, 0 }, LetGoId));
                if (own) series.Add(Link.BuildRequest(Device, Index, 1, BuildSet(config, true, 0xFF), LetGoId));
            }
            if (test && all) series.Add(Link.BuildRequest(Device, hiddenIndex, 1, new byte[] { 0 }, LetGoId));
            if (keys != null && all)
            {
                foreach (int cid in keys)
                {
                    series.Add(Link.BuildRequest(Device, reprogIndex, 3, new byte[] { (byte)(cid >> 8), (byte)cid, DivertOff, 0, 0 }, LetGoId));
                }
            }
            if (series.Count == 0) return 0;
            if (own) ownLightSentOn = true;
            if (Link.CanHandOver) return Link.HandOver(series.ToArray());
            int sent = 0;
            foreach (byte[] report in series)
            {
                if (Link.Write(report, 250) == 0) sent++;
            }
            return sent;
        }

        /// <summary>The light may be taken again: the display is on, the sleep is over, or a release is done.</summary>
        public void TakeAgain()
        {
            letGo = false;
        }

        // Commands that take the light from the keyboard: lights of the light test on, the own backlight off, the
        // Easy-Switch keys to this program.
        private bool TakesTheLight(int index, int function, byte[] args)
        {
            if (args == null) return false;
            if (lightTestIndex > 0 && index == lightTestIndex && function == 2)
            {
                foreach (byte b in args) if (b != 0) return true;
                return false;
            }
            if (index == Index && function == 1) return args.Length > 0 && args[0] == 0;
            if (reprogIndex > 0 && index == reprogIndex && function == 3) return args.Length > 2 && args[2] == DivertOn;
            return false;
        }

        // The keyboard answered with a refusal, and asking again would not change that.
        private bool GaveUp(int refusal, out int error)
        {
            LightTestOn = false;
            hiddenOn = false;
            error = refusal;
            return true;
        }

        /// <summary>True for an error code that the keyboard itself answered with, other than "busy". Codes from 0x100 on
        /// come from a receiver (HID++ 1.0, see HidppLink.Receive): 0x109, for one, says the keyboard is out of reach.</summary>
        public static bool Refused(int error)
        {
            return error > 0 && error < 0x100 && error != Busy;
        }

        // ---- the keyboard's own backlight during a hold -----------------------------------

        /// <summary>The keyboard's own backlight was switched off by this program and is not confirmed on again.</summary>
        public bool OwnLightOff { get; private set; }

        /// <summary>
        /// Switches the keyboard's own backlight on or off (BACKLIGHT2 "enabled") and keeps every other
        /// setting as the keyboard reports it. True once the keyboard reads back as asked; changed says
        /// whether it had to be switched. Also true when the keyboard refused, with error set: asking
        /// again would not change that. False with no answer: to be called again.
        /// afterWrite, if given, runs right after each write has been confirmed and before it is read
        /// back: the engine sends the light test command there, so that a light the write took down is
        /// back after one radio slot.
        /// </summary>
        public bool SetOwnLight(bool on, Action afterWrite, out bool changed, out int error)
        {
            changed = false;
            error = HidppLink.ErrTimeout;
            for (int round = 0; round < 4; round++)
            {
                Link.StashPending();
                byte[] config = GetConfig(700, 2, out error);
                if (config == null || config.Length < 3) return false;
                if (!on) configSeen = config;
                if ((config[0] != 0) == on)
                {
                    if (on)
                    {
                        if (ownLightSentOn) changed = true;     // by LetGoNow, seen only now
                        ownLightSentOn = false;
                    }
                    OwnLightOff = !on;
                    error = 0;
                    return true;
                }
                // Counted as off from the first write on: a write whose answer gets lost may still have
                // switched it off, and then it has to be switched on again later.
                if (!on) OwnLightOff = true;
                changed = true;
                Link.StashPending();
                if (!SetConfig(BuildSet(config, on, 0xFF), out error) && Refused(error))
                {
                    // Nothing left to try, and the last reading said it is not as asked: off stays
                    // on, and on stays off. Either way there is nothing to undo.
                    OwnLightOff = false;
                    return true;
                }
                if (afterWrite != null) afterWrite();
            }
            error = HidppLink.ErrTimeout;
            return false;
        }

        // ---- the Easy-Switch keys -----------------------------------------------------------
        //
        // While the light is held, the light test is on and the keyboard's own backlight is off. A
        // keyboard that went over to another computer like that would keep its test light on over
        // there, and its own backlight off, until it is back here or switched off and on. So while the
        // light is held the engine takes over the Easy-Switch keys: REPROG_CONTROLS_V4 (0x1B04) can send
        // a key to the program instead of the keyboard ("divert"). The keyboard forgets that when it is
        // switched off; the kind it would remember ("persistently divert") is never used. A press then
        // reaches the engine, which hands the light back, gives the keys back, and tells the keyboard
        // to change over to that computer with CHANGE_HOST (0x1814), as the key would have done itself.
        //
        // Measured on an MX Keys (Bluetooth): 24 controls, among them the Easy-Switch keys 0xD1, 0xD2
        // and 0xD3, which can be diverted. CHANGE_HOST function 0 answers the number of computers (3)
        // and the one the keyboard is on now, counted from 0.

        private const int ReprogFeature = 0x1B04;
        private const int ChangeHostFeature = 0x1814;
        private const int FirstSwitchKey = 0xD1;        // Easy-Switch key 1; key 2 and 3 follow
        private const byte Divertable = 0x20;           // getCidInfo flags
        private const byte DivertOn = 0x03;             // setCidReporting: divert, and the divert bit is valid
        private const byte DivertOff = 0x02;            // setCidReporting: do not divert, and the divert bit is valid

        private int reprogIndex;
        private int changeHostIndex;
        private int[] switchKeys;

        /// <summary>How many computers the keyboard can be paired with, and the one it is on now (from 0).</summary>
        public int HostCount { get; private set; }
        public int CurrentHost { get; private set; }

        /// <summary>The Easy-Switch keys were handed to this program and not confirmed back with the keyboard.</summary>
        public bool SwitchKeysDiverted { get; private set; }

        /// <summary>FindEasySwitch found the keys, so they can be handed over and back.</summary>
        public bool SwitchKeysKnown { get { return reprogIndex > 0 && switchKeys != null; } }

        /// <summary>
        /// Looks for what it takes to handle the Easy-Switch keys. 1 = possible, 0 = not possible on this
        /// keyboard (why says why), -1 = the keyboard did not answer. Changes nothing in the keyboard.
        /// </summary>
        public int FindEasySwitch(out string why)
        {
            why = "";
            int version, error;
            int reprog = FeatureIndex(Link, Device, ReprogFeature, 700, 2, ref featureSetIndex, out version, out error);
            if (reprog < 0) { why = "no answer"; return -1; }
            if (reprog == 0) { why = "the keyboard cannot hand its keys to a program"; return 0; }
            int change = FeatureIndex(Link, Device, ChangeHostFeature, 700, 2, ref featureSetIndex, out version, out error);
            if (change < 0) { why = "no answer"; return -1; }
            if (change == 0) { why = "the keyboard cannot be told to change computers"; return 0; }
            byte[] host = CallFeature(change, 0, null, 700, 2, false, out error);
            if (host == null || host.Length < 2)
            {
                why = "the keyboard did not say which computer it is on (error " + error + ")";
                return host == null && !Refused(error) ? -1 : 0;
            }
            byte[] count = CallFeature(reprog, 0, null, 700, 2, false, out error);
            if (count == null || count.Length < 1)
            {
                why = "the keyboard did not list its keys (error " + error + ")";
                return count == null && !Refused(error) ? -1 : 0;
            }
            // The answer about a control names the control but not its place in the list. A late answer
            // about the control before shows up as the same control twice, and the control asked about
            // goes missing. Every control is in the list once, so a repeat means: read the list again.
            System.Collections.Generic.List<int> keys = null;
            for (int pass = 0; pass < 2 && keys == null; pass++)
            {
                if (pass > 0) Thread.Sleep(700);
                Link.StashPending();
                System.Collections.Generic.List<int> found = new System.Collections.Generic.List<int>();
                System.Collections.Generic.HashSet<int> seen = new System.Collections.Generic.HashSet<int>();
                bool repeat = false;
                for (int i = 0; i < count[0] && found.Count < 3; i++)
                {
                    byte[] info = CallFeature(reprog, 1, new byte[] { (byte)i }, 700, 2, false, out error);
                    if (info == null)
                    {
                        if (Refused(error)) continue;
                        why = "no answer";
                        return -1;
                    }
                    if (info.Length < 5) continue;
                    int cid = (info[0] << 8) | info[1];
                    if (!seen.Add(cid)) { repeat = true; break; }
                    if (cid >= FirstSwitchKey && cid < FirstSwitchKey + 3 && (info[4] & Divertable) != 0) found.Add(cid);
                }
                if (!repeat) keys = found;
            }
            if (keys == null) { why = "no clear answer about its keys"; return -1; }
            if (keys.Count == 0) { why = "its Easy-Switch keys cannot be handed to a program"; return 0; }
            reprogIndex = reprog;
            changeHostIndex = change;
            HostCount = host[0];
            CurrentHost = host[1];
            switchKeys = keys.ToArray();
            return 1;
        }

        /// <summary>
        /// Hands the Easy-Switch keys to this program (divert = true) or back to the keyboard, and reads
        /// each key back. True once every key reads back as asked, or when the keyboard refused (error
        /// set): asking again would not change that. False with no answer: to be called again.
        /// changed says whether any key had to be switched. Call FindEasySwitch first; giving the keys
        /// back without it does nothing and is true.
        /// </summary>
        public bool DivertSwitchKeys(bool divert, out bool changed, out int error)
        {
            changed = false;
            error = 0;
            if (reprogIndex <= 0 || switchKeys == null)
            {
                if (divert) error = NoBacklight;
                return !divert;
            }
            int refusal = 0;
            // Believed to be the other way round already: then each key is switched first and read
            // back after, which saves a question per key when the keyboard is about to leave.
            bool believedOther = SwitchKeysDiverted != divert;
            foreach (int cid in switchKeys)
            {
                byte hi = (byte)(cid >> 8), lo = (byte)cid;
                bool done = false, refused = false;
                bool write = believedOther;
                for (int round = 0; round < 3 && !done && !refused; round++)
                {
                    if (write)
                    {
                        if (divert) SwitchKeysDiverted = true;  // from the first try on, as with the backlight
                        changed = true;
                        Link.StashPending();
                        byte[] r = CallFeature(reprogIndex, 3, new byte[] { hi, lo, divert ? DivertOn : DivertOff, 0, 0 }, 700, 2, false, out error);
                        if (r == null && Refused(error))
                        {
                            refused = true;
                            break;
                        }
                    }
                    write = true;
                    Link.StashPending();
                    byte[] state = CallFeature(reprogIndex, 2, new byte[] { hi, lo }, 700, 2, false, out error);
                    if (state == null)
                    {
                        if (!Refused(error)) return false;
                        refused = true;
                        break;
                    }
                    // Unlike the light test, this answer names its key, so a late answer cannot pass for it.
                    done = state.Length >= 3 && state[0] == hi && state[1] == lo && ((state[2] & 0x01) != 0) == divert;
                }
                if (refused)
                {
                    refusal = error;
                    continue;
                }
                if (!done)
                {
                    error = HidppLink.ErrTimeout;
                    return false;
                }
            }
            // A refused divert may have left some keys diverted: the caller gives them back.
            if (!divert || refusal == 0) SwitchKeysDiverted = divert;
            error = refusal;
            return true;
        }

        /// <summary>
        /// The computer (from 0) whose Easy-Switch key a "diverted keys" notification shows pressed,
        /// when that is not the computer the keyboard is on now. -1 for any other report.
        /// </summary>
        public int SwitchKeyPressed(byte[] b)
        {
            if (reprogIndex <= 0 || b == null || b.Length < 6) return -1;
            if (b[2] != (byte)reprogIndex || b[3] != 0x00) return -1;   // event 0, sent by the keyboard itself
            for (int i = 4; i + 1 < b.Length && i < 12; i += 2)
            {
                int cid = (b[i] << 8) | b[i + 1];
                int host = cid - FirstSwitchKey;
                if (host >= 0 && host < 3 && host < HostCount && host != CurrentHost) return host;
            }
            return -1;
        }

        /// <summary>
        /// Tells the keyboard to change over to another computer (from 0), as its Easy-Switch key would.
        /// The keyboard leaves at once, so no answer is awaited. False if it could not be written.
        /// </summary>
        public bool SwitchHost(int host)
        {
            if (changeHostIndex <= 0) return false;
            Link.StashPending();
            return Link.Send(Device, changeHostIndex, 1, new byte[] { (byte)host }, Link.SoftwareId, 250) == 0;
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
        /// The charge in percent from the first two bytes of a battery reply or notification,
        /// or 0 when the keyboard does not say. Most keyboards only know a few steps.
        /// </summary>
        public static int BatteryPercent(int feature, int first, int second)
        {
            if (first > 0 && first <= 100) return first;
            if (feature != 0x1004) return 0;
            // UNIFIED_BATTERY without a percentage: critical, low, good, full as bits 0..3
            if ((second & 0x01) != 0) return 5;
            if ((second & 0x02) != 0) return 15;
            if ((second & 0x04) != 0) return 50;
            if ((second & 0x08) != 0) return 100;
            return 0;
        }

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
