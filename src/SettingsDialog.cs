using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;
using System.Windows.Forms;

namespace DshWslShell
{
    internal sealed class SettingsDialog : Form
    {
        private sealed class DistroItem
        {
            public readonly string Name;
            public readonly string Display;

            public DistroItem(string name, string display)
            {
                Name = name;
                Display = display;
            }

            public override string ToString()
            {
                return Display;
            }
        }

        private sealed class Palette
        {
            public readonly Color Background;
            public readonly Color Surface;
            public readonly Color Field;
            public readonly Color Line;
            public readonly Color Text;
            public readonly Color Muted;
            public readonly Color Accent;
            public readonly Color AccentHover;
            public readonly Color AccentPressed;
            public readonly Color Danger;
            public readonly Color Hover;
            public readonly Color Pressed;
            public readonly Color Selection;

            public Palette(bool dark)
            {
                if (dark)
                {
                    Background = Color.FromArgb(25, 26, 28);
                    Surface = Color.FromArgb(32, 34, 39);
                    Field = Color.FromArgb(23, 25, 29);
                    Line = Color.FromArgb(48, 52, 59);
                    Text = Color.FromArgb(238, 240, 243);
                    Muted = Color.FromArgb(152, 162, 173);
                    Accent = Color.FromArgb(79, 124, 255);
                    AccentHover = Color.FromArgb(92, 137, 255);
                    AccentPressed = Color.FromArgb(66, 108, 232);
                    Danger = Color.FromArgb(255, 138, 138);
                    Hover = Color.FromArgb(42, 46, 53);
                    Pressed = Color.FromArgb(52, 58, 67);
                    Selection = Color.FromArgb(52, 62, 86);
                }
                else
                {
                    Background = Color.FromArgb(244, 245, 247);
                    Surface = Color.FromArgb(255, 255, 255);
                    Field = Color.FromArgb(255, 255, 255);
                    Line = Color.FromArgb(226, 229, 233);
                    Text = Color.FromArgb(28, 30, 33);
                    Muted = Color.FromArgb(107, 114, 128);
                    Accent = Color.FromArgb(63, 109, 232);
                    AccentHover = Color.FromArgb(53, 96, 207);
                    AccentPressed = Color.FromArgb(45, 84, 184);
                    Danger = Color.FromArgb(214, 69, 69);
                    Hover = Color.FromArgb(238, 241, 245);
                    Pressed = Color.FromArgb(227, 232, 238);
                    Selection = Color.FromArgb(226, 234, 255);
                }
            }
        }

        private sealed class BufferedPanel : Panel
        {
            public BufferedPanel()
            {
                DoubleBuffered = true;
                ResizeRedraw = true;
            }
        }

        private sealed class CardPanel : Panel
        {
            private readonly Color _surface;
            private readonly Color _line;
            private readonly int _radius;

            public CardPanel(Color background, Color surface, Color line, int radius)
            {
                BackColor = background;
                _surface = surface;
                _line = line;
                _radius = radius;
                SetStyle(
                    ControlStyles.UserPaint |
                    ControlStyles.AllPaintingInWmPaint |
                    ControlStyles.OptimizedDoubleBuffer |
                    ControlStyles.ResizeRedraw, true);
            }

            protected override void OnPaint(PaintEventArgs e)
            {
                Graphics graphics = e.Graphics;
                graphics.Clear(BackColor);
                graphics.SmoothingMode = SmoothingMode.AntiAlias;
                Rectangle rect = new Rectangle(0, 0, Width - 1, Height - 1);
                using (GraphicsPath path = RoundedRect(rect, _radius))
                using (SolidBrush fill = new SolidBrush(_surface))
                using (Pen border = new Pen(_line))
                {
                    graphics.FillPath(fill, path);
                    graphics.DrawPath(border, path);
                }
            }
        }

        private sealed class ThemedComboBox : ComboBox
        {
            [StructLayout(LayoutKind.Sequential)]
            private struct RECT
            {
                public int Left;
                public int Top;
                public int Right;
                public int Bottom;
            }

            [StructLayout(LayoutKind.Sequential)]
            private struct COMBOBOXINFO
            {
                public int cbSize;
                public RECT rcItem;
                public RECT rcButton;
                public int stateButton;
                public IntPtr hwndCombo;
                public IntPtr hwndItem;
                public IntPtr hwndList;
            }

            [DllImport("user32.dll")]
            private static extern bool GetComboBoxInfo(IntPtr hwnd, ref COMBOBOXINFO info);

            private readonly Palette _palette;
            private readonly float _scale;

            public ThemedComboBox(Palette palette, float scale)
            {
                _palette = palette;
                _scale = scale;
            }

            protected override void WndProc(ref Message m)
            {
                base.WndProc(ref m);
                if (m.Msg == 0x000F) PaintArrow();
            }

            private void PaintArrow()
            {
                if (Handle == IntPtr.Zero) return;
                COMBOBOXINFO info = new COMBOBOXINFO();
                info.cbSize = Marshal.SizeOf(typeof(COMBOBOXINFO));
                if (!GetComboBoxInfo(Handle, ref info)) return;
                Rectangle button = Rectangle.FromLTRB(
                    info.rcButton.Left, info.rcButton.Top, info.rcButton.Right, info.rcButton.Bottom);
                if (button.Width <= 0 || button.Height <= 0) return;

                using (Graphics graphics = Graphics.FromHwnd(Handle))
                {
                    using (SolidBrush fill = new SolidBrush(_palette.Field))
                    {
                        graphics.FillRectangle(fill, button);
                    }
                    graphics.SmoothingMode = SmoothingMode.AntiAlias;
                    float cx = button.Left + button.Width / 2f;
                    float cy = button.Top + button.Height / 2f;
                    float w = 4f * _scale;
                    float h = 2.3f * _scale;
                    using (Pen pen = new Pen(_palette.Muted, Math.Max(1f, 1.2f * _scale)))
                    {
                        pen.StartCap = LineCap.Round;
                        pen.EndCap = LineCap.Round;
                        pen.LineJoin = LineJoin.Round;
                        graphics.DrawLines(pen, new PointF[]
                        {
                            new PointF(cx - w, cy - h),
                            new PointF(cx, cy + h),
                            new PointF(cx + w, cy - h)
                        });
                    }
                }
            }
        }

        private const string FooterHint = "保存后生效；部分设置修改会重启 DSH。";

        private readonly float _scale;
        private readonly bool _dark;
        private readonly Palette _palette;
        private readonly Font _bodyFont;
        private readonly Font _hintFont;
        private readonly Font _titleFont;
        private readonly Font _subtitleFont;
        private readonly BufferedPanel _header;
        private readonly CardPanel _card;
        private readonly ThemedComboBox _distro;
        private readonly TextBox _port = new TextBox();
        private readonly TextBox _timeout = new TextBox();
        private readonly TextBox _command = new TextBox();
        private readonly CheckBox _closeToTray = new CheckBox();
        private readonly Label _statusLabel = new Label();
        private readonly TitleBarButton _closeButton;
        private readonly string _initialDistro;
        private Bitmap _iconBitmap;
        private bool _headerMouseDown;
        private Point _headerDragStart;

        /// <summary>The edited copy, valid after the dialog returns OK.</summary>
        public ShellSettings Result { get; private set; }

        public SettingsDialog(ShellSettings current)
        {
            ShellSettings original = current.Clone();
            _scale = GetSystemScale();
            _dark = NativeMethods.SystemUsesDarkTheme();
            _palette = new Palette(_dark);
            _initialDistro = original.WslDistro ?? "";
            _bodyFont = new Font("Microsoft YaHei UI", 9F, FontStyle.Regular, GraphicsUnit.Point);
            _hintFont = new Font("Microsoft YaHei UI", 8.5F, FontStyle.Regular, GraphicsUnit.Point);
            _titleFont = new Font("Microsoft YaHei UI", 12F, FontStyle.Bold, GraphicsUnit.Point);
            _subtitleFont = new Font("Microsoft YaHei UI", 9F, FontStyle.Regular, GraphicsUnit.Point);
            _iconBitmap = LoadIconBitmap(Scale(26));
            _distro = new ThemedComboBox(_palette, _scale);

            Text = "DSH WSL Shell 设置";
            FormBorderStyle = FormBorderStyle.None;
            MaximizeBox = false;
            MinimizeBox = false;
            ShowInTaskbar = false;
            StartPosition = FormStartPosition.CenterParent;
            AutoScaleMode = AutoScaleMode.None;
            BackColor = _palette.Background;
            DoubleBuffered = true;
            KeyPreview = true;
            ClientSize = new Size(620, 438);

            _header = new BufferedPanel();
            _header.Location = new Point(0, 0);
            _header.Size = new Size(620, 74);
            _header.BackColor = _palette.Background;
            _header.AccessibleRole = AccessibleRole.TitleBar;
            _header.AccessibleName = "设置窗口标题栏";
            _header.Paint += OnHeaderPaint;
            _header.MouseDown += OnHeaderMouseDown;
            _header.MouseMove += OnHeaderMouseMove;
            _header.MouseUp += OnHeaderMouseUp;

            _closeButton = new TitleBarButton(
                TitleBarGlyph.Close, "关闭", _scale, true,
                _palette.Background, _palette.Hover, _palette.Pressed,
                _palette.Text, _palette.Muted);
            _closeButton.Location = new Point(576, 12);
            _closeButton.Size = new Size(34, 28);
            _closeButton.Invoked += delegate
            {
                DialogResult = DialogResult.Cancel;
                Close();
            };
            _header.Controls.Add(_closeButton);

            _card = new CardPanel(_palette.Background, _palette.Surface, _palette.Line, Scale(14));
            _card.Location = new Point(20, 84);
            _card.Size = new Size(580, 262);

            Label lblDistro = MakeLabel("WSL 发行版", 18, 17, 118, _palette.Surface);
            _distro.Location = new Point(146, 14);
            _distro.Size = new Size(416, 32);
            _distro.DropDownStyle = ComboBoxStyle.DropDownList;
            _distro.FlatStyle = FlatStyle.Flat;
            _distro.BackColor = _palette.Field;
            _distro.ForeColor = _palette.Text;
            _distro.Font = _bodyFont;
            _distro.DrawMode = DrawMode.OwnerDrawFixed;
            _distro.ItemHeight = Scale(20);
            _distro.DrawItem += OnDistroDrawItem;

            Label lblPort = MakeLabel("起始端口", 18, 61, 118, _palette.Surface);
            _port.Location = new Point(146, 60);
            _port.Size = new Size(112, 30);
            _port.Text = original.StartingPort.ToString();
            _port.MaxLength = 5;
            _port.BorderStyle = BorderStyle.FixedSingle;
            _port.BackColor = _palette.Field;
            _port.ForeColor = _palette.Text;
            _port.Font = _bodyFont;
            _port.TextChanged += delegate { ResetStatus(); };
            Label lblPortHint = MakeHint("0 = 自动选择空闲端口", 270, 61, 290, _palette.Surface);

            Label lblTimeout = MakeLabel("启动超时（秒）", 18, 105, 118, _palette.Surface);
            _timeout.Location = new Point(146, 104);
            _timeout.Size = new Size(112, 30);
            _timeout.Text = original.StartupTimeoutSeconds.ToString();
            _timeout.MaxLength = 4;
            _timeout.BorderStyle = BorderStyle.FixedSingle;
            _timeout.BackColor = _palette.Field;
            _timeout.ForeColor = _palette.Text;
            _timeout.Font = _bodyFont;
            _timeout.TextChanged += delegate { ResetStatus(); };
            Label lblTimeoutHint = MakeHint("10–3600 秒", 270, 105, 290, _palette.Surface);

            Label lblCommand = MakeLabel("启动命令", 18, 149, 118, _palette.Surface);
            _command.Location = new Point(146, 146);
            _command.Size = new Size(416, 32);
            _command.Text = original.StartCommand;
            _command.BorderStyle = BorderStyle.FixedSingle;
            _command.BackColor = _palette.Field;
            _command.ForeColor = _palette.Text;
            _command.Font = _bodyFont;
            _command.TextChanged += delegate { ResetStatus(); };
            Label lblCommandHint = MakeHint(
                "{port} 会被替换为实际端口；命令在 WSL 中以 bash 执行",
                146, 181, 416, _palette.Surface);

            _closeToTray.Text = "关闭窗口时最小化到托盘（DSH 继续在后台运行）";
            _closeToTray.Location = new Point(18, 216);
            _closeToTray.Size = new Size(540, 26);
            _closeToTray.Checked = original.CloseToTray;
            _closeToTray.FlatStyle = FlatStyle.Flat;
            _closeToTray.BackColor = _palette.Surface;
            _closeToTray.ForeColor = _palette.Text;
            _closeToTray.Font = _bodyFont;

            _card.Controls.AddRange(new Control[]
            {
                lblDistro, _distro, lblPort, _port, lblPortHint,
                lblTimeout, _timeout, lblTimeoutHint,
                lblCommand, _command, lblCommandHint, _closeToTray
            });

            _statusLabel.Location = new Point(24, 356);
            _statusLabel.Size = new Size(370, 22);
            _statusLabel.BackColor = _palette.Background;
            _statusLabel.ForeColor = _palette.Muted;
            _statusLabel.Font = _hintFont;
            _statusLabel.TextAlign = ContentAlignment.MiddleLeft;
            _statusLabel.Text = FooterHint;
            _statusLabel.AutoEllipsis = true;

            Button cancel = MakeButton("取消", false);
            cancel.Location = new Point(408, 382);
            cancel.Size = new Size(84, 34);
            cancel.DialogResult = DialogResult.Cancel;

            Button save = MakeButton("保存", true);
            save.Location = new Point(502, 382);
            save.Size = new Size(96, 34);
            save.Click += OnSaveClick;

            Controls.Add(_card);
            Controls.Add(_header);
            Controls.Add(_statusLabel);
            Controls.Add(cancel);
            Controls.Add(save);

            AcceptButton = save;
            CancelButton = cancel;

            PopulateDistros(new List<string>(), original.WslDistro);
            ClientSize = new Size(Scale(620), Scale(438));
            ScaleControlTree(this, _scale);
        }

        protected override CreateParams CreateParams
        {
            get
            {
                CreateParams cp = base.CreateParams;
                cp.Style |= 0x00080000; // WS_SYSMENU
                return cp;
            }
        }

        protected override void OnHandleCreated(EventArgs e)
        {
            base.OnHandleCreated(e);
            NativeMethods.ApplyWindowChrome(Handle, _dark);
        }

        protected override void OnShown(EventArgs e)
        {
            base.OnShown(e);
            ThreadPool.QueueUserWorkItem(delegate { LoadDistrosAsync(); });
        }

        private void LoadDistrosAsync()
        {
            List<string> names = GetDistros();
            try
            {
                if (IsDisposed || !IsHandleCreated) return;
                BeginInvoke((Action)delegate
                {
                    if (IsDisposed) return;
                    string selected = GetSelectedDistroName();
                    if (selected.Length == 0 && _initialDistro.Length > 0) selected = _initialDistro;
                    PopulateDistros(names, selected);
                });
            }
            catch
            {
            }
        }

        private string GetSelectedDistroName()
        {
            DistroItem item = _distro.SelectedItem as DistroItem;
            return item == null ? "" : item.Name;
        }

        private void PopulateDistros(List<string> names, string selected)
        {
            _distro.BeginUpdate();
            try
            {
                _distro.Items.Clear();
                _distro.Items.Add(new DistroItem("", "（使用默认发行版）"));
                if (names != null)
                {
                    for (int i = 0; i < names.Count; i++)
                    {
                        string name = names[i];
                        if (string.IsNullOrEmpty(name)) continue;
                        bool exists = false;
                        for (int j = 0; j < _distro.Items.Count; j++)
                        {
                            DistroItem existing = (DistroItem)_distro.Items[j];
                            if (existing.Name == name)
                            {
                                exists = true;
                                break;
                            }
                        }
                        if (!exists) _distro.Items.Add(new DistroItem(name, name));
                    }
                }

                int selectedIndex = 0;
                if (!string.IsNullOrEmpty(selected))
                {
                    bool found = false;
                    for (int i = 0; i < _distro.Items.Count; i++)
                    {
                        DistroItem item = (DistroItem)_distro.Items[i];
                        if (item.Name == selected)
                        {
                            selectedIndex = i;
                            found = true;
                            break;
                        }
                    }
                    if (!found)
                    {
                        selectedIndex = _distro.Items.Add(new DistroItem(selected, selected + "（当前设置）"));
                    }
                }
                if (selectedIndex < 0) selectedIndex = 0;
                _distro.SelectedIndex = selectedIndex;
            }
            finally
            {
                _distro.EndUpdate();
            }
        }

        private static List<string> GetDistros()
        {
            List<string> names = new List<string>();
            try
            {
                ProcessStartInfo info = new ProcessStartInfo();
                info.FileName = Path.Combine(Environment.SystemDirectory, "wsl.exe");
                info.Arguments = "-l -q";
                info.UseShellExecute = false;
                info.CreateNoWindow = true;
                info.RedirectStandardOutput = true;
                info.StandardOutputEncoding = Encoding.Unicode;
                using (Process process = Process.Start(info))
                {
                    if (process == null) return names;
                    string output = process.StandardOutput.ReadToEnd();
                    process.WaitForExit(5000);
                    string[] lines = output.Split(new char[] { '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries);
                    for (int i = 0; i < lines.Length; i++)
                    {
                        string name = lines[i].Trim().Trim('\0');
                        if (name.Length > 0 && !names.Contains(name)) names.Add(name);
                    }
                }
            }
            catch
            {
            }
            return names;
        }

        private int Scale(int value)
        {
            return (int)Math.Round(value * _scale);
        }

        private static float GetSystemScale()
        {
            try
            {
                using (Graphics graphics = Graphics.FromHwnd(IntPtr.Zero))
                {
                    float scale = graphics.DpiX / 96f;
                    return scale < 1f ? 1f : scale;
                }
            }
            catch
            {
                return 1f;
            }
        }

        private static void ScaleControlTree(Control parent, float scale)
        {
            foreach (Control child in parent.Controls)
            {
                child.Location = new Point(
                    (int)Math.Round(child.Location.X * scale),
                    (int)Math.Round(child.Location.Y * scale));
                child.Size = new Size(
                    (int)Math.Round(child.Size.Width * scale),
                    (int)Math.Round(child.Size.Height * scale));
                ScaleControlTree(child, scale);
            }
        }

        private static Bitmap LoadIconBitmap(int size)
        {
            if (size <= 0) return null;
            try
            {
                using (Icon source = Icon.ExtractAssociatedIcon(Application.ExecutablePath))
                {
                    if (source == null) return null;
                    using (Icon sized = new Icon(source, new Size(size, size)))
                    {
                        return sized.ToBitmap();
                    }
                }
            }
            catch
            {
                return null;
            }
        }

        private static GraphicsPath RoundedRect(Rectangle bounds, int radius)
        {
            GraphicsPath path = new GraphicsPath();
            if (radius <= 0)
            {
                path.AddRectangle(bounds);
                return path;
            }
            int diameter = radius * 2;
            if (diameter > bounds.Width) diameter = bounds.Width;
            if (diameter > bounds.Height) diameter = bounds.Height;
            Rectangle arc = new Rectangle(bounds.Location, new Size(diameter, diameter));
            path.AddArc(arc, 180, 90);
            arc.X = bounds.Right - diameter;
            path.AddArc(arc, 270, 90);
            arc.Y = bounds.Bottom - diameter;
            path.AddArc(arc, 0, 90);
            arc.X = bounds.Left;
            path.AddArc(arc, 90, 90);
            path.CloseFigure();
            return path;
        }

        private Label MakeLabel(string text, int x, int y, int width, Color background)
        {
            Label label = new Label();
            label.Text = text;
            label.Location = new Point(x, y);
            label.Size = new Size(width, 30);
            label.TextAlign = ContentAlignment.MiddleLeft;
            label.BackColor = background;
            label.ForeColor = _palette.Text;
            label.Font = _bodyFont;
            return label;
        }

        private Label MakeHint(string text, int x, int y, int width, Color background)
        {
            Label label = new Label();
            label.Text = text;
            label.Location = new Point(x, y);
            label.Size = new Size(width, 30);
            label.TextAlign = ContentAlignment.MiddleLeft;
            label.BackColor = background;
            label.ForeColor = _palette.Muted;
            label.Font = _hintFont;
            return label;
        }

        private Button MakeButton(string text, bool primary)
        {
            Button button = new Button();
            button.Text = text;
            button.FlatStyle = FlatStyle.Flat;
            button.UseVisualStyleBackColor = false;
            button.Font = _bodyFont;
            button.Cursor = Cursors.Hand;
            button.FlatAppearance.BorderSize = 1;
            if (primary)
            {
                button.BackColor = _palette.Accent;
                button.ForeColor = Color.White;
                button.FlatAppearance.BorderColor = _palette.Accent;
                button.FlatAppearance.MouseOverBackColor = _palette.AccentHover;
                button.FlatAppearance.MouseDownBackColor = _palette.AccentPressed;
            }
            else
            {
                button.BackColor = _palette.Surface;
                button.ForeColor = _palette.Text;
                button.FlatAppearance.BorderColor = _palette.Line;
                button.FlatAppearance.MouseOverBackColor = _palette.Hover;
                button.FlatAppearance.MouseDownBackColor = _palette.Pressed;
            }
            return button;
        }

        private void OnHeaderPaint(object sender, PaintEventArgs e)
        {
            Graphics graphics = e.Graphics;
            graphics.Clear(_palette.Background);
            int left = Scale(24);
            int iconSize = Scale(26);
            if (_iconBitmap != null)
            {
                Rectangle iconRect = new Rectangle(left, (int)Math.Round((_header.Height - iconSize) / 2f), iconSize, iconSize);
                graphics.InterpolationMode = InterpolationMode.HighQualityBicubic;
                graphics.PixelOffsetMode = PixelOffsetMode.HighQuality;
                graphics.DrawImage(_iconBitmap, iconRect);
            }
            int textLeft = left + iconSize + Scale(12);
            int textRight = _header.Width - Scale(58);
            if (textRight > textLeft)
            {
                Rectangle titleRect = new Rectangle(textLeft, Scale(11), textRight - textLeft, Scale(30));
                TextRenderer.DrawText(
                    graphics,
                    "DSH WSL Shell 设置",
                    _titleFont,
                    titleRect,
                    _palette.Text,
                    TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix | TextFormatFlags.NoPadding);
                Rectangle subtitleRect = new Rectangle(textLeft, Scale(40), textRight - textLeft, Scale(22));
                TextRenderer.DrawText(
                    graphics,
                    "WSL 连接与启动选项",
                    _subtitleFont,
                    subtitleRect,
                    _palette.Muted,
                    TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix | TextFormatFlags.NoPadding);
            }
        }

        private void OnDistroDrawItem(object sender, DrawItemEventArgs e)
        {
            if (e.Index < 0 || e.Index >= _distro.Items.Count) return;
            bool edit = (e.State & DrawItemState.ComboBoxEdit) == DrawItemState.ComboBoxEdit;
            bool selected = !edit && (e.State & DrawItemState.Selected) == DrawItemState.Selected;
            Color background = selected ? _palette.Selection : _palette.Field;
            using (SolidBrush brush = new SolidBrush(background))
            {
                e.Graphics.FillRectangle(brush, e.Bounds);
            }
            string text = _distro.Items[e.Index].ToString();
            Rectangle textRect = new Rectangle(
                e.Bounds.X + Scale(8), e.Bounds.Y,
                Math.Max(0, e.Bounds.Width - Scale(12)), e.Bounds.Height);
            TextRenderer.DrawText(
                e.Graphics,
                text,
                _distro.Font,
                textRect,
                _palette.Text,
                TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix);
        }

        private void OnHeaderMouseDown(object sender, MouseEventArgs e)
        {
            if (e.Button != MouseButtons.Left) return;
            _headerMouseDown = true;
            _headerDragStart = Cursor.Position;
            _header.Capture = true;
        }

        private void OnHeaderMouseMove(object sender, MouseEventArgs e)
        {
            if (!_headerMouseDown || e.Button != MouseButtons.Left) return;
            Point current = Cursor.Position;
            int dx = current.X - _headerDragStart.X;
            int dy = current.Y - _headerDragStart.Y;
            int threshold = Scale(4);
            if (dx * dx + dy * dy < threshold * threshold) return;
            _headerMouseDown = false;
            _header.Capture = false;
            NativeMethods.ReleaseCapture();
            NativeMethods.SendMessage(
                Handle,
                NativeMethods.WM_SYSCOMMAND,
                (IntPtr)(NativeMethods.SC_MOVE | NativeMethods.HTCAPTION),
                IntPtr.Zero);
        }

        private void OnHeaderMouseUp(object sender, MouseEventArgs e)
        {
            _headerMouseDown = false;
            _header.Capture = false;
        }

        protected override bool ProcessCmdKey(ref Message msg, Keys keyData)
        {
            if (keyData == Keys.Escape && (_distro == null || !_distro.DroppedDown))
            {
                DialogResult = DialogResult.Cancel;
                Close();
                return true;
            }
            return base.ProcessCmdKey(ref msg, keyData);
        }

        private void ResetStatus()
        {
            if (_statusLabel == null) return;
            _statusLabel.Text = FooterHint;
            _statusLabel.ForeColor = _palette.Muted;
        }

        private void ShowValidation(string message, Control focus)
        {
            _statusLabel.Text = message;
            _statusLabel.ForeColor = _palette.Danger;
            if (focus != null) focus.Focus();
        }

        private void OnSaveClick(object sender, EventArgs e)
        {
            string command = (_command.Text ?? "").Trim();
            if (command.Length == 0)
            {
                ShowValidation("启动命令不能为空。", _command);
                return;
            }
            if (command.IndexOf("{port}", StringComparison.Ordinal) < 0)
            {
                ShowValidation("启动命令必须包含 {port} 占位符。", _command);
                _command.SelectAll();
                return;
            }
            int portValue;
            if (!int.TryParse(_port.Text.Trim(), out portValue) || portValue < 0 || portValue > 65535)
            {
                ShowValidation("起始端口必须是 0–65535 之间的整数。", _port);
                _port.SelectAll();
                return;
            }
            int timeoutValue;
            if (!int.TryParse(_timeout.Text.Trim(), out timeoutValue) || timeoutValue < 10 || timeoutValue > 3600)
            {
                ShowValidation("启动超时必须是 10–3600 之间的整数。", _timeout);
                _timeout.SelectAll();
                return;
            }

            DistroItem distro = _distro.SelectedItem as DistroItem;
            Result = new ShellSettings();
            Result.WslDistro = distro == null ? "" : distro.Name;
            Result.StartingPort = portValue;
            Result.StartCommand = command;
            Result.StartupTimeoutSeconds = timeoutValue;
            Result.CloseToTray = _closeToTray.Checked;
            Result.TrayHintShown = false;
            DialogResult = DialogResult.OK;
            Close();
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing)
            {
                if (_iconBitmap != null) _iconBitmap.Dispose();
                if (_bodyFont != null) _bodyFont.Dispose();
                if (_hintFont != null) _hintFont.Dispose();
                if (_titleFont != null) _titleFont.Dispose();
                if (_subtitleFont != null) _subtitleFont.Dispose();
            }
            base.Dispose(disposing);
        }
    }
}
