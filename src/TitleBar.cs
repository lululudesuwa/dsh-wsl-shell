using System;
using System.Drawing;
using System.Drawing.Text;
using System.Windows.Forms;

namespace DshWslShell
{
    internal enum TitleBarGlyph
    {
        Minimize,
        Maximize,
        Restore,
        Close,
        Settings
    }

    /// <summary>
    /// Integrated title bar drawn by the shell, so the top of the window shares
    /// the DSH surface instead of showing the system caption strip.
    /// </summary>
    internal sealed class TitleBar : Control
    {
        private const int BaseBarHeight = 26;
        private const int BaseButtonWidth = 36;
        private const int BaseSettingsButtonWidth = 34;
        private const int BaseIconSize = 14;

        private readonly Form _form;
        private readonly float _scale;
        private readonly Color _background;
        private readonly Color _foreground;
        private readonly Color _inactiveForeground;
        private readonly Font _titleFont;
        private readonly Bitmap _iconBitmap;
        private readonly ToolTip _toolTip;
        private readonly TitleBarButton _minButton;
        private readonly TitleBarButton _maxButton;
        private readonly TitleBarButton _closeButton;
        private readonly TitleBarButton _settingsButton;
        private readonly int _barHeight;
        private readonly int _buttonWidth;
        private readonly int _settingsButtonWidth;
        private int _controlsLeft;
        private bool _mouseDown;
        private bool _nativeMove;
        private Point _dragStart;
        private int _lastClickTick;
        private Point _lastClickPoint;
        private bool _active = true;

        public TitleBar(Form form, Icon icon, bool dark, float scale)
        {
            _form = form;
            _scale = scale < 1f ? 1f : scale;
            _barHeight = Scale(BaseBarHeight);
            _buttonWidth = Scale(BaseButtonWidth);
            _settingsButtonWidth = Scale(BaseSettingsButtonWidth);
            _background = dark ? Color.FromArgb(25, 26, 28) : Color.FromArgb(244, 245, 247);
            _foreground = dark ? Color.FromArgb(218, 223, 230) : Color.FromArgb(54, 60, 68);
            _inactiveForeground = dark ? Color.FromArgb(128, 134, 143) : Color.FromArgb(142, 148, 156);

            SetStyle(
                ControlStyles.UserPaint |
                ControlStyles.AllPaintingInWmPaint |
                ControlStyles.OptimizedDoubleBuffer |
                ControlStyles.ResizeRedraw |
                ControlStyles.Selectable, true);
            Dock = DockStyle.Top;
            Height = _barHeight;
            TabStop = false;
            BackColor = _background;
            AccessibleRole = AccessibleRole.TitleBar;
            AccessibleName = "窗口标题栏";

            _titleFont = new Font("Microsoft YaHei UI", 11.5f * _scale, FontStyle.Regular, GraphicsUnit.Pixel);
            _iconBitmap = CreateIconBitmap(icon, Scale(BaseIconSize));

            Color buttonForeground = dark ? Color.FromArgb(224, 228, 233) : Color.FromArgb(44, 48, 54);
            Color buttonInactive = dark ? Color.FromArgb(126, 132, 141) : Color.FromArgb(142, 148, 156);
            Color hover = dark ? Color.FromArgb(43, 46, 52) : Color.FromArgb(229, 232, 236);
            Color pressed = dark ? Color.FromArgb(55, 58, 64) : Color.FromArgb(218, 222, 228);

            _minButton = new TitleBarButton(
                TitleBarGlyph.Minimize, "最小化", _scale, false,
                _background, hover, pressed, buttonForeground, buttonInactive);
            _maxButton = new TitleBarButton(
                TitleBarGlyph.Maximize, "最大化", _scale, false,
                _background, hover, pressed, buttonForeground, buttonInactive);
            _closeButton = new TitleBarButton(
                TitleBarGlyph.Close, "关闭", _scale, true,
                _background, hover, pressed, buttonForeground, buttonInactive);
            _settingsButton = new TitleBarButton(
                TitleBarGlyph.Settings, "设置", _scale, false,
                _background, hover, pressed, buttonForeground, buttonInactive);

            _minButton.Invoked += delegate { SendCommand(NativeMethods.SC_MINIMIZE); };
            _maxButton.Invoked += delegate { ToggleMaximize(); };
            _closeButton.Invoked += delegate { _form.Close(); };
            _settingsButton.Invoked += delegate
            {
                EventHandler handler = SettingsRequested;
                if (handler != null) handler(this, EventArgs.Empty);
            };

            Controls.Add(_minButton);
            Controls.Add(_maxButton);
            Controls.Add(_closeButton);
            Controls.Add(_settingsButton);

            _toolTip = new ToolTip();
            _toolTip.SetToolTip(_minButton, "最小化");
            _toolTip.SetToolTip(_maxButton, "最大化");
            _toolTip.SetToolTip(_closeButton, "关闭");
            _toolTip.SetToolTip(_settingsButton, "设置");

            LayoutButtons();

            _form.Resize += OnFormResize;
            _form.Activated += OnFormActivated;
            _form.Deactivate += OnFormDeactivated;
        }

        public event EventHandler SettingsRequested;

        public bool IsInteracting
        {
            get { return _mouseDown || _nativeMove; }
        }

        private int Scale(int value)
        {
            return (int)Math.Round(value * _scale);
        }

        private static Bitmap CreateIconBitmap(Icon icon, int size)
        {
            if (icon == null || size <= 0) return null;
            try
            {
                using (Icon sized = new Icon(icon, new Size(size, size)))
                {
                    return sized.ToBitmap();
                }
            }
            catch
            {
                try { return icon.ToBitmap(); }
                catch { return null; }
            }
        }

        private void LayoutButtons()
        {
            if (_minButton == null || _maxButton == null || _closeButton == null || _settingsButton == null) return;
            int closeX = Width - _buttonWidth;
            _closeButton.Bounds = new Rectangle(closeX, 0, _buttonWidth, _barHeight);
            int maxX = closeX - _buttonWidth;
            _maxButton.Bounds = new Rectangle(maxX, 0, _buttonWidth, _barHeight);
            int minX = maxX - _buttonWidth;
            _minButton.Bounds = new Rectangle(minX, 0, _buttonWidth, _barHeight);
            int settingsX = minX - _settingsButtonWidth - Scale(4);
            _settingsButton.Bounds = new Rectangle(settingsX, 0, _settingsButtonWidth, _barHeight);
            _controlsLeft = settingsX;
        }

        protected override void OnResize(EventArgs e)
        {
            base.OnResize(e);
            LayoutButtons();
            Invalidate();
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics graphics = e.Graphics;
            graphics.Clear(_background);

            int iconSize = Scale(BaseIconSize);
            int left = Scale(10);
            if (_iconBitmap != null)
            {
                Rectangle iconRect = new Rectangle(left, (_barHeight - iconSize) / 2, iconSize, iconSize);
                graphics.InterpolationMode = System.Drawing.Drawing2D.InterpolationMode.HighQualityBicubic;
                graphics.PixelOffsetMode = System.Drawing.Drawing2D.PixelOffsetMode.HighQuality;
                graphics.DrawImage(_iconBitmap, iconRect);
            }

            int textLeft = left + iconSize + Scale(6);
            int textRight = _controlsLeft - Scale(8);
            if (textRight > textLeft)
            {
                Rectangle textRect = new Rectangle(textLeft, 0, textRight - textLeft, _barHeight);
                TextRenderer.DrawText(
                    graphics,
                    _form.Text,
                    _titleFont,
                    textRect,
                    _active ? _foreground : _inactiveForeground,
                    TextFormatFlags.Left |
                    TextFormatFlags.VerticalCenter |
                    TextFormatFlags.EndEllipsis |
                    TextFormatFlags.NoPrefix |
                    TextFormatFlags.NoPadding);
            }
        }

        protected override void OnMouseDown(MouseEventArgs e)
        {
            base.OnMouseDown(e);
            if (e.Button == MouseButtons.Left)
            {
                Point screenPoint = Cursor.Position;
                int now = Environment.TickCount;
                int elapsed = unchecked(now - _lastClickTick);
                Size doubleClickSize = SystemInformation.DoubleClickSize;
                bool doubleClick = _lastClickTick != 0 &&
                    elapsed >= 0 &&
                    elapsed <= SystemInformation.DoubleClickTime &&
                    Math.Abs(screenPoint.X - _lastClickPoint.X) <= doubleClickSize.Width &&
                    Math.Abs(screenPoint.Y - _lastClickPoint.Y) <= doubleClickSize.Height;
                if (doubleClick)
                {
                    _lastClickTick = 0;
                    _mouseDown = false;
                    Capture = false;
                    ToggleMaximize();
                    return;
                }
                _lastClickTick = now;
                _lastClickPoint = screenPoint;
                _mouseDown = true;
                _dragStart = screenPoint;
                Capture = true;
            }
        }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            base.OnMouseMove(e);
            if (!_mouseDown || e.Button != MouseButtons.Left) return;
            Point current = Cursor.Position;
            int dx = current.X - _dragStart.X;
            int dy = current.Y - _dragStart.Y;
            int threshold = Scale(4);
            if (dx * dx + dy * dy < threshold * threshold) return;

            _mouseDown = false;
            Capture = false;
            NativeMethods.ReleaseCapture();
            _nativeMove = true;
            try
            {
                NativeMethods.SendMessage(
                    _form.Handle,
                    NativeMethods.WM_SYSCOMMAND,
                    (IntPtr)(NativeMethods.SC_MOVE | NativeMethods.HTCAPTION),
                    IntPtr.Zero);
            }
            finally
            {
                _nativeMove = false;
            }
        }

        protected override void OnMouseUp(MouseEventArgs e)
        {
            _mouseDown = false;
            Capture = false;
            base.OnMouseUp(e);
        }

        private void ToggleMaximize()
        {
            bool maximized = _form.WindowState == FormWindowState.Maximized;
            SendCommand(maximized ? NativeMethods.SC_RESTORE : NativeMethods.SC_MAXIMIZE);
        }

        private void SendCommand(int command)
        {
            NativeMethods.SendMessage(
                _form.Handle,
                NativeMethods.WM_SYSCOMMAND,
                (IntPtr)command,
                IntPtr.Zero);
        }

        private void OnFormResize(object sender, EventArgs e)
        {
            bool maximized = _form.WindowState == FormWindowState.Maximized;
            TitleBarGlyph glyph = maximized ? TitleBarGlyph.Restore : TitleBarGlyph.Maximize;
            if (_maxButton.Glyph != glyph)
            {
                _maxButton.Glyph = glyph;
                _toolTip.SetToolTip(_maxButton, maximized ? "向下还原" : "最大化");
            }
            Invalidate();
        }

        private void OnFormActivated(object sender, EventArgs e)
        {
            SetActive(true);
        }

        private void OnFormDeactivated(object sender, EventArgs e)
        {
            SetActive(false);
        }

        private void SetActive(bool active)
        {
            if (_active == active) return;
            _active = active;
            _minButton.Active = active;
            _maxButton.Active = active;
            _closeButton.Active = active;
            _settingsButton.Active = active;
            Invalidate();
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing)
            {
                if (_form != null)
                {
                    _form.Resize -= OnFormResize;
                    _form.Activated -= OnFormActivated;
                    _form.Deactivate -= OnFormDeactivated;
                }
                if (_toolTip != null) _toolTip.Dispose();
                if (_titleFont != null) _titleFont.Dispose();
                if (_iconBitmap != null) _iconBitmap.Dispose();
            }
            base.Dispose(disposing);
        }
    }

    internal sealed class TitleBarButton : Control
    {
        private readonly float _scale;
        private readonly Color _background;
        private readonly Color _hoverBackground;
        private readonly Color _pressedBackground;
        private readonly Color _foreground;
        private readonly Color _inactiveForeground;
        private readonly bool _isClose;
        private readonly Font _iconFont;
        private TitleBarGlyph _glyph;
        private bool _hover;
        private bool _pressed;
        private bool _armed;
        private bool _active = true;

        public event EventHandler Invoked;

        public TitleBarButton(
            TitleBarGlyph glyph,
            string accessibleName,
            float scale,
            bool isClose,
            Color background,
            Color hoverBackground,
            Color pressedBackground,
            Color foreground,
            Color inactiveForeground)
        {
            _glyph = glyph;
            _scale = scale;
            _background = background;
            _hoverBackground = hoverBackground;
            _pressedBackground = pressedBackground;
            _foreground = foreground;
            _inactiveForeground = inactiveForeground;
            _isClose = isClose;
            _iconFont = CreateGlyphFont(scale);

            SetStyle(
                ControlStyles.UserPaint |
                ControlStyles.AllPaintingInWmPaint |
                ControlStyles.OptimizedDoubleBuffer |
                ControlStyles.ResizeRedraw |
                ControlStyles.Selectable, true);
            TabStop = false;
            Text = accessibleName;
            AccessibleName = accessibleName;
            AccessibleRole = AccessibleRole.PushButton;
        }

        public TitleBarGlyph Glyph
        {
            get { return _glyph; }
            set
            {
                if (_glyph == value) return;
                _glyph = value;
                Invalidate();
            }
        }

        public bool Active
        {
            get { return _active; }
            set
            {
                if (_active == value) return;
                _active = value;
                Invalidate();
            }
        }

        private static string _iconFontFamily;
        private static readonly object IconFontGate = new object();

        private static string GetIconFontFamily()
        {
            lock (IconFontGate)
            {
                if (_iconFontFamily == null)
                {
                    string family = "Segoe MDL2 Assets";
                    try
                    {
                        using (InstalledFontCollection fonts = new InstalledFontCollection())
                        {
                            foreach (FontFamily candidate in fonts.Families)
                            {
                                if (candidate.Name == "Segoe Fluent Icons")
                                {
                                    family = candidate.Name;
                                    break;
                                }
                            }
                        }
                    }
                    catch
                    {
                    }
                    _iconFontFamily = family;
                }
                return _iconFontFamily;
            }
        }

        private static Font CreateGlyphFont(float scale)
        {
            return new Font(GetIconFontFamily(), 9f * scale, FontStyle.Regular, GraphicsUnit.Pixel);
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics graphics = e.Graphics;
            using (SolidBrush brush = new SolidBrush(BackgroundForState()))
            {
                graphics.FillRectangle(brush, ClientRectangle);
            }
            TextRenderer.DrawText(
                graphics,
                GlyphText(),
                _iconFont,
                ClientRectangle,
                GlyphColor(),
                TextFormatFlags.HorizontalCenter |
                TextFormatFlags.VerticalCenter |
                TextFormatFlags.NoPadding |
                TextFormatFlags.NoPrefix |
                TextFormatFlags.SingleLine);
        }

        private string GlyphText()
        {
            switch (_glyph)
            {
                case TitleBarGlyph.Minimize: return "\uE921";
                case TitleBarGlyph.Maximize: return "\uE922";
                case TitleBarGlyph.Restore: return "\uE923";
                case TitleBarGlyph.Settings: return "\uE713";
                default: return "\uE8BB";
            }
        }

        private Color BackgroundForState()
        {
            if (_pressed)
            {
                return _isClose ? Color.FromArgb(178, 42, 31) : _pressedBackground;
            }
            if (_hover)
            {
                return _isClose ? Color.FromArgb(196, 43, 28) : _hoverBackground;
            }
            return _background;
        }

        private Color GlyphColor()
        {
            if ((_hover || _pressed) && _isClose) return Color.White;
            return _active ? _foreground : _inactiveForeground;
        }

        internal void InvokeButton()
        {
            if (!Enabled) return;
            if (Invoked != null) Invoked(this, EventArgs.Empty);
        }

        protected override AccessibleObject CreateAccessibilityInstance()
        {
            return new TitleBarButtonAccessibleObject(this);
        }

        protected override void OnMouseEnter(EventArgs e)
        {
            _hover = true;
            Invalidate();
            base.OnMouseEnter(e);
        }

        protected override void OnMouseLeave(EventArgs e)
        {
            _hover = false;
            Invalidate();
            base.OnMouseLeave(e);
        }

        protected override void OnMouseDown(MouseEventArgs e)
        {
            if (e.Button == MouseButtons.Left)
            {
                _armed = true;
                _pressed = true;
                Capture = true;
                Invalidate();
            }
            base.OnMouseDown(e);
        }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            if (_pressed)
            {
                bool inside = ClientRectangle.Contains(e.Location);
                if (_hover != inside)
                {
                    _hover = inside;
                    Invalidate();
                }
            }
            base.OnMouseMove(e);
        }

        protected override void OnMouseUp(MouseEventArgs e)
        {
            if (e.Button == MouseButtons.Left)
            {
                bool inside = ClientRectangle.Contains(e.Location);
                bool invoke = _armed && inside;
                _armed = false;
                _pressed = false;
                _hover = inside;
                Capture = false;
                Invalidate();
                if (invoke) InvokeButton();
            }
            base.OnMouseUp(e);
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing)
            {
                if (_iconFont != null) _iconFont.Dispose();
            }
            base.Dispose(disposing);
        }

        private sealed class TitleBarButtonAccessibleObject : ControlAccessibleObject
        {
            private readonly TitleBarButton _owner;

            public TitleBarButtonAccessibleObject(TitleBarButton owner) : base(owner)
            {
                _owner = owner;
            }

            public override string DefaultAction
            {
                get { return "按下"; }
            }

            public override void DoDefaultAction()
            {
                _owner.InvokeButton();
            }
        }
    }
}
