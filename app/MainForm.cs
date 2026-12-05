using System;
using System.ComponentModel;
using System.Drawing;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Windows.Forms;

namespace OpenStalkBridge
{
    public sealed class MainForm : Form
    {
        private readonly AppConfig _cfg;
        private readonly PipeClient _pipe = new PipeClient();
        private readonly HidReader _hid = new HidReader();
        private readonly Engine _engine;
        private readonly BindingList<Binding> _bindings;

        private readonly Timer _tick = new Timer { Interval = 10 };
        private readonly Timer _ui = new Timer { Interval = 250 };

        // status tab
        private readonly Label _lblDevice = new Label { AutoSize = true };
        private readonly Label _lblPlugin = new Label { AutoSize = true };
        private readonly Label _lblSpeedLimit = new Label { AutoSize = true };
        private readonly Label _lblPressed = new Label { AutoSize = true };
        private readonly Label _lblTele = new Label { AutoSize = true, Font = new Font(FontFamily.GenericMonospace, 9f) };

        // mapping tab
        private readonly DataGridView _grid = new DataGridView();
        private readonly Label _lblLearn = new Label { AutoSize = true, ForeColor = Color.DarkBlue, Font = new Font(SystemFonts.DefaultFont, FontStyle.Bold) };
        private readonly Button _btnSkip = new Button { Text = "Skip", Visible = false, AutoSize = true };
        private readonly Button _btnStopLearn = new Button { Text = "Stop", Visible = false, AutoSize = true };
        private int _learnRow = -1;
        private int _wizardStep = -1;

        // settings tab
        private readonly CheckBox _chkEu = new CheckBox { Text = "EU Light Stalk Layout  (pull = flash, push = high beam toggle)", AutoSize = true };
        private readonly CheckBox _chkComfort = new CheckBox { Text = "Enable 3-Blink Comfort Turn Signal  (short tap = ~3 flashes)", AutoSize = true };
        private readonly PropertyGrid _props = new PropertyGrid { Dock = DockStyle.Fill, ToolbarVisible = false, HelpVisible = true };
        private readonly ComboBox _cmbDevices = new ComboBox { DropDownStyle = ComboBoxStyle.DropDownList, Width = 260 };

        // log tab
        private readonly TextBox _txtLog = new TextBox { Multiline = true, ReadOnly = true, ScrollBars = ScrollBars.Vertical, Dock = DockStyle.Fill, Font = new Font(FontFamily.GenericMonospace, 9f) };

        private readonly NotifyIcon _tray = new NotifyIcon { Text = "OpenStalk Bridge", Icon = SystemIcons.Application, Visible = false };

        public MainForm()
        {
            _cfg = AppConfig.Load();
            _bindings = new BindingList<Binding>(_cfg.Bindings);
            _engine = new Engine(_pipe, _cfg);

            Text = "OpenStalk Bridge - MOZA stalk for ETS2 / ATS";
            ClientSize = new Size(940, 640);
            MinimumSize = new Size(760, 520);
            StartPosition = FormStartPosition.CenterScreen;

            var tabs = new TabControl { Dock = DockStyle.Fill };
            tabs.TabPages.Add(BuildStatusTab());
            tabs.TabPages.Add(BuildMappingTab());
            tabs.TabPages.Add(BuildSettingsTab());
            tabs.TabPages.Add(BuildLogTab());
            Controls.Add(tabs);

            ApplyDeviceIds();

            _hid.ButtonChanged += (b, down) => _engine.RawButton(b, down);
            _hid.DeviceStateChanged += active =>
            {
                if (!active)
                {
                    _engine.ClearButtons();
                    _engine.ReleaseAll("stalk disconnected");
                }
            };
            _engine.ConfirmedButton += OnConfirmedButton;
            _pipe.ConnectionChanged += connected => BeginInvokeSafe(() =>
            {
                if (connected) _engine.OnGameConnected();
                else _engine.OnGameDisconnected();
            });

            _tick.Tick += (s, e) => _engine.Tick();
            _ui.Tick += (s, e) => UiTick();

            _tray.DoubleClick += (s, e) => { Show(); WindowState = FormWindowState.Normal; _tray.Visible = false; };
            Resize += (s, e) =>
            {
                if (WindowState == FormWindowState.Minimized) { Hide(); _tray.Visible = true; }
            };

            Log.Write("OpenStalk Bridge started. Config: " + AppConfig.FilePath);
        }

        // ==========================================================================================
        // Window / raw input plumbing
        // ==========================================================================================

        protected override void OnHandleCreated(EventArgs e)
        {
            base.OnHandleCreated(e);
            _hid.Register(Handle);
            _pipe.Start();
            _tick.Start();
            _ui.Start();
            RefreshDevices();
        }

        protected override void WndProc(ref Message m)
        {
            if (m.Msg == Native.WM_INPUT) _hid.OnWmInput(m.LParam);
            else if (m.Msg == Native.WM_INPUT_DEVICE_CHANGE) { _hid.OnDeviceChange(m.WParam, m.LParam); }
            base.WndProc(ref m);
        }

        protected override void OnFormClosing(FormClosingEventArgs e)
        {
            try
            {
                _engine.ReleaseAll("closing");
                System.Threading.Thread.Sleep(100); // let RELEASEALL reach the plugin
                _cfg.Save();
            }
            catch { }
            _tick.Stop();
            _ui.Stop();
            _pipe.Dispose();
            _hid.Dispose();
            _tray.Visible = false;
            base.OnFormClosing(e);
        }

        private void BeginInvokeSafe(Action a)
        {
            try { if (IsHandleCreated && !IsDisposed) BeginInvoke(a); } catch (InvalidOperationException) { }
        }

        // ==========================================================================================
        // Tabs
        // ==========================================================================================

        private TabPage BuildStatusTab()
        {
            var page = new TabPage("Status");
            var flow = new FlowLayoutPanel { Dock = DockStyle.Fill, FlowDirection = FlowDirection.TopDown, Padding = new Padding(12), WrapContents = false, AutoScroll = true };
            var btnRelease = new Button { Text = "Release all inputs", AutoSize = true };
            btnRelease.Click += (s, e) => _engine.ReleaseAll("manual");
            flow.Controls.Add(_lblDevice);
            flow.Controls.Add(_lblPlugin);
            flow.Controls.Add(_lblSpeedLimit);
            flow.Controls.Add(_lblPressed);
            flow.Controls.Add(new Label { Text = "", AutoSize = true });
            flow.Controls.Add(_lblTele);
            flow.Controls.Add(btnRelease);
            page.Controls.Add(flow);
            return page;
        }

        private TabPage BuildMappingTab()
        {
            var page = new TabPage("Mapping");

            _grid.Dock = DockStyle.Fill;
            _grid.AutoGenerateColumns = false;
            _grid.AllowUserToAddRows = false;
            _grid.SelectionMode = DataGridViewSelectionMode.FullRowSelect;
            _grid.MultiSelect = false;
            _grid.RowHeadersVisible = false;
            _grid.AutoSizeColumnsMode = DataGridViewAutoSizeColumnsMode.Fill;
            _grid.DataError += (s, e) => { e.ThrowException = false; };

            _grid.Columns.Add(new DataGridViewTextBoxColumn { DataPropertyName = nameof(Binding.Button), HeaderText = "Button #", FillWeight = 12 });
            _grid.Columns.Add(new DataGridViewComboBoxColumn
            {
                DataPropertyName = nameof(Binding.Trigger), HeaderText = "Trigger", FillWeight = 14,
                DataSource = Enum.GetValues(typeof(Trigger)), ValueType = typeof(Trigger), FlatStyle = FlatStyle.Flat,
            });
            _grid.Columns.Add(new DataGridViewComboBoxColumn
            {
                DataPropertyName = nameof(Binding.Function), HeaderText = "Function", FillWeight = 26,
                DataSource = Enum.GetValues(typeof(Fn)), ValueType = typeof(Fn), FlatStyle = FlatStyle.Flat,
            });
            _grid.Columns.Add(new DataGridViewTextBoxColumn { DataPropertyName = nameof(Binding.Param), HeaderText = "Param (input name / key)", FillWeight = 18 });
            _grid.Columns.Add(new DataGridViewTextBoxColumn { DataPropertyName = nameof(Binding.Note), HeaderText = "Note", FillWeight = 40 });
            _grid.DataSource = _bindings;

            var bar = new FlowLayoutPanel { Dock = DockStyle.Top, AutoSize = true, Padding = new Padding(4) };
            Button AddBtn(string text, EventHandler h) { var b = new Button { Text = text, AutoSize = true }; b.Click += h; bar.Controls.Add(b); return b; }
            AddBtn("Learn wizard", (s, e) => StartWizard());
            AddBtn("Learn selected row", (s, e) => StartLearnRow());
            AddBtn("Add row", (s, e) => { _bindings.Add(new Binding { Function = Fn.GameInputPulse }); });
            AddBtn("Remove row", (s, e) => { if (_grid.CurrentRow != null && _grid.CurrentRow.Index >= 0) _bindings.RemoveAt(_grid.CurrentRow.Index); });
            AddBtn("Reset to defaults", (s, e) =>
            {
                if (MessageBox.Show(this, "Replace all mappings with the default list (buttons unassigned)?", "Reset", MessageBoxButtons.YesNo) != DialogResult.Yes) return;
                _bindings.Clear();
                foreach (var b in AppConfig.DefaultBindings()) _bindings.Add(b);
            });
            AddBtn("Save", (s, e) => SaveConfig());
            _btnSkip.Click += (s, e) => WizardAdvance();
            _btnStopLearn.Click += (s, e) => StopLearn("Learning stopped.");
            bar.Controls.Add(_btnSkip);
            bar.Controls.Add(_btnStopLearn);

            var help = new Label
            {
                Dock = DockStyle.Bottom, AutoSize = false, Height = 54, Padding = new Padding(6),
                Text = "Button # = HID button number of a stalk position (0 = unassigned). Several rows may use the same button. " +
                       "Trigger 'Release' fires when the position is left (useful for ring positions that have no own button). " +
                       "GameInputPulse/Hold: Param = control name from openstalk_inputs.txt. KeyboardKey: Param = key name (F5, K, NumPad7...).",
            };

            var learnBar = new FlowLayoutPanel { Dock = DockStyle.Top, AutoSize = true, Padding = new Padding(6, 2, 6, 2) };
            learnBar.Controls.Add(_lblLearn);

            page.Controls.Add(_grid);
            page.Controls.Add(help);
            page.Controls.Add(learnBar);
            page.Controls.Add(bar);
            return page;
        }

        private TabPage BuildSettingsTab()
        {
            var page = new TabPage("Settings");

            var top = new FlowLayoutPanel { Dock = DockStyle.Top, AutoSize = true, FlowDirection = FlowDirection.TopDown, Padding = new Padding(8), WrapContents = false };
            _chkEu.Checked = _cfg.EuLightLayout;
            _chkComfort.Checked = _cfg.ComfortIndicator;
            _chkEu.CheckedChanged += (s, e) => { _cfg.EuLightLayout = _chkEu.Checked; _props.Refresh(); };
            _chkComfort.CheckedChanged += (s, e) => { _cfg.ComfortIndicator = _chkComfort.Checked; _props.Refresh(); };
            top.Controls.Add(_chkEu);
            top.Controls.Add(_chkComfort);

            var dev = new FlowLayoutPanel { AutoSize = true, WrapContents = false };
            var btnRefresh = new Button { Text = "Refresh", AutoSize = true };
            var btnUse = new Button { Text = "Use this device", AutoSize = true };
            btnRefresh.Click += (s, e) => RefreshDevices();
            btnUse.Click += (s, e) =>
            {
                if (_cmbDevices.SelectedItem is HidDeviceInfo d)
                {
                    _cfg.DeviceVid = d.Vid.ToString("X4");
                    _cfg.DevicePid = d.Pid.ToString("X4");
                    ApplyDeviceIds();
                    _props.Refresh();
                }
            };
            dev.Controls.Add(new Label { Text = "Controller:", AutoSize = true, Margin = new Padding(0, 7, 4, 0) });
            dev.Controls.Add(_cmbDevices);
            dev.Controls.Add(btnRefresh);
            dev.Controls.Add(btnUse);
            top.Controls.Add(dev);

            var plug = new FlowLayoutPanel { AutoSize = true, WrapContents = false };
            var btnEts = new Button { Text = "Install plugin: ETS2", AutoSize = true };
            var btnAts = new Button { Text = "Install plugin: ATS", AutoSize = true };
            var btnBrowse = new Button { Text = "Install to game folder...", AutoSize = true };
            var btnSave = new Button { Text = "Save settings", AutoSize = true };
            btnEts.Click += (s, e) => InstallPlugin(GameLocator.FindGame(GameLocator.Ets2Folder), "ETS2");
            btnAts.Click += (s, e) => InstallPlugin(GameLocator.FindGame(GameLocator.AtsFolder), "ATS");
            btnBrowse.Click += (s, e) =>
            {
                using var dlg = new OpenFileDialog { Filter = "Game executable|eurotrucks2.exe;amtrucks.exe", Title = "Select eurotrucks2.exe or amtrucks.exe" };
                if (dlg.ShowDialog(this) == DialogResult.OK) InstallPlugin(GameLocator.RootFromExe(dlg.FileName), "game");
            };
            btnSave.Click += (s, e) => SaveConfig();
            plug.Controls.Add(btnEts);
            plug.Controls.Add(btnAts);
            plug.Controls.Add(btnBrowse);
            plug.Controls.Add(btnSave);
            top.Controls.Add(plug);

            _props.SelectedObject = _cfg;
            _props.PropertyValueChanged += (s, e) =>
            {
                _chkEu.Checked = _cfg.EuLightLayout;
                _chkComfort.Checked = _cfg.ComfortIndicator;
                ApplyDeviceIds();
            };

            page.Controls.Add(_props);
            page.Controls.Add(top);
            return page;
        }

        private TabPage BuildLogTab()
        {
            var page = new TabPage("Log");
            var bar = new FlowLayoutPanel { Dock = DockStyle.Top, AutoSize = true };
            var btnClear = new Button { Text = "Clear", AutoSize = true };
            var btnOpen = new Button { Text = "Open log folder", AutoSize = true };
            btnClear.Click += (s, e) => _txtLog.Clear();
            btnOpen.Click += (s, e) =>
            {
                string dir = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "OpenStalkBridge");
                try { System.Diagnostics.Process.Start("explorer.exe", dir); } catch { }
            };
            bar.Controls.Add(btnClear);
            bar.Controls.Add(btnOpen);
            page.Controls.Add(_txtLog);
            page.Controls.Add(bar);
            return page;
        }

        // ==========================================================================================
        // Periodic UI work: heartbeat, watchdog, status
        // ==========================================================================================

        private void UiTick()
        {
            _pipe.Send("HB");
            if (_pipe.Connected && _pipe.MsSinceLastRx > 2000)
            {
                Log.Write("No data from plugin for 2 s - reconnecting");
                _pipe.Reset();
            }

            var t = _pipe.Telemetry;
            _lblDevice.Text = "Stalk: " + (_hid.DeviceActive ? $"connected (VID_{_hid.WantVid:X4} PID_{_hid.WantPid:X4})"
                                                              : $"waiting for VID_{_hid.WantVid:X4} PID_{_hid.WantPid:X4} - move the stalk (HidHide: allow OpenStalkBridge.exe)");
            _lblPlugin.Text = "Game plugin: " + (_pipe.Connected
                ? $"connected - {(_pipe.GameId == "ats" ? "American Truck Simulator" : _pipe.GameId == "eut2" ? "Euro Truck Simulator 2" : _pipe.GameId)} (plugin {_pipe.PluginVersion})"
                : "not connected - start the game (plugin installed?)");
            _lblSpeedLimit.Text = "Speed-limit cruise: " + _engine.SpeedLimitStatus;
            var pressed = _engine.ConfirmedButtons.OrderBy(x => x).ToList();
            _lblPressed.Text = "Pressed buttons: " + (pressed.Count == 0 ? "-" : string.Join(", ", pressed));

            if (t.Valid)
            {
                var sb = new StringBuilder();
                sb.AppendLine(string.Format(CultureInfo.InvariantCulture, "Speed {0,6:0} {1}   Cruise {2,4:0} {1}   Nav limit {3,4:0} {1}{4}",
                    t.Speed * t.UnitFactor, t.Unit, t.Cruise * t.UnitFactor, t.NavLimit * t.UnitFactor, t.Paused ? "   [paused]" : ""));
                sb.AppendLine($"Blinker switch L/R: {B(t.LBlinker)}/{B(t.RBlinker)}   Hazard: {B(t.Hazard)}");
                sb.AppendLine($"Lights: parking {B(t.LightParking)}  low {B(t.LightLow)}  high {B(t.LightHigh)}   Wipers: {B(t.Wipers)}");
                sb.AppendLine($"Gear: {(t.Gear > 0 ? "D" + t.Gear : t.Gear < 0 ? "R" + (-t.Gear) : "N")}   Parking brake: {B(t.ParkingBrake)}   Engine: {B(t.Engine)}");
                _lblTele.Text = sb.ToString();
            }
            else _lblTele.Text = "(no telemetry)";

            HighlightPressedRows(pressed);
            DrainLog();
        }

        private static string B(bool v) => v ? "ON" : "off";

        private void HighlightPressedRows(System.Collections.Generic.List<int> pressed)
        {
            foreach (DataGridViewRow row in _grid.Rows)
            {
                if (row.DataBoundItem is not Binding b) continue;
                Color want = b.Button != 0 && pressed.Contains(b.Button) ? Color.FromArgb(200, 240, 200)
                           : row.Index == _learnRow ? Color.FromArgb(255, 240, 180) : Color.Empty;
                if (row.DefaultCellStyle.BackColor != want) row.DefaultCellStyle.BackColor = want;
            }
        }

        private void DrainLog()
        {
            var sb = new StringBuilder();
            while (Log.Pending.TryDequeue(out string? line)) sb.AppendLine(line);
            if (sb.Length == 0) return;
            if (_txtLog.TextLength > 200_000) _txtLog.Clear();
            _txtLog.AppendText(sb.ToString());
        }

        // ==========================================================================================
        // Learn mode
        // ==========================================================================================

        private void StartLearnRow()
        {
            if (_grid.CurrentRow == null || _grid.CurrentRow.Index < 0) return;
            _wizardStep = -1;
            _learnRow = _grid.CurrentRow.Index;
            _lblLearn.Text = $"Move the stalk to the position for '{_bindings[_learnRow].Function}' ...";
            _btnStopLearn.Visible = true;
            _btnSkip.Visible = false;
        }

        private void StartWizard()
        {
            _wizardStep = -1;
            _btnStopLearn.Visible = true;
            _btnSkip.Visible = true;
            WizardAdvance();
        }

        private void WizardAdvance()
        {
            _wizardStep++;
            if (_wizardStep >= AppConfig.WizardSteps.Length)
            {
                StopLearn("Wizard finished - press Save. Check the rows and adjust anything you like.");
                return;
            }
            var step = AppConfig.WizardSteps[_wizardStep];
            int idx = -1;
            for (int i = 0; i < _bindings.Count; i++)
                if (_bindings[i].Function == step.Function) { idx = i; break; }
            if (idx < 0)
            {
                _bindings.Add(new Binding { Function = step.Function, Note = step.Prompt });
                idx = _bindings.Count - 1;
            }
            _learnRow = idx;
            if (idx < _grid.Rows.Count) _grid.CurrentCell = _grid.Rows[idx].Cells[0];
            _lblLearn.Text = $"Step {_wizardStep + 1}/{AppConfig.WizardSteps.Length}:  {step.Prompt}";
        }

        private void StopLearn(string msg)
        {
            _learnRow = -1;
            _wizardStep = -1;
            _lblLearn.Text = msg;
            _btnSkip.Visible = false;
            _btnStopLearn.Visible = false;
        }

        private void OnConfirmedButton(int button, bool down)
        {
            if (!down || _learnRow < 0 || _learnRow >= _bindings.Count) return;
            _bindings[_learnRow].Button = button;
            _bindings.ResetItem(_learnRow);
            Log.Write($"Learned button {button} -> {_bindings[_learnRow].Function}");
            if (_wizardStep >= 0) WizardAdvance();
            else StopLearn($"Button {button} assigned. Press Save to keep it.");
        }

        // ==========================================================================================
        // Helpers
        // ==========================================================================================

        private void ApplyDeviceIds()
        {
            ushort vid = ParseHex(_cfg.DeviceVid, 0x346E), pid = ParseHex(_cfg.DevicePid, 0x0024);
            if (vid != _hid.WantVid || pid != _hid.WantPid)
            {
                _hid.WantVid = vid;
                _hid.WantPid = pid;
                _hid.DropActive("Device selection changed");
            }
            _engine.UpdateConfig(_cfg);
        }

        private static ushort ParseHex(string s, ushort fallback)
        {
            s = (s ?? "").Trim();
            if (s.StartsWith("0x", StringComparison.OrdinalIgnoreCase)) s = s.Substring(2);
            return ushort.TryParse(s, NumberStyles.HexNumber, CultureInfo.InvariantCulture, out ushort v) ? v : fallback;
        }

        private void RefreshDevices()
        {
            _cmbDevices.Items.Clear();
            foreach (var d in HidReader.Enumerate())
            {
                _cmbDevices.Items.Add(d);
                if (d.Vid == _hid.WantVid && d.Pid == _hid.WantPid) _cmbDevices.SelectedItem = d;
            }
            if (_cmbDevices.SelectedIndex < 0 && _cmbDevices.Items.Count > 0) _cmbDevices.SelectedIndex = 0;
        }

        private void SaveConfig()
        {
            try
            {
                _grid.EndEdit();
                _cfg.Save();
                _engine.UpdateConfig(_cfg);
                Log.Write("Settings saved");
            }
            catch (Exception ex)
            {
                MessageBox.Show(this, "Could not save: " + ex.Message, "OpenStalk Bridge", MessageBoxButtons.OK, MessageBoxIcon.Error);
            }
        }

        private void InstallPlugin(string? root, string label)
        {
            if (root == null)
            {
                MessageBox.Show(this, $"{label} was not found in your Steam libraries. Use 'Install to game folder...'.", "Install plugin");
                return;
            }
            try
            {
                string dest = GameLocator.Install(root);
                _cfg.LastGamePath = root;
                MessageBox.Show(this, "Plugin installed to:\n" + dest + "\n\nRestart the game. On first start confirm the 'SDK features' dialog.", "Install plugin",
                                MessageBoxButtons.OK, MessageBoxIcon.Information);
                Log.Write("Plugin installed to " + dest);
            }
            catch (UnauthorizedAccessException)
            {
                MessageBox.Show(this, "Access denied. Close the game, or run OpenStalk Bridge once as administrator to install the plugin.", "Install plugin",
                                MessageBoxButtons.OK, MessageBoxIcon.Warning);
            }
            catch (IOException ex)
            {
                MessageBox.Show(this, "Could not copy the plugin (is the game running?)\n" + ex.Message, "Install plugin",
                                MessageBoxButtons.OK, MessageBoxIcon.Warning);
            }
            catch (Exception ex)
            {
                MessageBox.Show(this, ex.Message, "Install plugin", MessageBoxButtons.OK, MessageBoxIcon.Error);
            }
        }
    }
}
