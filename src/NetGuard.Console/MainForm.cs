using System;
using System.Collections.Generic;
using System.Drawing;
using System.Linq;
using System.Net;
using System.Net.NetworkInformation;
using System.Net.Sockets;
using System.Windows.Forms;
using Microsoft.VisualBasic;

namespace NetGuard.ConsoleApp
{
    internal sealed class AgentRow
    {
        public string Ip;
        public string Host;
        public bool Blocked;
        public DateTime? Since;
        public DateTime? Until;
        public string Version;
        public bool DryRun;
        public DateTime? LastSeen;
        public bool Responded;
        public int Missed;
    }

    public sealed class MainForm : Form
    {
        private readonly ConsoleSettings _settings;
        private readonly Dictionary<string, AgentRow> _rows =
            new Dictionary<string, AgentRow>(StringComparer.OrdinalIgnoreCase);
        private readonly List<IPAddress> _localAddresses;

        private DataGridView _grid;
        private TextBox _logBox;
        private ToolStrip _toolbar;
        private ToolStripButton _refreshButton;
        private ToolStripButton _blockSelectedButton;
        private ToolStripButton _unblockSelectedButton;
        private ToolStripButton _blockAllButton;
        private ToolStripButton _unblockAllButton;
        private ToolStripButton _settingsButton;
        private StatusStrip _statusStrip;
        private ToolStripStatusLabel _statusLabel;
        private Timer _scanTimer;
        private NotifyIcon _tray;
        private SplitContainer _split;

        private bool _scanning;
        private bool _busy;
        private bool _reallyExit;

        public MainForm()
        {
            _settings = ConsoleSettings.Load();
            _localAddresses = GetLocalAddresses();
            BuildUi();
            BuildTray();

            Shown += async (sender, args) =>
            {
                try
                {
                    _split.SplitterDistance = Math.Max(220, _split.Height - 200);
                }
                catch
                {
                    // keep the default splitter position
                }

                _scanTimer.Interval = _settings.ScanIntervalSeconds * 1000;
                _scanTimer.Start();
                await ScanAsync();
            };

            FormClosing += OnFormClosing;

            if (string.IsNullOrEmpty(_settings.Token))
            {
                Log("Токен доступа не задан. Откройте «Настройки» и укажите токен из пакета установки.");
            }
            else
            {
                Log("NetGuard готов. Токен загружен.");
            }
        }

        private void BuildUi()
        {
            Text = "NetGuard — управление интернетом";
            StartPosition = FormStartPosition.CenterScreen;
            MinimumSize = new Size(860, 480);
            Size = new Size(1040, 640);
            Font = new Font("Segoe UI", 9F);
            Icon = SystemIcons.Shield;

            _toolbar = new ToolStrip
            {
                GripStyle = ToolStripGripStyle.Hidden,
                RenderMode = ToolStripRenderMode.System,
                Padding = new Padding(6, 4, 6, 4),
                Font = new Font("Segoe UI", 9F)
            };

            _refreshButton = CreateButton("Обновить", "Найти компьютеры в локальной сети");
            _blockSelectedButton = CreateButton("Отключить", "Заблокировать интернет на выбранных компьютерах");
            _unblockSelectedButton = CreateButton("Включить", "Разблокировать интернет на выбранных компьютерах");
            _blockAllButton = CreateButton("Отключить всем", "Заблокировать интернет на всех найденных компьютерах");
            _unblockAllButton = CreateButton("Включить всем", "Разблокировать интернет на всех найденных компьютерах");

            var addButton = CreateButton("Добавить ПК", "Добавить IP-адрес компьютера вручную");
            var removeButton = CreateButton("Удалить", "Убрать выбранные компьютеры из списка");
            _settingsButton = CreateButton("Настройки", "Токен и параметры сети");

            _refreshButton.Click += async (sender, args) => await ScanAsync();
            _blockSelectedButton.Click += async (sender, args) => await SendToAsync(GetSelectedRows(), true);
            _unblockSelectedButton.Click += async (sender, args) => await SendToAsync(GetSelectedRows(), false);
            _blockAllButton.Click += async (sender, args) => await SendToAsync(_rows.Values.Where(r => r.Responded), true);
            _unblockAllButton.Click += async (sender, args) => await SendToAsync(_rows.Values.Where(r => r.Responded), false);
            addButton.Click += (sender, args) => AddHost();
            removeButton.Click += (sender, args) => RemoveSelected();
            _settingsButton.Click += (sender, args) => OpenSettings();

            _toolbar.Items.Add(_refreshButton);
            _toolbar.Items.Add(new ToolStripSeparator());
            _toolbar.Items.Add(_blockSelectedButton);
            _toolbar.Items.Add(_unblockSelectedButton);
            _toolbar.Items.Add(new ToolStripSeparator());
            _toolbar.Items.Add(_blockAllButton);
            _toolbar.Items.Add(_unblockAllButton);
            _toolbar.Items.Add(new ToolStripSeparator());
            _toolbar.Items.Add(addButton);
            _toolbar.Items.Add(removeButton);
            _toolbar.Items.Add(new ToolStripSeparator());
            _toolbar.Items.Add(_settingsButton);

            _grid = new DataGridView
            {
                Dock = DockStyle.Fill,
                AllowUserToAddRows = false,
                AllowUserToDeleteRows = false,
                AllowUserToResizeRows = false,
                AutoSizeColumnsMode = DataGridViewAutoSizeColumnsMode.Fill,
                BackgroundColor = Color.White,
                BorderStyle = BorderStyle.None,
                CellBorderStyle = DataGridViewCellBorderStyle.SingleHorizontal,
                ColumnHeadersHeight = 34,
                EnableHeadersVisualStyles = false,
                MultiSelect = true,
                ReadOnly = true,
                RowHeadersVisible = false,
                SelectionMode = DataGridViewSelectionMode.FullRowSelect,
                RowTemplate = { Height = 30 }
            };

            _grid.ColumnHeadersDefaultCellStyle.BackColor = Color.FromArgb(245, 247, 250);
            _grid.ColumnHeadersDefaultCellStyle.SelectionBackColor = Color.FromArgb(245, 247, 250);
            _grid.ColumnHeadersDefaultCellStyle.SelectionForeColor = Color.Black;
            _grid.ColumnHeadersDefaultCellStyle.Font = new Font("Segoe UI", 9F, FontStyle.Bold);
            _grid.ColumnHeadersDefaultCellStyle.Padding = new Padding(4, 0, 4, 0);
            _grid.DefaultCellStyle.Font = new Font("Segoe UI", 9F);
            _grid.DefaultCellStyle.Padding = new Padding(4, 0, 4, 0);
            _grid.DefaultCellStyle.SelectionBackColor = Color.FromArgb(210, 230, 250);
            _grid.DefaultCellStyle.SelectionForeColor = Color.Black;

            _grid.Columns.Add(MakeColumn("host", "Компьютер", 190));
            _grid.Columns.Add(MakeColumn("ip", "IP-адрес", 120));
            _grid.Columns.Add(MakeColumn("state", "Состояние", 210));
            _grid.Columns.Add(MakeColumn("since", "Заблокирован с", 130));
            _grid.Columns.Add(MakeColumn("until", "До", 130));
            _grid.Columns.Add(MakeColumn("version", "Версия", 70));
            _grid.ColumnHeadersDefaultCellStyle.WrapMode = DataGridViewTriState.False;

            _grid.CellDoubleClick += async (sender, args) =>
            {
                if (args.RowIndex < 0)
                {
                    return;
                }

                AgentRow row = _grid.Rows[args.RowIndex].Tag as AgentRow;
                if (row == null)
                {
                    return;
                }

                await SendToAsync(new[] { row }, !row.Blocked);
            };

            _logBox = new TextBox
            {
                Dock = DockStyle.Fill,
                Multiline = true,
                ReadOnly = true,
                ScrollBars = ScrollBars.Vertical,
                BackColor = Color.FromArgb(250, 250, 250),
                BorderStyle = BorderStyle.None,
                Font = new Font("Consolas", 9F)
            };

            _split = new SplitContainer
            {
                Dock = DockStyle.Fill,
                Orientation = Orientation.Horizontal,
                SplitterWidth = 6,
                FixedPanel = FixedPanel.Panel2
            };

            _split.Panel1.Controls.Add(_grid);
            _split.Panel2.Controls.Add(_logBox);
            _split.Panel2.Padding = new Padding(6, 0, 6, 6);
            _split.Panel1.Padding = new Padding(6);

            _statusStrip = new StatusStrip
            {
                SizingGrip = false,
                Font = new Font("Segoe UI", 9F)
            };
            _statusLabel = new ToolStripStatusLabel("Поиск компьютеров…");
            _statusStrip.Items.Add(_statusLabel);

            _scanTimer = new Timer { Interval = 5000 };
            _scanTimer.Tick += async (sender, args) => await ScanAsync();

            Controls.Add(_split);
            Controls.Add(_toolbar);
            Controls.Add(_statusStrip);
        }

        private static DataGridViewTextBoxColumn MakeColumn(string name, string header, int fillWeight)
        {
            return new DataGridViewTextBoxColumn
            {
                Name = name,
                HeaderText = header,
                FillWeight = fillWeight,
                SortMode = DataGridViewColumnSortMode.NotSortable,
                ReadOnly = true
            };
        }

        private static ToolStripButton CreateButton(string text, string toolTip)
        {
            return new ToolStripButton(text)
            {
                DisplayStyle = ToolStripItemDisplayStyle.Text,
                ToolTipText = toolTip,
                AutoSize = true,
                Margin = new Padding(2, 1, 2, 1)
            };
        }

        private void BuildTray()
        {
            _tray = new NotifyIcon
            {
                Icon = SystemIcons.Shield,
                Text = "NetGuard — управление интернетом",
                Visible = true
            };

            var menu = new ContextMenuStrip();
            menu.Items.Add("Открыть", null, (sender, args) => RestoreFromTray());
            menu.Items.Add(new ToolStripSeparator());
            menu.Items.Add("Отключить интернет всем", null, async (sender, args) => await SendToAsync(_rows.Values.Where(r => r.Responded), true));
            menu.Items.Add("Включить интернет всем", null, async (sender, args) => await SendToAsync(_rows.Values.Where(r => r.Responded), false));
            menu.Items.Add(new ToolStripSeparator());
            menu.Items.Add("Выход", null, (sender, args) => ExitApplication());

            _tray.ContextMenuStrip = menu;
            _tray.DoubleClick += (sender, args) => RestoreFromTray();
        }

        private async System.Threading.Tasks.Task ScanAsync()
        {
            if (_scanning)
            {
                return;
            }

            _scanning = true;
            _refreshButton.Enabled = false;

            try
            {
                var known = new List<string>(_settings.KnownHosts);
                foreach (AgentRow row in _rows.Values)
                {
                    if (!known.Contains(row.Ip))
                    {
                        known.Add(row.Ip);
                    }
                }

                int discoveryPort = _settings.DiscoveryPort;
                List<DiscoveryResult> results = await System.Threading.Tasks.Task.Run(
                    () => DiscoveryClient.Scan(discoveryPort, 1400, known));

                MergeResults(results);
            }
            catch (Exception exception)
            {
                Log("Ошибка поиска: " + exception.Message);
            }
            finally
            {
                _scanning = false;
                _refreshButton.Enabled = true;
                UpdateStatus();
            }
        }

        private void MergeResults(List<DiscoveryResult> results)
        {
            var answered = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (DiscoveryResult result in results)
            {
                answered.Add(result.Address.ToString());
            }

            results = Deduplicate(results);

            var chosen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (DiscoveryResult result in results)
            {
                chosen.Add(result.Address.ToString());
            }

            var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            bool knownChanged = false;

            // Drop addresses which answered but belong to a host that is
            // already represented by another (better) address.
            foreach (string ip in answered)
            {
                if (chosen.Contains(ip))
                {
                    continue;
                }

                _rows.Remove(ip);
                if (_settings.KnownHosts.Remove(ip))
                {
                    knownChanged = true;
                }
            }

            foreach (DiscoveryResult result in results)
            {
                string ip = result.Address.ToString();
                seen.Add(ip);

                AgentRow row;
                if (!_rows.TryGetValue(ip, out row))
                {
                    row = new AgentRow { Ip = ip };
                    _rows[ip] = row;
                }

                row.Host = string.IsNullOrEmpty(result.Status.Host) ? ip : result.Status.Host;
                row.Blocked = result.Status.Blocked;
                row.Since = result.Status.Since;
                row.Until = result.Status.Until;
                row.Version = result.Status.Version;
                row.DryRun = result.Status.DryRun;
                row.LastSeen = result.LastSeen;
                row.Responded = true;
                row.Missed = 0;

                if (!_settings.KnownHosts.Contains(ip))
                {
                    _settings.KnownHosts.Add(ip);
                    knownChanged = true;
                }
            }

            // A computer may answer from several network interfaces; keep only
            // one row per host name and forget stale addresses of that host.
            foreach (DiscoveryResult result in results)
            {
                string host = result.Status.Host;
                if (string.IsNullOrEmpty(host))
                {
                    continue;
                }

                string currentIp = result.Address.ToString();
                foreach (AgentRow stale in _rows.Values
                             .Where(r => r.Ip != currentIp && string.Equals(r.Host, host, StringComparison.OrdinalIgnoreCase))
                             .ToList())
                {
                    _rows.Remove(stale.Ip);
                    if (_settings.KnownHosts.Remove(stale.Ip))
                    {
                        knownChanged = true;
                    }
                }
            }

            foreach (AgentRow row in _rows.Values)
            {
                if (!seen.Contains(row.Ip))
                {
                    row.Missed++;
                    if (row.Missed >= 3)
                    {
                        row.Responded = false;
                    }
                }
            }

            foreach (string host in _settings.KnownHosts)
            {
                IPAddress address;
                if (!IPAddress.TryParse((host ?? string.Empty).Trim(), out address))
                {
                    continue;
                }

                string ip = address.ToString();
                if (!_rows.ContainsKey(ip))
                {
                    _rows[ip] = new AgentRow
                    {
                        Ip = ip,
                        Host = ip,
                        Responded = false,
                        Missed = 3
                    };
                }
            }

            if (knownChanged)
            {
                _settings.Save();
            }

            RebuildGrid();
        }

        private List<DiscoveryResult> Deduplicate(List<DiscoveryResult> results)
        {
            var best = new Dictionary<string, DiscoveryResult>(StringComparer.OrdinalIgnoreCase);

            foreach (DiscoveryResult result in results)
            {
                string key = string.IsNullOrEmpty(result.Status.Host)
                    ? result.Address.ToString()
                    : result.Status.Host;

                DiscoveryResult existing;
                if (!best.TryGetValue(key, out existing) ||
                    AddressScore(result.Address) > AddressScore(existing.Address))
                {
                    best[key] = result;
                }
            }

            return new List<DiscoveryResult>(best.Values);
        }

        private int AddressScore(IPAddress address)
        {
            byte[] bytes = address.GetAddressBytes();
            if (bytes.Length != 4)
            {
                return 0;
            }

            foreach (IPAddress local in _localAddresses)
            {
                byte[] localBytes = local.GetAddressBytes();
                if (localBytes.Length == 4 &&
                    localBytes[0] == bytes[0] &&
                    localBytes[1] == bytes[1] &&
                    localBytes[2] == bytes[2])
                {
                    return 3;
                }
            }

            if (bytes[0] == 10 ||
                (bytes[0] == 192 && bytes[1] == 168) ||
                (bytes[0] == 172 && bytes[1] >= 16 && bytes[1] <= 31) ||
                bytes[0] == 127)
            {
                return 2;
            }

            return 1;
        }

        private static List<IPAddress> GetLocalAddresses()
        {
            var result = new List<IPAddress>();

            try
            {
                foreach (NetworkInterface networkInterface in NetworkInterface.GetAllNetworkInterfaces())
                {
                    if (networkInterface.OperationalStatus != OperationalStatus.Up)
                    {
                        continue;
                    }

                    foreach (UnicastIPAddressInformation unicast in networkInterface.GetIPProperties().UnicastAddresses)
                    {
                        if (unicast.Address.AddressFamily == AddressFamily.InterNetwork)
                        {
                            result.Add(unicast.Address);
                        }
                    }
                }
            }
            catch
            {
                // best effort
            }

            return result;
        }

        private void RebuildGrid()
        {
            var selected = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (DataGridViewRow row in _grid.SelectedRows)
            {
                AgentRow agent = row.Tag as AgentRow;
                if (agent != null)
                {
                    selected.Add(agent.Ip);
                }
            }

            _grid.SuspendLayout();
            _grid.Rows.Clear();

            foreach (AgentRow agent in _rows.Values
                         .OrderBy(r => r.Host, StringComparer.CurrentCultureIgnoreCase)
                         .ThenBy(r => r.Ip, StringComparer.OrdinalIgnoreCase))
            {
                int index = _grid.Rows.Add(
                    string.IsNullOrEmpty(agent.Host) ? agent.Ip : agent.Host,
                    agent.Ip,
                    StateText(agent),
                    agent.Since.HasValue ? agent.Since.Value.ToString("dd.MM HH:mm") : string.Empty,
                    agent.Until.HasValue ? agent.Until.Value.ToString("dd.MM HH:mm") : string.Empty,
                    agent.Version ?? string.Empty);

                DataGridViewRow row = _grid.Rows[index];
                row.Tag = agent;

                if (!agent.Responded)
                {
                    row.DefaultCellStyle.BackColor = Color.FromArgb(240, 240, 240);
                    row.DefaultCellStyle.ForeColor = Color.Gray;
                }
                else if (agent.Blocked)
                {
                    row.DefaultCellStyle.BackColor = Color.FromArgb(255, 236, 236);
                    row.DefaultCellStyle.ForeColor = Color.FromArgb(140, 20, 20);
                }
                else
                {
                    row.DefaultCellStyle.BackColor = Color.FromArgb(236, 250, 236);
                    row.DefaultCellStyle.ForeColor = Color.FromArgb(20, 100, 20);
                }

                if (selected.Contains(agent.Ip))
                {
                    row.Selected = true;
                }
            }

            _grid.ResumeLayout();
        }

        private static string StateText(AgentRow row)
        {
            if (!row.Responded)
            {
                return "нет ответа";
            }

            string text = row.Blocked ? "интернет отключён" : "интернет доступен";
            if (row.DryRun)
            {
                text += " (тест)";
            }

            return text;
        }

        private List<AgentRow> GetSelectedRows()
        {
            var result = new List<AgentRow>();
            foreach (DataGridViewRow row in _grid.SelectedRows)
            {
                AgentRow agent = row.Tag as AgentRow;
                if (agent != null)
                {
                    result.Add(agent);
                }
            }

            return result;
        }

        private async System.Threading.Tasks.Task SendToAsync(IEnumerable<AgentRow> rows, bool block)
        {
            if (_busy)
            {
                return;
            }

            List<AgentRow> targets = rows.ToList();
            if (targets.Count == 0)
            {
                MessageBox.Show(this, "Сначала выберите компьютеры в таблице.", "NetGuard",
                    MessageBoxButtons.OK, MessageBoxIcon.Information);
                return;
            }

            if (string.IsNullOrEmpty(_settings.Token))
            {
                MessageBox.Show(this, "Не задан токен доступа. Откройте «Настройки» и укажите токен из пакета установки.",
                    "NetGuard", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                OpenSettings();
                if (string.IsNullOrEmpty(_settings.Token))
                {
                    return;
                }
            }

            _busy = true;
            SetBusy(true);

            int succeeded = 0;
            int failed = 0;

            foreach (AgentRow target in targets)
            {
                string command = block ? "BLOCK 0" : "UNBLOCK";
                try
                {
                    string response = await ControlClient.SendAsync(
                        target.Ip, _settings.ControlPort, command, _settings.Token);

                    if (response != null &&
                        response.StartsWith(Protocol.OkPrefix, StringComparison.OrdinalIgnoreCase))
                    {
                        succeeded++;
                        Log(target.Ip + " (" + target.Host + "): " +
                            (block ? "интернет отключён" : "интернет включён"));
                    }
                    else
                    {
                        failed++;
                        Log(target.Ip + " (" + target.Host + "): ошибка — " + (response ?? "нет ответа"));
                    }
                }
                catch (Exception exception)
                {
                    failed++;
                    Log(target.Ip + " (" + target.Host + "): " + exception.Message);
                }
            }

            _busy = false;
            SetBusy(false);

            Log(string.Format("Готово: успешно {0}, ошибок {1}", succeeded, failed));
            await ScanAsync();
        }

        private void SetBusy(bool busy)
        {
            _toolbar.Enabled = !busy;
            Cursor = busy ? Cursors.WaitCursor : Cursors.Default;
        }

        private void AddHost()
        {
            string value = Interaction.InputBox(
                "Введите IP-адрес компьютера (например, 192.168.1.20):",
                "Добавить компьютер",
                string.Empty);

            if (string.IsNullOrWhiteSpace(value))
            {
                return;
            }

            IPAddress address;
            if (!IPAddress.TryParse(value.Trim(), out address))
            {
                MessageBox.Show(this, "Некорректный IP-адрес.", "NetGuard",
                    MessageBoxButtons.OK, MessageBoxIcon.Warning);
                return;
            }

            string ip = address.ToString();
            if (!_settings.KnownHosts.Contains(ip))
            {
                _settings.KnownHosts.Add(ip);
                _settings.Save();
            }

            if (!_rows.ContainsKey(ip))
            {
                _rows[ip] = new AgentRow { Ip = ip, Host = ip, Responded = false, Missed = 3 };
            }

            RebuildGrid();
            _ = ScanAsync();
        }

        private void RemoveSelected()
        {
            List<AgentRow> selected = GetSelectedRows();
            if (selected.Count == 0)
            {
                return;
            }

            if (MessageBox.Show(this, "Убрать выбранные компьютеры из списка?", "NetGuard",
                    MessageBoxButtons.YesNo, MessageBoxIcon.Question) != DialogResult.Yes)
            {
                return;
            }

            foreach (AgentRow agent in selected)
            {
                _settings.KnownHosts.Remove(agent.Ip);
                _rows.Remove(agent.Ip);
            }

            _settings.Save();
            RebuildGrid();
            UpdateStatus();
        }

        private void OpenSettings()
        {
            using (var form = new SettingsForm(_settings.Clone()))
            {
                if (form.ShowDialog(this) == DialogResult.OK)
                {
                    _settings.CopyFrom(form.Settings);
                    _settings.Save();
                    _scanTimer.Interval = _settings.ScanIntervalSeconds * 1000;
                    Log("Настройки сохранены.");
                }
            }
        }

        private void RestoreFromTray()
        {
            Show();
            ShowInTaskbar = true;
            WindowState = FormWindowState.Normal;
            Activate();
        }

        private void ExitApplication()
        {
            _reallyExit = true;
            Close();
        }

        private void OnFormClosing(object sender, FormClosingEventArgs args)
        {
            if (args.CloseReason == CloseReason.WindowsShutDown ||
                args.CloseReason == CloseReason.TaskManagerClosing)
            {
                _reallyExit = true;
            }

            if (!_reallyExit && _settings.MinimizeToTray)
            {
                args.Cancel = true;
                Hide();
                ShowInTaskbar = false;
                _tray.ShowBalloonTip(1500, "NetGuard", "Консоль свёрнута в трей", ToolTipIcon.Info);
                return;
            }

            _scanTimer.Stop();
            _tray.Visible = false;
            _tray.Dispose();
        }

        private void UpdateStatus()
        {
            int total = _rows.Count;
            int blocked = _rows.Values.Count(r => r.Responded && r.Blocked);
            int offline = _rows.Values.Count(r => !r.Responded);
            _statusLabel.Text = string.Format(
                "Компьютеров: {0}    Заблокировано: {1}    Не отвечают: {2}    Обновлено: {3:HH:mm:ss}",
                total, blocked, offline, DateTime.Now);
        }

        private void Log(string message)
        {
            string line = DateTime.Now.ToString("HH:mm:ss") + "  " + message;
            _logBox.AppendText(line + Environment.NewLine);
        }
    }
}
