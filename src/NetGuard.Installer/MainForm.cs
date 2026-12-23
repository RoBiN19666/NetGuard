using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using System.Windows.Forms;

namespace NetGuard.Installer
{
    public sealed class MainForm : Form
    {
        private readonly bool _preview;
        private TextBox _veyonPath;
        private DataGridView _grid;
        private TextBox _password;
        private TextBox _passwordConfirm;
        private Button _passwordEye;
        private Button _passwordConfirmEye;
        private Button _installButton;
        private Button _uninstallButton;
        private Button _checkButton;
        private Button _openLogButton;
        private Button _wolButton;
        private Button _browseButton;
        private Button _closeButton;
        private TextBox _log;
        private Label _roleLabel;
        private Label _veyonVersionLabel;
        private GroupBox _passwordGroup;
        private string _lastCheckLog;
        private System.Windows.Forms.Timer _versionTimer;

        public MainForm(bool preview)
        {
            _preview = preview;
            AutoScaleMode = AutoScaleMode.None;
            BuildUi();
            LoadPlugins();
        }

        private void BuildUi()
        {
            Text = "NetGuard — установка плагинов Veyon";
            StartPosition = FormStartPosition.CenterScreen;
            MinimumSize = new Size(1000, 700);
            Size = new Size(1050, 740);
            Font = new Font("Segoe UI", 9F);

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
            root.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            root.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            root.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            root.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            root.RowStyles.Add(new RowStyle(SizeType.Absolute, 140));

            var top = new TableLayoutPanel
            {
                Dock = DockStyle.Fill,
                AutoSize = true,
                ColumnCount = 3,
                RowCount = 3
            };
            top.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
            top.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            top.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));

            top.Controls.Add(new Label
            {
                Text = "Папка Veyon:",
                AutoSize = true,
                Anchor = AnchorStyles.Left,
                Margin = new Padding(0, 6, 8, 0)
            }, 0, 0);

            _veyonPath = new TextBox
            {
                Dock = DockStyle.Fill,
                Margin = new Padding(0, 4, 6, 4)
            };
            _veyonPath.TextChanged += (sender, args) =>
            {
                RefreshStatuses();
                if (_versionTimer != null)
                {
                    _versionTimer.Stop();
                    _versionTimer.Start();
                }
            };
            top.Controls.Add(_veyonPath, 1, 0);

            _versionTimer = new System.Windows.Forms.Timer { Interval = 500 };
            _versionTimer.Tick += (sender, args) =>
            {
                _versionTimer.Stop();
                RefreshVersion();
            };

            _browseButton = new Button
            {
                Text = "Обзор...",
                Width = 100,
                Height = 28,
                Anchor = AnchorStyles.Right
            };
            _browseButton.Click += (sender, args) => BrowseVeyon();
            top.Controls.Add(_browseButton, 2, 0);

            _roleLabel = new Label
            {
                AutoSize = true,
                Margin = new Padding(0, 4, 0, 6),
                ForeColor = _preview ? Color.FromArgb(180, 90, 0) : Color.FromArgb(27, 127, 58)
            };
            _roleLabel.Text = _preview
                ? "Режим просмотра: установка и удаление недоступны. Запустите без --preview."
                : "Права администратора есть. Установка и удаление доступны.";
            top.Controls.Add(_roleLabel, 0, 1);
            top.SetColumnSpan(_roleLabel, 3);

            _veyonVersionLabel = new Label
            {
                AutoSize = true,
                Margin = new Padding(0, 0, 0, 6)
            };
            top.Controls.Add(_veyonVersionLabel, 0, 2);
            top.SetColumnSpan(_veyonVersionLabel, 3);
            root.Controls.Add(top, 0, 0);

            _grid = new DataGridView
            {
                Dock = DockStyle.Fill,
                AllowUserToAddRows = false,
                AllowUserToDeleteRows = false,
                AllowUserToResizeRows = false,
                RowHeadersVisible = false,
                SelectionMode = DataGridViewSelectionMode.FullRowSelect,
                MultiSelect = false,
                BackgroundColor = Color.White,
                BorderStyle = BorderStyle.FixedSingle,
                ColumnHeadersHeight = 30,
                RowTemplate = { Height = 30 }
            };
            _grid.Columns.Add(new DataGridViewCheckBoxColumn
            {
                Name = "Selected",
                HeaderText = "",
                Width = 34,
                ReadOnly = false
            });
            _grid.Columns.Add(new DataGridViewTextBoxColumn
            {
                Name = "Plugin",
                HeaderText = "Плагин",
                Width = 190,
                ReadOnly = true
            });
            _grid.Columns.Add(new DataGridViewTextBoxColumn
            {
                Name = "Description",
                HeaderText = "Что делает",
                AutoSizeMode = DataGridViewAutoSizeColumnMode.Fill,
                ReadOnly = true
            });
            _grid.Columns.Add(new DataGridViewTextBoxColumn
            {
                Name = "Status",
                HeaderText = "Состояние",
                Width = 260,
                ReadOnly = true
            });
            _grid.CellValueChanged += (sender, args) => UpdatePasswordGroupState();
            root.Controls.Add(_grid, 0, 1);

            _passwordGroup = new GroupBox
            {
                Text = "Пароль Veyon Master (если выбран плагин пароля)",
                Dock = DockStyle.Fill,
                AutoSize = true,
                Padding = new Padding(10, 6, 10, 8)
            };
            var passwordLayout = new TableLayoutPanel
            {
                Dock = DockStyle.Fill,
                AutoSize = true,
                ColumnCount = 6,
                RowCount = 2
            };
            passwordLayout.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
            passwordLayout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 50));
            passwordLayout.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
            passwordLayout.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
            passwordLayout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 50));
            passwordLayout.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
            passwordLayout.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            passwordLayout.RowStyles.Add(new RowStyle(SizeType.AutoSize));

            passwordLayout.Controls.Add(new Label
            {
                Text = "Новый пароль:",
                AutoSize = true,
                Anchor = AnchorStyles.Left,
                Margin = new Padding(0, 4, 8, 4)
            }, 0, 0);
            _password = new TextBox
            {
                Dock = DockStyle.Fill,
                UseSystemPasswordChar = true,
                Margin = new Padding(0, 2, 12, 2)
            };
            passwordLayout.Controls.Add(_password, 1, 0);

            _passwordEye = new Button
            {
                Text = "👁",
                Width = 32,
                Height = 25,
                FlatStyle = FlatStyle.Flat,
                TabStop = false,
                Margin = new Padding(2, 1, 8, 1)
            };
            _passwordEye.Click += (sender, args) => TogglePassword(_password, _passwordEye);
            passwordLayout.Controls.Add(_passwordEye, 2, 0);

            passwordLayout.Controls.Add(new Label
            {
                Text = "Повтор:",
                AutoSize = true,
                Anchor = AnchorStyles.Left,
                Margin = new Padding(0, 4, 8, 4)
            }, 3, 0);
            _passwordConfirm = new TextBox
            {
                Dock = DockStyle.Fill,
                UseSystemPasswordChar = true,
                Margin = new Padding(0, 2, 0, 2)
            };
            passwordLayout.Controls.Add(_passwordConfirm, 4, 0);

            _passwordConfirmEye = new Button
            {
                Text = "👁",
                Width = 32,
                Height = 25,
                FlatStyle = FlatStyle.Flat,
                TabStop = false,
                Margin = new Padding(2, 1, 0, 1)
            };
            _passwordConfirmEye.Click += (sender, args) => TogglePassword(_passwordConfirm, _passwordConfirmEye);
            passwordLayout.Controls.Add(_passwordConfirmEye, 5, 0);

            var hint = new Label
            {
                Text = "Пустые поля: если пароль уже задан, он сохранится; если пароля нет — защита устанавливается выключенной, задайте пароль в конфигураторе.",
                AutoSize = false,
                Dock = DockStyle.Fill,
                Height = 40,
                ForeColor = Color.FromArgb(100, 100, 100),
                Margin = new Padding(0, 4, 0, 0)
            };
            passwordLayout.Controls.Add(hint, 0, 1);
            passwordLayout.SetColumnSpan(hint, 6);
            _passwordGroup.Controls.Add(passwordLayout);
            root.Controls.Add(_passwordGroup, 0, 2);

            var buttons = new FlowLayoutPanel
            {
                Dock = DockStyle.Fill,
                FlowDirection = FlowDirection.RightToLeft,
                AutoSize = true,
                Padding = new Padding(0, 8, 0, 8)
            };
            _installButton = new Button
            {
                Text = "Установить / обновить отмеченные",
                Width = 245,
                Height = 32
            };
            _installButton.Click += async (sender, args) => await InstallSelectedAsync();
            buttons.Controls.Add(_installButton);

            _uninstallButton = new Button
            {
                Text = "Удалить отмеченные",
                Width = 175,
                Height = 32
            };
            _uninstallButton.Click += async (sender, args) => await UninstallSelectedAsync();
            buttons.Controls.Add(_uninstallButton);

            _checkButton = new Button
            {
                Text = "Проверка NetGuard",
                Width = 160,
                Height = 32
            };
            _checkButton.Click += async (sender, args) => await CheckAsync();
            buttons.Controls.Add(_checkButton);

            _openLogButton = new Button
            {
                Text = "Открыть лог",
                Width = 110,
                Height = 32,
                Enabled = false
            };
            _openLogButton.Click += (sender, args) => OpenLog();
            buttons.Controls.Add(_openLogButton);

            _wolButton = new Button
            {
                Text = "WoL",
                Width = 70,
                Height = 32
            };
            _wolButton.Click += (sender, args) => OpenWol();
            buttons.Controls.Add(_wolButton);

            _closeButton = new Button
            {
                Text = "Закрыть",
                Width = 100,
                Height = 32
            };
            _closeButton.Click += (sender, args) => Close();
            buttons.Controls.Add(_closeButton);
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

            if (_preview)
            {
                _installButton.Enabled = false;
                _uninstallButton.Enabled = false;
            }
        }

        private void LoadPlugins()
        {
            var veyonDir = Installer.FindVeyonDirectory();
            _veyonPath.Text = veyonDir ?? string.Empty;

            _grid.Rows.Clear();
            foreach (var plugin in Installer.Plugins)
            {
                var rowIndex = _grid.Rows.Add(true, plugin.Name, plugin.Description, Installer.GetStatus(veyonDir, plugin));
                _grid.Rows[rowIndex].Tag = plugin;
            }

            UpdatePasswordGroupState();
            RefreshStatuses();
            RefreshVersion();
        }

        private void BrowseVeyon()
        {
            using var dialog = new FolderBrowserDialog
            {
                Description = "Выберите папку установки Veyon (где лежит veyon-core.dll)",
                SelectedPath = _veyonPath.Text
            };
            if (dialog.ShowDialog(this) == DialogResult.OK)
            {
                _veyonPath.Text = dialog.SelectedPath;
                RefreshVersion();
            }
        }

        private void RefreshStatuses()
        {
            if (_grid == null)
            {
                return;
            }

            var veyonDir = _veyonPath.Text.Trim();
            foreach (DataGridViewRow row in _grid.Rows)
            {
                if (row.Tag is PluginInfo plugin)
                {
                    row.Cells["Status"].Value = Installer.GetStatus(veyonDir, plugin);
                }
            }
        }

        private void RefreshVersion()
        {
            if (_veyonVersionLabel == null || _veyonPath == null)
            {
                return;
            }

            try
            {
                var info = Installer.DetectVeyon(_veyonPath.Text.Trim());
                if (info.Found == false)
                {
                    _veyonVersionLabel.Text = "Veyon не найден. Укажите папку установки Veyon.";
                    _veyonVersionLabel.ForeColor = Color.FromArgb(180, 0, 0);
                    return;
                }

                var version = string.IsNullOrEmpty(info.VersionText) ? "версия не определена" : info.VersionText;
                var architecture = info.Is64Bit ? "x64" : "не x64";

                if (info.IsExact)
                {
                    _veyonVersionLabel.Text = "Veyon " + version + " x64 — совместима.";
                    _veyonVersionLabel.ForeColor = Color.FromArgb(27, 127, 58);
                }
                else if (info.IsOlder)
                {
                    _veyonVersionLabel.Text = "Veyon " + version + " (" + architecture +
                                              ") — устарела. Нужна 4.9.7 x64; при установке будет предложено обновить.";
                    _veyonVersionLabel.ForeColor = Color.FromArgb(180, 90, 0);
                }
                else if (info.IsNewer)
                {
                    _veyonVersionLabel.Text = "Veyon " + version + " — новее 4.9.7. Плагин под 4.9.7 с ней несовместим.";
                    _veyonVersionLabel.ForeColor = Color.FromArgb(180, 0, 0);
                }
                else
                {
                    _veyonVersionLabel.Text = "Veyon " + version + " (" + architecture +
                                              ") — требуется версия 4.9.7 x64.";
                    _veyonVersionLabel.ForeColor = Color.FromArgb(180, 0, 0);
                }
            }
            catch (Exception exception)
            {
                _veyonVersionLabel.Text = "Не удалось определить версию Veyon: " + exception.Message;
                _veyonVersionLabel.ForeColor = Color.FromArgb(180, 0, 0);
            }
        }

        private async Task<bool> EnsureVeyonCompatibleAsync(string veyonDir)
        {
            var info = Installer.DetectVeyon(veyonDir);
            RefreshVersion();

            if (info.IsExact)
            {
                return true;
            }

            if (info.Found == false)
            {
                MessageBox.Show(this, "Veyon не найден в выбранной папке.", "NetGuard",
                    MessageBoxButtons.OK, MessageBoxIcon.Warning);
                return false;
            }

            if (info.IsNewer)
            {
                MessageBox.Show(this,
                    "Установлен Veyon " + info.VersionText + ". Он новее 4.9.7.\r\n\r\n" +
                    "NetGuard собран под Veyon 4.9.7 и с более новыми версиями несовместим. " +
                    "Нужна отдельная сборка плагина под вашу версию Veyon или установка Veyon 4.9.7 x64.",
                    "NetGuard", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                return false;
            }

            if (info.IsOlder)
            {
                var architecture = info.Is64Bit ? "x64" : "x86";
                var answer = MessageBox.Show(this,
                    "Установлен Veyon " + info.VersionText + " (" + architecture + ").\r\n\r\n" +
                    "Для работы NetGuard нужна Veyon 4.9.7 x64. Обновить Veyon сейчас? " +
                    "Будут закрыты Veyon Master, Configurator и служба; плагины будут установлены после обновления.",
                    "NetGuard — обновление Veyon", MessageBoxButtons.YesNo, MessageBoxIcon.Question);
                if (answer != DialogResult.Yes)
                {
                    AppendLog("Установка отменена: Veyon " + info.VersionText + " не обновлён.");
                    return false;
                }

                SetBusy(true);
                try
                {
                    await Task.Run(() => Installer.UpdateVeyon(veyonDir, AppendLog));
                }
                catch (Exception exception)
                {
                    AppendLog("ОШИБКА обновления Veyon: " + exception.Message);
                    MessageBox.Show(this, "Не удалось обновить Veyon:\r\n" + exception.Message,
                        "NetGuard", MessageBoxButtons.OK, MessageBoxIcon.Error);
                    return false;
                }
                finally
                {
                    SetBusy(false);
                }

                var updated = Installer.DetectVeyon(veyonDir);
                RefreshVersion();
                if (updated.IsExact == false)
                {
                    MessageBox.Show(this,
                        "После обновления Veyon не стала 4.9.7 x64. Установка плагинов остановлена.\r\n\r\n" +
                        "Запустите проверку NetGuard и пришлите лог.",
                        "NetGuard", MessageBoxButtons.OK, MessageBoxIcon.Error);
                    return false;
                }

                return true;
            }

            MessageBox.Show(this,
                "Не удалось определить версию Veyon. Для работы NetGuard нужна Veyon 4.9.7 x64.\r\n\r\n" +
                "Установите Veyon 4.9.7 x64 или пришлите лог проверки NetGuard.",
                "NetGuard", MessageBoxButtons.OK, MessageBoxIcon.Warning);
            return false;
        }

        private void UpdatePasswordGroupState()
        {
            if (_passwordGroup == null || _grid == null)
            {
                return;
            }

            var masterSelected = GetSelected().Any(p => p.Kind == PluginKind.MasterLock);
            _password.Enabled = masterSelected;
            _passwordConfirm.Enabled = masterSelected;
            _passwordEye.Enabled = masterSelected;
            _passwordConfirmEye.Enabled = masterSelected;
        }

        private List<PluginInfo> GetSelected()
        {
            var selected = new List<PluginInfo>();
            _grid.EndEdit();
            foreach (DataGridViewRow row in _grid.Rows)
            {
                if (row.Tag is PluginInfo plugin &&
                    row.Cells["Selected"].Value is bool isSelected &&
                    isSelected)
                {
                    selected.Add(plugin);
                }
            }

            return selected;
        }

        private async System.Threading.Tasks.Task InstallSelectedAsync()
        {
            var selected = GetSelected();
            if (selected.Count == 0)
            {
                MessageBox.Show(this, "Отметьте хотя бы один плагин.", "NetGuard",
                    MessageBoxButtons.OK, MessageBoxIcon.Information);
                return;
            }

            var veyonDir = _veyonPath.Text.Trim();
            if (!IsVeyonDirectory(veyonDir))
            {
                MessageBox.Show(this, "Укажите папку Veyon, где есть veyon-core.dll и папка plugins.", "NetGuard",
                    MessageBoxButtons.OK, MessageBoxIcon.Warning);
                return;
            }

            var password = _password.Text;
            var passwordConfirm = _passwordConfirm.Text;
            if (selected.Any(p => p.Kind == PluginKind.MasterLock))
            {
                if (!File.Exists(Path.Combine(veyonDir, "veyon-master.exe")))
                {
                    var answer = MessageBox.Show(this,
                        "На этом ПК не найден veyon-master.exe. Плагин пароля нужен только на учительском ПК.\r\n\r\nВсё равно установить?",
                        "NetGuard", MessageBoxButtons.YesNo, MessageBoxIcon.Question);
                    if (answer != DialogResult.Yes)
                    {
                        return;
                    }
                }

                if (!string.IsNullOrEmpty(password) || !string.IsNullOrEmpty(passwordConfirm))
                {
                    if (password.Length < 4)
                    {
                        MessageBox.Show(this, "Пароль должен быть не короче 4 символов.", "NetGuard",
                            MessageBoxButtons.OK, MessageBoxIcon.Warning);
                        return;
                    }

                    if (password != passwordConfirm)
                    {
                        MessageBox.Show(this, "Пароли не совпадают.", "NetGuard",
                            MessageBoxButtons.OK, MessageBoxIcon.Warning);
                        return;
                    }
                }
            }

            if (await EnsureVeyonCompatibleAsync(veyonDir) == false)
            {
                return;
            }

            var names = string.Join("\r\n", selected.Select(p => "  • " + p.Name));
            var confirm = MessageBox.Show(this,
                "Установить / обновить выбранные плагины:\r\n\r\n" + names +
                "\r\n\r\nVeyon Master, Configurator и служба будут перезапущены.",
                "NetGuard", MessageBoxButtons.YesNo, MessageBoxIcon.Question);
            if (confirm != DialogResult.Yes)
            {
                return;
            }

            var success = false;
            SetBusy(true);
            try
            {
                await System.Threading.Tasks.Task.Run(() =>
                    Installer.Install(veyonDir, selected, password, AppendLog));
                AppendLog("Установка завершена.");
                success = true;
            }
            catch (Exception exception)
            {
                AppendLog("ОШИБКА: " + exception.Message);
                MessageBox.Show(this, "Ошибка установки:\r\n" + exception.Message, "NetGuard",
                    MessageBoxButtons.OK, MessageBoxIcon.Error);
            }
            finally
            {
                SetBusy(false);
                RefreshStatuses();
                RefreshVersion();
            }

            if (success && !_preview)
            {
                MessageBox.Show(this,
                    "Готово. Перезапустите Veyon Master и Veyon Configurator, чтобы загрузить новые плагины.",
                    "NetGuard", MessageBoxButtons.OK, MessageBoxIcon.Information);
            }
        }

        private async System.Threading.Tasks.Task UninstallSelectedAsync()
        {
            var selected = GetSelected();
            if (selected.Count == 0)
            {
                MessageBox.Show(this, "Отметьте хотя бы один плагин.", "NetGuard",
                    MessageBoxButtons.OK, MessageBoxIcon.Information);
                return;
            }

            var veyonDir = _veyonPath.Text.Trim();
            if (!IsVeyonDirectory(veyonDir))
            {
                MessageBox.Show(this, "Укажите папку Veyon, где есть veyon-core.dll и папка plugins.", "NetGuard",
                    MessageBoxButtons.OK, MessageBoxIcon.Warning);
                return;
            }

            var names = string.Join("\r\n", selected.Select(p => "  • " + p.Name));
            var warning = selected.Any(p => p.Kind == PluginKind.MasterLock)
                ? "\r\n\r\nДля плагина пароля также будет удалён сохранённый пароль."
                : string.Empty;
            var confirm = MessageBox.Show(this,
                "Удалить выбранные плагины:\r\n\r\n" + names + warning +
                "\r\n\r\nVeyon Master, Configurator и служба будут перезапущены.",
                "NetGuard", MessageBoxButtons.YesNo, MessageBoxIcon.Warning);
            if (confirm != DialogResult.Yes)
            {
                return;
            }

            var success = false;
            SetBusy(true);
            try
            {
                await System.Threading.Tasks.Task.Run(() => Installer.Uninstall(veyonDir, selected, AppendLog));
                AppendLog("Удаление завершено.");
                success = true;
            }
            catch (Exception exception)
            {
                AppendLog("ОШИБКА: " + exception.Message);
                MessageBox.Show(this, "Ошибка удаления:\r\n" + exception.Message, "NetGuard",
                    MessageBoxButtons.OK, MessageBoxIcon.Error);
            }
            finally
            {
                SetBusy(false);
                RefreshStatuses();
            }

            if (success)
            {
                MessageBox.Show(this, "Готово. Перезапустите Veyon Master и Veyon Configurator.",
                    "NetGuard", MessageBoxButtons.OK, MessageBoxIcon.Information);
            }
        }

        private static bool IsVeyonDirectory(string path)
        {
            return !string.IsNullOrWhiteSpace(path) &&
                   File.Exists(Path.Combine(path, "veyon-core.dll")) &&
                   Directory.Exists(Path.Combine(path, "plugins"));
        }

        private void SetBusy(bool busy)
        {
            if (_preview)
            {
                _installButton.Enabled = false;
                _uninstallButton.Enabled = false;
                _checkButton.Enabled = !busy;
                _openLogButton.Enabled = !busy && string.IsNullOrEmpty(_lastCheckLog) == false;
                return;
            }

            _installButton.Enabled = !busy;
            _uninstallButton.Enabled = !busy;
            _checkButton.Enabled = !busy;
            _openLogButton.Enabled = !busy && string.IsNullOrEmpty(_lastCheckLog) == false;
            _wolButton.Enabled = !busy;
            _veyonPath.Enabled = !busy;
            _browseButton.Enabled = !busy;
            _grid.Enabled = !busy;
            _password.Enabled = !busy;
            _passwordConfirm.Enabled = !busy;
            _passwordEye.Enabled = !busy;
            _passwordConfirmEye.Enabled = !busy;
            _closeButton.Enabled = !busy;
            Cursor = busy ? Cursors.WaitCursor : Cursors.Default;
            UpdatePasswordGroupState();
        }

        private async Task CheckAsync()
        {
            SetBusy(true);
            AppendLog("Запуск проверки NetGuard...");
            try
            {
                var veyonDir = _veyonPath.Text.Trim();
                var result = await Task.Run(() => Diagnostics.Run(veyonDir));
                _lastCheckLog = result.LogPath;
                _openLogButton.Enabled = string.IsNullOrEmpty(_lastCheckLog) == false;
                AppendLog(result.Report);
                if (string.IsNullOrEmpty(_lastCheckLog) == false)
                {
                    AppendLog("Лог сохранён: " + _lastCheckLog);
                    MessageBox.Show(this,
                        "Проверка завершена.\r\n\r\nЛог сохранён:\r\n" + _lastCheckLog,
                        "NetGuard — проверка", MessageBoxButtons.OK, MessageBoxIcon.Information);
                }
                else
                {
                    AppendLog("Не удалось сохранить лог в файл.");
                }
            }
            catch (Exception exception)
            {
                AppendLog("Ошибка проверки: " + exception.Message);
                MessageBox.Show(this, "Ошибка проверки:\r\n" + exception.Message,
                    "NetGuard — проверка", MessageBoxButtons.OK, MessageBoxIcon.Error);
            }
            finally
            {
                SetBusy(false);
                if (string.IsNullOrEmpty(_lastCheckLog) == false && File.Exists(_lastCheckLog))
                {
                    _openLogButton.Enabled = true;
                }
            }
        }

        private void OpenLog()
        {
            if (string.IsNullOrEmpty(_lastCheckLog) || File.Exists(_lastCheckLog) == false)
            {
                MessageBox.Show(this, "Лог проверки ещё не создан или файл удалён.",
                    "NetGuard — проверка", MessageBoxButtons.OK, MessageBoxIcon.Information);
                return;
            }

            try
            {
                Process.Start(new ProcessStartInfo(_lastCheckLog) { UseShellExecute = true });
            }
            catch (Exception exception)
            {
                MessageBox.Show(this, "Не удалось открыть лог:\r\n" + exception.Message,
                    "NetGuard — проверка", MessageBoxButtons.OK, MessageBoxIcon.Error);
            }
        }

        private void OpenWol()
        {
            using var form = new WolForm(_veyonPath.Text.Trim(), _preview);
            form.ShowDialog(this);
        }

        private void TogglePassword(TextBox box, Button button)
        {
            box.UseSystemPasswordChar = !box.UseSystemPasswordChar;
            button.Text = box.UseSystemPasswordChar ? "👁" : "🙈";
            button.AccessibleName = box.UseSystemPasswordChar ? "Показать пароль" : "Скрыть пароль";
            box.Focus();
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
