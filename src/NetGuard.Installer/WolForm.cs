using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using System.Windows.Forms;

namespace NetGuard.Installer
{
    public sealed class WolForm : Form
    {
        private readonly string _veyonDir;
        private readonly bool _readOnly;
        private DataGridView _grid;
        private TextBox _broadcast;
        private CheckBox _allInterfaces;
        private TextBox _log;
        private Button _resolveButton;
        private Button _saveButton;
        private Button _sendButton;
        private Button _diagnosticsButton;
        private Button _openLogButton;
        private Button _closeButton;
        private string _lastLog;

        public WolForm(string veyonDir, bool readOnly = false)
        {
            _veyonDir = veyonDir ?? string.Empty;
            _readOnly = readOnly;
            AutoScaleMode = AutoScaleMode.None;
            Text = "NetGuard — Wake-on-LAN";
            StartPosition = FormStartPosition.CenterParent;
            MinimumSize = new Size(900, 620);
            Size = new Size(1050, 700);
            Font = new Font("Segoe UI", 9F);
            BuildUi();
            _saveButton.Enabled = !_readOnly;
            LoadComputers();
        }

        private void BuildUi()
        {
            var root = new TableLayoutPanel
            {
                Dock = DockStyle.Fill,
                ColumnCount = 1,
                RowCount = 5,
                Padding = new Padding(10)
            };
            root.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            root.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            root.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
            root.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            root.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            root.RowStyles.Add(new RowStyle(SizeType.Absolute, 150));

            var info = new Label
            {
                AutoSize = false,
                Dock = DockStyle.Fill,
                Height = 42,
                Text = "Veyon отправляет Magic Packet только на MAC-адрес из каталога. Если MAC пустой, компьютер не разбудить. " +
                       "Включите ученические ПК, нажмите «Найти MAC (ARP)» и обязательно «Сохранить MAC в Veyon». " +
                       "Кнопка «Отправить» шлёт пакет выбранным строкам (или всем строкам с MAC, если ничего не выбрано).",
                Margin = new Padding(0, 0, 0, 8)
            };
            root.Controls.Add(info, 0, 0);

            _grid = new DataGridView
            {
                Dock = DockStyle.Fill,
                AllowUserToAddRows = false,
                AllowUserToDeleteRows = false,
                AllowUserToResizeRows = false,
                MultiSelect = true,
                SelectionMode = DataGridViewSelectionMode.FullRowSelect,
                EditMode = DataGridViewEditMode.EditOnKeystrokeOrF2,
                AutoSizeColumnsMode = DataGridViewAutoSizeColumnsMode.Fill,
                RowHeadersVisible = false
            };
            _grid.Columns.Add(new DataGridViewTextBoxColumn { HeaderText = "Место", ReadOnly = true });
            _grid.Columns.Add(new DataGridViewTextBoxColumn { HeaderText = "Имя", ReadOnly = true });
            _grid.Columns.Add(new DataGridViewTextBoxColumn { HeaderText = "IP", ReadOnly = true });
            _grid.Columns.Add(new DataGridViewTextBoxColumn { HeaderText = "MAC", ReadOnly = false });
            _grid.Columns.Add(new DataGridViewTextBoxColumn { HeaderText = "Статус", ReadOnly = true });
            _grid.Columns[3].FillWeight = 160;
            _grid.CellEndEdit += (sender, args) =>
            {
                if (args.RowIndex >= 0 && _grid.Rows[args.RowIndex].Tag is NetworkComputer computer)
                {
                    computer.MacAddress = Convert.ToString(_grid.Rows[args.RowIndex].Cells[3].Value).Trim();
                    _grid.Rows[args.RowIndex].Cells[4].Value = string.IsNullOrEmpty(computer.MacAddress)
                        ? "MAC не задан"
                        : "MAC задан";
                }
            };
            root.Controls.Add(_grid, 0, 1);

            var options = new FlowLayoutPanel
            {
                Dock = DockStyle.Fill,
                AutoSize = true,
                WrapContents = false,
                Padding = new Padding(0, 6, 0, 6)
            };
            options.Controls.Add(new Label
            {
                Text = "Broadcast:",
                AutoSize = true,
                Margin = new Padding(0, 6, 6, 0)
            });
            _broadcast = new TextBox
            {
                Text = "255.255.255.255",
                Width = 160,
                Margin = new Padding(0, 3, 14, 0)
            };
            options.Controls.Add(_broadcast);
            _allInterfaces = new CheckBox
            {
                Text = "также broadcast всех интерфейсов",
                Checked = true,
                AutoSize = true,
                Margin = new Padding(0, 5, 0, 0)
            };
            options.Controls.Add(_allInterfaces);
            root.Controls.Add(options, 0, 2);

            var buttons = new FlowLayoutPanel
            {
                Dock = DockStyle.Fill,
                FlowDirection = FlowDirection.RightToLeft,
                AutoSize = true,
                Padding = new Padding(0, 4, 0, 8)
            };
            _closeButton = new Button { Text = "Закрыть", Width = 90, Height = 32 };
            _closeButton.Click += (sender, args) => Close();
            buttons.Controls.Add(_closeButton);

            _openLogButton = new Button { Text = "Открыть лог", Width = 110, Height = 32, Enabled = false };
            _openLogButton.Click += (sender, args) => OpenLog();
            buttons.Controls.Add(_openLogButton);

            _diagnosticsButton = new Button { Text = "Проверить WoL", Width = 130, Height = 32 };
            _diagnosticsButton.Click += async (sender, args) => await RunDiagnosticsAsync();
            buttons.Controls.Add(_diagnosticsButton);

            _sendButton = new Button { Text = "Отправить выбранным / всем", Width = 210, Height = 32 };
            _sendButton.Click += (sender, args) => SendMagicPacket();
            buttons.Controls.Add(_sendButton);

            _saveButton = new Button { Text = "Сохранить MAC в Veyon", Width = 190, Height = 32 };
            _saveButton.Click += async (sender, args) => await SaveMacsAsync();
            buttons.Controls.Add(_saveButton);

            _resolveButton = new Button { Text = "Найти MAC (ARP)", Width = 150, Height = 32 };
            _resolveButton.Click += async (sender, args) => await ResolveMacsAsync();
            buttons.Controls.Add(_resolveButton);

            root.Controls.Add(buttons, 0, 3);

            _log = new TextBox
            {
                Dock = DockStyle.Fill,
                Multiline = true,
                ReadOnly = true,
                ScrollBars = ScrollBars.Vertical,
                Font = new Font("Consolas", 9F),
                BackColor = Color.FromArgb(250, 250, 250),
                BorderStyle = BorderStyle.FixedSingle,
                MaxLength = 0
            };
            root.Controls.Add(_log, 0, 4);
            Controls.Add(root);
        }

        private void LoadComputers()
        {
            try
            {
                _grid.Rows.Clear();
                var computers = VeyonNetworkObjects.Load(_veyonDir, AppendLog);
                if (VeyonNetworkObjects.IsBuiltinDirectoryActive(_veyonDir) == false)
                {
                    AppendLog("Внимание: активный каталог Veyon — не BuiltinDirectory. Изменения MAC в BuiltinDirectory могут не использоваться.");
                }

                foreach (var computer in computers)
                {
                    var rowIndex = _grid.Rows.Add(
                        computer.Location,
                        computer.Name,
                        computer.HostAddress,
                        computer.MacAddress,
                        string.IsNullOrEmpty(computer.MacAddress) ? "MAC не задан" : "MAC задан");
                    _grid.Rows[rowIndex].Tag = computer;
                }

                AppendLog("Компьютеров Veyon: " + computers.Count +
                          "; без MAC: " + computers.Count(computer => string.IsNullOrEmpty(computer.MacAddress)) + ".");
                _grid.ClearSelection();
            }
            catch (Exception exception)
            {
                AppendLog("Не удалось загрузить компьютеры Veyon: " + exception.Message);
            }
        }

        private async Task ResolveMacsAsync()
        {
            var rows = _grid.SelectedRows.Cast<DataGridViewRow>().ToList();
            if (rows.Count == 0)
            {
                rows = _grid.Rows.Cast<DataGridViewRow>()
                    .Where(row => string.IsNullOrEmpty(Convert.ToString(row.Cells[3].Value)) ||
                                  Convert.ToString(row.Cells[3].Value) == "MAC не задан")
                    .ToList();
            }

            if (rows.Count == 0)
            {
                MessageBox.Show(this, "Нет строк с пустым MAC. Выделите нужные ПК или очистите MAC.",
                    "NetGuard — WoL", MessageBoxButtons.OK, MessageBoxIcon.Information);
                return;
            }

            var targets = rows
                .Select(row => new { Index = row.Index, Host = Convert.ToString(row.Cells[2].Value) })
                .ToList();
            SetBusy(true);
            AppendLog("Опрашиваю " + targets.Count + " ПК через ARP...");
            try
            {
                var resolved = await Task.Run(() => targets
                    .Select(target => new { target.Index, Mac = WolSender.ResolveMac(target.Host) })
                    .ToList());

                var found = 0;
                foreach (var item in resolved)
                {
                    if (string.IsNullOrEmpty(item.Mac))
                    {
                        _grid.Rows[item.Index].Cells[4].Value = "ARP: нет ответа";
                        continue;
                    }

                    _grid.Rows[item.Index].Cells[3].Value = item.Mac;
                    _grid.Rows[item.Index].Cells[4].Value = "MAC найден";
                    if (_grid.Rows[item.Index].Tag is NetworkComputer computer)
                    {
                        computer.MacAddress = item.Mac;
                    }

                    found++;
                }

                AppendLog("ARP: найдено MAC " + found + " из " + targets.Count + ".");
            }
            finally
            {
                SetBusy(false);
            }
        }

        private async Task SaveMacsAsync()
        {
            var computers = new List<NetworkComputer>();
            foreach (DataGridViewRow row in _grid.Rows)
            {
                if (row.Tag is NetworkComputer computer == false)
                {
                    continue;
                }

                var mac = Convert.ToString(row.Cells[3].Value).Trim();
                if (string.IsNullOrEmpty(mac) || mac == "MAC не задан")
                {
                    continue;
                }

                computer.MacAddress = mac;
                computers.Add(computer);
            }

            if (computers.Count == 0)
            {
                MessageBox.Show(this, "Нет MAC-адресов для сохранения. Сначала нажмите «Найти MAC (ARP)» или впишите MAC вручную.",
                    "NetGuard — WoL", MessageBoxButtons.OK, MessageBoxIcon.Information);
                return;
            }

            var answer = MessageBox.Show(this,
                "Сохранить MAC в Veyon?\r\n\r\nБудут закрыты Veyon Master и Configurator. " +
                "После сохранения откройте Veyon Master заново. Автоматически создаётся резервная копия конфигурации.",
                "NetGuard — WoL", MessageBoxButtons.YesNo, MessageBoxIcon.Question);
            if (answer != DialogResult.Yes)
            {
                return;
            }

            SetBusy(true);
            try
            {
                var count = await Task.Run(() => VeyonNetworkObjects.SaveMacAddresses(_veyonDir, computers, AppendLog));
                AppendLog("Сохранено MAC: " + count + ".");
                LoadComputers();
                MessageBox.Show(this,
                    "MAC сохранены в Veyon.\r\n\r\nПерезапустите Veyon Master, чтобы он загрузил новый каталог.",
                    "NetGuard — WoL", MessageBoxButtons.OK, MessageBoxIcon.Information);
            }
            catch (Exception exception)
            {
                AppendLog("ОШИБКА сохранения MAC: " + exception.Message);
                MessageBox.Show(this, "Не удалось сохранить MAC:\r\n" + exception.Message,
                    "NetGuard — WoL", MessageBoxButtons.OK, MessageBoxIcon.Error);
            }
            finally
            {
                SetBusy(false);
            }
        }

        private void SendMagicPacket()
        {
            var rows = _grid.SelectedRows.Cast<DataGridViewRow>().ToList();
            if (rows.Count == 0)
            {
                rows = _grid.Rows.Cast<DataGridViewRow>()
                    .Where(row => string.IsNullOrEmpty(Convert.ToString(row.Cells[3].Value).Trim()) == false)
                    .ToList();
            }

            var targets = rows
                .Select(row => new
                {
                    Mac = Convert.ToString(row.Cells[3].Value).Trim(),
                    Name = Convert.ToString(row.Cells[1].Value)
                })
                .Where(target => string.IsNullOrEmpty(target.Mac) == false)
                .ToList();

            if (targets.Count == 0)
            {
                MessageBox.Show(this, "У выбранных ПК не заполнен MAC.", "NetGuard — WoL",
                    MessageBoxButtons.OK, MessageBoxIcon.Warning);
                return;
            }

            try
            {
                var sent = 0;
                var sentComputers = 0;
                foreach (var target in targets)
                {
                    var packets = WolSender.Send(target.Mac, _broadcast.Text, _allInterfaces.Checked, AppendLog);
                    sent += packets;
                    if (packets > 0)
                    {
                        sentComputers++;
                    }
                }

                AppendLog("Magic Packet: ПК " + sentComputers + " из " + targets.Count + ", адресов " + sent + ".");
                MessageBox.Show(this,
                    "Magic Packet отправлен: ПК " + sentComputers + " из " + targets.Count +
                    ", адресов " + sent + ".\r\n\r\n" +
                    "Учительский ПК и ученик должны быть в одном broadcast-домене. " +
                    "Если ПК не проснулся — проверьте BIOS (ErP/Deep Sleep), Fast Startup и настройки NIC. " +
                    "Для кнопки Veyon Master MAC должен быть сохранён в Veyon.",
                    "NetGuard — WoL", MessageBoxButtons.OK, MessageBoxIcon.Information);
            }
            catch (Exception exception)
            {
                AppendLog("ОШИБКА отправки Magic Packet: " + exception.Message);
                MessageBox.Show(this, "Не удалось отправить Magic Packet:\r\n" + exception.Message,
                    "NetGuard — WoL", MessageBoxButtons.OK, MessageBoxIcon.Error);
            }
        }

        private async Task RunDiagnosticsAsync()
        {
            SetBusy(true);
            try
            {
                var result = await Task.Run(() => Diagnostics.RunWol(_veyonDir));
                _lastLog = result.LogPath;
                _openLogButton.Enabled = string.IsNullOrEmpty(_lastLog) == false;
                AppendLog(result.Report);
                if (string.IsNullOrEmpty(_lastLog) == false)
                {
                    AppendLog("Лог сохранён: " + _lastLog);
                    MessageBox.Show(this, "Проверка WoL завершена.\r\n\r\nЛог сохранён:\r\n" + _lastLog,
                        "NetGuard — WoL", MessageBoxButtons.OK, MessageBoxIcon.Information);
                }
            }
            catch (Exception exception)
            {
                AppendLog("Ошибка проверки WoL: " + exception.Message);
            }
            finally
            {
                SetBusy(false);
            }
        }

        private void OpenLog()
        {
            if (string.IsNullOrEmpty(_lastLog) || File.Exists(_lastLog) == false)
            {
                return;
            }

            try
            {
                System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(_lastLog) { UseShellExecute = true });
            }
            catch (Exception exception)
            {
                MessageBox.Show(this, "Не удалось открыть лог:\r\n" + exception.Message,
                    "NetGuard — WoL", MessageBoxButtons.OK, MessageBoxIcon.Error);
            }
        }

        private void SetBusy(bool busy)
        {
            _grid.Enabled = !busy;
            _broadcast.Enabled = !busy;
            _allInterfaces.Enabled = !busy;
            _resolveButton.Enabled = !busy;
            _saveButton.Enabled = !busy && !_readOnly;
            _sendButton.Enabled = !busy;
            _diagnosticsButton.Enabled = !busy;
            _openLogButton.Enabled = !busy && string.IsNullOrEmpty(_lastLog) == false;
            _closeButton.Enabled = !busy;
            Cursor = busy ? Cursors.WaitCursor : Cursors.Default;
        }

        private void AppendLog(string message)
        {
            if (InvokeRequired)
            {
                BeginInvoke(new Action<string>(AppendLog), message);
                return;
            }

            _log.AppendText(DateTime.Now.ToString("HH:mm:ss") + "  " + message + Environment.NewLine);
            _log.SelectionStart = _log.TextLength;
            _log.ScrollToCaret();
            Application.DoEvents();
        }
    }
}
