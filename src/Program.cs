// The tray program around the keep-alive engine: an icon near the clock with the battery switch,
// the steady light and animations switches, pause, "start with Windows", the settings file and the log.
// Written in C# 5 so that the compiler that ships with Windows can build it.
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Globalization;
using System.IO;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;
using System.Windows.Forms;
using Microsoft.Win32;

[assembly: AssemblyTitle("MX Keys Always Lit")]
[assembly: AssemblyProduct("MX Keys Always Lit")]
[assembly: AssemblyDescription("Keeps the backlight of a Logitech MX Keys keyboard on")]
[assembly: AssemblyVersion("1.3.0.0")]
[assembly: AssemblyFileVersion("1.3.0.0")]

namespace MxBacklight
{
    /// <summary>A small log file next to the program. Starts over when it reaches about 1 MB.</summary>
    internal sealed class FileLog
    {
        private const long MaxBytes = 1000000;
        private readonly string path;
        private readonly object gate = new object();

        public FileLog(string path)
        {
            this.path = path;
        }

        public string FilePath { get { return path; } }

        public void Write(string message)
        {
            string line = DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss.fff", CultureInfo.InvariantCulture)
                + " " + message + Environment.NewLine;
            lock (gate)
            {
                try
                {
                    FileInfo file = new FileInfo(path);
                    if (file.Exists && file.Length > MaxBytes)
                    {
                        string previous = path + ".1";
                        if (File.Exists(previous)) File.Delete(previous);
                        File.Move(path, previous);
                    }
                    File.AppendAllText(path, line, Encoding.UTF8);
                }
                catch
                {
                    // Logging must never break the program.
                }
            }
        }
    }

    /// <summary>Reads the settings file, and writes one with the defaults the first time.</summary>
    public static class SettingsFile
    {
        private const string Template = @"# MX Keys Always Lit - settings
# Lines that start with # are comments. A change takes effect the next time the program
# starts: right-click its icon near the clock, choose Exit, then start it again.

# Keep the backlight on while the keyboard is plugged into its charging cable.
# There the keyboard's own timer is 5 minutes, so one refresh every few minutes is enough,
# and the short blink that comes with a refresh is rarely seen.
KeepLitOnCable = yes

# Seconds between two refreshes on the charging cable. Has to stay below those 5 minutes.
PoweredIntervalSeconds = 240

# Keep the backlight on while the keyboard runs on battery.
# On battery the keyboard switches its backlight off 5 seconds after the last key press, so
# it has to be refreshed every 4 seconds. Every refresh shows as a short blink, and a light
# that never goes out empties the keyboard's battery much sooner.
# The menu of the icon near the clock has a switch for this setting.
KeepLitOnBattery = no

# Seconds between two refreshes on battery, from 1 to 4.3. Anything longer lets the light go out.
BatteryIntervalSeconds = 4

# Steady light: hold the backlight on with the keyboard's own factory light test instead of
# refreshing it. There is no blink at all, on battery and on the cable. The price:
#   - the light has one fixed, full brightness, and the brightness keys do nothing meanwhile
#   - on battery it empties the keyboard much sooner
#   - the light test is a command that Logitech does not document. It is not stored in the
#     keyboard: switching the keyboard off and on ends it.
#   - while the light is held, the keyboard's own backlight is switched off, so that its timer
#     cannot switch the light off at the end of a typing pause. The keyboard remembers that
#     setting, so this program switches it back on whenever the hold ends, and whenever it finds
#     it still off later (after a crash, for example).
# Keyboards without that test are refreshed as described above. Tested on the original MX Keys.
# The menu of the icon near the clock has a switch for this setting.
SteadyLight = no

# Seconds between two repeats of the steady light command, from 0.3 to 30. If the light goes out
# anyway, it is back within this time.
SteadyRepeatSeconds = 1

# While the light is held, the Easy-Switch keys (1, 2, 3) come to this program instead of the
# keyboard. A press hands the light back to the keyboard, then changes computers as the key would.
#   - pairing a new device (holding a key down for 3 seconds) needs a pause first: Pause in the menu
#   - if this program is stopped hard, the keys do nothing until the keyboard is switched off and
#     on, or this program starts again
# no = the keys stay with the keyboard. A keyboard that changes computers while the light is held
# then stays lit over there, with its own backlight off, until it comes back or is switched off and on.
HandleEasySwitchKeys = yes

# How a refresh is sent: auto, tight or careful.
#   tight   = OFF and ON follow each other as closely as the radio link allows
#   careful = ON is only sent once the keyboard has confirmed OFF
#   auto    = tight over Bluetooth, careful through a USB receiver
Mode = auto

# Milliseconds between OFF and ON in the tight mode. 0 = measured on the link.
GapMs = 0

# Effect that is sent when the light is switched back on. 255 = leave it as it is, 0 = static.
Effect = 255

# Let the light go after this many minutes without any mouse or keyboard input on this PC,
# and take it back at the next input. 0 = never.
IdlePauseMinutes = 0

# Let the light go while Windows is locked, and take it back at the unlock. A key press still
# lights the keyboard the usual way.
PauseWhenLocked = yes

# The same while the display of this PC is off, which is also what a laptop does first when it
# goes to sleep.
PauseWhenDisplayOff = yes

# Animations: the keyboard's lights play in patterns while you are away, when the keyboard is
# switched on or arrives from another computer, and before the light goes out. The price:
#   - they use the keyboard's factory light test, a command that Logitech does not document,
#     also when SteadyLight is no. It is not stored in the keyboard: switching the keyboard off
#     and on ends it.
#   - on battery they empty the keyboard sooner
#   - they flash: the whole backlight switches on and off, at most twice a second
#   - while the away animations play, the Easy-Switch keys (1, 2, 3) come to this program, as
#     described at HandleEasySwitchKeys, and pairing a new device needs a pause first
# A keyboard plays them only on a power source it is kept lit on (KeepLitOnCable,
# KeepLitOnBattery), and not while its battery is at 10 % or below. This program never keeps
# the PC awake for them.
# The menu of the icon near the clock has a switch for this setting.
Animations = no

# What plays while you are away: cycle, pulse, heartbeat, wave, colors or none.
# cycle = pulse, heartbeat, wave and colors, one after the other.
AwayAnimation = cycle

# Seconds each animation plays in the cycle, from 5 to 600.
AwayCycleSeconds = 30

# yes = the away animations start when Windows locks, and end at the unlock.
AwayWhenLocked = yes

# The away animations also start after this many minutes without any mouse or keyboard input
# on this PC, from 1 to 1440, and end at the next input. 0 = never.
AwayAfterMinutes = 0

# The away animations end after this many minutes, from 1 to 240, with the goodbye. They also
# end, without a goodbye, shortly before this PC goes to sleep.
AwayMaxMinutes = 15

# A sweep from left to right when the keyboard is switched on.
HelloAnimation = yes

# The Easy-Switch light of this computer blinks twice when the keyboard arrives from another
# computer.
ArrivalAnimation = yes

# Orange and a sweep from right to left before the light goes out.
GoodbyeAnimation = yes

# yes = write every single refresh to the log file, and add ""Note a flicker in the log"" to
# the menu. Only useful for troubleshooting.
Verbose = no
";

        public static KeeperSettings Load(string path, Action<string> log, out bool created)
        {
            KeeperSettings settings = new KeeperSettings();
            created = false;
            try
            {
                if (!File.Exists(path))
                {
                    string text = Template.Replace("\r\n", "\n").Replace("\n", "\r\n");
                    File.WriteAllText(path, text, new UTF8Encoding(false));
                    created = true;
                    return settings;
                }
                HashSet<string> seen = new HashSet<string>();
                foreach (string raw in File.ReadAllLines(path))
                {
                    string line = raw.Trim();
                    if (line.Length == 0 || line[0] == '#' || line[0] == ';') continue;
                    int equals = line.IndexOf('=');
                    if (equals <= 0) continue;
                    string key = line.Substring(0, equals).Trim().ToLowerInvariant();
                    seen.Add(key);
                    string value = line.Substring(equals + 1).Trim();
                    double number;
                    bool isNumber = double.TryParse(value.Replace(',', '.'), NumberStyles.Float, CultureInfo.InvariantCulture, out number);
                    bool understood = true;
                    switch (key)
                    {
                        case "keeplitoncable":
                            settings.KeepLitOnCable = IsYes(value);
                            break;
                        case "keeplitonbattery":
                            settings.KeepLitOnBattery = IsYes(value);
                            break;
                        case "batteryintervalseconds":
                            if (isNumber) settings.BatteryIntervalSeconds = Clamp(number, 1, 4.3); else understood = false;
                            break;
                        case "poweredintervalseconds":
                            if (isNumber) settings.PoweredIntervalSeconds = Clamp(number, 5, 3600); else understood = false;
                            break;
                        case "mode":
                            string mode = value.ToLowerInvariant();
                            if (mode == "auto" || mode == "tight" || mode == "careful") settings.Mode = mode; else understood = false;
                            break;
                        case "gapms":
                            if (isNumber) settings.GapMs = Clamp(number, 0, 500); else understood = false;
                            break;
                        case "effect":
                            if (isNumber) settings.Effect = (int)Clamp(number, 0, 255); else understood = false;
                            break;
                        case "steadylight":
                            settings.SteadyLight = IsYes(value);
                            break;
                        case "steadyrepeatseconds":
                            if (isNumber) settings.SteadyRepeatSeconds = Clamp(number, 0.3, 30); else understood = false;
                            break;
                        case "handleeasyswitchkeys":
                            settings.HandleEasySwitchKeys = IsYes(value);
                            break;
                        case "pausewhenlocked":
                            settings.PauseWhenLocked = IsYes(value);
                            break;
                        case "pausewhendisplayoff":
                            settings.PauseWhenDisplayOff = IsYes(value);
                            break;
                        case "idlepauseminutes":
                            if (isNumber) settings.IdlePauseMinutes = (int)Clamp(number, 0, 100000); else understood = false;
                            break;
                        case "verbose":
                            settings.Verbose = IsYes(value);
                            break;
                        case "animations":
                            settings.Animations = IsYes(value);
                            break;
                        case "awayanimation":
                            string away = value.ToLowerInvariant();
                            if (away == "cycle" || away == "none" || AnimationLibrary.Find(away) != null) settings.AwayAnimation = away; else understood = false;
                            break;
                        case "awaycycleseconds":
                            if (isNumber) settings.AwayCycleSeconds = Clamp(number, 5, 600); else understood = false;
                            break;
                        case "awaywhenlocked":
                            settings.AwayWhenLocked = IsYes(value);
                            break;
                        case "awayafterminutes":
                            if (isNumber) settings.AwayAfterMinutes = (int)Clamp(number, 0, 1440); else understood = false;
                            break;
                        case "awaymaxminutes":
                            if (isNumber) settings.AwayMaxMinutes = Clamp(number, 1, 240); else understood = false;
                            break;
                        case "helloanimation":
                            settings.HelloAnimation = IsYes(value);
                            break;
                        case "arrivalanimation":
                            settings.ArrivalAnimation = IsYes(value);
                            break;
                        case "goodbyeanimation":
                            settings.GoodbyeAnimation = IsYes(value);
                            break;
                        default:
                            understood = false;
                            break;
                    }
                    if (!understood) log("settings: did not understand '" + line + "'");
                }
                AddMissing(path, seen, log);
            }
            catch (Exception ex)
            {
                log("settings: " + ex.Message + " (using the defaults)");
            }
            return settings;
        }

        /// <summary>
        /// A file written by an older version lacks the newer settings: adds each one at the end of the file, with
        /// its explanation and its default value, in the order of the template. The file's own lines stay as they are.
        /// </summary>
        private static void AddMissing(string path, HashSet<string> seen, Action<string> log)
        {
            List<string> added = new List<string>();
            StringBuilder text = new StringBuilder();
            foreach (string block in Template.Replace("\r\n", "\n").Split(new string[] { "\n\n" }, StringSplitOptions.RemoveEmptyEntries))
            {
                string[] lines = block.Trim('\n').Split('\n');
                string last = lines[lines.Length - 1].Trim();
                int equals = last.IndexOf('=');
                if (last.Length == 0 || last[0] == '#' || equals <= 0) continue;
                string key = last.Substring(0, equals).Trim();
                if (seen.Contains(key.ToLowerInvariant())) continue;
                added.Add(key);
                text.Append("\r\n").Append(string.Join("\r\n", lines)).Append("\r\n");
            }
            if (added.Count == 0) return;
            try
            {
                string old = File.ReadAllText(path);
                string start = old.Length > 0 && !old.EndsWith("\n") ? "\r\n" : "";
                File.AppendAllText(path, start + text.ToString(), new UTF8Encoding(false));
                log("settings: added " + string.Join(", ", added.ToArray()) + " to the settings file, each with its explanation and default value");
            }
            catch (Exception ex)
            {
                log("settings: could not add the newer settings to the file: " + ex.Message);
            }
        }

        /// <summary>Changes one value in the settings file and leaves the rest of the file as it is.</summary>
        public static void Save(string path, string key, string value, Action<string> log)
        {
            try
            {
                List<string> lines = new List<string>();
                if (File.Exists(path)) lines.AddRange(File.ReadAllLines(path));
                bool found = false;
                for (int i = 0; i < lines.Count; i++)
                {
                    string line = lines[i].Trim();
                    if (line.Length == 0 || line[0] == '#' || line[0] == ';') continue;
                    int equals = line.IndexOf('=');
                    if (equals <= 0) continue;
                    if (!string.Equals(line.Substring(0, equals).Trim(), key, StringComparison.OrdinalIgnoreCase)) continue;
                    lines[i] = key + " = " + value;
                    found = true;
                }
                if (!found) lines.Add(key + " = " + value);
                File.WriteAllLines(path, lines.ToArray(), new UTF8Encoding(false));
            }
            catch (Exception ex)
            {
                log("settings: could not save " + key + ": " + ex.Message);
            }
        }

        private static bool IsYes(string value)
        {
            string v = value.ToLowerInvariant();
            return v == "yes" || v == "true" || v == "1" || v == "on";
        }

        private static double Clamp(double value, double low, double high)
        {
            return value < low ? low : (value > high ? high : value);
        }
    }

    /// <summary>
    /// The active power plan's timeouts and lid action, for the power source asked about. Each value is -1
    /// when it cannot be read.
    /// </summary>
    public static class PowerPlan
    {
        private static readonly Guid SleepGroup = new Guid("238c9fa8-0aad-41ed-83f4-97be242c8f20");
        private static readonly Guid SleepTimeout = new Guid("29f6c1db-86da-48c5-9fdb-f2b67b1f44da");
        private static readonly Guid ButtonsGroup = new Guid("4f971e89-eebd-4455-a8de-9e59040e7347");
        private static readonly Guid LidActionSetting = new Guid("5ca83367-6e45-459f-a27b-476b1d01c936");
        private static readonly Guid VideoGroup = new Guid("7516b95f-f776-4464-8c53-06167f40cc99");
        private static readonly Guid DisplayTimeout = new Guid("3c0bc021-c8a8-4e07-a973-6b14cbcb2b7e");
        private static readonly Guid DisplayTimeoutLocked = new Guid("8ec4b3a5-6868-48c2-be75-4f3044be88a7");

        [DllImport("powrprof.dll")]
        private static extern uint PowerGetActiveScheme(IntPtr userRootPowerKey, out IntPtr activePolicyGuid);

        [DllImport("powrprof.dll")]
        private static extern uint PowerReadACValueIndex(IntPtr rootPowerKey, ref Guid schemeGuid, ref Guid subGroupGuid, ref Guid settingGuid, out uint value);

        [DllImport("powrprof.dll")]
        private static extern uint PowerReadDCValueIndex(IntPtr rootPowerKey, ref Guid schemeGuid, ref Guid subGroupGuid, ref Guid settingGuid, out uint value);

        [DllImport("kernel32.dll")]
        private static extern IntPtr LocalFree(IntPtr memory);

        /// <summary>Seconds of no input before Windows sleeps; 0 = never.</summary>
        public static int SleepTimeoutSeconds(bool onBattery)
        {
            return Read(SleepGroup, SleepTimeout, onBattery);
        }

        /// <summary>What closing the lid does: 0 = nothing, 1 = sleep, 2 = hibernate, 3 = shut down.</summary>
        public static int LidAction(bool onBattery)
        {
            return Read(ButtonsGroup, LidActionSetting, onBattery);
        }

        /// <summary>Seconds of no input before the display goes off, the one for a locked PC while locked; 0 = never.</summary>
        public static int DisplayTimeoutSeconds(bool onBattery, bool locked)
        {
            return Read(VideoGroup, locked ? DisplayTimeoutLocked : DisplayTimeout, onBattery);
        }

        [DllImport("powrprof.dll")]
        [return: MarshalAs(UnmanagedType.U1)]
        private static extern bool GetPwrCapabilities([Out] byte[] capabilities);

        /// <summary>
        /// Whether the PC has modern standby (S0 low power idle): it then sleeps when its display goes off, on the charger
        /// too, and Windows stops desktop programs within seconds. AoAc of SYSTEM_POWER_CAPABILITIES, byte 20 of 76.
        /// </summary>
        public static bool ModernStandby()
        {
            try
            {
                byte[] caps = new byte[128];
                if (!GetPwrCapabilities(caps)) return false;
                return caps[20] != 0;
            }
            catch
            {
                return false;
            }
        }

        private static int Read(Guid group, Guid setting, bool onBattery)
        {
            IntPtr active = IntPtr.Zero;
            try
            {
                if (PowerGetActiveScheme(IntPtr.Zero, out active) != 0 || active == IntPtr.Zero) return -1;
                Guid scheme = (Guid)Marshal.PtrToStructure(active, typeof(Guid));
                uint value;
                uint error = onBattery
                    ? PowerReadDCValueIndex(IntPtr.Zero, ref scheme, ref group, ref setting, out value)
                    : PowerReadACValueIndex(IntPtr.Zero, ref scheme, ref group, ref setting, out value);
                if (error != 0) return -1;
                return value > int.MaxValue ? int.MaxValue : (int)value;
            }
            catch
            {
                return -1;
            }
            finally
            {
                if (active != IntPtr.Zero) LocalFree(active);
            }
        }
    }

    /// <summary>
    /// A window that is never shown. It hears Windows announce that devices came or went, that the
    /// display was switched off or on, and that the lid was closed or opened.
    /// </summary>
    internal sealed class DeviceWatcher : Form
    {
        private const int WM_DEVICECHANGE = 0x0219;
        private const long DBT_DEVNODES_CHANGED = 0x0007;
        private const int WM_POWERBROADCAST = 0x0218;
        private const long PBT_POWERSETTINGCHANGE = 0x8013;

        // GUID_CONSOLE_DISPLAY_STATE: 0 = the display is off, 1 = on, 2 = dimmed.
        private static readonly Guid ConsoleDisplayState = new Guid("6FE69556-704A-47A0-8F24-C28D936FDA47");

        // GUID_LIDSWITCH_STATE_CHANGE: 0 = the lid is closed, 1 = open. Windows sends the state once at registration.
        private static readonly Guid LidSwitchState = new Guid("ba3e0f4d-b817-4094-a2d1-d56379e6a0f3");

        [DllImport("user32.dll", SetLastError = true)]
        private static extern IntPtr RegisterPowerSettingNotification(IntPtr recipient, ref Guid setting, int flags);

        [DllImport("user32.dll")]
        [return: MarshalAs(UnmanagedType.Bool)]
        private static extern bool UnregisterPowerSettingNotification(IntPtr handle);

        private IntPtr displayNotification = IntPtr.Zero;
        private IntPtr lidNotification = IntPtr.Zero;

        public event EventHandler DevicesChanged;

        /// <summary>The display was switched on (true) or off (false). Also raised once at the start.</summary>
        public event Action<bool> DisplayChanged;

        /// <summary>The lid was opened (true) or closed (false). Raised once at the start on a PC with a lid.</summary>
        public event Action<bool> LidChanged;

        public DeviceWatcher()
        {
            ShowInTaskbar = false;
            FormBorderStyle = FormBorderStyle.FixedToolWindow;
            StartPosition = FormStartPosition.Manual;
            Location = new Point(-32000, -32000);
            Size = new Size(1, 1);
            CreateHandle();
        }

        /// <summary>Asks Windows to tell this window about the display. Call once the events are subscribed.</summary>
        public void WatchDisplay()
        {
            if (displayNotification != IntPtr.Zero) return;
            try
            {
                Guid setting = ConsoleDisplayState;
                displayNotification = RegisterPowerSettingNotification(Handle, ref setting, 0);
            }
            catch { }
        }

        /// <summary>Asks Windows to tell this window about the lid. Call once the events are subscribed.</summary>
        public void WatchLid()
        {
            if (lidNotification != IntPtr.Zero) return;
            try
            {
                Guid setting = LidSwitchState;
                lidNotification = RegisterPowerSettingNotification(Handle, ref setting, 0);
            }
            catch { }
        }

        protected override void Dispose(bool disposing)
        {
            if (displayNotification != IntPtr.Zero)
            {
                try { UnregisterPowerSettingNotification(displayNotification); } catch { }
                displayNotification = IntPtr.Zero;
            }
            if (lidNotification != IntPtr.Zero)
            {
                try { UnregisterPowerSettingNotification(lidNotification); } catch { }
                lidNotification = IntPtr.Zero;
            }
            base.Dispose(disposing);
        }

        protected override void SetVisibleCore(bool value)
        {
            base.SetVisibleCore(false);
        }

        protected override void WndProc(ref Message m)
        {
            if (m.Msg == WM_DEVICECHANGE && m.WParam.ToInt64() == DBT_DEVNODES_CHANGED)
            {
                EventHandler handler = DevicesChanged;
                if (handler != null) handler(this, EventArgs.Empty);
            }
            else if (m.Msg == WM_POWERBROADCAST && m.WParam.ToInt64() == PBT_POWERSETTINGCHANGE && m.LParam != IntPtr.Zero)
            {
                // POWERBROADCAST_SETTING: the setting's GUID, the length of the data, the data.
                try
                {
                    Guid setting = (Guid)Marshal.PtrToStructure(m.LParam, typeof(Guid));
                    int length = Marshal.ReadInt32(m.LParam, 16);
                    if (setting == ConsoleDisplayState && length >= 4)
                    {
                        bool on = Marshal.ReadInt32(m.LParam, 20) != 0;
                        Action<bool> handler = DisplayChanged;
                        if (handler != null) handler(on);
                    }
                    else if (setting == LidSwitchState && length >= 4)
                    {
                        bool open = Marshal.ReadInt32(m.LParam, 20) != 0;
                        Action<bool> handler = LidChanged;
                        if (handler != null) handler(open);
                    }
                }
                catch { }
            }
            base.WndProc(ref m);
        }
    }

    internal sealed class TrayApp : ApplicationContext
    {
        private readonly FileLog log;
        private readonly KeeperSettings settings;
        private readonly Keeper keeper;
        private readonly NotifyIcon tray;
        private readonly ContextMenuStrip menu;
        private readonly ToolStripMenuItem statusItem;
        private readonly ToolStripMenuItem batteryItem;
        private readonly ToolStripMenuItem steadyItem;
        private readonly ToolStripMenuItem animationsItem;
        private readonly ToolStripMenuItem pauseItem;
        private readonly ToolStripMenuItem autostartItem;
        private readonly System.Windows.Forms.Timer statusTimer;
        private readonly System.Windows.Forms.Timer rescanTimer;
        private readonly System.Windows.Forms.Timer sleepTimer;
        private readonly DeviceWatcher watcher;
        private readonly Icon iconOn;
        private readonly Icon iconOff;
        private readonly string settingsPath;
        private readonly EventWaitHandle quitEvent;
        private readonly RegisteredWaitHandle quitWait;
        private bool closing;
        private bool displayKnown;
        private bool lidClosed;
        private bool modernStandby;         // Windows sleeps when the display goes off, on the charger too
        private bool lidKnown;              // Windows reported the lid once: its first report is the state as found
        private double lidClosedAt = -1;    // when the lid was closed while the program ran; -1 when open or closed before

        [DllImport("user32.dll")]
        [return: MarshalAs(UnmanagedType.Bool)]
        private static extern bool DestroyIcon(IntPtr handle);

        [StructLayout(LayoutKind.Sequential)]
        private struct LASTINPUTINFO
        {
            public uint cbSize;
            public uint dwTime;
        }

        [DllImport("user32.dll")]
        [return: MarshalAs(UnmanagedType.Bool)]
        private static extern bool GetLastInputInfo(ref LASTINPUTINFO info);

        public TrayApp(FileLog log)
        {
            this.log = log;
            string folder = AppDomain.CurrentDomain.BaseDirectory;
            settingsPath = Path.Combine(folder, Program.FileName + ".ini");
            bool firstRun;
            settings = SettingsFile.Load(settingsPath, log.Write, out firstRun);
            keeper = new Keeper(settings, log.Write);
            modernStandby = PowerPlan.ModernStandby();
            keeper.StandbyAtDisplayOff = modernStandby;
            if (modernStandby) log.Write("this PC sleeps when its display goes off (modern standby): the away animations end before the display does");

            iconOn = MakeIcon(true);
            iconOff = MakeIcon(false);

            statusItem = new ToolStripMenuItem("Starting...");
            statusItem.Enabled = false;
            batteryItem = new ToolStripMenuItem(BatteryItemText());
            batteryItem.CheckOnClick = true;
            batteryItem.Checked = settings.KeepLitOnBattery;
            batteryItem.Click += delegate { SetKeepLitOnBattery(batteryItem.Checked); };
            steadyItem = new ToolStripMenuItem("Steady light (no blink, full brightness)");
            steadyItem.CheckOnClick = true;
            steadyItem.Checked = settings.SteadyLight;
            steadyItem.Click += delegate { SetSteadyLight(steadyItem.Checked); };
            animationsItem = new ToolStripMenuItem("Animations");
            animationsItem.CheckOnClick = true;
            animationsItem.Checked = settings.Animations;
            animationsItem.Click += delegate { SetAnimations(animationsItem.Checked); };
            pauseItem = new ToolStripMenuItem("Pause");
            pauseItem.CheckOnClick = true;
            pauseItem.Click += delegate { keeper.Paused = pauseItem.Checked; UpdateStatus(); };
            autostartItem = new ToolStripMenuItem("Start with Windows");
            autostartItem.Click += delegate { Program.SetAutostart(!Program.IsAutostart()); };
            ToolStripMenuItem settingsItem = new ToolStripMenuItem("Open settings");
            settingsItem.Click += delegate { OpenInNotepad(settingsPath); };
            ToolStripMenuItem logItem = new ToolStripMenuItem("Open log");
            logItem.Click += delegate { OpenInNotepad(log.FilePath); };
            ToolStripMenuItem exitItem = new ToolStripMenuItem("Exit");
            exitItem.Click += delegate { Shutdown(); };

            menu = new ContextMenuStrip();
            menu.Items.AddRange(new ToolStripItem[]
            {
                statusItem, new ToolStripSeparator(), batteryItem, steadyItem, animationsItem, pauseItem, autostartItem, new ToolStripSeparator()
            });
            if (settings.Verbose)
            {
                // For troubleshooting: the note lands between the refreshes it belongs to.
                ToolStripMenuItem noteItem = new ToolStripMenuItem("Note a flicker in the log");
                noteItem.Click += delegate { log.Write("NOTE FROM THE USER: the light flickered just now"); };
                menu.Items.Add(noteItem);
            }
            menu.Items.AddRange(new ToolStripItem[] { settingsItem, logItem, new ToolStripSeparator(), exitItem });
            menu.Opening += delegate { autostartItem.Checked = Program.IsAutostart(); UpdateStatus(); };

            tray = new NotifyIcon();
            tray.Icon = iconOff;
            tray.Text = Program.AppName;
            tray.ContextMenuStrip = menu;
            tray.Visible = true;

            // Devices that come and go arrive in bursts: wait for the burst to end, then look once.
            watcher = new DeviceWatcher();
            rescanTimer = new System.Windows.Forms.Timer();
            rescanTimer.Interval = 400;
            rescanTimer.Tick += delegate { rescanTimer.Stop(); keeper.RescanSoon(); };
            watcher.DevicesChanged += delegate { rescanTimer.Stop(); rescanTimer.Start(); };
            watcher.DisplayChanged += OnDisplayChanged;
            watcher.LidChanged += OnLidChanged;
            watcher.WatchDisplay();
            watcher.WatchLid();

            // The away animations end shortly before Windows sleeps (D2, D3).
            sleepTimer = new System.Windows.Forms.Timer();
            sleepTimer.Interval = 1000;
            sleepTimer.Tick += delegate { CheckSleepSoon(); };

            SystemEvents.PowerModeChanged += OnPowerModeChanged;
            SystemEvents.SessionEnding += OnSessionEnding;
            SystemEvents.SessionSwitch += OnSessionSwitch;

            // "MxKeysAlwaysLit.exe --quit" sets this event to end the running copy cleanly.
            quitEvent = new EventWaitHandle(false, EventResetMode.AutoReset, Program.QuitEventName);
            quitWait = ThreadPool.RegisterWaitForSingleObject(quitEvent, OnQuitRequested, null, Timeout.Infinite, true);

            statusTimer = new System.Windows.Forms.Timer();
            statusTimer.Interval = 2000;
            statusTimer.Tick += delegate { UpdateStatus(); };

            keeper.Start();
            statusTimer.Start();
            sleepTimer.Start();
            if (firstRun)
            {
                tray.ShowBalloonTip(10000, Program.AppName,
                    "Running. Plugged into its charging cable, the keyboard now stays lit. "
                    + "On battery it is left alone unless you switch that on: right-click this icon.", ToolTipIcon.Info);
            }
        }

        private void SetKeepLitOnBattery(bool on)
        {
            settings.KeepLitOnBattery = on;
            SettingsFile.Save(settingsPath, "KeepLitOnBattery", on ? "yes" : "no", log.Write);
            log.Write("keep lit on battery: " + (on ? "yes" : "no"));
            keeper.SettingsChanged();
            UpdateStatus();
        }

        private string BatteryItemText()
        {
            return settings.SteadyLight ? "Keep lit on battery too" : "Keep lit on battery too (blinks every few seconds)";
        }

        private void SetSteadyLight(bool on)
        {
            if (on)
            {
                string keys = settings.HandleEasySwitchKeys
                    ? "  -  While the light is held, the keyboard's own backlight is switched off and its Easy-Switch keys (1, 2, 3) "
                      + "come to this program, which hands the light back before it changes computers. Both are given back when the hold ends. "
                      + "Pairing a new device needs a pause first.\r\n\r\n"
                    : "  -  While the light is held, the keyboard's own backlight is switched off. It is switched back on when the hold ends. "
                      + "A keyboard that changes computers while the light is held stays lit over there.\r\n\r\n";
                DialogResult answer = MessageBox.Show(
                    "Steady light holds the backlight on with the keyboard's own factory light test instead of refreshing it. "
                    + "The light no longer blinks, but:\r\n\r\n"
                    + "  -  It has one fixed, full brightness, and the brightness keys do nothing meanwhile.\r\n"
                    + "  -  On battery it empties the keyboard much sooner.\r\n"
                    + "  -  The light test is a command that Logitech does not document. It is not stored in the keyboard, "
                    + "and switching the keyboard off and on ends it.\r\n"
                    + keys
                    + "Keyboards without that test are refreshed as before.\r\n\r\n"
                    + "Switch steady light on?",
                    Program.AppName, MessageBoxButtons.YesNo, MessageBoxIcon.Information);
                if (answer != DialogResult.Yes)
                {
                    steadyItem.Checked = false;
                    return;
                }
            }
            settings.SteadyLight = on;
            SettingsFile.Save(settingsPath, "SteadyLight", on ? "yes" : "no", log.Write);
            log.Write("steady light: " + (on ? "yes" : "no"));
            keeper.SettingsChanged();
            UpdateStatus();
        }

        private void SetAnimations(bool on)
        {
            if (on)
            {
                string keys = settings.HandleEasySwitchKeys
                    ? "  -  While the away animations play, the Easy-Switch keys (1, 2, 3) come to this program, which hands the light back "
                      + "before it changes computers. Pairing a new device needs a pause first.\r\n"
                    : "";
                DialogResult answer = MessageBox.Show(
                    "Animations play the keyboard's lights in patterns: while you are away (when Windows is locked), when the keyboard "
                    + "is switched on or arrives from another computer, and before the light goes out.\r\n\r\n"
                    + "  -  They use the keyboard's factory light test, a command that Logitech does not document, also when steady light "
                    + "is off. It is not stored in the keyboard, and switching the keyboard off and on ends it.\r\n"
                    + "  -  On battery they empty the keyboard sooner.\r\n"
                    + "  -  They flash: the whole backlight switches on and off, at most twice a second.\r\n"
                    + keys
                    + "\r\nSwitch animations on?",
                    Program.AppName, MessageBoxButtons.YesNo, MessageBoxIcon.Information);
                if (answer != DialogResult.Yes)
                {
                    animationsItem.Checked = false;
                    return;
                }
            }
            settings.Animations = on;
            SettingsFile.Save(settingsPath, "Animations", on ? "yes" : "no", log.Write);
            log.Write("animations: " + (on ? "yes" : "no"));
            keeper.SettingsChanged();
            UpdateStatus();
        }

        // Whether Windows is about to sleep (SleepComing): the lid was just closed and closing it does something, or the
        // idle time comes within 10 s of the sleep timeout. And whether the display goes off within 10 s (D3): asked on
        // battery, and on a PC with modern standby, which sleeps with its display. Each value is read for the current
        // power source.
        private void CheckSleepSoon()
        {
            if (closing) return;
            bool battery = SystemInformation.PowerStatus.PowerLineStatus == PowerLineStatus.Offline;
            double idle = IdleSeconds();
            double lidFor = lidClosed && lidClosedAt >= 0 ? (HidppLink.NowMs - lidClosedAt) / 1000.0 : -1;
            int lidAction = lidFor >= 0 ? PowerPlan.LidAction(battery) : 0;
            int sleep = PowerPlan.SleepTimeoutSeconds(battery);
            string why = SleepComing.Why(lidFor, lidAction, sleep, idle);
            bool soon = why != null;
            if (soon != keeper.SleepSoon)
            {
                if (settings.Verbose) log.Write(soon ? "sleep coming: " + why : "sleep no longer coming");
                keeper.SleepSoon = soon;
            }
            int display = battery || modernStandby ? PowerPlan.DisplayTimeoutSeconds(battery, keeper.Locked) : -1;
            string displayWhy = SleepComing.DisplayWhy(display, idle, battery);
            bool displaySoon = displayWhy != null;
            if (displaySoon != keeper.DisplaySoon)
            {
                if (settings.Verbose) log.Write(displaySoon ? "display going off: " + displayWhy : "the display no longer going off");
                keeper.DisplaySoon = displaySoon;
            }
        }

        private static double IdleSeconds()
        {
            LASTINPUTINFO info = new LASTINPUTINFO();
            info.cbSize = (uint)Marshal.SizeOf(typeof(LASTINPUTINFO));
            if (!GetLastInputInfo(ref info)) return 0;
            uint ms = unchecked((uint)Environment.TickCount - info.dwTime);      // also right once the tick count wraps
            return ms / 1000.0;
        }

        private void OnLidChanged(bool open)
        {
            // Windows reports the lid once when it is first asked: a lid closed then was closed before the program started,
            // on a laptop that works closed. Only a close seen while the program runs may mean a sleep.
            bool first = !lidKnown;
            lidKnown = true;
            if (!first && lidClosed == !open) return;
            lidClosed = !open;
            lidClosedAt = open || first ? -1 : HidppLink.NowMs;
            if (settings.Verbose) log.Write(open ? "the lid is open" : (first ? "the lid was closed when the program started" : "the lid is closed"));
            CheckSleepSoon();
        }

        private void OnQuitRequested(object state, bool timedOut)
        {
            try { watcher.BeginInvoke(new MethodInvoker(Shutdown)); } catch { }
        }

        private void OnPowerModeChanged(object sender, PowerModeChangedEventArgs e)
        {
            // Windows gives a program about two seconds before it sleeps.
            if (e.Mode == PowerModes.Suspend) keeper.Sleep(1800);
            else if (e.Mode == PowerModes.Resume) keeper.WakeUp();
        }

        private void OnSessionSwitch(object sender, SessionSwitchEventArgs e)
        {
            if (e.Reason == SessionSwitchReason.SessionLock) keeper.Locked = true;
            else if (e.Reason == SessionSwitchReason.SessionUnlock) keeper.Locked = false;
        }

        private void OnDisplayChanged(bool on)
        {
            if (displayKnown && keeper.DisplayOff == !on) return;
            displayKnown = true;
            if (settings.Verbose) log.Write(on ? "the display is on" : "the display is off");
            keeper.DisplayOff = !on;
        }

        private void OnSessionEnding(object sender, SessionEndingEventArgs e)
        {
            Shutdown();
        }

        private static void OpenInNotepad(string path)
        {
            try { Process.Start("notepad.exe", "\"" + path + "\""); } catch { }
        }

        private void UpdateStatus()
        {
            if (closing) return;
            KeyboardStatus[] keyboards = keeper.GetStatus();
            bool lit = false;
            string text;
            string tip;
            PauseCause cause = keeper.Cause;
            Show shown = keeper.Show;
            KeyboardStatus playing = null;      // one playing hello, arrival or goodbye
            bool away = false;                  // one playing the away animations
            foreach (KeyboardStatus k0 in keyboards)
            {
                if (string.IsNullOrEmpty(k0.Animation)) continue;
                lit = true;                     // an animation counts as lit
                if (k0.Animation == "away") away = true;
                else if (playing == null) playing = k0;
            }
            if (cause == PauseCause.User)
            {
                text = "Paused";
                tip = Program.AppName + ": paused";
            }
            else if (playing != null)
            {
                text = playing.Name + ": animation " + playing.Animation;
                tip = text;
            }
            else if (shown == Show.Away && away)
            {
                text = "Away animations playing (" + keeper.AwayWhy + ")";
                tip = Program.AppName + ": away animations playing";
            }
            else if (shown == Show.Dark)
            {
                text = "Paused: the away animations are over";
                tip = Program.AppName + ": paused, the away animations are over";
            }
            else if (cause != PauseCause.None)
            {
                string why = cause == PauseCause.Idle ? "nobody at the PC"
                    : (cause == PauseCause.Locked ? "Windows is locked"
                    : (cause == PauseCause.DisplayOff ? "the display is off" : "the PC is asleep"));
                text = "Paused: " + why;
                tip = Program.AppName + ": paused, " + why;
            }
            else if (keyboards.Length == 0)
            {
                text = "No backlit keyboard connected";
                tip = Program.AppName + ": no keyboard connected";
            }
            else
            {
                KeyboardStatus k = keyboards[0];
                foreach (KeyboardStatus other in keyboards)
                {
                    if (other.Refreshing) { k = other; break; }     // show one that is being kept lit, if there is one
                }
                string source = !k.PowerKnown ? "connected" : (k.ExternalPower ? "on the cable" : "on battery");
                if (k.Refreshing && k.Holding)
                {
                    lit = true;
                    text = k.Name + ": kept lit steadily, " + source + (k.SwitchKeys ? ", Easy-Switch keys handled here" : "");
                    tip = k.Name + ": backlight held on";
                }
                else if (k.Refreshing)
                {
                    lit = true;
                    text = k.Name + ": kept lit, " + source + ", refreshed every " + Every(k.IntervalSeconds);
                    tip = k.Name + ": backlight kept on";
                }
                else if (k.BatteryLow)
                {
                    text = k.Name + ": battery low, light left to the keyboard";
                    tip = k.Name + ": battery low, not kept lit";
                }
                else
                {
                    text = k.Name + ": " + source + ", light left to the keyboard";
                    tip = k.Name + ": " + source + ", not kept lit";
                }
                if (keyboards.Length > 1) text += " (and " + (keyboards.Length - 1) + " more)";
            }
            if (tip.Length > 63) tip = tip.Substring(0, 60) + "...";    // the most a tray tooltip can hold
            if (statusItem.Text != text) statusItem.Text = text;
            if (pauseItem.Checked != keeper.Paused) pauseItem.Checked = keeper.Paused;
            if (batteryItem.Checked != settings.KeepLitOnBattery) batteryItem.Checked = settings.KeepLitOnBattery;
            if (steadyItem.Checked != settings.SteadyLight) steadyItem.Checked = settings.SteadyLight;
            if (animationsItem.Checked != settings.Animations) animationsItem.Checked = settings.Animations;
            string batteryText = BatteryItemText();
            if (batteryItem.Text != batteryText) batteryItem.Text = batteryText;
            Icon wanted = lit ? iconOn : iconOff;
            if (!object.ReferenceEquals(tray.Icon, wanted)) tray.Icon = wanted;
            if (tray.Text != tip) tray.Text = tip;
        }

        private static string Every(double seconds)
        {
            if (seconds < 90) return seconds.ToString("0.#", CultureInfo.InvariantCulture) + " s";
            return (seconds / 60.0).ToString("0.#", CultureInfo.InvariantCulture) + " min";
        }

        private void Shutdown()
        {
            if (closing) return;
            closing = true;
            try { statusTimer.Stop(); rescanTimer.Stop(); sleepTimer.Stop(); } catch { }
            try { tray.Visible = false; } catch { }
            try
            {
                SystemEvents.PowerModeChanged -= OnPowerModeChanged;
                SystemEvents.SessionEnding -= OnSessionEnding;
                SystemEvents.SessionSwitch -= OnSessionSwitch;
            }
            catch { }
            keeper.Stop();      // leaves the backlight enabled and the light test ended
            ExitThread();
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing)
            {
                try { quitWait.Unregister(null); } catch { }
                try { quitEvent.Close(); } catch { }
                try { statusTimer.Dispose(); rescanTimer.Dispose(); } catch { }
                try { tray.Dispose(); menu.Dispose(); watcher.Dispose(); } catch { }
                try { iconOn.Dispose(); iconOff.Dispose(); } catch { }
            }
            base.Dispose(disposing);
        }

        // A key cap with the letter A. Yellow rim and letter while a keyboard is kept lit, grey otherwise.
        private static Icon MakeIcon(bool lit)
        {
            using (Bitmap bitmap = new Bitmap(32, 32, System.Drawing.Imaging.PixelFormat.Format32bppArgb))
            {
                using (Graphics g = Graphics.FromImage(bitmap))
                {
                    g.SmoothingMode = SmoothingMode.AntiAlias;
                    g.Clear(Color.Transparent);
                    Color body = Color.FromArgb(255, 52, 56, 64);
                    Color light = lit ? Color.FromArgb(255, 255, 208, 80) : Color.FromArgb(255, 165, 168, 174);
                    using (GraphicsPath cap = RoundedBox(3f, 4f, 26f, 24f, 6f))
                    {
                        if (lit)
                        {
                            using (Pen halo = new Pen(Color.FromArgb(110, light), 5f)) g.DrawPath(halo, cap);
                        }
                        using (SolidBrush fill = new SolidBrush(body)) g.FillPath(fill, cap);
                        using (Pen rim = new Pen(light, 2f)) g.DrawPath(rim, cap);
                    }
                    using (Pen stroke = new Pen(light, 3f))
                    {
                        stroke.StartCap = LineCap.Round;
                        stroke.EndCap = LineCap.Round;
                        g.DrawLine(stroke, 10.5f, 22f, 16f, 10f);
                        g.DrawLine(stroke, 16f, 10f, 21.5f, 22f);
                        g.DrawLine(stroke, 12.5f, 18f, 19.5f, 18f);
                    }
                }
                IntPtr handle = bitmap.GetHicon();
                try
                {
                    using (Icon borrowed = Icon.FromHandle(handle))
                    {
                        return (Icon)borrowed.Clone();   // a copy that owns its own handle
                    }
                }
                finally
                {
                    DestroyIcon(handle);
                }
            }
        }

        private static GraphicsPath RoundedBox(float x, float y, float width, float height, float radius)
        {
            float d = radius * 2f;
            GraphicsPath path = new GraphicsPath();
            path.AddArc(x, y, d, d, 180, 90);
            path.AddArc(x + width - d, y, d, d, 270, 90);
            path.AddArc(x + width - d, y + height - d, d, d, 0, 90);
            path.AddArc(x, y + height - d, d, d, 90, 90);
            path.CloseFigure();
            return path;
        }
    }

    internal static class Program
    {
        public const string AppName = "MX Keys Always Lit";
        public const string FileName = "MxKeysAlwaysLit";
        public const string QuitEventName = @"Local\MxKeysAlwaysLit.Quit";
        private const string RunningName = @"Local\MxKeysAlwaysLit.Running";
        private const string RunKey = @"Software\Microsoft\Windows\CurrentVersion\Run";

        // MxKeysAlwaysLit.exe                  run in the tray (does nothing if it is already running)
        // MxKeysAlwaysLit.exe --quit           end the running copy and wait until it is gone
        // MxKeysAlwaysLit.exe --autostart on   start with Windows (off: no longer)
        [STAThread]
        private static int Main(string[] args)
        {
            string command = args.Length > 0 ? args[0].Trim().ToLowerInvariant() : "";
            if (command == "--quit") return Quit() ? 0 : 1;
            if (command == "--autostart")
            {
                string value = args.Length > 1 ? args[1].Trim().ToLowerInvariant() : "";
                if (value != "on" && value != "off") return 2;
                return SetAutostart(value == "on") ? 0 : 1;
            }
            if (command.Length > 0) return 2;

            bool first;
            using (Mutex running = new Mutex(true, RunningName, out first))
            {
                if (!first) return 0;
                FileLog log = new FileLog(Path.Combine(AppDomain.CurrentDomain.BaseDirectory, FileName + ".log"));
                try
                {
                    log.Write("---- " + AppName + " " + Assembly.GetExecutingAssembly().GetName().Version.ToString(3) + " started");
                    Application.ThreadException += delegate(object sender, ThreadExceptionEventArgs e) { log.Write("error: " + e.Exception); };
                    AppDomain.CurrentDomain.UnhandledException += delegate(object sender, UnhandledExceptionEventArgs e) { log.Write("fatal error: " + e.ExceptionObject); };
                    Application.SetUnhandledExceptionMode(UnhandledExceptionMode.CatchException);
                    Application.EnableVisualStyles();
                    Application.SetCompatibleTextRenderingDefault(false);
                    using (TrayApp app = new TrayApp(log))
                    {
                        Application.Run(app);
                    }
                    log.Write("---- stopped");
                }
                catch (Exception ex)
                {
                    log.Write("fatal error: " + ex);
                    return 1;
                }
                finally
                {
                    running.ReleaseMutex();
                }
            }
            return 0;
        }

        private static bool Quit()
        {
            EventWaitHandle quit;
            try
            {
                quit = EventWaitHandle.OpenExisting(QuitEventName);
            }
            catch (WaitHandleCannotBeOpenedException)
            {
                return true;    // it is not running
            }
            catch (Exception)
            {
                return false;
            }
            using (quit)
            {
                quit.Set();
            }
            for (int i = 0; i < 150; i++)
            {
                bool gone;
                using (new Mutex(false, RunningName, out gone))
                {
                    if (gone) return true;
                }
                Thread.Sleep(100);
            }
            return false;
        }

        public static bool SetAutostart(bool on)
        {
            try
            {
                using (RegistryKey key = Registry.CurrentUser.CreateSubKey(RunKey))
                {
                    if (key == null) return false;
                    if (on) key.SetValue(FileName, "\"" + Application.ExecutablePath + "\"");
                    else key.DeleteValue(FileName, false);
                }
                return true;
            }
            catch (Exception)
            {
                return false;
            }
        }

        public static bool IsAutostart()
        {
            try
            {
                using (RegistryKey key = Registry.CurrentUser.OpenSubKey(RunKey))
                {
                    string value = key == null ? null : key.GetValue(FileName) as string;
                    return value != null
                        && string.Equals(value.Trim().Trim('"'), Application.ExecutablePath, StringComparison.OrdinalIgnoreCase);
                }
            }
            catch (Exception)
            {
                return false;
            }
        }
    }
}
