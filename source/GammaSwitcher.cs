// Gamma Switcher. Native gamma-ramp calculation and private NVAPI declarations
// adapted from nvBrightness, Copyright (c) 2025 Pete Batard <pete@akeo.ie>.
// https://github.com/pbatard/nvBrightness -- GPL-3.0-or-later.
// This application is distributed under GPL-3.0-or-later; see LICENSE.txt.
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;
using System.Windows.Forms;
using System.Xml.Serialization;
using Microsoft.Win32;

[assembly: AssemblyTitle("Gamma Switcher")]
[assembly: AssemblyDescription("NM, DT and 3MOD NVIDIA desktop color presets")]
[assembly: AssemblyVersion("1.2.0.0")]

namespace GammaSwitcher
{
    public sealed class Preset
    {
        public readonly string Name;
        public readonly int Brightness;
        public readonly int Contrast;
        public readonly double Gamma;
        public Preset(string name, int brightness, int contrast, double gamma)
        { Name = name; Brightness = brightness; Contrast = contrast; Gamma = gamma; }
        public int[] Values()
        {
            // NVIDIA's 0..100% desktop sliders map to its internal 80..120 range.
            int b = 80 + (int)Math.Round(Brightness * 0.4);
            int c = 80 + (int)Math.Round(Contrast * 0.4);
            int g = (int)Math.Round(Gamma * 100);
            return new int[] { b, b, b, c, c, c, g, g, g };
        }
        public static readonly Preset[] All = {
            new Preset("NM", 50, 50, 1.0), new Preset("DT", 60, 50, 1.5),
            new Preset("3MOD", 70, 50, 2.0)
        };
        public static int Match(int[] values)
        {
            for (int i = 0; i < All.Length; i++)
                if (values.SequenceEqual(All[i].Values())) return i;
            return -1;
        }
    }

    public sealed class DisplayTarget
    {
        public string DeviceName;
        public string MonitorId;
        public string Label;
        public uint DisplayId;
        public uint RegistryId;
        public bool Primary;
        public override string ToString() { return Label; }
        public string ColorKey { get { return @"Software\NVIDIA Corporation\Global\NVTweak\Devices\" + RegistryId + @"-0\Color"; } }
    }

    public sealed class OriginalColor
    {
        public string DeviceName;
        public string MonitorId;
        public uint RegistryId;
        public int[] Values;
        public bool[] Existed;
        public bool FlagExisted;
        public int Flag;
        public bool Matches(DisplayTarget target) { return MonitorId == target.MonitorId; }
    }

    public sealed class RecoveryState
    {
        public List<OriginalColor> Displays = new List<OriginalColor>();
    }

    public sealed class Settings
    {
        public bool RestoreOnExit = true;
    }

    internal static class Files
    {
        public static readonly string Root = AppDomain.CurrentDomain.BaseDirectory;
        public static string PathFor(string name) { return Path.Combine(Root, name); }
        public static T Read<T>(string name) where T : new()
        {
            if (!File.Exists(PathFor(name))) return new T();
            using (var stream = File.OpenRead(PathFor(name))) return (T)new XmlSerializer(typeof(T)).Deserialize(stream);
        }
        public static void Write<T>(string name, T value)
        {
            string destination = PathFor(name);
            string temporary = destination + ".tmp";
            using (var stream = new FileStream(temporary, FileMode.Create, FileAccess.Write, FileShare.None))
            { new XmlSerializer(typeof(T)).Serialize(stream, value); stream.Flush(true); }
            if (File.Exists(destination)) File.Replace(temporary, destination, null);
            else File.Move(temporary, destination);
        }
        public static void Log(string message)
        {
            try { File.AppendAllText(PathFor("GammaSwitcher.log"), DateTime.Now.ToString("s") + " " + message + Environment.NewLine); }
            catch { }
        }
    }

    internal sealed class Nvidia : IDisposable
    {
        [DllImport("nvapi64.dll", EntryPoint = "nvapi_QueryInterface", CallingConvention = CallingConvention.Cdecl)]
        static extern IntPtr QueryInterface(uint id);
        [UnmanagedFunctionPointer(CallingConvention.Cdecl)] delegate int InitializeDelegate();
        [UnmanagedFunctionPointer(CallingConvention.Cdecl)] delegate int ErrorDelegate(int status, StringBuilder text);
        [UnmanagedFunctionPointer(CallingConvention.Cdecl, CharSet = CharSet.Ansi)] delegate int DisplayIdDelegate([MarshalAs(UnmanagedType.LPStr)] string name, out uint id);
        [UnmanagedFunctionPointer(CallingConvention.Cdecl)] delegate int LuidDelegate(uint id, uint mode, out Guid guid);
        [UnmanagedFunctionPointer(CallingConvention.Cdecl)] delegate int SetGammaDelegate(uint id, ref GammaData gamma);
        [StructLayout(LayoutKind.Sequential)] internal struct GammaData
        {
            public uint Version;
            [MarshalAs(UnmanagedType.ByValArray, SizeConst = 3072)] public float[] Ramp;
            public uint Flags;
        }
        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)] struct DisplayDevice
        {
            public int Size;
            [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 32)] public string Name;
            [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 128)] public string Description;
            public uint Flags;
            [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 128)] public string Id;
            [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 128)] public string Key;
        }
        [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern bool EnumDisplayDevices(string name, uint index, ref DisplayDevice device, uint flags);
        InitializeDelegate unload;
        ErrorDelegate error;
        DisplayIdDelegate displayId;
        LuidDelegate luid;
        SetGammaDelegate setGamma;
        bool initialized;
        static T Load<T>(uint id) where T : class
        {
            IntPtr pointer = QueryInterface(id);
            if (pointer == IntPtr.Zero) throw new InvalidOperationException("The NVIDIA driver does not support a required color function (0x" + id.ToString("X8") + ").");
            return Marshal.GetDelegateForFunctionPointer(pointer, typeof(T)) as T;
        }
        public Nvidia()
        {
            try
            {
                error = Load<ErrorDelegate>(0x6C2D048C);
                Check(Load<InitializeDelegate>(0x0150E828)(), "Initialize NVIDIA");
                initialized = true;
                unload = Load<InitializeDelegate>(0xD22BDD7E);
                displayId = Load<DisplayIdDelegate>(0xAE457190);
                luid = Load<LuidDelegate>(0xD4A859F2);
                setGamma = Load<SetGammaDelegate>(0x7082A053);
            }
            catch { Dispose(); throw; }
        }
        void Check(int status, string action)
        {
            if (status == 0) return;
            var description = new StringBuilder(128);
            if (error != null) error(status, description);
            throw new InvalidOperationException(action + " failed: " + description + " (" + status + ").");
        }
        public List<DisplayTarget> Displays()
        {
            var result = new List<DisplayTarget>();
            foreach (Screen screen in Screen.AllScreens.OrderByDescending(s => s.Primary))
            {
                uint id;
                if (displayId(screen.DeviceName, out id) != 0 || id == 0) continue;
                Guid guid;
                Check(luid(id, 1, out guid), "Identify " + screen.DeviceName);
                uint registryId = BitConverter.ToUInt32(guid.ToByteArray(), 4) ^ 0xF0000000;
                if (registryId == 0) continue;
                var monitor = new DisplayDevice(); monitor.Size = Marshal.SizeOf(typeof(DisplayDevice));
                bool found = EnumDisplayDevices(screen.DeviceName, 0, ref monitor, 0);
                string description = found && !String.IsNullOrWhiteSpace(monitor.Description) ? monitor.Description : "NVIDIA display";
                result.Add(new DisplayTarget { DeviceName = screen.DeviceName, DisplayId = id,
                    RegistryId = registryId, Primary = screen.Primary,
                    MonitorId = found && !String.IsNullOrEmpty(monitor.Id) ? monitor.Id : screen.DeviceName,
                    Label = screen.DeviceName.Replace(@"\\.\", "") + "  /  " + description + (screen.Primary ? "  (primary)" : "") });
            }
            return result;
        }
        public OriginalColor Read(DisplayTarget target)
        {
            var original = new OriginalColor { DeviceName = target.DeviceName, MonitorId = target.MonitorId,
                RegistryId = target.RegistryId, Values = new int[9], Existed = new bool[9] };
            using (var key = Registry.CurrentUser.OpenSubKey(target.ColorKey))
            {
                for (int i = 0; i < 9; i++)
                {
                    object value = key == null ? null : key.GetValue((3538946 + i).ToString(CultureInfo.InvariantCulture));
                    original.Existed[i] = value != null;
                    if (value != null && !(value is int)) throw new InvalidOperationException("Unexpected NVIDIA color value format. Original settings were left untouched.");
                    original.Values[i] = value == null ? 100 : (int)value;
                }
                object flag = key == null ? null : key.GetValue("NvCplGammaSet");
                if (flag != null && !(flag is int)) throw new InvalidOperationException("Unexpected NVIDIA gamma flag format.");
                original.FlagExisted = flag != null; original.Flag = flag == null ? 0 : (int)flag;
            }
            Validate(original.Values);
            return original;
        }
        public static void Validate(int[] values)
        {
            if (values == null || values.Length != 9) throw new InvalidOperationException("Invalid NVIDIA color snapshot.");
            for (int i = 0; i < 9; i++)
            {
                int minimum = i < 6 ? 80 : 30;
                int maximum = i < 6 ? 120 : 280;
                if (values[i] < minimum || values[i] > maximum)
                    throw new InvalidOperationException("NVIDIA color values are outside the supported range.");
            }
        }
        public static GammaData BuildGamma(int[] values)
        {
            Validate(values);
            var data = new GammaData { Version = (uint)Marshal.SizeOf(typeof(GammaData)) | 0x10000,
                Ramp = new float[3072], Flags = 1 };
            // Interleaved R/G/B, 1024 samples per channel, as used by NVIDIA.
            for (int sample = 0; sample < 1024; sample++)
                for (int channel = 0; channel < 3; channel++)
                {
                    float contrast = (values[3 + channel] - 100f) / 100f;
                    float centered = sample / 1023f - 0.5f;
                    float adjusted = contrast <= 0 ? (1f + contrast) * centered : centered / (1f - contrast);
                    float linear = Math.Max(0f, Math.Min(1f, (values[channel] - 100f) / 100f + adjusted + 0.5f));
                    data.Ramp[3 * sample + channel] = (float)Math.Pow(linear, 100.0 / values[6 + channel]);
                }
            return data;
        }
        void SetRamp(DisplayTarget target, int[] values)
        { var data = BuildGamma(values); Check(setGamma(target.DisplayId, ref data), "Apply NVIDIA colors"); }
        void WriteValues(DisplayTarget target, OriginalColor original, int[] values)
        {
            using (var key = Registry.CurrentUser.CreateSubKey(target.ColorKey))
            {
                if (key == null) throw new IOException("NVIDIA color settings could not be opened.");
                for (int i = 0; i < 9; i++)
                {
                    string name = (3538946 + i).ToString(CultureInfo.InvariantCulture);
                    if (original != null && !original.Existed[i]) key.DeleteValue(name, false);
                    else key.SetValue(name, values[i], RegistryValueKind.DWord);
                }
                if (original != null && !original.FlagExisted) key.DeleteValue("NvCplGammaSet", false);
                else key.SetValue("NvCplGammaSet", original == null ? 1 : original.Flag, RegistryValueKind.DWord);
                key.Flush();
            }
        }
        public void Set(DisplayTarget target, int[] values, OriginalColor original)
        {
            var previous = Read(target);
            SetRamp(target, values);
            try { WriteValues(target, original, values); }
            catch (Exception failure)
            {
                try { SetRamp(target, previous.Values); WriteValues(target, previous, previous.Values); }
                catch (Exception rollback) { throw new InvalidOperationException(failure.Message + " Restore also failed: " + rollback.Message); }
                throw;
            }
        }
        public void Dispose() { if (initialized && unload != null) { unload(); initialized = false; } }
    }

    internal sealed class ColorController : IDisposable
    {
        public readonly Nvidia Api;
        public List<DisplayTarget> Targets;
        public readonly RecoveryState Recovery;
        public ColorController()
        {
            Recovery = Files.Read<RecoveryState>("original-colors.xml");
            foreach (var original in Recovery.Displays)
            {
                Nvidia.Validate(original.Values);
                if (String.IsNullOrEmpty(original.MonitorId) || original.Existed == null || original.Existed.Length != 9)
                    throw new InvalidOperationException("The saved original color snapshot is invalid.");
            }
            Api = new Nvidia();
            try { Refresh(); } catch { Api.Dispose(); throw; }
        }
        public void Refresh() { Targets = Api.Displays(); }
        public void Apply(DisplayTarget target, Preset preset)
        {
            if (!Recovery.Displays.Any(x => x.Matches(target)))
            {
                var original = Api.Read(target);
                Recovery.Displays.Add(original);
                try { SaveRecovery(); }
                catch { Recovery.Displays.Remove(original); throw; }
            }
            Api.Set(target, preset.Values(), null);
            Files.Log("Applied " + preset.Name + " to " + target.DeviceName);
        }
        public void ResetMainToNm(DisplayTarget target)
        {
            if (!target.Primary) throw new InvalidOperationException("Startup reset requires the main monitor.");
            // A new sign-in establishes NM as the baseline. An earlier session's
            // backup must never restore yesterday's DT/3MOD after today's reset.
            var baseline = new OriginalColor { DeviceName = target.DeviceName,
                MonitorId = target.MonitorId, RegistryId = target.RegistryId,
                Values = Preset.All[0].Values(), Existed = Enumerable.Repeat(true, 9).ToArray(),
                FlagExisted = true, Flag = 1 };
            Recovery.Displays.RemoveAll(x => x.Matches(target));
            Recovery.Displays.Add(baseline);
            SaveRecovery();
            Api.Set(target, baseline.Values, null);
            Files.Log("Startup NM reset applied to " + target.DeviceName + "; reset baseline is NM.");
        }
        void SaveRecovery()
        {
            if (Recovery.Displays.Count == 0)
            { if (File.Exists(Files.PathFor("original-colors.xml"))) File.Delete(Files.PathFor("original-colors.xml")); }
            else Files.Write("original-colors.xml", Recovery);
        }
        public void RestoreAll()
        {
            Refresh();
            var errors = new List<string>();
            foreach (var original in Recovery.Displays.ToArray())
            {
                var target = Targets.FirstOrDefault(x => original.Matches(x));
                if (target == null) { errors.Add(original.DeviceName + " is disconnected; its backup was kept."); continue; }
                try
                {
                    Api.Set(target, original.Values, original);
                    Recovery.Displays.Remove(original); SaveRecovery();
                    Files.Log("Restored original colors on " + target.DeviceName);
                }
                catch (Exception exception) { errors.Add(exception.Message); }
            }
            if (errors.Count != 0) throw new InvalidOperationException(String.Join(Environment.NewLine, errors));
        }
        public void Dispose() { Api.Dispose(); }
    }

    internal static class Program
    {
        [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern IntPtr FindWindow(string className, string title);
        [DllImport("user32.dll")] static extern bool PostMessage(IntPtr window, uint message, IntPtr wparam, IntPtr lparam);
        [STAThread] static int Main(string[] args)
        {
            bool startupLaunch = IsStartupLaunch(args);
            if (args.Length > 0 && !startupLaunch) return Command(args);
            bool created;
            using (var mutex = new Mutex(true, @"Local\GammaSwitcher_NM_DT_3MOD", out created))
            {
                if (!created) { IntPtr window = FindWindow(null, "Gamma Switcher"); if (window != IntPtr.Zero) PostMessage(window, startupLaunch ? 0x8008u : 0x8007u, IntPtr.Zero, IntPtr.Zero); return 0; }
                Application.EnableVisualStyles(); Application.SetCompatibleTextRenderingDefault(false);
                Application.ThreadException += delegate(object sender, ThreadExceptionEventArgs e) { Files.Log(e.Exception.ToString()); MessageBox.Show(e.Exception.Message, "Gamma Switcher"); };
                Application.Run(new MainForm(startupLaunch));
                return 0;
            }
        }
        static bool IsStartupLaunch(string[] args)
        { return args.Length == 1 && String.Equals(args[0], "--startup", StringComparison.OrdinalIgnoreCase); }
        static int Command(string[] args)
        {
            string report = args.Length > 1 ? Path.GetFullPath(args[1]) : Files.PathFor("diagnostics.txt");
            var output = new StringBuilder();
            try
            {
                if (args[0] == "--enable-startup" || args[0] == "--disable-startup" || args[0] == "--startup-status")
                {
                    if (args[0] != "--startup-status") Startup.SetEnabled(args[0] == "--enable-startup");
                    output.AppendLine("Launch at Windows sign-in: " + (Startup.Enabled ? "enabled" : "disabled"));
                    output.AppendLine("Command: " + Startup.Command);
                }
                else if (args[0] == "--self-test") SelfTest(output);
                else if (args[0] == "--diagnostics" || args[0] == "--smoke-test")
                {
                    using (var api = new Nvidia())
                    {
                        var targets = api.Displays();
                        output.AppendLine("NVIDIA initialization: OK; connected NVIDIA displays: " + targets.Count);
                        foreach (var target in targets)
                            output.AppendLine(target.Label + " | id=" + target.DisplayId.ToString("X8") + " | registry=" + target.RegistryId + " | colors=" + String.Join(",", api.Read(target).Values));
                        if (targets.Count == 0) throw new InvalidOperationException("No connected NVIDIA display found.");
                        if (args[0] == "--smoke-test")
                        {
                            var target = MainMonitor.Select(targets);
                            if (target == null) throw new InvalidOperationException("No primary NVIDIA display found.");
                            var original = api.Read(target);
                            // Preserve a durable recovery file before the first driver mutation.
                            if (File.Exists(Files.PathFor("original-colors.xml"))) throw new InvalidOperationException("Restore the existing session backup before running a hardware smoke test.");
                            var recovery = new RecoveryState(); recovery.Displays.Add(original); Files.Write("original-colors.xml", recovery);
                            try
                            {
                                foreach (var preset in Preset.All)
                                {
                                    api.Set(target, preset.Values(), null);
                                    Assert(api.Read(target).Values.SequenceEqual(preset.Values()), "NVIDIA registry round trip: " + preset.Name);
                                    output.AppendLine(preset.Name + ": native driver accepted ramp; saved NVIDIA values verified.");
                                }
                            }
                            finally
                            {
                                api.Set(target, original.Values, original);
                                Assert(api.Read(target).Values.SequenceEqual(original.Values), "Restore round trip");
                                File.Delete(Files.PathFor("original-colors.xml"));
                                output.AppendLine("Original NVIDIA colors restored and verified.");
                            }
                        }
                    }
                }
                else throw new ArgumentException("Use --self-test, --diagnostics, --smoke-test, --enable-startup, --disable-startup or --startup-status, optionally followed by a report path.");
                File.WriteAllText(report, output.ToString()); return 0;
            }
            catch (Exception exception) { output.AppendLine("FAILED: " + exception); File.WriteAllText(report, output.ToString()); return 1; }
        }
        static void Assert(bool condition, string description) { if (!condition) throw new InvalidOperationException(description); }
        static void SelfTest(StringBuilder output)
        {
            Assert(IsStartupLaunch(new[] { "--startup" }), "Recognize Windows startup launch");
            Assert(!IsStartupLaunch(new string[0]), "Manual launch must not reset colors");
            Assert(!IsStartupLaunch(new[] { "--startup-status" }), "Startup status must not launch/reset");
            Assert(Startup.Command == "\"" + Assembly.GetExecutingAssembly().Location + "\" --startup", "Quoted Windows startup command with tray/reset flag");
            var main = new DisplayTarget { Primary = true, DeviceName = "main" };
            var secondary = new DisplayTarget { Primary = false, DeviceName = "secondary" };
            Assert(MainMonitor.Select(new[] { secondary, main }) == main, "Choose primary even when listed second");
            Assert(MainMonitor.Select(new[] { secondary }) == null, "Never fall back to secondary");
            Assert(MainMonitor.Select(new DisplayTarget[0]) == null, "Handle missing main monitor");
            Assert(Marshal.SizeOf(typeof(Nvidia.GammaData)) == 12296, "Native ABI size");
            Assert(Preset.All[0].Values().SequenceEqual(new int[] { 100,100,100,100,100,100,100,100,100 }), "NM mapping");
            Assert(Preset.All[1].Values().SequenceEqual(new int[] { 104,104,104,100,100,100,150,150,150 }), "DT mapping");
            Assert(Preset.All[2].Values().SequenceEqual(new int[] { 108,108,108,100,100,100,200,200,200 }), "3MOD mapping");
            var ramps = Preset.All.Select(x => Nvidia.BuildGamma(x.Values())).ToArray();
            Assert(ramps[0].Version == 77832 && ramps[0].Flags == 1, "Native ABI version and flags");
            for (int preset = 0; preset < ramps.Length; preset++)
            {
                for (int sample = 0; sample < 1024; sample++)
                {
                    float v = ramps[preset].Ramp[sample * 3];
                    Assert(v >= 0 && v <= 1 && !Single.IsNaN(v), "Bounded ramp");
                    Assert(v == ramps[preset].Ramp[sample * 3 + 1] && v == ramps[preset].Ramp[sample * 3 + 2], "Neutral channel balance");
                    if (sample > 0) Assert(v >= ramps[preset].Ramp[(sample - 1) * 3], "Monotonic ramp");
                    if (preset == 0) Assert(Math.Abs(v - sample / 1023f) < 0.000001, "NM identity ramp");
                }
                Assert(Preset.Match(Preset.All[preset].Values()) == preset, "Preset detection");
            }
            Assert(Math.Abs(ramps[1].Ramp[512 * 3] - Math.Pow(512.0 / 1023 + 0.04, 1 / 1.5)) < 0.000001, "DT midpoint");
            Assert(Math.Abs(ramps[2].Ramp[512 * 3] - Math.Sqrt(512.0 / 1023 + 0.08)) < 0.000001, "3MOD midpoint");
            Assert(ramps[0].Ramp[1536] < ramps[1].Ramp[1536] && ramps[1].Ramp[1536] < ramps[2].Ramp[1536], "Preset ordering");
            bool rejected = false; try { Nvidia.BuildGamma(new int[9]); } catch (InvalidOperationException) { rejected = true; }
            Assert(rejected, "Reject invalid color snapshot");
            output.AppendLine("PASS: startup/manual argument handling, quoted tray/reset startup command, primary-monitor targeting, no secondary fallback, preset mappings, native ABI, all 9,216 ramp samples, identity, monotonicity, channel balance, midpoint values, preset detection, invalid-input rejection.");
        }
    }
}
