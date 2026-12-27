using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Text;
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

        private readonly ComboBox _distro = new ComboBox();
        private readonly NumericUpDown _port = new NumericUpDown();
        private readonly NumericUpDown _timeout = new NumericUpDown();
        private readonly TextBox _command = new TextBox();
        private readonly CheckBox _closeToTray = new CheckBox();

        /// <summary>The edited copy, valid after the dialog returns OK.</summary>
        public ShellSettings Result { get; private set; }

        public SettingsDialog(ShellSettings current)
        {
            ShellSettings original = current.Clone();
            float scale = GetSystemScale();

            Text = "DSH WSL Shell 设置";
            FormBorderStyle = FormBorderStyle.FixedDialog;
            MaximizeBox = false;
            MinimizeBox = false;
            ShowInTaskbar = false;
            StartPosition = FormStartPosition.CenterParent;
            ClientSize = new Size(590, 350);
            AutoScaleMode = AutoScaleMode.None;
            Font = new Font("Microsoft YaHei UI", 9F, FontStyle.Regular, GraphicsUnit.Point);
            try { Icon = Icon.ExtractAssociatedIcon(Application.ExecutablePath); }
            catch { }

            Label lblDistro = MakeLabel("WSL 发行版", 24, 30, 120);
            _distro.Location = new Point(150, 26);
            _distro.Size = new Size(416, 28);
            _distro.DropDownStyle = ComboBoxStyle.DropDownList;

            Label lblPort = MakeLabel("起始端口", 24, 82, 120);
            _port.Location = new Point(150, 78);
            _port.Size = new Size(110, 28);
            _port.Minimum = 0;
            _port.Maximum = 65535;
            _port.Value = original.StartingPort;
            Label lblPortHint = MakeHint("0 = 自动选择；否则从该端口起找空闲端口", 272, 82, 300);

            Label lblTimeout = MakeLabel("启动超时（秒）", 24, 130, 120);
            _timeout.Location = new Point(150, 126);
            _timeout.Size = new Size(110, 28);
            _timeout.Minimum = 10;
            _timeout.Maximum = 3600;
            _timeout.Value = original.StartupTimeoutSeconds;
            Label lblTimeoutHint = MakeHint("10–3600 秒；超时后可在窗口内重试", 272, 130, 300);

            Label lblCommand = MakeLabel("启动命令", 24, 178, 120);
            _command.Location = new Point(150, 174);
            _command.Size = new Size(416, 28);
            _command.Text = original.StartCommand;
            Label lblCommandHint = MakeHint("{port} 会被替换为实际端口；命令在 WSL 中以 bash 执行", 150, 206, 420);

            _closeToTray.Text = "关闭窗口时最小化到托盘（DSH 继续在后台运行）";
            _closeToTray.Location = new Point(24, 242);
            _closeToTray.Size = new Size(548, 26);
            _closeToTray.Checked = original.CloseToTray;

            Label lblFooter = MakeHint("点右下角“保存”后生效；端口、发行版或启动命令的修改需要重启 DSH。", 24, 278, 548);

            Button save = new Button();
            save.Text = "保存";
            save.Location = new Point(378, 310);
            save.Size = new Size(90, 30);
            save.Click += OnSaveClick;

            Button cancel = new Button();
            cancel.Text = "取消";
            cancel.Location = new Point(476, 310);
            cancel.Size = new Size(90, 30);
            cancel.DialogResult = DialogResult.Cancel;

            Controls.AddRange(new Control[]
            {
                lblDistro, _distro, lblPort, _port, lblPortHint,
                lblTimeout, _timeout, lblTimeoutHint,
                lblCommand, _command, lblCommandHint,
                _closeToTray, lblFooter, save, cancel
            });
            AcceptButton = save;
            CancelButton = cancel;

            ClientSize = new Size((int)Math.Round(590 * scale), (int)Math.Round(350 * scale));
            ScaleControlTree(this, scale);
            PopulateDistros(original.WslDistro);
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

        private static Label MakeLabel(string text, int x, int y, int width)
        {
            Label label = new Label();
            label.Text = text;
            label.Location = new Point(x, y);
            label.Size = new Size(width, 24);
            label.TextAlign = ContentAlignment.MiddleLeft;
            return label;
        }

        private static Label MakeHint(string text, int x, int y, int width)
        {
            Label label = new Label();
            label.Text = text;
            label.Location = new Point(x, y);
            label.Size = new Size(width, 24);
            label.TextAlign = ContentAlignment.MiddleLeft;
            label.ForeColor = SystemColors.GrayText;
            return label;
        }

        private void PopulateDistros(string selected)
        {
            _distro.Items.Add(new DistroItem("", "（使用默认发行版）"));
            foreach (string name in GetDistros())
            {
                _distro.Items.Add(new DistroItem(name, name));
            }

            bool found = false;
            for (int i = 0; i < _distro.Items.Count; i++)
            {
                DistroItem item = (DistroItem)_distro.Items[i];
                if (item.Name == (selected ?? ""))
                {
                    _distro.SelectedIndex = i;
                    found = true;
                    break;
                }
            }
            if (!found)
            {
                DistroItem extra = new DistroItem(selected, selected + "（当前设置）");
                int index = _distro.Items.Add(extra);
                _distro.SelectedIndex = index;
            }
            if (_distro.SelectedIndex < 0) _distro.SelectedIndex = 0;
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

        private void OnSaveClick(object sender, EventArgs e)
        {
            string command = (_command.Text ?? "").Trim();
            if (command.Length == 0)
            {
                MessageBox.Show(this, "启动命令不能为空。", Text, MessageBoxButtons.OK, MessageBoxIcon.Warning);
                _command.Focus();
                return;
            }
            if (command.IndexOf("{port}", StringComparison.Ordinal) < 0)
            {
                MessageBox.Show(this, "启动命令必须包含 {port} 占位符，例如：\n\ndsh web --no-open --port {port}",
                    Text, MessageBoxButtons.OK, MessageBoxIcon.Warning);
                _command.Focus();
                _command.SelectAll();
                return;
            }

            DistroItem distro = _distro.SelectedItem as DistroItem;
            Result = new ShellSettings();
            Result.WslDistro = distro == null ? "" : distro.Name;
            Result.StartingPort = (int)_port.Value;
            Result.StartCommand = command;
            Result.StartupTimeoutSeconds = (int)_timeout.Value;
            Result.CloseToTray = _closeToTray.Checked;
            Result.TrayHintShown = false;
            DialogResult = DialogResult.OK;
            Close();
        }
    }
}
