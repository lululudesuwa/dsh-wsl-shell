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

        private sealed class FieldHost : Panel
        {
            private readonly Color _field;
            private readonly Color _line;
            private readonly Color _focus;
            private readonly int _radius;
            private readonly int _lift;
            private readonly Control _editor;
            private bool _focused;

            public FieldHost(
                Control editor, Color surface, Color field, Color line, Color focus,
                int radius, int horizontalPadding, int lift)
            {
                _editor = editor;
                _field = field;
                _line = line;
                _focus = focus;
                _radius = radius;
                _lift = lift;
                BackColor = surface;
                DoubleBuffered = true;
                ResizeRedraw = true;
                Padding = new Padding(horizontalPadding, 0, horizontalPadding, 0);
                TextBox textBox = editor as TextBox;
                if (textBox != null) textBox.BorderStyle = BorderStyle.None;
                editor.BackColor = field;
                editor.Enter += delegate { _focused = true; Invalidate(); };
                editor.Leave += delegate { _focused = false; Invalidate(); };
                Click += delegate { editor.Focus(); };
                Controls.Add(editor);
                LayoutEditor();
            }

            protected override void OnResize(EventArgs e)
            {
                base.OnResize(e);
                LayoutEditor();
            }

            private void LayoutEditor()
            {
                if (_editor == null) return;
                int top = (Height - _editor.Height) / 2 - _lift + 1;
                _editor.Location = new Point(Padding.Left, Math.Max(0, top));
                _editor.Width = Math.Max(0, Width - Padding.Horizontal);
            }

            public void Relayout()
            {
                LayoutEditor();
            }

            protected override void OnPaint(PaintEventArgs e)
            {
                Graphics graphics = e.Graphics;
                graphics.Clear(BackColor);
                graphics.SmoothingMode = SmoothingMode.AntiAlias;
                Rectangle rect = new Rectangle(0, 0, Width - 1, Height - 1);
                using (GraphicsPath path = RoundedRect(rect, _radius))
                using (SolidBrush fill = new SolidBrush(_field))
                using (Pen border = new Pen(_focused ? _focus : _line))
                {
                    graphics.FillPath(fill, path);
                    graphics.DrawPath(border, path);
                }
            }
        }

        private sealed class ThemedCheckBox : CheckBox
        {
            private readonly Color _field;
            private readonly Color _line;
            private readonly Color _accent;
            private readonly Color _text;
            private readonly Color _muted;
            private readonly int _boxSize;
            private readonly int _gap;
            private readonly int _radius;
            private bool _hovered;

            public ThemedCheckBox(Palette palette, int boxSize, int gap, int radius)
            {
                _field = palette.Field;
                _line = palette.Line;
                _accent = palette.Accent;
                _text = palette.Text;
                _muted = palette.Muted;
                _boxSize = boxSize;
                _gap = gap;
                _radius = radius;
                AutoSize = false;
                FlatStyle = FlatStyle.Flat;
                Cursor = Cursors.Hand;
                SetStyle(
                    ControlStyles.UserPaint |
                    ControlStyles.AllPaintingInWmPaint |
                    ControlStyles.OptimizedDoubleBuffer |
                    ControlStyles.ResizeRedraw, true);
            }

            protected override void OnCheckedChanged(EventArgs e)
            {
                base.OnCheckedChanged(e);
                Invalidate();
            }

            protected override void OnTextChanged(EventArgs e)
            {
                base.OnTextChanged(e);
                Invalidate();
            }

            protected override void OnMouseEnter(EventArgs e)
            {
                base.OnMouseEnter(e);
                _hovered = true;
                Invalidate();
            }

            protected override void OnMouseLeave(EventArgs e)
            {
                base.OnMouseLeave(e);
                _hovered = false;
                Invalidate();
            }

            protected override void OnGotFocus(EventArgs e)
            {
                base.OnGotFocus(e);
                Invalidate();
            }

            protected override void OnLostFocus(EventArgs e)
            {
                base.OnLostFocus(e);
                Invalidate();
            }

            protected override void OnPaint(PaintEventArgs e)
            {
                Graphics graphics = e.Graphics;
                graphics.Clear(BackColor);
                graphics.SmoothingMode = SmoothingMode.AntiAlias;

                Rectangle box = new Rectangle(0, (Height - _boxSize) / 2, _boxSize, _boxSize);
                bool active = Enabled && (Focused || _hovered);
                using (GraphicsPath path = RoundedRect(box, _radius))
                using (SolidBrush fill = new SolidBrush(Checked ? _accent : _field))
                using (Pen border = new Pen(Checked || active ? _accent : _line, Math.Max(1f, _boxSize / 14f)))
                {
                    graphics.FillPath(fill, path);
                    graphics.DrawPath(border, path);
                }

                if (Checked)
                {
                    using (Pen check = new Pen(Color.White, Math.Max(1.8f, _boxSize / 8f)))
                    {
                        check.StartCap = LineCap.Round;
                        check.EndCap = LineCap.Round;
                        check.LineJoin = LineJoin.Round;
                        graphics.DrawLines(check, new PointF[]
                        {
                            new PointF(box.Left + _boxSize * 0.26f, box.Top + _boxSize * 0.52f),
                            new PointF(box.Left + _boxSize * 0.44f, box.Top + _boxSize * 0.69f),
                            new PointF(box.Left + _boxSize * 0.75f, box.Top + _boxSize * 0.33f)
                        });
                    }
                }

                Rectangle textRect = new Rectangle(
                    box.Right + _gap, 0, Math.Max(0, Width - box.Right - _gap), Height);
                TextRenderer.DrawText(
                    graphics,
                    Text,
                    Font,
                    textRect,
                    Enabled ? _text : _muted,
                    TextFormatFlags.Left | TextFormatFlags.VerticalCenter |
                    TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix | TextFormatFlags.NoPadding);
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
        private readonly CardPanel _card;
        private readonly ThemedComboBox _distro;
        private readonly TextBox _port = new TextBox();
        private readonly TextBox _timeout = new TextBox();
        private readonly TextBox _command = new TextBox();
        private readonly ThemedCheckBox _closeToTray;
        private readonly Label _statusLabel = new Label();
        private readonly string _initialDistro;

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
            _distro = new ThemedComboBox(_palette, _scale);
            _closeToTray = new ThemedCheckBox(_palette, Scale(18), Scale(9), Scale(4));

            Text = "DSH WSL Shell 设置";
            FormBorderStyle = FormBorderStyle.FixedDialog;
            MaximizeBox = false;
            MinimizeBox = false;
            ShowInTaskbar = false;
            StartPosition = FormStartPosition.CenterParent;
            AutoScaleMode = AutoScaleMode.None;
            BackColor = _palette.Background;
            DoubleBuffered = true;
            KeyPreview = true;
            ClientSize = new Size(620, 374);

            _card = new CardPanel(_palette.Background, _palette.Surface, _palette.Line, Scale(14));
            _card.Location = new Point(20, 20);
            _card.Size = new Size(580, 262);

            Label lblDistro = MakeLabel("WSL 发行版", 18, 14, 118, _palette.Surface);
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

            Label lblPort = MakeLabel("起始端口", 18, 58, 118, _palette.Surface);
            _port.Text = original.StartingPort.ToString();
            _port.MaxLength = 5;
            _port.ForeColor = _palette.Text;
            _port.Font = _bodyFont;
            _port.TextChanged += delegate { ResetStatus(); };
            FieldHost portHost = new FieldHost(
                _port, _palette.Surface, _palette.Field, _palette.Line, _palette.Accent, Scale(8), Scale(10), Scale(1));
            portHost.Location = new Point(146, 58);
            portHost.Size = new Size(112, 32);
            Label lblPortHint = MakeHint("0 = 自动选择空闲端口", 270, 58, 290, _palette.Surface);

            Label lblTimeout = MakeLabel("启动超时（秒）", 18, 102, 118, _palette.Surface);
            _timeout.Text = original.StartupTimeoutSeconds.ToString();
            _timeout.MaxLength = 4;
            _timeout.ForeColor = _palette.Text;
            _timeout.Font = _bodyFont;
            _timeout.TextChanged += delegate { ResetStatus(); };
            FieldHost timeoutHost = new FieldHost(
                _timeout, _palette.Surface, _palette.Field, _palette.Line, _palette.Accent, Scale(8), Scale(10), Scale(1));
            timeoutHost.Location = new Point(146, 102);
            timeoutHost.Size = new Size(112, 32);
            Label lblTimeoutHint = MakeHint("10–3600 秒", 270, 102, 290, _palette.Surface);

            Label lblCommand = MakeLabel("启动命令", 18, 146, 118, _palette.Surface);
            _command.Text = original.StartCommand;
            _command.ForeColor = _palette.Text;
            _command.Font = _bodyFont;
            _command.TextChanged += delegate { ResetStatus(); };
            FieldHost commandHost = new FieldHost(
                _command, _palette.Surface, _palette.Field, _palette.Line, _palette.Accent, Scale(8), Scale(10), Scale(1));
            commandHost.Location = new Point(146, 146);
            commandHost.Size = new Size(416, 32);
            Label lblCommandHint = MakeHint(
                "{port} 会被替换为实际端口；命令在 WSL 中以 bash 执行",
                146, 182, 416, _palette.Surface);

            _closeToTray.Text = "关闭窗口时最小化到托盘（DSH 继续在后台运行）";
            _closeToTray.Location = new Point(18, 216);
            _closeToTray.Size = new Size(540, 26);
            _closeToTray.Checked = original.CloseToTray;
            _closeToTray.BackColor = _palette.Surface;
            _closeToTray.ForeColor = _palette.Text;
            _closeToTray.Font = _bodyFont;

            _card.Controls.AddRange(new Control[]
            {
                lblDistro, _distro, lblPort, portHost, lblPortHint,
                lblTimeout, timeoutHost, lblTimeoutHint,
                lblCommand, commandHost, lblCommandHint, _closeToTray
            });

            _statusLabel.Location = new Point(24, 292);
            _statusLabel.Size = new Size(370, 22);
            _statusLabel.BackColor = _palette.Background;
            _statusLabel.ForeColor = _palette.Muted;
            _statusLabel.Font = _hintFont;
            _statusLabel.TextAlign = ContentAlignment.MiddleLeft;
            _statusLabel.Text = FooterHint;
            _statusLabel.AutoEllipsis = true;

            Button cancel = MakeButton("取消", false);
            cancel.Location = new Point(408, 318);
            cancel.Size = new Size(84, 34);
            cancel.DialogResult = DialogResult.Cancel;

            Button save = MakeButton("保存", true);
            save.Location = new Point(502, 318);
            save.Size = new Size(96, 34);
            save.Click += OnSaveClick;

            Controls.Add(_card);
            Controls.Add(_statusLabel);
            Controls.Add(cancel);
            Controls.Add(save);

            AcceptButton = save;
            CancelButton = cancel;

            PopulateDistros(new List<string>(), original.WslDistro);
            ClientSize = new Size(Scale(620), Scale(374));
            ScaleControlTree(this, _scale);
            portHost.Relayout();
            timeoutHost.Relayout();
            commandHost.Relayout();
        }

        protected override void OnHandleCreated(EventArgs e)
        {
            base.OnHandleCreated(e);
            NativeMethods.ApplyWindowTheme(Handle, _dark);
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
                try
                {
                    info.EnvironmentVariables["WSL_UTF8"] = "1";
                }
                catch
                {
                }
                using (Process process = Process.Start(info))
                {
                    if (process == null) return names;
                    string output;
                    using (Stream stream = process.StandardOutput.BaseStream)
                    using (MemoryStream buffer = new MemoryStream())
                    {
                        stream.CopyTo(buffer);
                        output = DecodeProcessOutput(buffer.ToArray());
                    }
                    process.WaitForExit(5000);
                    string[] lines = output.Split(new char[] { '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries);
                    for (int i = 0; i < lines.Length; i++)
                    {
                        string name = lines[i].Trim().Trim('\0', '\uFEFF');
                        if (name.Length > 0 && !names.Contains(name)) names.Add(name);
                    }
                }
            }
            catch
            {
            }
            return names;
        }

        private static string DecodeProcessOutput(byte[] data)
        {
            if (data == null || data.Length == 0) return "";
            if (data.Length >= 2 && data[0] == 0xFF && data[1] == 0xFE)
            {
                return Encoding.Unicode.GetString(data, 2, data.Length - 2);
            }

            int evenNulls = 0;
            int oddNulls = 0;
            for (int i = 0; i < data.Length; i++)
            {
                if (data[i] != 0) continue;
                if ((i & 1) == 0) evenNulls++;
                else oddNulls++;
            }
            if (oddNulls > evenNulls && oddNulls > data.Length / 8)
            {
                return Encoding.Unicode.GetString(data);
            }

            int offset = 0;
            if (data.Length >= 3 && data[0] == 0xEF && data[1] == 0xBB && data[2] == 0xBF)
            {
                offset = 3;
            }
            return Encoding.UTF8.GetString(data, offset, data.Length - offset);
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
            label.Size = new Size(width, 32);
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
            label.Size = new Size(width, 32);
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
            button.Resize += delegate { ApplyRoundedRegion(button, Scale(8)); };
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

        private static void ApplyRoundedRegion(Control control, int radius)
        {
            if (control.Width <= 0 || control.Height <= 0) return;
            using (GraphicsPath path = RoundedRect(
                new Rectangle(0, 0, control.Width, control.Height), radius))
            {
                Region previous = control.Region;
                control.Region = new Region(path);
                if (previous != null) previous.Dispose();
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
                if (_bodyFont != null) _bodyFont.Dispose();
                if (_hintFont != null) _hintFont.Dispose();
            }
            base.Dispose(disposing);
        }
    }
}
