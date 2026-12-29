// Minimal HID++ 2.0 transport for Windows: finds Logitech HID++ interfaces and exchanges reports.
// Written in C# 5 so that the compiler that ships with Windows (and PowerShell's Add-Type) can build it.
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Threading;
using Microsoft.Win32.SafeHandles;

namespace MxBacklight
{
    /// <summary>One top-level HID collection of a Logitech device.</summary>
    public sealed class HidCollection
    {
        public string Path;
        public string Interface;   // the same for all collections of one interface, see HidFinder.InterfaceKey
        public int VendorId;
        public int ProductId;
        public int Version;
        public int UsagePage;
        public int Usage;
        public int InLen;
        public int OutLen;

        public bool CanShort
        {
            get { return (UsagePage == 0xFF00 && Usage == 0x0001) || (UsagePage == 0xFF43 && (Usage & 0x01) != 0); }
        }

        public bool CanLong
        {
            get { return (UsagePage == 0xFF00 && Usage == 0x0002) || (UsagePage == 0xFF43 && (Usage & 0x02) != 0); }
        }
    }

    /// <summary>One incoming HID report with the time it arrived.</summary>
    public sealed class HidReport
    {
        public byte[] Data;
        public double Ms;
    }

    internal static class Native
    {
        public const uint GENERIC_READ = 0x80000000;
        public const uint GENERIC_WRITE = 0x40000000;
        public const uint FILE_SHARE_RW = 3;
        public const uint OPEN_EXISTING = 3;
        public const uint FILE_FLAG_OVERLAPPED = 0x40000000;
        public const int DIGCF_PRESENT = 0x02;
        public const int DIGCF_DEVICEINTERFACE = 0x10;
        public const int ERROR_IO_PENDING = 997;
        public const int ERROR_TIMEOUT = 1460;
        public const int ERROR_NOT_SUPPORTED = 50;
        public const int HIDP_STATUS_SUCCESS = 0x00110000;

        [StructLayout(LayoutKind.Sequential)]
        public struct SP_DEVICE_INTERFACE_DATA
        {
            public int cbSize;
            public Guid InterfaceClassGuid;
            public int Flags;
            public IntPtr Reserved;
        }

        [StructLayout(LayoutKind.Sequential)]
        public struct HIDD_ATTRIBUTES
        {
            public int Size;
            public ushort VendorID;
            public ushort ProductID;
            public ushort VersionNumber;
        }

        [StructLayout(LayoutKind.Sequential)]
        public struct HIDP_CAPS
        {
            public ushort Usage;
            public ushort UsagePage;
            public ushort InputReportByteLength;
            public ushort OutputReportByteLength;
            public ushort FeatureReportByteLength;
            [MarshalAs(UnmanagedType.ByValArray, SizeConst = 17)]
            public ushort[] Reserved;
            public ushort NumberLinkCollectionNodes;
            public ushort NumberInputButtonCaps;
            public ushort NumberInputValueCaps;
            public ushort NumberInputDataIndices;
            public ushort NumberOutputButtonCaps;
            public ushort NumberOutputValueCaps;
            public ushort NumberOutputDataIndices;
            public ushort NumberFeatureButtonCaps;
            public ushort NumberFeatureValueCaps;
            public ushort NumberFeatureDataIndices;
        }

        [DllImport("hid.dll")]
        public static extern void HidD_GetHidGuid(out Guid guid);

        [DllImport("hid.dll", SetLastError = true)]
        [return: MarshalAs(UnmanagedType.U1)]
        public static extern bool HidD_GetAttributes(SafeFileHandle h, ref HIDD_ATTRIBUTES attr);

        [DllImport("hid.dll", SetLastError = true)]
        [return: MarshalAs(UnmanagedType.U1)]
        public static extern bool HidD_GetPreparsedData(SafeFileHandle h, out IntPtr preparsed);

        [DllImport("hid.dll")]
        [return: MarshalAs(UnmanagedType.U1)]
        public static extern bool HidD_FreePreparsedData(IntPtr preparsed);

        [DllImport("hid.dll")]
        public static extern int HidP_GetCaps(IntPtr preparsed, out HIDP_CAPS caps);

        [DllImport("setupapi.dll", SetLastError = true, CharSet = CharSet.Unicode)]
        public static extern IntPtr SetupDiGetClassDevsW(ref Guid classGuid, IntPtr enumerator, IntPtr hwndParent, int flags);

        [DllImport("setupapi.dll", SetLastError = true)]
        public static extern bool SetupDiEnumDeviceInterfaces(IntPtr set, IntPtr devInfo, ref Guid classGuid, int index, ref SP_DEVICE_INTERFACE_DATA data);

        [DllImport("setupapi.dll", SetLastError = true, CharSet = CharSet.Unicode)]
        public static extern bool SetupDiGetDeviceInterfaceDetailW(IntPtr set, ref SP_DEVICE_INTERFACE_DATA data, IntPtr detail, int size, out int required, IntPtr devInfo);

        [DllImport("setupapi.dll", SetLastError = true)]
        public static extern bool SetupDiDestroyDeviceInfoList(IntPtr set);

        [DllImport("kernel32.dll", SetLastError = true, CharSet = CharSet.Unicode)]
        public static extern SafeFileHandle CreateFileW(string name, uint access, uint share, IntPtr security, uint disposition, uint flags, IntPtr template);

        [DllImport("kernel32.dll", SetLastError = true)]
        public static extern bool ReadFile(SafeFileHandle h, IntPtr buffer, int count, out int done, IntPtr overlapped);

        [DllImport("kernel32.dll", SetLastError = true)]
        public static extern bool WriteFile(SafeFileHandle h, IntPtr buffer, int count, out int done, IntPtr overlapped);

        public const uint IOCTL_HID_SET_OUTPUT_REPORT = 0x000B0195;     // hidclass.h

        // With the plain handle, for calls that may still run while the link is closed (HidppLink.SetOutputReport).
        [DllImport("kernel32.dll", SetLastError = true)]
        public static extern bool DeviceIoControl(IntPtr h, uint code, IntPtr input, int inputLen, IntPtr output, int outputLen, out int done, IntPtr overlapped);

        [DllImport("kernel32.dll", SetLastError = true)]
        public static extern bool GetOverlappedResult(IntPtr h, IntPtr overlapped, out int done, bool wait);

        [DllImport("kernel32.dll", SetLastError = true)]
        public static extern bool GetOverlappedResult(SafeFileHandle h, IntPtr overlapped, out int done, bool wait);

        [DllImport("kernel32.dll", SetLastError = true)]
        public static extern bool CancelIoEx(SafeFileHandle h, IntPtr overlapped);
    }

    /// <summary>Finds the HID++ collections of Logitech devices (receivers, Bluetooth, USB).</summary>
    public static class HidFinder
    {
        public static HidCollection[] Find()
        {
            List<HidCollection> list = new List<HidCollection>();
            Guid guid;
            Native.HidD_GetHidGuid(out guid);
            IntPtr set = Native.SetupDiGetClassDevsW(ref guid, IntPtr.Zero, IntPtr.Zero,
                Native.DIGCF_PRESENT | Native.DIGCF_DEVICEINTERFACE);
            if (set == new IntPtr(-1)) return list.ToArray();
            try
            {
                Native.SP_DEVICE_INTERFACE_DATA data = new Native.SP_DEVICE_INTERFACE_DATA();
                data.cbSize = Marshal.SizeOf(typeof(Native.SP_DEVICE_INTERFACE_DATA));
                for (int i = 0; Native.SetupDiEnumDeviceInterfaces(set, IntPtr.Zero, ref guid, i, ref data); i++)
                {
                    int needed;
                    Native.SetupDiGetDeviceInterfaceDetailW(set, ref data, IntPtr.Zero, 0, out needed, IntPtr.Zero);
                    if (needed <= 0) continue;
                    IntPtr detail = Marshal.AllocHGlobal(needed);
                    try
                    {
                        // cbSize of SP_DEVICE_INTERFACE_DETAIL_DATA_W: 8 on 64-bit, 6 on 32-bit.
                        Marshal.WriteInt32(detail, IntPtr.Size == 8 ? 8 : 6);
                        if (!Native.SetupDiGetDeviceInterfaceDetailW(set, ref data, detail, needed, out needed, IntPtr.Zero)) continue;
                        string path = Marshal.PtrToStringUni(new IntPtr(detail.ToInt64() + 4));
                        HidCollection c = Describe(path);
                        if (c != null) list.Add(c);
                    }
                    finally
                    {
                        Marshal.FreeHGlobal(detail);
                    }
                }
            }
            finally
            {
                Native.SetupDiDestroyDeviceInfoList(set);
            }
            return list.ToArray();
        }

        // The collections of one interface share the path up to "&colNN" and the instance id up to
        // its last part, which numbers the collection:
        //   \\?\hid#vid_046d&pid_c52b&mi_02&col01#7&1a2b3c4d&0&0000#{guid}
        // Keeping the instance id tells two identical receivers apart.
        private static string InterfaceKey(string path)
        {
            string key = path.ToLowerInvariant();
            int cut = key.IndexOf("&col", StringComparison.Ordinal);
            if (cut < 0) return key;
            string head = key.Substring(0, cut);
            int a = key.IndexOf('#', cut);
            int b = a >= 0 ? key.IndexOf('#', a + 1) : -1;
            if (a < 0 || b <= a) return head;
            string instance = key.Substring(a + 1, b - a - 1);
            int amp = instance.LastIndexOf('&');
            if (amp > 0) instance = instance.Substring(0, amp);
            return head + "#" + instance;
        }

        private static HidCollection Describe(string path)
        {
            if (string.IsNullOrEmpty(path)) return null;
            // Access 0: enough to read attributes, and never fights another program for the device.
            using (SafeFileHandle h = Native.CreateFileW(path, 0, Native.FILE_SHARE_RW, IntPtr.Zero, Native.OPEN_EXISTING, 0, IntPtr.Zero))
            {
                if (h.IsInvalid) return null;
                Native.HIDD_ATTRIBUTES attr = new Native.HIDD_ATTRIBUTES();
                attr.Size = Marshal.SizeOf(typeof(Native.HIDD_ATTRIBUTES));
                if (!Native.HidD_GetAttributes(h, ref attr)) return null;
                if (attr.VendorID != 0x046D) return null;
                IntPtr preparsed;
                if (!Native.HidD_GetPreparsedData(h, out preparsed)) return null;
                try
                {
                    Native.HIDP_CAPS caps;
                    if (Native.HidP_GetCaps(preparsed, out caps) != Native.HIDP_STATUS_SUCCESS) return null;
                    if (caps.UsagePage != 0xFF00 && caps.UsagePage != 0xFF43) return null;
                    HidCollection c = new HidCollection();
                    c.Path = path;
                    c.Interface = InterfaceKey(path);
                    c.VendorId = attr.VendorID;
                    c.ProductId = attr.ProductID;
                    c.Version = attr.VersionNumber;
                    c.UsagePage = caps.UsagePage;
                    c.Usage = caps.Usage;
                    c.InLen = caps.InputReportByteLength;
                    c.OutLen = caps.OutputReportByteLength;
                    return c;
                }
                finally
                {
                    Native.HidD_FreePreparsedData(preparsed);
                }
            }
        }
    }

    /// <summary>
    /// One HID++ interface: the short and/or long report collections of a receiver,
    /// or the single collection of a Bluetooth device. Reads run on background threads.
    /// </summary>
    public sealed class HidppLink : IDisposable
    {
        public const int ErrTimeout = -1;   // no matching reply in time
        public const int ErrWrite = -2;     // the report could not be written (see LastWin32Error)

        private sealed class Chan
        {
            public HidCollection Info;
            public SafeFileHandle Handle;
            public IntPtr ReadBuf;
            public IntPtr WriteBuf;
            public IntPtr ReadOv;
            public IntPtr WriteOv;
            public ManualResetEvent ReadEvent;
            public ManualResetEvent WriteEvent;
            public Thread Reader;
            public readonly object WriteLock = new object();
        }

        private static readonly Stopwatch Clock = Stopwatch.StartNew();
        private readonly List<Chan> chans = new List<Chan>();
        private readonly Queue<HidReport> queue = new Queue<HidReport>();
        private readonly List<HidReport> others = new List<HidReport>();
        private Chan shortChan;
        private Chan longChan;
        private volatile bool closing;
        private volatile bool broken;
        private int lastWin32Error;
        private int softwareId = 0x0D;

        public string Interface { get; private set; }
        public int ProductId { get; private set; }
        public int UsagePage { get; private set; }
        public bool HasShort { get { return shortChan != null; } }
        public bool HasLong { get { return longChan != null; } }
        public bool Broken { get { return broken; } }
        public int LastWin32Error { get { return lastWin32Error; } }
        public int SoftwareId { get { return softwareId; } set { softwareId = value & 0x0F; } }
        public static double NowMs { get { return Clock.Elapsed.TotalMilliseconds; } }

        private HidppLink() { }

        /// <summary>Opens the HID++ collections of one interface. Returns null if none could be opened.</summary>
        public static HidppLink Open(HidCollection[] collections)
        {
            HidppLink link = new HidppLink();
            foreach (HidCollection info in collections)
            {
                if (!info.CanShort && !info.CanLong) continue;
                SafeFileHandle h = Native.CreateFileW(info.Path, Native.GENERIC_READ | Native.GENERIC_WRITE,
                    Native.FILE_SHARE_RW, IntPtr.Zero, Native.OPEN_EXISTING, Native.FILE_FLAG_OVERLAPPED, IntPtr.Zero);
                if (h.IsInvalid)
                {
                    link.lastWin32Error = Marshal.GetLastWin32Error();
                    h.Dispose();
                    continue;
                }
                Chan c = new Chan();
                c.Info = info;
                c.Handle = h;
                c.ReadBuf = Marshal.AllocHGlobal(Math.Max(info.InLen, 64));
                c.WriteBuf = Marshal.AllocHGlobal(Math.Max(info.OutLen, 64));
                c.ReadOv = Marshal.AllocHGlobal(Marshal.SizeOf(typeof(NativeOverlapped)));
                c.WriteOv = Marshal.AllocHGlobal(Marshal.SizeOf(typeof(NativeOverlapped)));
                c.ReadEvent = new ManualResetEvent(false);
                c.WriteEvent = new ManualResetEvent(false);
                link.chans.Add(c);
                if (info.CanShort && link.shortChan == null) link.shortChan = c;
                if (info.CanLong && link.longChan == null) link.longChan = c;
                link.Interface = info.Interface;
                link.ProductId = info.ProductId;
                link.UsagePage = info.UsagePage;
            }
            if (link.chans.Count == 0) return null;
            if (link.CanHandOver) WarmUp();
            foreach (Chan c in link.chans)
            {
                c.Reader = new Thread(link.ReadLoop);
                c.Reader.IsBackground = true;
                c.Reader.Name = "hidpp-read";
                c.Reader.Start(c);
            }
            return link;
        }

        private static void PrepareOverlapped(IntPtr ov, ManualResetEvent ev)
        {
            NativeOverlapped o = new NativeOverlapped();
            o.EventHandle = ev.SafeWaitHandle.DangerousGetHandle();
            Marshal.StructureToPtr(o, ov, false);
        }

        private void Fail(int win32Error)
        {
            lastWin32Error = win32Error;
            broken = true;
            lock (queue) { Monitor.PulseAll(queue); }
        }

        private void ReadLoop(object state)
        {
            Chan c = (Chan)state;
            int len = c.Info.InLen;
            while (!closing)
            {
                c.ReadEvent.Reset();
                PrepareOverlapped(c.ReadOv, c.ReadEvent);
                int n;
                if (!Native.ReadFile(c.Handle, c.ReadBuf, len, out n, c.ReadOv))
                {
                    int err = Marshal.GetLastWin32Error();
                    if (err != Native.ERROR_IO_PENDING)
                    {
                        if (!closing) Fail(err);
                        return;
                    }
                }
                if (!Native.GetOverlappedResult(c.Handle, c.ReadOv, out n, true))
                {
                    if (!closing) Fail(Marshal.GetLastWin32Error());
                    return;
                }
                if (n <= 0) continue;
                HidReport r = new HidReport();
                r.Data = new byte[n];
                Marshal.Copy(c.ReadBuf, r.Data, 0, n);
                r.Ms = NowMs;
                lock (queue)
                {
                    queue.Enqueue(r);
                    while (queue.Count > 4096) queue.Dequeue();
                    Monitor.PulseAll(queue);
                }
                // Software id 0: the device speaks by itself (a key it was told to send here, its battery).
                Action notified = Notified;
                if (notified != null && n >= 4 && (r.Data[0] == 0x10 || r.Data[0] == 0x11) && (r.Data[3] & 0x0F) == 0)
                {
                    try { notified(); } catch { }
                }
            }
        }

        /// <summary>
        /// Called on the reading thread when a report arrives that the device sent by itself, not as an
        /// answer. The report stays in the queue as usual. Must return at once.
        /// </summary>
        public volatile Action Notified;

        // ---- a series that has to arrive ----------------------------------------------------
        //
        // Of the commands that reach the keyboard in one radio slot only the last one counts: of seven written at once
        // it answered the third, the sixth and the seventh (measured on an MX Keys over Bluetooth on 2026-12-29).
        // WriteFile does not wait for the keyboard, so a quick series loses most of its commands. With
        // IOCTL_HID_SET_OUTPUT_REPORT the keyboard confirms each report before Windows sends the next one: seven of
        // seven arrived, in order, ten times out of ten. But such a call comes back only once the keyboard has
        // confirmed, and its radio may nap for up to 0.9 s first. So each report of a series gets a thread of its own:
        // the calls then all wait in the driver, which goes on delivering them also while Windows stops this program.

        private sealed class Series
        {
            public int Left;
            public readonly ManualResetEvent Done = new ManualResetEvent(false);
        }

        private const int SeriesMs = 2500;      // the longest wait for a series: after that the keyboard is out of reach
        private volatile Series series;         // handed over last, or null. Set under the channel's WriteLock.

        /// <summary>Whether HandOver can be used: over Bluetooth, where it was measured.</summary>
        public bool CanHandOver { get { return UsagePage == 0xFF43 && longChan != null && shortChan == null; } }

        /// <summary>
        /// Hands these reports over, to be delivered in this order, and comes back after 1 to 2 ms for each, without
        /// waiting for the keyboard. Whatever is written afterwards waits until the keyboard has them all: in the same
        /// radio slot it could push one of them out. Returns how many were handed over.
        /// </summary>
        public int HandOver(byte[][] reports)
        {
            if (!CanHandOver || broken || closing || reports.Length == 0) return 0;
            Chan c = longChan;
            Series s = new Series();
            s.Left = reports.Length;
            lock (c.WriteLock)      // never in the middle of a Write
            {
                if (closing) return 0;
                series = s;
            }
            foreach (byte[] report in reports)
            {
                byte[] full = new byte[c.Info.OutLen];
                Buffer.BlockCopy(report, 0, full, 0, Math.Min(report.Length, full.Length));
                ManualResetEvent ready = new ManualResetEvent(false);
                Thread t = new Thread(delegate()
                {
                    try { SetOutputReport(c.Handle, full, ready); }
                    catch { }       // the link is being closed
                    ready.Set();
                    if (Interlocked.Decrement(ref s.Left) == 0) s.Done.Set();
                });
                t.IsBackground = true;
                t.Name = "hidpp-hand-over";
                t.Start();
                ready.WaitOne(100);
                // One more millisecond for the call to reach the driver: the reports have to keep their order.
                double until = NowMs + 1;
                while (NowMs < until) Thread.Sleep(0);
            }
            return reports.Length;
        }

        /// <summary>Waits until the keyboard has the series handed over last, or its time is up.</summary>
        public void AwaitHandedOver()
        {
            Series s = series;
            if (s == null || s.Done.WaitOne(SeriesMs)) return;
            lock (longChan.WriteLock)       // the keyboard is out of reach: nobody waits for this series again
            {
                if (series == s) series = null;
            }
        }

        // Sends one report the confirmed way and waits until the keyboard has it. Sets ready right before the call.
        // Returns 0, or a Win32 error code.
        private static int SetOutputReport(SafeFileHandle handle, byte[] report, ManualResetEvent ready)
        {
            IntPtr buf = Marshal.AllocHGlobal(report.Length);
            IntPtr ov = Marshal.AllocHGlobal(Marshal.SizeOf(typeof(NativeOverlapped)));
            ManualResetEvent done = new ManualResetEvent(false);
            bool held = false;
            try
            {
                // Keeps the handle open until Windows is done with the buffers, also when the link is closed meanwhile.
                handle.DangerousAddRef(ref held);
                IntPtr h = handle.DangerousGetHandle();
                Marshal.Copy(report, 0, buf, report.Length);
                PrepareOverlapped(ov, done);
                ready.Set();
                int n;
                if (Native.DeviceIoControl(h, Native.IOCTL_HID_SET_OUTPUT_REPORT, buf, report.Length, IntPtr.Zero, 0, out n, ov)) return 0;
                int err = Marshal.GetLastWin32Error();
                if (err != Native.ERROR_IO_PENDING) return err;
                return Native.GetOverlappedResult(h, ov, out n, true) ? 0 : Marshal.GetLastWin32Error();
            }
            finally
            {
                if (held) handle.DangerousRelease();
                Marshal.FreeHGlobal(buf);
                Marshal.FreeHGlobal(ov);
                done.Dispose();
            }
        }

        // .NET compiles a function at its first call, which takes longer than the millisecond between two reports of a
        // series, and could turn their order around. So SetOutputReport is called once in advance, with no device.
        private static bool warm;
        private static void WarmUp()
        {
            if (warm) return;
            warm = true;
            using (SafeFileHandle none = new SafeFileHandle(IntPtr.Zero, false))
            using (ManualResetEvent ready = new ManualResetEvent(false))
            {
                SetOutputReport(none, new byte[1], ready);
            }
        }

        /// <summary>
        /// Writes one raw report (first byte = report id), after a series handed over before it. Returns 0, or a Win32
        /// error code.
        /// </summary>
        public int Write(byte[] report, int timeoutMs)
        {
            Chan c = report[0] == 0x10 ? shortChan : longChan;
            if (c == null || broken || closing) return Native.ERROR_NOT_SUPPORTED;
            while (true)
            {
                Series before = series;
                if (before != null) before.Done.WaitOne(SeriesMs);
                lock (c.WriteLock)
                {
                    if (closing) return Native.ERROR_NOT_SUPPORTED;     // Dispose frees the buffers under this lock
                    if (series != before) continue;                     // another one was handed over meanwhile
                    series = null;
                    return WriteNow(c, report, timeoutMs);
                }
            }
        }

        // Under the channel's WriteLock.
        private int WriteNow(Chan c, byte[] report, int timeoutMs)
        {
            int len = c.Info.OutLen;
            byte[] buf = new byte[len];
            Buffer.BlockCopy(report, 0, buf, 0, Math.Min(report.Length, len));
            Marshal.Copy(buf, 0, c.WriteBuf, len);
            c.WriteEvent.Reset();
            PrepareOverlapped(c.WriteOv, c.WriteEvent);
            int n;
            if (Native.WriteFile(c.Handle, c.WriteBuf, len, out n, c.WriteOv)) return 0;
            int err = Marshal.GetLastWin32Error();
            if (err != Native.ERROR_IO_PENDING) { lastWin32Error = err; return err; }
            if (!c.WriteEvent.WaitOne(timeoutMs))
            {
                Native.CancelIoEx(c.Handle, c.WriteOv);
                Native.GetOverlappedResult(c.Handle, c.WriteOv, out n, true);
                lastWin32Error = Native.ERROR_TIMEOUT;
                return Native.ERROR_TIMEOUT;
            }
            if (!Native.GetOverlappedResult(c.Handle, c.WriteOv, out n, false))
            {
                err = Marshal.GetLastWin32Error();
                lastWin32Error = err;
                return err;
            }
            return 0;
        }

        /// <summary>Builds a HID++ 2.0 request. Uses a short report when it fits and the link has one.</summary>
        public byte[] BuildRequest(int device, int featureIndex, int function, byte[] args, int swId)
        {
            int n = args == null ? 0 : args.Length;
            bool useShort = shortChan != null && n <= 3;
            byte[] r = new byte[useShort ? 7 : 20];
            r[0] = (byte)(useShort ? 0x10 : 0x11);
            r[1] = (byte)device;
            r[2] = (byte)featureIndex;
            r[3] = (byte)(((function & 0x0F) << 4) | (swId & 0x0F));
            for (int i = 0; i < n && 4 + i < r.Length; i++) r[4 + i] = args[i];
            return r;
        }

        /// <summary>Sends a request without waiting for the reply. Returns 0, or a Win32 error code.</summary>
        public int Send(int device, int featureIndex, int function, byte[] args, int swId, int timeoutMs)
        {
            return Write(BuildRequest(device, featureIndex, function, args, swId), timeoutMs);
        }

        /// <summary>Next incoming report, or null on timeout.</summary>
        public HidReport Take(int timeoutMs)
        {
            double deadline = NowMs + timeoutMs;
            lock (queue)
            {
                while (queue.Count == 0)
                {
                    if (broken || closing) return null;
                    double left = deadline - NowMs;
                    if (left <= 0) return null;
                    Monitor.Wait(queue, (int)Math.Ceiling(left));
                }
                return queue.Dequeue();
            }
        }

        /// <summary>
        /// Waits for the reply to a request. Returns the reply parameters, or null with
        /// error = ErrTimeout, or a HID++ error code (2.0 codes as is, 1.0 codes + 0x100).
        /// Reports that are not the reply are kept for TakeOthers().
        /// </summary>
        public byte[] Receive(int device, int featureIndex, int function, int swId, int timeoutMs, out int error)
        {
            byte fs = (byte)(((function & 0x0F) << 4) | (swId & 0x0F));
            byte feat = (byte)featureIndex;
            double deadline = NowMs + timeoutMs;
            while (true)
            {
                double left = deadline - NowMs;
                if (left <= 0) break;
                HidReport r = Take((int)Math.Ceiling(left));
                if (r == null) break;
                byte[] b = r.Data;
                if (b.Length >= 7 && (b[0] == 0x10 || b[0] == 0x11) && (b[1] == (byte)device || b[1] == (byte)(device ^ 0xFF)))
                {
                    if (b[2] == feat && b[3] == fs)
                    {
                        byte[] payload = new byte[b.Length - 4];
                        Buffer.BlockCopy(b, 4, payload, 0, payload.Length);
                        error = 0;
                        return payload;
                    }
                    if (b[2] == 0xFF && b[3] == feat && b[4] == fs) { error = b[5]; return null; }
                    if (b[2] == 0x8F && b[3] == feat && b[4] == fs) { error = 0x100 + b[5]; return null; }
                }
                lock (others)
                {
                    others.Add(r);
                    if (others.Count > 4096) others.RemoveAt(0);
                }
            }
            error = ErrTimeout;
            return null;
        }

        /// <summary>Sends a request and waits for its reply.</summary>
        public byte[] Request(int device, int featureIndex, int function, byte[] args, int timeoutMs, out int error)
        {
            return Request(device, featureIndex, function, args, softwareId, timeoutMs, out error);
        }

        /// <summary>The same under another software id than the link's.</summary>
        public byte[] Request(int device, int featureIndex, int function, byte[] args, int swId, int timeoutMs, out int error)
        {
            if (Send(device, featureIndex, function, args, swId, timeoutMs) != 0)
            {
                error = ErrWrite;
                return null;
            }
            return Receive(device, featureIndex, function, swId, timeoutMs, out error);
        }

        /// <summary>Keeps a report for TakeOthers().</summary>
        public void Stash(HidReport r)
        {
            if (r == null) return;
            lock (others)
            {
                others.Add(r);
                if (others.Count > 4096) others.RemoveAt(0);
            }
        }

        /// <summary>Moves every report that is waiting to be read over to TakeOthers().</summary>
        public void StashPending()
        {
            while (true)
            {
                HidReport r;
                lock (queue)
                {
                    if (queue.Count == 0) return;
                    r = queue.Dequeue();
                }
                Stash(r);
            }
        }

        /// <summary>Returns and clears the reports that were not replies (notifications, other programs' traffic).</summary>
        public HidReport[] TakeOthers()
        {
            lock (others)
            {
                HidReport[] a = others.ToArray();
                others.Clear();
                return a;
            }
        }

        public void Dispose()
        {
            if (closing) return;
            closing = true;
            if (!broken) AwaitHandedOver();     // closing would call back what is still on its way
            foreach (Chan c in chans)
            {
                try { Native.CancelIoEx(c.Handle, IntPtr.Zero); } catch { }
            }
            lock (queue) { Monitor.PulseAll(queue); }
            foreach (Chan c in chans)
            {
                bool stopped = c.Reader == null || c.Reader.Join(1000);
                lock (c.WriteLock)      // another thread may be writing (BacklightTarget.LetGoNow)
                {
                    c.Handle.Dispose();
                    if (stopped)
                    {
                        // Only free the buffers once the reader thread is gone.
                        Marshal.FreeHGlobal(c.ReadBuf);
                        Marshal.FreeHGlobal(c.WriteBuf);
                        Marshal.FreeHGlobal(c.ReadOv);
                        Marshal.FreeHGlobal(c.WriteOv);
                        c.ReadEvent.Dispose();
                        c.WriteEvent.Dispose();
                    }
                }
            }
            chans.Clear();
        }
    }
}
