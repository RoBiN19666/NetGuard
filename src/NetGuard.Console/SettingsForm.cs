using System;
using System.Drawing;
using System.Windows.Forms;

namespace NetGuard.ConsoleApp
{
    public sealed class SettingsForm : Form
    {
        private readonly TextBox _tokenBox;
        private readonly CheckBox _showToken;
        private readonly NumericUpDown _controlPort;
        private readonly NumericUpDown _discoveryPort;
        private readonly NumericUpDown _scanInterval;
        private readonly TextBox _knownHosts;
        private readonly CheckBox _minimizeToTray;

        public ConsoleSettings Settings { get; private set; }

        public SettingsForm(ConsoleSettings settings)
        {
            Settings = settings ?? new ConsoleSettings();

            Text = "Настройки NetGuard";
            FormBorderStyle = FormBorderStyle.FixedDialog;
            StartPosition = FormStartPosition.CenterParent;
            MinimizeBox = false;
            MaximizeBox = false;
            ShowInTaskbar = false;
            ClientSize = new Size(560, 470);
            Font = new Font("Segoe UI", 9F);

            var layout = new TableLayoutPanel
            {
                Dock = DockStyle.Fill,
                ColumnCount = 2,
                RowCount = 8,
                Padding = new Padding(14)
            };
            layout.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 190));
            layout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 34));
            layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 26));
            layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 34));
            layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 34));
            layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 34));
            layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 34));
            layout.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
            layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 44));

            layout.Controls.Add(MakeLabel("Токен доступа:"), 0, 0);
            _tokenBox = new TextBox
            {
                Dock = DockStyle.Fill,
                UseSystemPasswordChar = true,
                Text = Settings.Token ?? string.Empty
            };
            layout.Controls.Add(_tokenBox, 1, 0);

            _showToken = new CheckBox
            {
                Text = "Показать токен",
                AutoSize = true,
                Margin = new Padding(0, 2, 0, 0)
            };
            _showToken.CheckedChanged += (sender, args) => _tokenBox.UseSystemPasswordChar = !_showToken.Checked;
            layout.Controls.Add(_showToken, 1, 1);

            layout.Controls.Add(MakeLabel("Порт управления (TCP):"), 0, 2);
            _controlPort = MakePortBox(Settings.ControlPort);
            layout.Controls.Add(_controlPort, 1, 2);

            layout.Controls.Add(MakeLabel("Порт обнаружения (UDP):"), 0, 3);
            _discoveryPort = MakePortBox(Settings.DiscoveryPort);
            layout.Controls.Add(_discoveryPort, 1, 3);

            layout.Controls.Add(MakeLabel("Интервал обновления, сек:"), 0, 4);
            _scanInterval = new NumericUpDown
            {
                Dock = DockStyle.Left,
                Width = 90,
                Minimum = 2,
                Maximum = 60,
                Value = Math.Max(2, Math.Min(60, Settings.ScanIntervalSeconds))
            };
            layout.Controls.Add(_scanInterval, 1, 4);

            _minimizeToTray = new CheckBox
            {
                Text = "Сворачивать в системный трей",
                AutoSize = true,
                Checked = Settings.MinimizeToTray,
                Margin = new Padding(0, 6, 0, 0)
            };
            layout.Controls.Add(_minimizeToTray, 1, 5);

            layout.Controls.Add(MakeLabel("Известные компьютеры (по одному IP в строке):"), 0, 6);
            _knownHosts = new TextBox
            {
                Dock = DockStyle.Fill,
                Multiline = true,
                ScrollBars = ScrollBars.Vertical,
                AcceptsReturn = true,
                Text = string.Join(Environment.NewLine, Settings.KnownHosts.ToArray())
            };
            layout.Controls.Add(_knownHosts, 1, 6);

            var buttons = new FlowLayoutPanel
            {
                Dock = DockStyle.Fill,
                FlowDirection = FlowDirection.RightToLeft,
                Padding = new Padding(0, 6, 0, 0)
            };

            var cancelButton = new Button { Text = "Отмена", DialogResult = DialogResult.Cancel, Width = 96, Height = 30 };
            var okButton = new Button { Text = "Сохранить", Width = 110, Height = 30 };
            okButton.Click += (sender, args) => SaveAndClose();

            buttons.Controls.Add(cancelButton);
            buttons.Controls.Add(okButton);
            layout.Controls.Add(buttons, 0, 7);
            layout.SetColumnSpan(buttons, 2);

            Controls.Add(layout);
            CancelButton = cancelButton;
            AcceptButton = okButton;
        }

        private static Label MakeLabel(string text)
        {
            return new Label
            {
                Text = text,
                AutoSize = true,
                Anchor = AnchorStyles.Left,
                Margin = new Padding(0, 6, 8, 0)
            };
        }

        private static NumericUpDown MakePortBox(int value)
        {
            return new NumericUpDown
            {
                Dock = DockStyle.Left,
                Width = 100,
                Minimum = 1,
                Maximum = 65535,
                Value = value
            };
        }

        private void SaveAndClose()
        {
            var updated = new ConsoleSettings
            {
                Token = _tokenBox.Text.Trim(),
                ControlPort = (int)_controlPort.Value,
                DiscoveryPort = (int)_discoveryPort.Value,
                ScanIntervalSeconds = (int)_scanInterval.Value,
                MinimizeToTray = _minimizeToTray.Checked,
                KnownHosts = new System.Collections.Generic.List<string>()
            };

            foreach (string line in _knownHosts.Text.Split(new[] { '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries))
            {
                string host = line.Trim();
                if (host.Length > 0 && !updated.KnownHosts.Contains(host))
                {
                    updated.KnownHosts.Add(host);
                }
            }

            Settings.CopyFrom(updated);
            DialogResult = DialogResult.OK;
            Close();
        }
    }
}
