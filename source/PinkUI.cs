// Gamma Switcher UI. GPL-3.0-or-later; see LICENSE.txt.
using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Globalization;
using System.Linq;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Windows.Forms;
using Microsoft.Win32;

namespace GammaSwitcher
{
    internal static class Palette
    {
        public static readonly Color Background = Color.FromArgb(255, 242, 247);
        public static readonly Color Card = Color.FromArgb(255, 251, 253);
        public static readonly Color Selected = Color.FromArgb(255, 225, 238);
        public static readonly Color Hover = Color.FromArgb(255, 237, 245);
        public static readonly Color Border = Color.FromArgb(238, 210, 223);
        public static readonly Color Foreground = Color.FromArgb(91, 56, 73);
        public static readonly Color Muted = Color.FromArgb(145, 105, 124);
        public static readonly Color Accent = Color.FromArgb(183, 70, 120);
    }

    internal static class MainMonitor
    {
        // Never fall back to a secondary monitor if the main one is unavailable.
        public static DisplayTarget Select(IEnumerable<DisplayTarget> targets)
        { return targets.FirstOrDefault(x => x.Primary); }
    }

    internal static class Startup
    {
        const string RunKey = @"Software\Microsoft\Windows\CurrentVersion\Run";
        const string ValueName = "GammaSwitcher";
        public static string Command { get { return "\"" + Assembly.GetExecutingAssembly().Location + "\" --startup"; } }
        public static bool Enabled
        {
            get
            {
                using (var key = Registry.CurrentUser.OpenSubKey(RunKey))
                    return key != null && String.Equals(key.GetValue(ValueName) as string, Command, StringComparison.OrdinalIgnoreCase);
            }
        }
        public static void SetEnabled(bool enabled)
        {
            using (var key = Registry.CurrentUser.CreateSubKey(RunKey))
            {
                if (key == null) throw new InvalidOperationException("Windows startup settings could not be opened.");
                if (enabled) key.SetValue(ValueName, Command, RegistryValueKind.String);
                else key.DeleteValue(ValueName, false);
                key.Flush();
            }
            if (Enabled != enabled) throw new InvalidOperationException("Windows startup preference could not be verified.");
        }
    }

    internal sealed class PinkMenuColors : ProfessionalColorTable
    {
        public override Color ToolStripDropDownBackground { get { return Palette.Card; } }
        public override Color MenuBorder { get { return Palette.Border; } }
        public override Color MenuItemSelected { get { return Palette.Selected; } }
        public override Color MenuItemBorder { get { return Palette.Border; } }
        public override Color CheckBackground { get { return Palette.Selected; } }
        public override Color CheckSelectedBackground { get { return Palette.Selected; } }
        public override Color CheckPressedBackground { get { return Palette.Selected; } }
        public override Color ImageMarginGradientBegin { get { return Palette.Card; } }
        public override Color ImageMarginGradientMiddle { get { return Palette.Card; } }
        public override Color ImageMarginGradientEnd { get { return Palette.Card; } }
        public override Color SeparatorDark { get { return Palette.Border; } }
        public override Color SeparatorLight { get { return Palette.Card; } }
    }

    internal sealed class PresetButton : Button
    {
        public readonly Preset Preset;
        public readonly int Number;
        public bool Active;
        bool hover;
        public PresetButton(Preset preset, int number)
        {
            Preset = preset; Number = number; FlatStyle = FlatStyle.Flat;
            FlatAppearance.BorderSize = 0; Cursor = Cursors.Hand;
            Text = preset.Name; AccessibleName = preset.Name + " preset";
            AccessibleDescription = preset.Brightness + "% brightness, " + preset.Contrast + "% contrast, gamma " + preset.Gamma.ToString("0.0", CultureInfo.InvariantCulture);
            SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer, true);
        }
        protected override void OnMouseEnter(EventArgs e) { hover = true; Invalidate(); base.OnMouseEnter(e); }
        protected override void OnMouseLeave(EventArgs e) { hover = false; Invalidate(); base.OnMouseLeave(e); }
        protected override void OnGotFocus(EventArgs e) { Invalidate(); base.OnGotFocus(e); }
        protected override void OnLostFocus(EventArgs e) { Invalidate(); base.OnLostFocus(e); }
        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.Clear(Palette.Background);
            // Draw in logical pixels; this also keeps text proportional at higher DPI.
            g.ScaleTransform(Width / 184f, Height / 266f);
            Color fill = Active ? Palette.Selected : hover ? Palette.Hover : Palette.Card;
            using (var shadow = Rounded(new RectangleF(1, 4, 181, 261), 17))
            using (var brush = new SolidBrush(Color.FromArgb(247, 225, 236))) g.FillPath(brush, shadow);
            using (var path = Rounded(new RectangleF(1, 1, 181, 261), 17))
            using (var brush = new SolidBrush(fill))
            using (var pen = new Pen(Active ? Palette.Accent : Palette.Border, Active ? 1.8f : 1f))
            { g.FillPath(brush, path); g.DrawPath(pen, path); }

            Draw(g, Preset.Name, 26, FontStyle.Bold, Active ? Palette.Accent : Palette.Foreground, 17, 18);
            Draw(g, Active ? "selected" : "preset " + Number, 11, FontStyle.Regular, Palette.Muted, 19, 53);
            DrawHeart(g, 150, 25, Active ? Palette.Accent : Color.FromArgb(232, 183, 206));
            Draw(g, Preset.Gamma.ToString("0.0", CultureInfo.InvariantCulture), 53, FontStyle.Regular, Palette.Foreground, 13, 78);
            Draw(g, "gamma", 12, FontStyle.Regular, Palette.Muted, 20, 139);
            using (var pen = new Pen(Palette.Border)) g.DrawLine(pen, 18, 167, 165, 167);
            Draw(g, "brightness", 12, FontStyle.Regular, Palette.Muted, 18, 181);
            Draw(g, Preset.Brightness + "%", 12, FontStyle.Bold, Palette.Foreground, 136, 181);
            Draw(g, "contrast", 12, FontStyle.Regular, Palette.Muted, 18, 206);
            Draw(g, Preset.Contrast + "%", 12, FontStyle.Bold, Palette.Foreground, 136, 206);
            Draw(g, "Ctrl + Alt + " + Number, 11, FontStyle.Regular, Palette.Muted, 18, 239);
            if (Focused && ShowFocusCues)
            {
                using (var path = Rounded(new RectangleF(6, 6, 171, 251), 13))
                using (var pen = new Pen(Palette.Accent, 1f)) { pen.DashStyle = DashStyle.Dot; g.DrawPath(pen, path); }
            }
        }
        static void Draw(Graphics g, string text, float size, FontStyle style, Color color, float x, float y)
        {
            using (var font = new Font("Segoe UI", size, style, GraphicsUnit.Pixel))
            using (var brush = new SolidBrush(color)) g.DrawString(text, font, brush, x, y);
        }
        static void DrawHeart(Graphics g, float x, float y, Color color)
        {
            using (var heart = new GraphicsPath())
            using (var brush = new SolidBrush(color))
            {
                heart.AddBezier(x + 7, y + 13, x - 10, y + 3, x + 1, y - 6, x + 7, y + 1);
                heart.AddBezier(x + 7, y + 1, x + 13, y - 6, x + 24, y + 3, x + 7, y + 13);
                heart.CloseFigure(); g.FillPath(brush, heart);
            }
        }
        static GraphicsPath Rounded(RectangleF r, float radius)
        {
            float d = radius * 2; var path = new GraphicsPath();
            path.AddArc(r.X, r.Y, d, d, 180, 90); path.AddArc(r.Right - d, r.Y, d, d, 270, 90);
            path.AddArc(r.Right - d, r.Bottom - d, d, d, 0, 90); path.AddArc(r.X, r.Bottom - d, d, d, 90, 90);
            path.CloseFigure(); return path;
        }
    }

    internal sealed class MainForm : Form
    {
        [DllImport("user32.dll", SetLastError = true)] static extern bool RegisterHotKey(IntPtr window, int id, uint modifiers, uint key);
        [DllImport("user32.dll")] static extern bool UnregisterHotKey(IntPtr window, int id);
        [DllImport("user32.dll")] static extern bool SetForegroundWindow(IntPtr window);
        [DllImport("dwmapi.dll")] static extern int DwmSetWindowAttribute(IntPtr window, int attribute, ref int value, int size);
        readonly PresetButton[] cards = new PresetButton[3];
        readonly ToolStripMenuItem[] trayPresets = new ToolStripMenuItem[3];
        readonly NotifyIcon tray = new NotifyIcon();
        readonly ToolTip tooltips = new ToolTip();
        readonly List<int> hotkeys = new List<int>();
        readonly ToolStripMenuItem startupItem = new ToolStripMenuItem("Launch at Windows sign-in");
        readonly ToolStripMenuItem restoreItem = new ToolStripMenuItem("Restore colors on exit");
        readonly Timer startupTimer = new Timer();
        readonly bool startupLaunch;
        bool startupHidden;
        bool initializationQueued;
        bool startupResetPending;
        int startupResetAttempts;
        ColorController controller;
        Settings settings = new Settings();
        DisplayTarget target;
        int selected = -1;

        public MainForm(bool startupLaunch)
        {
            this.startupLaunch = startupLaunch;
            startupHidden = startupLaunch;
            Text = "Gamma Switcher"; Name = "GammaSwitcherWindow";
            AutoScaleMode = AutoScaleMode.Dpi; AutoScaleDimensions = new SizeF(96, 96);
            ClientSize = new Size(600, 294); FormBorderStyle = FormBorderStyle.FixedSingle;
            MaximizeBox = false; StartPosition = FormStartPosition.CenterScreen;
            BackColor = Palette.Background; ForeColor = Palette.Foreground;
            Font = new Font("Segoe UI", 10f); DoubleBuffered = true;
            using (var stream = Assembly.GetExecutingAssembly().GetManifestResourceStream("GammaSwitcher.ico"))
                if (stream != null) Icon = new Icon(stream);
            BuildTray();
            for (int i = 0; i < cards.Length; i++)
            {
                int index = i;
                var card = new PresetButton(Preset.All[i], i + 1);
                card.SetBounds(14 + i * 194, 14, 184, 266);
                card.Click += delegate { Apply(index); };
                card.ContextMenuStrip = ContextMenuStrip;
                tooltips.SetToolTip(card, Preset.All[i].Name + "  /  Ctrl + Alt + " + (i + 1));
                cards[i] = card; Controls.Add(card);
            }
            Resize += delegate { if (WindowState == FormWindowState.Minimized) Hide(); };
            startupTimer.Interval = 2000;
            startupTimer.Tick += delegate { TryStartupReset(); };
            Activated += delegate { if (controller != null) RefreshMainDisplay(); };
            FormClosing += ClosingApp;
        }
        protected override void OnHandleCreated(EventArgs e)
        {
            base.OnHandleCreated(e);
            if (!initializationQueued)
            {
                initializationQueued = true;
                BeginInvoke((Action)Initialize);
            }
        }
        protected override void SetVisibleCore(bool value)
        {
            if (startupHidden)
            {
                // Create the message window and tray icon without ever showing
                // the form. Hidden startup must still initialize NVIDIA/hotkeys.
                if (!IsHandleCreated) CreateHandle();
                base.SetVisibleCore(false);
                return;
            }
            base.SetVisibleCore(value);
        }
        void SetTitleBarColor(int attribute, Color color)
        {
            int value = color.R | (color.G << 8) | (color.B << 16);
            DwmSetWindowAttribute(Handle, attribute, ref value, 4);
        }
        void Initialize()
        {
            try
            {
                int light = 0, rounded = 2;
                DwmSetWindowAttribute(Handle, 20, ref light, 4);
                DwmSetWindowAttribute(Handle, 33, ref rounded, 4);
                SetTitleBarColor(34, Palette.Border); SetTitleBarColor(35, Palette.Background); SetTitleBarColor(36, Palette.Foreground);
            }
            catch { }
            try { settings = Files.Read<Settings>("settings.xml"); }
            catch (Exception exception) { if (startupLaunch) Files.Log("Startup preference load: " + exception.Message); else Fail(exception); }
            if (startupLaunch) BeginStartupReset();
            else
            {
                try { controller = new ColorController(); RefreshMainDisplay(); }
                catch (Exception exception) { Fail(exception); }
            }
            RegisterKeys();
        }
        void BeginStartupReset()
        {
            startupHidden = true; Hide();
            startupTimer.Stop(); startupResetPending = true; startupResetAttempts = 0;
            TryStartupReset();
        }
        void TryStartupReset()
        {
            if (!startupResetPending) { startupTimer.Stop(); return; }
            try
            {
                if (controller == null) controller = new ColorController();
                controller.Refresh(); target = MainMonitor.Select(controller.Targets);
                if (target == null) throw new InvalidOperationException("Waiting for the main NVIDIA display.");
                controller.ResetMainToNm(target);
                SetActive(0); startupResetPending = false; startupTimer.Stop();
                Files.Log("Startup ready; window visible=" + Visible + "; active preset=NM.");
            }
            catch (Exception exception)
            {
                startupResetAttempts++;
                if (startupResetAttempts == 1 || startupResetAttempts == 30)
                    Files.Log("Startup NM reset waiting: " + exception.Message);
                tray.Text = "Gamma Switcher - waiting to apply startup NM";
                // Retry quietly until the driver and main monitor are ready.
                startupTimer.Interval = startupResetAttempts < 30 ? 2000 : 10000;
                startupTimer.Start();
            }
        }
        void CancelStartupReset()
        { startupResetPending = false; startupTimer.Stop(); }
        void BuildTray()
        {
            var menu = new ContextMenuStrip { Renderer = new ToolStripProfessionalRenderer(new PinkMenuColors()), Font = new Font("Segoe UI", 9f) };
            menu.Items.Add("Open Gamma Switcher", null, delegate { ShowApp(); });
            menu.Items.Add(new ToolStripSeparator());
            for (int i = 0; i < 3; i++)
            {
                int index = i;
                trayPresets[i] = new ToolStripMenuItem(Preset.All[i].Name + "    Ctrl+Alt+" + (i + 1), null, delegate { Apply(index); });
                menu.Items.Add(trayPresets[i]);
            }
            menu.Items.Add("Cycle presets", null, delegate { Cycle(); });
            menu.Items.Add("Restore original colors", null, delegate { Restore(); });
            menu.Items.Add("Refresh main display", null, delegate { Reconnect(); });
            menu.Items.Add(new ToolStripSeparator());
            startupItem.Click += delegate { try { Startup.SetEnabled(!Startup.Enabled); startupItem.Checked = Startup.Enabled; } catch (Exception exception) { Fail(exception); } };
            restoreItem.Click += delegate { settings.RestoreOnExit = !settings.RestoreOnExit; restoreItem.Checked = settings.RestoreOnExit; SaveSettings(); };
            menu.Items.Add(startupItem); menu.Items.Add(restoreItem);
            menu.Items.Add(new ToolStripSeparator());
            menu.Items.Add("Exit", null, delegate { Close(); });
            foreach (ToolStripItem item in menu.Items) item.ForeColor = Palette.Foreground;
            menu.Opening += delegate
            {
                restoreItem.Checked = settings.RestoreOnExit;
                try { startupItem.Checked = Startup.Enabled; } catch (Exception exception) { Files.Log(exception.Message); }
            };
            ContextMenuStrip = menu;
            tray.Icon = Icon; tray.Text = "Gamma Switcher"; tray.ContextMenuStrip = menu;
            tray.DoubleClick += delegate { ShowApp(); }; tray.Visible = true;
        }
        void RegisterKeys()
        {
            uint[] keys = { 0x31, 0x32, 0x33, 0x47, 0x30 };
            var failures = new List<string>();
            for (int i = 0; i < keys.Length; i++)
                if (RegisterHotKey(Handle, i + 1, 0x4003, keys[i])) hotkeys.Add(i + 1);
                else failures.Add("Ctrl+Alt+" + (char)keys[i]);
            if (failures.Count > 0) Notify("Shortcut already in use: " + String.Join(", ", failures) + ". Preset buttons still work.");
        }
        void Reconnect()
        {
            try { if (controller == null) controller = new ColorController(); RefreshMainDisplay(); }
            catch (Exception exception) { Fail(exception); }
        }
        void RefreshMainDisplay()
        {
            if (controller == null) return;
            try
            {
                controller.Refresh(); target = MainMonitor.Select(controller.Targets);
                foreach (var card in cards) card.Enabled = target != null;
                SetActive(target == null ? -1 : Preset.Match(controller.Api.Read(target).Values));
                if (target == null) tray.Text = "Gamma Switcher - main NVIDIA display unavailable";
            }
            catch (Exception exception)
            {
                target = null; SetActive(-1);
                foreach (var card in cards) card.Enabled = false;
                Files.Log(exception.ToString()); tray.Text = "Gamma Switcher - refresh main display to reconnect";
            }
        }
        void SaveSettings()
        { try { Files.Write("settings.xml", settings); } catch (Exception exception) { Files.Log("Settings: " + exception.Message); } }
        void SetActive(int index)
        {
            selected = index;
            for (int i = 0; i < cards.Length; i++)
            {
                if (cards[i] != null) { cards[i].Active = i == index; cards[i].Invalidate(); }
                trayPresets[i].Checked = i == index;
            }
            tray.Text = index < 0 ? "Gamma Switcher" : "Gamma Switcher - " + Preset.All[index].Name;
        }
        void Apply(int index)
        {
            // An explicit choice by the user takes precedence over a delayed
            // startup reset, so NM cannot unexpectedly replace that choice.
            CancelStartupReset();
            try
            {
                if (controller == null) controller = new ColorController();
                // Resolve the current Windows primary display again before any mutation.
                controller.Refresh(); target = MainMonitor.Select(controller.Targets);
                if (target == null) throw new InvalidOperationException("Your main monitor is not available on the NVIDIA GPU. Reconnect it, then use Refresh main display in the tray menu.");
                Cursor = Cursors.WaitCursor; controller.Apply(target, Preset.All[index]);
                SetActive(index);
            }
            catch (Exception exception) { Fail(exception); }
            finally { Cursor = Cursors.Default; }
        }
        void Cycle() { RefreshMainDisplay(); Apply((selected + 1) % 3); }
        void Restore()
        {
            CancelStartupReset();
            if (controller == null) return;
            try { controller.RestoreAll(); RefreshMainDisplay(); }
            catch (Exception exception) { Fail(exception); }
        }
        void Notify(string message)
        { Files.Log(message); tray.BalloonTipTitle = "Gamma Switcher"; tray.BalloonTipText = message; tray.ShowBalloonTip(4000); }
        void Fail(Exception exception)
        {
            Files.Log(exception.ToString()); ShowApp();
            MessageBox.Show(this, exception.Message, "Gamma Switcher", MessageBoxButtons.OK, MessageBoxIcon.Information);
        }
        public void ShowApp() { startupHidden = false; Show(); WindowState = FormWindowState.Normal; Activate(); SetForegroundWindow(Handle); }
        void ClosingApp(object sender, FormClosingEventArgs e)
        {
            startupTimer.Stop();
            if (controller != null && settings.RestoreOnExit)
            {
                try { controller.RestoreAll(); }
                catch (Exception exception)
                {
                    Files.Log(exception.ToString());
                    if (e.CloseReason != CloseReason.WindowsShutDown && e.CloseReason != CloseReason.TaskManagerClosing)
                    {
                        e.Cancel = true; ShowApp();
                        MessageBox.Show(this, "The original colors could not be restored.\n\n" + exception.Message + "\n\nThe backup was kept. Retry Restore original colors in the tray menu, or uncheck Restore colors on exit there to close.", "Gamma Switcher", MessageBoxButtons.OK, MessageBoxIcon.Information);
                        return;
                    }
                }
            }
            SaveSettings(); foreach (int id in hotkeys) UnregisterHotKey(Handle, id);
            startupTimer.Dispose(); tray.Visible = false; tray.Dispose(); tooltips.Dispose(); if (controller != null) controller.Dispose();
        }
        protected override void WndProc(ref Message message)
        {
            if (message.Msg == 0x0312)
            {
                int id = message.WParam.ToInt32();
                if (id >= 1 && id <= 3) Apply(id - 1); else if (id == 4) Cycle(); else if (id == 5) Restore();
            }
            else if (message.Msg == 0x8007) ShowApp();
            else if (message.Msg == 0x8008) BeginStartupReset();
            else if (message.Msg == 0x007E && IsHandleCreated && controller != null)
                BeginInvoke((Action)delegate { if (startupResetPending) TryStartupReset(); else RefreshMainDisplay(); });
            base.WndProc(ref message);
        }
    }
}
