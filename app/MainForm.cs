using System;
using System.Collections.Generic;
using System.Drawing;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Windows.Forms;
using Microsoft.Web.WebView2.Core;
using Microsoft.Web.WebView2.WinForms;

namespace OpenStalkBridge
{
    /// <summary>
    /// Main window. Owns the bridge (HID reader, pipe, engine) and hosts the HTML UI (ui/index.html,
    /// embedded) in WebView2. UI and host talk through JSON web messages.
    /// </summary>
    public sealed class MainForm : Form
    {
        private AppConfig _cfg;
        private readonly PipeClient _pipe = new PipeClient();
        private readonly HidReader _hid = new HidReader();
        private readonly Engine _engine;

        private WebView2 _web = new WebView2 { Dock = DockStyle.Fill };
        private bool _uiReady;

        private readonly Timer _tick = new Timer { Interval = 10 };
        private readonly Timer _ui = new Timer { Interval = 80 };
        private int _uiCount;

        private readonly NotifyIcon _tray = new NotifyIcon { Text = "OpenStalk Bridge", Visible = false };
        private bool _inputsChecked;
        private string _rejectedShown = "";
        private string _shifterShown = "";
        private bool _startHidden;      // launched with --minimized: stay in the tray
        private bool _exiting;          // real exit (tray menu), not just closing the window
        private bool _trayHintShown;
        private UpdateInfo? _update;                // newer release found on GitHub (null = none / not checked)
        private bool _updChecking;
        private bool _updBalloonShown;
        private readonly Timer _updTimer = new Timer { Interval = 6 * 60 * 60 * 1000 }; // re-check every 6 h
        private readonly AcEvoLink _evo;       // Assetto Corsa EVO (shared memory + keyboard)
        private readonly BeamNgLink _bng;      // BeamNG.drive (Lua mod + UDP)
        private readonly OmsiLink _omsi;       // OMSI 2 / openOMSI (plugin DLL + UDP)
        private readonly GameRouter _router;   // AC EVO while it is driven, otherwise the ETS2/ATS plugin
        private System.Threading.EventWaitHandle? _showEvent;

        private static readonly JsonSerializerOptions JsonOpts = CreateJsonOptions();

        private static JsonSerializerOptions CreateJsonOptions()
        {
            var o = new JsonSerializerOptions();
            o.Converters.Add(new JsonStringEnumConverter());
            return o;
        }

        public MainForm(bool startMinimized = false)
        {
            _cfg = AppConfig.Load();
            _cfg.StartWithWindows = AutoStart.IsEnabled();
            _startHidden = startMinimized && _cfg.StartMinimized;
            _evo = new AcEvoLink(() => _cfg);
            _bng = new BeamNgLink(() => _cfg);
            _omsi = new OmsiLink(() => _cfg) { Buses = () => GameLocator.OmsiBusList, AskedVars = GameLocator.OmsiAskedVars, AskedKeys = GameLocator.OmsiAskedKeys };
            _router = new GameRouter(_pipe, _evo, _bng, _omsi);
            // AC EVO's keys are on the number pad: tell the user when the app had to switch NumLock on
            KeySender.NumLockTurnedOn += () =>
            {
                try { if (IsHandleCreated) BeginInvoke(new Action(() => Post(new { type = "toast", key = "numLockOn", kind = "" }))); } catch { }
            };
            _engine = new Engine(_router, _cfg);

            Text = "OpenStalk Bridge";
            ClientSize = new Size(1280, 800);
            MinimumSize = new Size(980, 640);
            StartPosition = FormStartPosition.CenterScreen;
            BackColor = Color.FromArgb(10, 11, 13);
            _web.DefaultBackgroundColor = BackColor;
            Icon appIcon = SystemIcons.Application;
            try { appIcon = Icon.ExtractAssociatedIcon(Application.ExecutablePath) ?? appIcon; } catch { }
            Icon = appIcon;
            _tray.Icon = appIcon;
            try
            {
                // blue tile for the notification area: the dark app icon disappears on a dark taskbar
                using var ts = Assembly.GetExecutingAssembly().GetManifestResourceStream("tray.ico");
                if (ts != null) _tray.Icon = new Icon(ts, SystemInformation.SmallIconSize);
            }
            catch { }
            Controls.Add(_web);

            ApplyDeviceIds();

            _hid.ButtonChanged += (b, down) => _engine.RawButton(b, down);
            _hid.DeviceStateChanged += active =>
            {
                if (active) return;
                _engine.ClearButtons();
                _engine.ReleaseAll("stalk disconnected");
            };
            _pipe.ConnectionChanged += connected => BeginInvokeSafe(() =>
            {
                _inputsChecked = false;
                if (connected) _engine.OnGameConnected();
                else _engine.OnGameDisconnected();
            });

            _tick.Tick += (s, e) => { Alive("AC EVO", _evo.Poll, null); Alive("BeamNG", _bng.Poll, null); Alive("OMSI", _omsi.Poll, _omsi.StartAnew); Alive("Engine", _engine.Tick, null); };
            _omsi.PluginStarted += () => { GameLocator.OmsiLoadedOpl = GameLocator.OmsiNextOpl = null; _omsiTold = false; _omsiToldFor = null; _omsiReadFor = null; };
            _omsi.ConnectionChanged += connected =>
            {
                if (connected) _engine.OnGameConnected();
                else _engine.OnGameDisconnected();
            };
            _bng.ConnectionChanged += connected =>
            {
                if (connected) _engine.OnGameConnected();
                else _engine.OnGameDisconnected();
            };
            _evo.ConnectionChanged += connected =>
            {
                if (connected) _engine.OnGameConnected();
                else _engine.OnGameDisconnected();
            };
            _ui.Tick += (s, e) => UiTick();

            _tray.DoubleClick += (s, e) => ShowFromTray();
            _tray.BalloonTipClicked += (s, e) => ShowFromTray();
            _updTimer.Tick += (s, e) => _ = CheckUpdatesAsync(false);
            _tray.ContextMenuStrip = BuildTrayMenu();
            _tray.Visible = true;
            // minimize stays on the taskbar like any other window; only the X button hides to the tray

            // a second launch signals this event -> bring the window back
            try
            {
                _showEvent = new System.Threading.EventWaitHandle(false, System.Threading.EventResetMode.AutoReset, Program.ShowEventName);
                var waiter = new System.Threading.Thread(() =>
                {
                    while (true)
                    {
                        var ev = _showEvent;
                        if (ev == null) break;
                        try { if (!ev.WaitOne()) break; } catch { break; }
                        if (_showEvent == null) break;
                        BeginInvokeSafe(ShowFromTray);
                    }
                }) { IsBackground = true, Name = "ShowSignal" };
                waiter.Start();
            }
            catch (Exception ex) { Log.Write("Single-instance signal unavailable: " + ex.Message); }

            Log.Write("OpenStalk Bridge started. Config: " + AppConfig.FilePath);
        }

        // ==========================================================================================
        // Window, raw input and WebView2 setup
        // ==========================================================================================

        // ==========================================================================================
        // Tray
        // ==========================================================================================

        private static readonly Dictionary<string, string[]> TrayText = new Dictionary<string, string[]>
        {
            // open, exit, still-running hint, WebView2 missing, update available
            ["en"] = new[] { "Open OpenStalk Bridge", "Exit", "OpenStalk Bridge keeps running in the tray. Right-click the icon to exit.",
                             "The interface needs the Microsoft Edge WebView2 Runtime. It is built into Windows 11; on other systems install it from:",
                             "Version {0} is available. Click here to see what's new." },
            ["tr"] = new[] { "OpenStalk Bridge'i aç", "Çıkış", "OpenStalk Bridge sistem tepsisinde çalışmaya devam ediyor. Kapatmak için simgeye sağ tıkla.",
                             "Arayüz için Microsoft Edge WebView2 Runtime gerekiyor. Windows 11'de hazır gelir; diğer sistemlerde buradan kurabilirsin:",
                             "{0} sürümü çıktı. Yenilikleri görmek için tıkla." },
            ["de"] = new[] { "OpenStalk Bridge öffnen", "Beenden", "OpenStalk Bridge läuft im Infobereich weiter. Zum Beenden mit Rechtsklick auf das Symbol.",
                             "Die Oberfläche benötigt die Microsoft Edge WebView2 Runtime. Unter Windows 11 ist sie enthalten, sonst hier installieren:",
                             "Version {0} ist verfügbar. Hier klicken, um die Neuerungen zu sehen." },
            ["zh"] = new[] { "打开 OpenStalk Bridge", "退出", "OpenStalk Bridge 仍在托盘中运行。右键单击图标即可退出。",
                             "界面需要 Microsoft Edge WebView2 Runtime。Windows 11 已自带；其他系统请从以下地址安装：",
                             "新版本 {0} 已发布。点击此处查看更新内容。" },
            ["es"] = new[] { "Abrir OpenStalk Bridge", "Salir", "OpenStalk Bridge sigue funcionando en la bandeja. Haz clic derecho en el icono para salir.",
                             "La interfaz necesita Microsoft Edge WebView2 Runtime. Viene con Windows 11; en otros sistemas instálalo desde:",
                             "La versión {0} está disponible. Haz clic aquí para ver las novedades." },
            ["ru"] = new[] { "Открыть OpenStalk Bridge", "Выход", "OpenStalk Bridge продолжает работать в трее. Чтобы выйти, щёлкните значок правой кнопкой.",
                             "Интерфейсу нужен Microsoft Edge WebView2 Runtime. В Windows 11 он уже есть, на других системах установите его отсюда:",
                             "Доступна версия {0}. Нажмите, чтобы посмотреть, что нового." },
            ["ko"] = new[] { "OpenStalk Bridge 열기", "종료", "OpenStalk Bridge가 트레이에서 계속 실행됩니다. 종료하려면 아이콘을 마우스 오른쪽 버튼으로 클릭하세요.",
                             "인터페이스에 Microsoft Edge WebView2 Runtime이 필요합니다. Windows 11에는 기본 포함되어 있으며, 다른 시스템에서는 다음에서 설치하세요:",
                             "버전 {0}을(를) 사용할 수 있습니다. 새로운 기능을 보려면 여기를 클릭하세요." },
        };

        // AC EVO notices: keys missing (close the game), keys set, game runs as administrator
        private static readonly Dictionary<string, string[]> AcEvoText = new Dictionary<string, string[]>
        {
            ["en"] = new[] { "AC EVO: {0} controls have no key yet. Close the game and OpenStalk Bridge sets them by itself.",
                             "AC EVO: {0} keys set. Start the game and drive.",
                             "AC EVO runs as administrator, so Windows blocks the keys of OpenStalk Bridge. Open OpenStalk Bridge and click \"Restart as administrator\"." },
            ["tr"] = new[] { "AC EVO: {0} kontrolün henüz tuşu yok. Oyunu kapat, OpenStalk Bridge kendisi atasın.",
                             "AC EVO: {0} tuş atandı. Oyunu açıp sürebilirsin.",
                             "AC EVO yönetici olarak çalışıyor, Windows OpenStalk Bridge'in tuşlarını engelliyor. OpenStalk Bridge'i açıp \"Yönetici olarak yeniden başlat\"a tıkla." },
            ["de"] = new[] { "AC EVO: {0} Steuerungen haben noch keine Taste. Schließe das Spiel, OpenStalk Bridge belegt sie selbst.",
                             "AC EVO: {0} Tasten belegt. Starte das Spiel und fahr los.",
                             "AC EVO läuft als Administrator, Windows blockiert daher die Tasten von OpenStalk Bridge. Öffne OpenStalk Bridge und klicke auf \"Als Administrator neu starten\"." },
            ["zh"] = new[] { "AC EVO：有 {0} 个控制尚未设置按键。关闭游戏后，OpenStalk Bridge 会自动设置。",
                             "AC EVO：已设置 {0} 个按键。启动游戏即可驾驶。",
                             "AC EVO 以管理员身份运行，Windows 会阻止 OpenStalk Bridge 的按键。请打开 OpenStalk Bridge 并点击“以管理员身份重新启动”。" },
            ["es"] = new[] { "AC EVO: {0} controles aún no tienen tecla. Cierra el juego y OpenStalk Bridge los asignará solo.",
                             "AC EVO: {0} teclas asignadas. Abre el juego y conduce.",
                             "AC EVO se ejecuta como administrador, así que Windows bloquea las teclas de OpenStalk Bridge. Abre OpenStalk Bridge y pulsa \"Reiniciar como administrador\"." },
            ["ru"] = new[] { "AC EVO: у {0} команд ещё нет клавиши. Закройте игру, и OpenStalk Bridge назначит их сам.",
                             "AC EVO: назначено клавиш: {0}. Запускайте игру.",
                             "AC EVO запущена от имени администратора, поэтому Windows блокирует клавиши OpenStalk Bridge. Откройте OpenStalk Bridge и нажмите «Перезапустить от имени администратора»." },
            ["ko"] = new[] { "AC EVO: 컨트롤 {0}개에 아직 키가 없습니다. 게임을 닫으면 OpenStalk Bridge가 직접 설정합니다.",
                             "AC EVO: 키 {0}개를 설정했습니다. 게임을 시작하고 주행하세요.",
                             "AC EVO가 관리자 권한으로 실행 중이라 Windows가 OpenStalk Bridge의 키를 막습니다. OpenStalk Bridge를 열고 \"관리자 권한으로 다시 시작\"을 누르세요." },
        };

        private string[] AcEvoStrings()
        {
            string lang = string.IsNullOrEmpty(_cfg.Language) ? CultureInfo.CurrentUICulture.TwoLetterISOLanguageName : _cfg.Language;
            return AcEvoText.TryGetValue(lang, out var t) ? t : AcEvoText["en"];
        }

        // ---- openOMSI starts without plugins after a new installation (see OpenOmsi.cs) ----
        private static readonly Dictionary<string, string> OpenOmsiText = new Dictionary<string, string>
        {
            ["en"] = "openOMSI is running with its plugins switched off, so the stalk can't work. Click here to fix it.",
            ["tr"] = "openOMSI eklentileri kapalı çalışıyor, bu yüzden kol çalışmaz. Düzeltmek için buraya tıkla.",
            ["de"] = "openOMSI läuft mit abgeschalteten Plugins, der Hebel funktioniert so nicht. Zum Beheben hier klicken.",
            ["zh"] = "openOMSI 正在禁用插件的状态下运行，拨杆无法工作。点击此处解决。",
            ["es"] = "openOMSI se está ejecutando con los plugins desactivados y la palanca no puede funcionar. Haz clic aquí para arreglarlo.",
            ["ru"] = "openOMSI работает с отключёнными плагинами, поэтому подрулевой переключатель не действует. Нажмите здесь, чтобы исправить.",
            ["ko"] = "openOMSI가 플러그인이 꺼진 상태로 실행 중이라 스톡이 작동하지 않습니다. 여기를 눌러 해결하세요.",
        };
        private bool _ooWarned;
        private string OpenOmsiFolder => !string.IsNullOrEmpty(_cfg.OpenOmsiPath) && Directory.Exists(_cfg.OpenOmsiPath) ? _cfg.OpenOmsiPath : GameLocator.OpenOmsiDefaultFolder;

        /// <summary>Once per openOMSI session, also while the window is in the tray.</summary>
        private void OpenOmsiWatch()
        {
            if (!_cfg.OmsiEnabled || _omsi.Connected) return;
            if (!OpenOmsi.Check(OpenOmsiFolder).PluginsOff) { _ooWarned = false; return; }
            if (GameLocator.OpenOmsiFolder() == null) { _ooWarned = false; return; }
            if (_ooWarned) return;
            _ooWarned = true;
            Log.Write("openOMSI is running, but its plugins are switched off (openOMSI: Settings, General, Online, Disable plugins)");
            string lang = string.IsNullOrEmpty(_cfg.Language) ? CultureInfo.CurrentUICulture.TwoLetterISOLanguageName : _cfg.Language;
            Balloon(OpenOmsiText.TryGetValue(lang, out var t) ? t : OpenOmsiText["en"]);
        }

        private void AllowOpenOmsiPlugins()
        {
            if (GameLocator.OpenOmsiFolder() != null)
            {
                ToastKey("tOoRunning", "err", "Close openOMSI and its launcher first, then click again.");
                return;
            }
            try
            {
                OpenOmsi.AllowPlugins(OpenOmsiFolder);
                Log.Write("openOMSI: plugins switched on in its settings");
                RefreshGameStatus();
                ToastKey("tOoDone", "ok", "Done - openOMSI will load plugins from the next start.");
            }
            catch (Exception ex)
            {
                Log.Write("openOMSI settings could not be changed: " + ex.Message);
                ToastKey("tOoFail", "err", "Could not change openOMSI's settings: " + ex.Message, new { msg = ex.Message });
            }
        }

        // ---- OMSI: a small box over the game (see NoticeForm.cs) ----
        private static readonly Dictionary<string, string[]> NoticeText = new Dictionary<string, string[]>
        {
            // active, no name known, restart, why, no power, what to do, why (the plugin itself), bus read, not on this bus
            ["en"] = new[] { "OpenStalk Bridge is active", "The stalk is ready.",
                             "Restart the game once", "The game started before OpenStalk Bridge had read this bus. If something does not work, close the game and open it again.",
                             "The bus has no power", "Switch its electrics on in the game.",
                             "The game started before OpenStalk Bridge could update its plugin. Close the game and its launcher, wait 10 seconds and open it again.",
                             "{0}: lights, doors and switches are set up from its scripts.", "This bus does not have this" },
            ["tr"] = new[] { "OpenStalk Bridge aktif", "Kol hazır.",
                             "Oyunu bir kez yeniden başlat", "Oyun, OpenStalk Bridge bu otobüsü okumadan önce açılmış. Bir şey çalışmazsa oyunu kapatıp yeniden aç.",
                             "Otobüste elektrik yok", "Oyunda otobüsün elektriğini aç.",
                             "Oyun, OpenStalk Bridge eklentisini güncelleyemeden açılmış. Oyunu ve başlatıcısını kapat, 10 saniye bekle ve yeniden aç.",
                             "{0}: ışıklar, kapılar ve düğmeler otobüsün kendi dosyalarından okundu.", "Bu otobüste bu özellik yok" },
            ["de"] = new[] { "OpenStalk Bridge ist aktiv", "Der Hebel ist bereit.",
                             "Das Spiel einmal neu starten", "Das Spiel wurde gestartet, bevor OpenStalk Bridge diesen Bus gelesen hatte. Wenn etwas nicht funktioniert, das Spiel schließen und neu öffnen.",
                             "Der Bus hat keinen Strom", "Im Spiel die Elektrik des Busses einschalten.",
                             "Das Spiel wurde gestartet, bevor OpenStalk Bridge sein Plugin aktualisieren konnte. Spiel und Launcher schließen, 10 Sekunden warten und neu öffnen.",
                             "{0}: Licht, Türen und Schalter sind aus den Skripten des Busses eingerichtet.", "Das hat dieser Bus nicht" },
            ["zh"] = new[] { "OpenStalk Bridge 已启用", "拨杆已就绪。",
                             "请重启一次游戏", "游戏在 OpenStalk Bridge 读取这辆巴士之前就已启动。如果有功能不起作用，请关闭游戏后重新打开。",
                             "巴士没有电", "请在游戏中打开巴士的电源。",
                             "游戏在 OpenStalk Bridge 更新插件之前就已启动。请关闭游戏及其启动器，等待 10 秒后重新打开。",
                             "{0}：已根据其脚本设置灯光、车门和开关。", "此巴士没有该功能" },
            ["es"] = new[] { "OpenStalk Bridge está activo", "La palanca está lista.",
                             "Reinicia el juego una vez", "El juego se inició antes de que OpenStalk Bridge leyera este autobús. Si algo no funciona, cierra el juego y vuelve a abrirlo.",
                             "El autobús no tiene corriente", "Conecta su sistema eléctrico en el juego.",
                             "El juego se inició antes de que OpenStalk Bridge pudiera actualizar su plugin. Cierra el juego y su launcher, espera 10 segundos y vuelve a abrirlo.",
                             "{0}: luces, puertas e interruptores configurados a partir de sus scripts.", "Este autobús no tiene esta función" },
            ["ru"] = new[] { "OpenStalk Bridge работает", "Переключатель готов.",
                             "Перезапустите игру один раз", "Игра запустилась раньше, чем OpenStalk Bridge прочитал этот автобус. Если что-то не работает, закройте игру и откройте её снова.",
                             "В автобусе нет питания", "Включите бортовую сеть автобуса в игре.",
                             "Игра запустилась раньше, чем OpenStalk Bridge обновил свой плагин. Закройте игру и лаунчер, подождите 10 секунд и откройте снова.",
                             "{0}: свет, двери и переключатели настроены по его скриптам.", "В этом автобусе этого нет" },
            ["ko"] = new[] { "OpenStalk Bridge 작동 중", "스톡이 준비되었습니다.",
                             "게임을 한 번 다시 시작하세요", "OpenStalk Bridge가 이 버스를 읽기 전에 게임이 시작되었습니다. 작동하지 않는 것이 있으면 게임을 닫고 다시 여세요.",
                             "버스에 전원이 없습니다", "게임에서 버스의 전원을 켜세요.",
                             "OpenStalk Bridge가 플러그인을 업데이트하기 전에 게임이 시작되었습니다. 게임과 런처를 닫고 10초 기다린 뒤 다시 여세요.",
                             "{0}: 스크립트에서 조명, 문, 스위치를 설정했습니다.", "이 버스에는 이 기능이 없습니다" },
        };
        private string[] NoticeStrings()
        {
            string lang = string.IsNullOrEmpty(_cfg.Language) ? CultureInfo.CurrentUICulture.TwoLetterISOLanguageName : _cfg.Language;
            return NoticeText.TryGetValue(lang, out var t) ? t : NoticeText["en"];
        }
        private bool _omsiDllWaits;     // the game runs with an older plugin (or none): the new one can only go in while it is closed
        private bool _omsiTold;         // "active" was shown for this start of the game
        private string? _omsiToldFor;   // the bus the restart was asked for
        private long _omsiDriveAt, _omsiFrontAt;
        private string? _omsiReadFor;   // the bus "active" was shown for

        [System.Runtime.InteropServices.DllImport("user32.dll")] private static extern IntPtr GetForegroundWindow();
        [System.Runtime.InteropServices.DllImport("user32.dll")] private static extern uint GetWindowThreadProcessId(IntPtr h, out uint pid);
        private static bool OmsiInFront()
        {
            try
            {
                GetWindowThreadProcessId(GetForegroundWindow(), out uint pid);
                using var p = System.Diagnostics.Process.GetProcessById((int)pid);
                return p.ProcessName.IndexOf("omsi", StringComparison.OrdinalIgnoreCase) >= 0;
            }
            catch { return true; }
        }


        private void Notice(string title, string text, bool warn)
        {
            Log.Write("Notice: " + title);
            Image? icon = null;
            try
            {
                using var s = Assembly.GetExecutingAssembly().GetManifestResourceStream("tray.ico");
                if (s != null) { using var i = new Icon(s, 48, 48); icon = i.ToBitmap(); }
            }
            catch { }
            NoticeForm.Display(title, text, warn, icon, warn ? 9000 : 6500);
        }

        /// <summary>Whether this is the folder of the OMSI that runs (openOMSI and OMSI 2 can both be installed).</summary>
        private bool IsRunningOmsi(string root)
        {
            static string Full(string p) => Path.GetFullPath(p).TrimEnd('\\', '/');
            bool Same(string? p) => !string.IsNullOrEmpty(p) && Full(root).Equals(Full(p), StringComparison.OrdinalIgnoreCase);
            return (Same(_cfg.OpenOmsiPath) || Same(GameLocator.OpenOmsiFolder()) || Same(GameLocator.OpenOmsiDefaultFolder)) == GameLocator.OpenOmsiRunning();
        }

        /// <summary>About once a second: says once per start of the game that the stalk works, and when the game has to be started again.</summary>
        private void OmsiNoticeWatch()
        {
            long now = Environment.TickCount64;
            if (!_cfg.OmsiEnabled || !_cfg.OmsiNotice || !_omsi.Connected) { _omsiDriveAt = 0; return; }
            if (_omsiDriveAt == 0) _omsiDriveAt = now;
            if (now - _omsiDriveAt < 2500 || (_omsi.UnknownBus && now - _omsiDriveAt < 10000)) return;     // the bus is found out first
            if ((_omsiScan == null || !_omsiScan.IsCompleted) && now - _omsiDriveAt < 60000) return;            // still reading the buses: not known yet whether the game has the right list
            var (brand, model) = _omsi.BusName;
            string bus = (brand + " " + model).Trim();
            bool old = _omsi.RestartNeeded;
            if (!old && _omsiDllWaits) old = true;
            if (!old && !_omsiTold && GameLocator.OmsiLoadedOpl == null && !_omsi.UnknownBus)
                old = GameLocator.OmsiRoots(_cfg.OmsiPath, _cfg.OpenOmsiPath).Exists(r => IsRunningOmsi(r) && GameLocator.OmsiListIsOld(r));
            var t = NoticeStrings();
            if (old && (_omsiDllWaits ? _omsiToldFor == null : _omsiToldFor != bus))
            {
                _omsiToldFor = bus; _omsiTold = true;
                Notice(t[2], _omsiDllWaits ? t[6] : t[3], true);
            }
            else if (_omsiReadFor != bus && (_omsi.BusRead || now - _omsiDriveAt > 25000) && OmsiInFront())
            {
                // once for every other bus, when its scripts have been read and the game (not its loading window) is in front
                if (_omsiFrontAt == 0) _omsiFrontAt = now;
                if (now - _omsiFrontAt < 3000) return;
                _omsiTold = true; _omsiReadFor = bus; _omsiFrontAt = 0;
                Notice(t[0], bus.Length == 0 ? t[1] : _omsi.BusRead ? string.Format(t[7], bus) : bus, false);
            }
            else if (_omsiReadFor != bus) _omsiFrontAt = 0;
        }

        // One part that stumbles must not take the others with it: it is noted, and a part that keeps stumbling starts anew.
        private readonly Dictionary<string, (int InARow, long Told)> _stumbles = new Dictionary<string, (int, long)>();
        private void Alive(string name, Action part, Action? anew)
        {
            try { part(); if (_stumbles.Count > 0 && _stumbles.TryGetValue(name, out var ok) && ok.InARow > 0) _stumbles[name] = (0, ok.Told); }
            catch (Exception ex)
            {
                _stumbles.TryGetValue(name, out var s); long now = Environment.TickCount64; s.InARow++;
                if (s.Told == 0 || now - s.Told > 10000) { s.Told = now; Log.Write(name + " stumbled: " + ex); }
                if (anew != null && s.InARow == 20) { Log.Write(name + ": starting anew"); try { anew(); } catch (Exception e2) { Log.Write(name + ": " + e2.Message); } s.InARow = 0; }
                _stumbles[name] = s;
            }
        }

        private void Balloon(string text)
        {
            try { _tray.ShowBalloonTip(6000, "OpenStalk Bridge", text, ToolTipIcon.Info); } catch { }
        }

        // ---- AC EVO: key bindings in the game file, administrator check (every ~2 s) ----
        private bool _acRunning, _acKeysPending, _acElevated, _acAdminWarned;

        private void AcEvoWatch()
        {
            if (!_cfg.AcEvoEnabled) { _acRunning = _acElevated = false; return; }
            System.Diagnostics.Process[] procs;
            try { procs = System.Diagnostics.Process.GetProcessesByName("AssettoCorsaEVO"); } catch { return; }
            bool running = procs.Length > 0;
            bool elevated = running && !Elevation.Self && Elevation.IsElevated(procs[0]) == true;
            foreach (var p in procs) p.Dispose();

            if (elevated != _acElevated)
            {
                _acElevated = elevated;
                if (elevated)
                {
                    Log.Write("AC EVO runs as administrator: Windows blocks keys from OpenStalk Bridge - restart it as administrator");
                    if (!_acAdminWarned) { _acAdminWarned = true; Balloon(AcEvoStrings()[2]); }
                }
            }

            if (running && !_acRunning)
            {
                // the game was started: keys missing in its controls? They can only be written while it is closed.
                var miss = AcEvoBindings.Missing(_cfg.AcEvo);
                if (miss != null && miss.Count > 0)
                {
                    _acKeysPending = true;
                    _cfg.AcEvoSetupDone = false;   // show the setup card
                    SaveQuiet();
                    PushConfig();
                    Balloon(string.Format(AcEvoStrings()[0], miss.Count));
                    Post(new { type = "acevoKeys", check = true, pending = true, found = true, missing = miss });
                }
            }
            else if (!running && _acRunning && _acKeysPending)
            {
                // the game was closed: write the keys now (give it a moment to save its own files first)
                _acKeysPendingAt = Environment.TickCount64 + 3000;
            }
            _acRunning = running;

            if (_acKeysPending && !running && _acKeysPendingAt > 0 && Environment.TickCount64 >= _acKeysPendingAt) ApplyAcEvoKeys(true);
        }
        private long _acKeysPendingAt;

        private void ApplyAcEvoKeys(bool auto)
        {
            if (AcEvoBindings.GameRunning())
            {
                // pressed while the game runs: done as soon as it is closed
                _acKeysPending = true;
                _acKeysPendingAt = 0;
                _acRunning = true;
                var m0 = AcEvoBindings.Missing(_cfg.AcEvo);
                Post(new { type = "acevoKeys", check = false, ok = false, code = "pending", added = 0, found = m0 != null, missing = m0 ?? new List<string>() });
                return;
            }
            _acKeysPending = false;
            _acKeysPendingAt = 0;
            var r = AcEvoBindings.Apply(_cfg.AcEvo);
            SaveQuiet();
            PushConfig();
            var miss = AcEvoBindings.Missing(_cfg.AcEvo);
            Post(new { type = "acevoKeys", check = false, ok = r.Ok, code = r.Code, added = r.Added, found = miss != null, missing = miss ?? new List<string>() });
            if (auto && r.Ok && r.Added > 0) Balloon(string.Format(AcEvoStrings()[1], r.Added));
        }

        private string[] TrayStrings()
        {
            string lang = string.IsNullOrEmpty(_cfg.Language) ? CultureInfo.CurrentUICulture.TwoLetterISOLanguageName : _cfg.Language;
            return TrayText.TryGetValue(lang, out var t) ? t : TrayText["en"];
        }

        private ContextMenuStrip BuildTrayMenu()
        {
            var menu = new ContextMenuStrip();
            var open = new ToolStripMenuItem { Font = new Font(SystemFonts.MenuFont ?? SystemFonts.DefaultFont, FontStyle.Bold) };
            var exit = new ToolStripMenuItem();
            open.Click += (s, e) => ShowFromTray();
            exit.Click += (s, e) => { _exiting = true; Close(); };
            menu.Items.Add(open);
            menu.Items.Add(new ToolStripSeparator());
            menu.Items.Add(exit);
            var t0 = TrayStrings();
            open.Text = t0[0];
            exit.Text = t0[1];
            menu.Opening += (s, e) => { var t = TrayStrings(); open.Text = t[0]; exit.Text = t[1]; };
            return menu;
        }

        private void HideToTray(bool showHint)
        {
            Hide();
            _tray.Visible = true;
            if (showHint && !_trayHintShown)
            {
                _trayHintShown = true;
                try { _tray.ShowBalloonTip(3000, "OpenStalk Bridge", TrayStrings()[2], ToolTipIcon.Info); } catch { }
            }
        }

        private void ShowFromTray()
        {
            Show();
            if (WindowState == FormWindowState.Minimized) WindowState = FormWindowState.Normal;
            Activate();
            BringToFront();
        }

        /// <summary>Started with --minimized: create the window handle (raw input + pipe run) but stay hidden.</summary>
        protected override void SetVisibleCore(bool value)
        {
            if (_startHidden && value)
            {
                _startHidden = false;
                if (!IsHandleCreated) CreateHandle();
                base.SetVisibleCore(false);
                return;
            }
            base.SetVisibleCore(value);
        }

        protected override void OnHandleCreated(EventArgs e)
        {
            base.OnHandleCreated(e);
            SetDarkTitleBar(_cfg.Theme != "light");
            _hid.Register(Handle);
            _pipe.Start();
            _tick.Start();
            _ui.Start();
            _updTimer.Start();
            // first check a few seconds after start, so it never slows down startup
            System.Threading.Tasks.Task.Delay(8000).ContinueWith(t => BeginInvokeSafe(() => _ = CheckUpdatesAsync(false)));
        }

        protected override async void OnLoad(EventArgs e)
        {
            base.OnLoad(e);
            await StartPanel();
        }

        /// <summary>
        /// On some computers Windows stops painting the panel while a game is in front on another monitor (seen with ATS: one picture every
        /// 3 s). Then the panel is opened again with its drawing done without the graphics card, and it stays that way.
        /// </summary>
        private void PanelWithoutGpu()
        {
            if (_cfg.PanelSoftware) return;
            _cfg.PanelSoftware = true;
            SaveQuiet();
            Log.Write("The dashboard is not being drawn while the game is in front - from now on it is drawn without the graphics card");
            BeginInvokeSafe(() =>
            {
                _uiReady = false;
                var old = _web;
                _web = new WebView2 { Dock = DockStyle.Fill, DefaultBackgroundColor = BackColor };
                Controls.Add(_web);
                Controls.Remove(old);
                old.Dispose();
                _ = StartPanel();
            });
        }

        private async System.Threading.Tasks.Task StartPanel()
        {
            try
            {
                string dataDir = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "OpenStalkBridge", _cfg.PanelSoftware ? "WebView2Soft" : "WebView2");   // other start options need a folder of their own
                // A game in front (seen with BeamNG) made Chromium treat this window as covered even on another
                // monitor, so the panel froze at the last state or went blank until the window was clicked.
                // Keep painting and timers running while the window is open.
                var opts = new CoreWebView2EnvironmentOptions
                {
                    AdditionalBrowserArguments = "--disable-features=CalculateNativeWinOcclusion " +
                                                 "--disable-backgrounding-occluded-windows --disable-renderer-backgrounding " +
                                                 "--disable-background-timer-throttling" + (_cfg.PanelSoftware ? " --disable-gpu" : "")
                };
                var env = await CoreWebView2Environment.CreateAsync(null, dataDir, opts);
                await _web.EnsureCoreWebView2Async(env);
                var s = _web.CoreWebView2.Settings;
                s.AreDefaultContextMenusEnabled = false;
                s.IsStatusBarEnabled = false;
                s.IsZoomControlEnabled = false;
                s.AreBrowserAcceleratorKeysEnabled = false;
                s.AreDevToolsEnabled = false;
                _web.CoreWebView2.WebMessageReceived += OnWebMessage;
                _web.CoreWebView2.ProcessFailed += (o, a) =>
                {
                    Log.Write("Dashboard: " + a.ProcessFailedKind);
                    if (a.ProcessFailedKind == CoreWebView2ProcessFailedKind.RenderProcessExited)
                        BeginInvokeSafe(() => { _uiReady = false; try { _web.NavigateToString(LoadUi()); } catch (Exception ex) { Log.Write("Dashboard: " + ex.Message); } });
                };
                _web.NavigateToString(LoadUi());
            }
            catch (Exception ex)
            {
                Log.Write("WebView2 could not start: " + ex.Message);
                MessageBox.Show(this,
                    TrayStrings()[3] + "\nhttps://go.microsoft.com/fwlink/p/?LinkId=2124703\n\n" + ex.Message,
                    "OpenStalk Bridge", MessageBoxButtons.OK, MessageBoxIcon.Error);
            }
        }

        private static string LoadUi()
        {
            using var stream = Assembly.GetExecutingAssembly().GetManifestResourceStream("ui.index.html");
            if (stream == null) return "<html><body style='background:#111;color:#eee;font-family:sans-serif'>UI resource missing</body></html>";
            using var reader = new StreamReader(stream);
            return reader.ReadToEnd();
        }

        protected override void WndProc(ref Message m)
        {
            if (m.Msg == Native.WM_INPUT) _hid.OnWmInput(m.LParam);
            else if (m.Msg == Native.WM_INPUT_DEVICE_CHANGE) _hid.OnDeviceChange(m.WParam, m.LParam);
            base.WndProc(ref m);
        }

        protected override void OnFormClosing(FormClosingEventArgs e)
        {
            // the X button only hides the window; real exit comes from the tray menu or Windows shutdown
            if (!_exiting && e.CloseReason == CloseReason.UserClosing && _cfg.CloseToTray)
            {
                e.Cancel = true;
                HideToTray(true);
                return;
            }
            try
            {
                _engine.ReleaseAll("closing");
                System.Threading.Thread.Sleep(100); // let RELEASEALL reach the plugin
                _cfg.Save();
            }
            catch { }
            _tick.Stop();
            _ui.Stop();
            _updTimer.Stop();
            _evo.Dispose();
            _bng.Dispose();
            _omsi.Dispose();
            _pipe.Dispose();
            _hid.Dispose();
            _tray.Visible = false;
            _tray.Dispose();
            var sev = _showEvent;
            _showEvent = null;
            try { sev?.Set(); } catch { }
            base.OnFormClosing(e);
        }

        private void BeginInvokeSafe(Action a)
        {
            try { if (IsHandleCreated && !IsDisposed) BeginInvoke(a); } catch (InvalidOperationException) { }
        }

        [DllImport("dwmapi.dll")]
        private static extern int DwmSetWindowAttribute(IntPtr hwnd, int attr, ref int value, int size);

        private void SetDarkTitleBar(bool dark)
        {
            try
            {
                int v = dark ? 1 : 0;
                DwmSetWindowAttribute(Handle, 20, ref v, sizeof(int)); // DWMWA_USE_IMMERSIVE_DARK_MODE
                BackColor = dark ? Color.FromArgb(10, 11, 13) : Color.FromArgb(233, 236, 240);
            }
            catch { }
        }

        // ==========================================================================================
        // Host -> UI
        // ==========================================================================================

        private void Post(object msg)
        {
            if (!_uiReady || _web.CoreWebView2 == null) return;
            try { _web.CoreWebView2.PostWebMessageAsJson(JsonSerializer.Serialize(msg, JsonOpts)); }
            catch (Exception ex) { Log.Write("UI post failed: " + ex.Message); }
        }

        private void Toast(string text, string kind = "") => Post(new { type = "toast", text, kind });

        /// <summary>
        /// Saves the log, the settings and a short system summary into one zip the user can attach to a bug report.
        /// </summary>
        private void ExportLogs()
        {
            string dir = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "OpenStalkBridge");
            using var dlg = new SaveFileDialog
            {
                Filter = "ZIP (*.zip)|*.zip",
                FileName = "OpenStalkBridge-logs-" + DateTime.Now.ToString("yyyyMMdd-HHmm") + ".zip",
                InitialDirectory = Environment.GetFolderPath(Environment.SpecialFolder.Desktop),
                OverwritePrompt = true,
            };
            if (dlg.ShowDialog(this) != DialogResult.OK) return;
            try
            {
                if (File.Exists(dlg.FileName)) File.Delete(dlg.FileName);
                using var zip = System.IO.Compression.ZipFile.Open(dlg.FileName, System.IO.Compression.ZipArchiveMode.Create);
                void Add(string path, string name)
                {
                    if (!File.Exists(path)) return;
                    // the log is open for writing: read it shared instead of ZipFile.CreateEntryFromFile
                    using var src = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
                    using var dst = zip.CreateEntry(name).Open();
                    src.CopyTo(dst);
                }
                Add(Path.Combine(dir, "openstalk.log"), "openstalk.log");
                Add(AppConfig.FilePath, "config.json");
                // OMSI 2 / openOMSI: the plugin writes its own log next to the dll
                try
                {
                    int n = 0;
                    foreach (string omsiRoot in GameLocator.OmsiRoots(_cfg.OmsiPath, _cfg.OpenOmsiPath))
                        Add(Path.Combine(omsiRoot, "plugins", "openstalk_omsi.log"), n++ == 0 ? "openstalk_omsi.log" : $"openstalk_omsi_{n}.log");
                }
                catch { }
                var info = zip.CreateEntry("info.txt");
                using (var w = new StreamWriter(info.Open()))
                {
                    w.WriteLine("OpenStalk Bridge " + AppVersion);
                    w.WriteLine("Windows: " + Environment.OSVersion.VersionString + (Environment.Is64BitOperatingSystem ? " 64-bit" : ""));
                    w.WriteLine(".NET: " + Environment.Version);
                    w.WriteLine("Language: " + CultureInfo.CurrentUICulture.Name + " / app: " + (_cfg.Language ?? ""));
                    w.WriteLine("Administrator: " + Elevation.Self);
                    w.WriteLine("Exported: " + DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss"));
                }
                Log.Write("Logs exported to " + dlg.FileName);
                Post(new { type = "toast", key = "logExported", kind = "ok" });
                try { System.Diagnostics.Process.Start("explorer.exe", "/select,\"" + dlg.FileName + "\""); } catch { }
            }
            catch (Exception ex)
            {
                Log.Write("Log export failed: " + ex.Message);
                Post(new { type = "toast", key = "logExportFail", kind = "err" });
            }
        }

        /// <summary>Toast translated by the UI: key from the UI dictionary, args fill {placeholders}, text is the English fallback.</summary>
        private void ToastKey(string key, string kind, string text, object? args = null) =>
            Post(new { type = "toast", key, kind, text, args });

        private object DeviceList() =>
            HidReader.Enumerate().Select(d => new { vid = d.Vid.ToString("X4"), pid = d.Pid.ToString("X4") }).ToList();

        private static readonly string AppVersion =
            (Assembly.GetExecutingAssembly().GetName().Version is Version v) ? $"{v.Major}.{v.Minor}.{v.Build}" : "";

        private long _wokeAt = -10000;

        private void PushConfig()
        {
            _cfg.StartWithWindows = AutoStart.IsEnabled();
            Post(new { type = "config", config = _cfg, devices = DeviceList(), appVersion = AppVersion });
        }

        private void UiTick()
        {
            _uiCount++;
            if (_uiCount % 3 == 0)
            {
                _pipe.Alive();
                if (_pipe.Connected && _pipe.MsSinceLastRx > 2000)
                {
                    Log.Write("No data from plugin for 2 s - reconnecting");
                    _pipe.Reset();
                }
            }

            if (!_inputsChecked && _pipe.Connected && _pipe.PluginInputs.Length > 0) CheckPluginInputs();
            string shifter = _pipe.ShifterType;
            if (shifter != _shifterShown)
            {
                _shifterShown = shifter;
                if (shifter == "hshifter")
                    ToastKey("tShifter", "err", "The game transmission is set to H-shifter. Switch it to Automatic in Options > Controls, otherwise the gear selector cannot work.", null);
            }
            string rejected = _pipe.RejectedControls;
            if (rejected.Length > 0 && rejected != _rejectedShown)
            {
                _rejectedShown = rejected;
                ToastKey("tRejected", "err", "The game does not know these controls: " + rejected, new { list = rejected });
            }

            if (_uiCount % 25 == 0) AcEvoWatch();
            if (_uiCount % 60 == 30) OpenOmsiWatch();

            var logs = new List<string>();
            while (logs.Count < 200 && Log.Pending.TryDequeue(out string? line)) logs.Add(line);

            // game/plugin check for the setup card: every ~5 s, and only while the game is not connected (also while the window is closed)
            if (!_pipe.Connected && !_statusBusy && ((_uiReady && _gamesStatus == null && _uiCount % 12 == 0) || _uiCount % (_bng.Connected || _evo.Connected ? 600 : 60) == 0)) RefreshGameStatus();
            if (_uiCount % 12 == 0) OmsiNoticeWatch();
            if (_omsi.NoPower && _cfg.OmsiNotice) { var n = NoticeStrings(); Notice(n[4], n[5], true); }
            if (_omsi.Missing is string lacks)
            {
                _omsi.Missing = null;
                if (_cfg.OmsiNotice) Notice(NoticeStrings()[8], _omsi.BusName.Name, true);
                if (_uiReady) ToastKey("tOmsiMissing", "err", "Not on this bus: " + lacks, new { name = lacks });
            }
            if (!_uiReady) { _omsi.NoPower = false; return; }
            if (_omsi.NoPower)
            {
                _omsi.NoPower = false;
                ToastKey("tOmsiNoPower", "err", "The bus has no power: switch its electrics on in the game.");
            }
            if (_omsiNewBuses)
            {
                _omsiNewBuses = false;
                ToastKey("tOmsiNewBus", "ok", "New OMSI buses found. Restart the game once, then all of their controls work.");
            }
            var t = _router.Telemetry;
            bool evo = _router.IsAcEvo;
            bool bng = _router.IsBeamNg;
            bool omsi = _router.IsOmsi;
            string? playing = evo ? "acevo" : bng ? "beamng" : (omsi || _pipe.Connected) ? "truck" : null;
            if (playing != null && playing != _cfg.LastGame) { _cfg.LastGame = playing; SaveQuiet(); }
            string? truckGame = _pipe.Connected ? _pipe.GameId switch { "ats" => "ats", "eut2" => "ets2", _ => null } : null;
            if (truckGame != null && truckGame != _cfg.LastTruckGame) { _cfg.LastTruckGame = truckGame; SaveQuiet(); }
            Post(new
            {
                games = _gamesStatus,
                type = "state",
                device = new { active = _hid.DeviceActive, vid = _hid.WantVid.ToString("X4"), pid = _hid.WantPid.ToString("X4") },
                plugin = evo ? new { connected = true, game = "acevo", version = AppVersion }
                       : bng ? new { connected = true, game = "beamng", version = AppVersion }
                       : omsi ? new { connected = true, game = "omsi", version = AppVersion }
                             : new { connected = _pipe.Connected, game = _pipe.GameId, version = _pipe.PluginVersion },
                vehicle = evo ? new { kind = "car", brand = "", name = _router.AcEvoCar, fogF = _router.AcEvoFrontFog, fogR = _router.AcEvoRearFog, rain = _router.AcEvoRainLight }
                        : bng ? new { kind = "car", brand = "", name = _router.BeamNgCar, fogF = true, fogR = false, rain = false }
                        : omsi ? new { kind = "bus", brand = _omsi.BusName.Brand, name = _omsi.BusName.Name, fogF = true, fogR = true, rain = false }
                              : new { kind = _pipe.VehicleKind, brand = _pipe.VehicleBrand, name = _pipe.VehicleName, fogF = false, fogR = false, rain = false },
                pressed = _engine.ConfirmedButtons.OrderBy(x => x).ToArray(),
                tele = new
                {
                    valid = t.Valid,
                    speed = t.Speed, cruise = t.Cruise, limit = t.NavLimit,
                    factor = t.UnitFactor, unit = t.Unit,
                    pb = t.ParkingBrake, lb = t.LBlinker, rb = t.RBlinker, llb = t.LBlinkerLight, lrb = t.RBlinkerLight,
                    hz = t.Hazard,
                    // BeamNG: no parking light stage; 1 = low beam, 2 = high beam
                    lp = bng ? false : t.LightParking, lo = bng ? t.LightStage >= 1 : t.LightLow, hi = bng ? t.LightStage >= 2 : t.LightHigh, bc = t.Beacon, wp = t.Wipers, en = t.Engine,
                    gear = t.Gear, gl = bng ? _router.BeamNgGear : "", man = bng && _router.BeamNgManual, gx = bng ? _router.BeamNgGearText : "", siren = bng && _router.BeamNgSiren, retarder = t.Retarder, mb = t.MotorBrake, eb = _engine.EngineBrakeStage, paused = t.Paused,
                    wl = t.WiperLevel, rn = t.RainLight, fl = t.Flash || _engine.FlashActive, fp = _engine.FlashPulled, ls = t.LightStage,
                },
                bus = omsi ? _omsi.BusState : null,
                sl = new { on = _engine.SpeedLimitMode, status = _engine.SpeedLimitStatus, code = _engine.SpeedLimitCode,
                           limit = _engine.SpeedLimitValue, cruise = _engine.SpeedLimitCruise, unit = t.Unit },
                log = logs,
                lastGame = _cfg.LastGame,
                acAdmin = _acElevated,
            });
        }

        /// <summary>Warn once per connection about control names the plugin does not provide.</summary>
        private void CheckPluginInputs()
        {
            _inputsChecked = true;
            var have = new HashSet<string>(_pipe.PluginInputs, StringComparer.Ordinal);
            var used = new HashSet<string>(StringComparer.Ordinal);
            foreach (var p in typeof(GameInputNames).GetProperties())
                if (!p.Name.EndsWith("Prefix", StringComparison.Ordinal) && p.GetValue(_cfg.Names) is string v && !string.IsNullOrWhiteSpace(v)) used.Add(v.Trim());
            foreach (var b in _cfg.Bindings)
                if ((b.Function == Fn.GameInputPulse || b.Function == Fn.GameInputHold) && !string.IsNullOrWhiteSpace(b.Param)) used.Add(b.Param.Trim());
            var missing = used.Where(u => !have.Contains(u)).OrderBy(u => u).ToList();
            if (missing.Count == 0) return;
            string list = string.Join(", ", missing);
            Log.Write("Not in openstalk_inputs.txt (these functions will not work): " + list);
            ToastKey("tMissing", "err", "Missing in openstalk_inputs.txt: " + list, new { list });
        }

        // ==========================================================================================
        // UI -> host
        // ==========================================================================================

        private void OnWebMessage(object? sender, CoreWebView2WebMessageReceivedEventArgs e)
        {
            try
            {
                using var doc = JsonDocument.Parse(e.WebMessageAsJson);
                var root = doc.RootElement;
                string cmd = root.TryGetProperty("cmd", out var c) ? c.GetString() ?? "" : "";
                switch (cmd)
                {
                    case "ready":
                        _uiReady = true;
                        PushConfig();
                        if (_update != null) PostUpdate(false);
                        break;
                    case "checkUpdates":
                        _ = CheckUpdatesAsync(true);
                        break;
                    case "downloadUpdate":
                        if (_update != null)
                        {
                            string url = IsInstalled ? _update.SetupUrl : _update.ZipUrl;
                            OpenUrl(string.IsNullOrEmpty(url) ? _update.PageUrl : url);
                        }
                        break;
                    case "openIssue":
                        OpenUrl("https://github.com/ageldev/OpenStalkBridge/issues/new/choose");
                        break;
                    case "openDiscussion":
                        OpenUrl("https://github.com/ageldev/OpenStalkBridge/discussions");
                        break;
                    case "openReleaseNotes":
                        OpenUrl(_update?.PageUrl ?? UpdateChecker.ReleasesPage);
                        break;
                    case "skipUpdate":
                        if (_update != null)
                        {
                            _cfg.SkippedVersion = _update.Version;
                            SaveQuiet();
                            PostUpdate(false);
                        }
                        break;
                    case "saveConfig":
                        ApplyConfigFromUi(root.GetProperty("config").GetRawText());
                        break;
                    case "theme":
                        SetDarkTitleBar(root.TryGetProperty("dark", out var d) && d.GetBoolean());
                        break;
                    case "releaseAll":
                        _engine.ReleaseAll("manual");
                        break;
                    case "stuck":
                        if (!Visible || WindowState == FormWindowState.Minimized) break;
                        if (!_cfg.PanelSoftware) PanelWithoutGpu();
                        else if (Environment.TickCount64 - _wokeAt > 60000) { _wokeAt = Environment.TickCount64; Log.Write("The dashboard is not being drawn"); }
                        break;
                    case "drawn":
                        long gap = root.TryGetProperty("ms", out var gapEl) ? gapEl.GetInt64() : 0;
                        if (gap > 0) Log.Write($"The dashboard is drawn again after {gap} ms");
                        break;
                    case "toggleSpeedLimit":
                        _engine.ToggleSpeedLimitMode();
                        break;
                    case "resetMapping":
                        _cfg.ResetBindings(root.TryGetProperty("profile", out var rp) ? rp.GetString() ?? "truck" : "truck");
                        _cfg.DefaultsVersion = AppConfig.CurrentDefaultsVersion;
                        SaveQuiet();
                        PushConfig();
                        break;
                    case "refreshDevices":
                        Post(new { type = "devices", devices = DeviceList() });
                        break;
                    case "install":
                        Install(root.GetProperty("game").GetString() ?? "");
                        break;
                    case "openOmsiPlugins":
                        AllowOpenOmsiPlugins();
                        break;
                    case "acevoKeysCheck":
                    {
                        var miss = AcEvoBindings.Missing(_cfg.AcEvo);
                        Post(new { type = "acevoKeys", check = true, pending = _acKeysPending, found = miss != null, missing = miss ?? new List<string>() });
                        break;
                    }
                    case "acevoKeysApply":
                        ApplyAcEvoKeys(false);
                        break;
                    case "restartAdmin":
                        if (Elevation.RestartAsAdmin()) { _exiting = true; Close(); }
                        break;
                    case "exportLogs":
                        ExportLogs();
                        break;
                    case "openLogFolder":
                        string dir = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "OpenStalkBridge");
                        try { System.Diagnostics.Process.Start("explorer.exe", dir); } catch { }
                        break;
                }
            }
            catch (Exception ex)
            {
                Log.Write("UI message error: " + ex.Message);
            }
        }

        private void ApplyConfigFromUi(string json)
        {
            var incoming = JsonSerializer.Deserialize<AppConfig>(json, JsonOpts);
            if (incoming == null) return;
            incoming.Names ??= new GameInputNames();
            incoming.Bindings ??= new List<Binding>();
            incoming.GameBindings ??= new Dictionary<string, List<Binding>>();
            if (string.IsNullOrEmpty(incoming.LastGamePath)) incoming.LastGamePath = _cfg.LastGamePath;
            incoming.DefaultsVersion = Math.Max(incoming.DefaultsVersion, _cfg.DefaultsVersion);
            incoming.SkippedVersion = _cfg.SkippedVersion; // only changed by "Skip this version"
            incoming.LastTruckGame = _cfg.LastTruckGame;
            incoming.PanelSoftware = _cfg.PanelSoftware;
            incoming.LastGame = _cfg.LastGame;             // only changed by the app (game detection)
            incoming.AcEvo ??= new AcEvoKeys();
            bool updatesTurnedOn = incoming.CheckForUpdates && !_cfg.CheckForUpdates;
            if (incoming.StartWithWindows != AutoStart.IsEnabled()) AutoStart.Set(incoming.StartWithWindows);
            _cfg = incoming;
            ApplyDeviceIds();
            SaveQuiet();
            if (updatesTurnedOn) _ = CheckUpdatesAsync(false);
        }

        // ==========================================================================================
        // Updates
        // ==========================================================================================

        /// <summary>Installed with the Setup (Inno Setup puts its uninstaller next to the exe) or portable.</summary>
        private static bool IsInstalled => File.Exists(Path.Combine(AppContext.BaseDirectory, "unins000.exe"));

        /// <summary>
        /// Asks GitHub for the latest release. Automatic checks respect the setting and stay silent on errors;
        /// a manual check (button in Settings) always runs and reports the result.
        /// </summary>
        private async System.Threading.Tasks.Task CheckUpdatesAsync(bool manual)
        {
            if (_updChecking) return;
            if (!manual && !_cfg.CheckForUpdates) return;
            _updChecking = true;
            if (manual) Post(new { type = "update", status = "checking", current = AppVersion });
            UpdateInfo? info;
            try { info = await UpdateChecker.GetLatestAsync(); }
            finally { _updChecking = false; }

            if (info == null)
            {
                if (manual) Post(new { type = "update", status = "error", current = AppVersion });
                return;
            }
            if (!UpdateChecker.IsNewer(info.Version, AppVersion))
            {
                _update = null;
                Log.Write($"Update check: {AppVersion} is the latest version");
                if (manual) Post(new { type = "update", status = "latest", current = AppVersion });
                else Post(new { type = "update", status = "none", current = AppVersion });
                return;
            }

            bool isNew = _update?.Version != info.Version;
            _update = info;
            if (isNew) Log.Write($"Update available: {info.Version} (installed {AppVersion})");
            PostUpdate(manual);

            bool skipped = info.Version == _cfg.SkippedVersion;
            if (!manual && !skipped && !Visible && !_updBalloonShown)
            {
                _updBalloonShown = true;
                try { _tray.ShowBalloonTip(6000, "OpenStalk Bridge", string.Format(TrayStrings()[4], info.Version), ToolTipIcon.Info); } catch { }
            }
        }

        /// <summary>Tell the UI about the known update. manual = the user asked, so show it even if skipped.</summary>
        private void PostUpdate(bool manual)
        {
            if (_update == null) return;
            Post(new
            {
                type = "update",
                status = "available",
                version = _update.Version,
                current = AppVersion,
                skipped = !manual && _update.Version == _cfg.SkippedVersion,
                installed = IsInstalled,
                notes = _update.Notes,
            });
        }

        private static void OpenUrl(string url)
        {
            if (!url.StartsWith("https://github.com/", StringComparison.OrdinalIgnoreCase)) return; // only our release links
            try { System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(url) { UseShellExecute = true }); }
            catch (Exception ex) { Log.Write("Could not open browser: " + ex.Message); }
        }

        private void SaveQuiet()
        {
            try { _cfg.Save(); }
            catch (Exception ex) { Log.Write("Could not save config: " + ex.Message); }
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

        private object? _gamesStatus;

        private bool _bngAutoTried;
        private string _omsiAutoFor = "";   // the trigger list the plugin was last put in place for

        /// <summary>Trigger names the user typed for "Game control" in the OMSI layout.</summary>
        private List<string> OmsiCustomTriggers()
        {
            var list = new List<string>();
            foreach (var b in _cfg.BindingsFor("omsi"))
                if ((b.Function == Fn.GameInputPulse || b.Function == Fn.GameInputHold) && !string.IsNullOrWhiteSpace(b.Param))
                    list.Add(b.Param.Trim());

            return list;
        }

        private System.Threading.Tasks.Task? _omsiScan;
        private string _omsiScanOf = "";
        private volatile bool _omsiNewBuses;      // read while the game runs: the plugin's list is a game start behind
        private long _omsiTryAt;

        /// <summary>
        /// Reads the installed OMSI buses in the background: at the start, and again when a bus was added. True once that is done
        /// (the plugin is put in place after it, because its list holds the names those buses use).
        /// </summary>
        private bool OmsiBusesRead()
        {
            if (!_cfg.OmsiEnabled) return true;
            if (_omsiScan != null && !_omsiScan.IsCompleted) return false;
            var roots = GameLocator.OmsiRoots(_cfg.OmsiPath, _cfg.OpenOmsiPath);
            foreach (string r in OpenOmsi.ContentFolders(OpenOmsiFolder)) roots.Add(r);
            string of = "";
            foreach (string r in roots)
                try
                {
                    var v = new System.IO.DirectoryInfo(System.IO.Path.Combine(r, "Vehicles"));
                    if (!v.Exists) continue;
                    // every bus folder counts: Steam makes the folder first and fills it later
                    long sum = 0; int n = 0;
                    foreach (var d in v.EnumerateDirectories()) { n++; sum = unchecked(sum * 31 + d.LastWriteTimeUtc.Ticks + d.Name.GetHashCode()); }
                    of += v.FullName + ":" + n + ":" + sum + ";";
                }
                catch { }
            if (of.Length == 0 || of == _omsiScanOf) return true;
            bool playing = GameLocator.OmsiBusList != null && GameLocator.OmsiRunning();
            if (playing && !_omsi.UnknownBus) return true;   // later: do not take disk time from the game (unless the bus being driven is a new one)
            string? loaded = playing ? GameLocator.OmsiLoadedOpl ?? GameLocator.BuildOmsiOpl(Array.Empty<string>()) : null;
            int before = GameLocator.OmsiBusList?.List.Count ?? 0;
            _omsiScanOf = of;
            _omsiScan = System.Threading.Tasks.Task.Factory.StartNew(() =>
            {
                try
                {
                    System.Threading.Thread.CurrentThread.Priority = System.Threading.ThreadPriority.BelowNormal;
                    long t = Environment.TickCount64;
                    var b = OmsiBuses.Scan(roots);
                    GameLocator.OmsiLoadedOpl = loaded;
                    GameLocator.OmsiBusList = b;
                    Log.Write($"OMSI: read the controls of {b.List.Count} buses in {Environment.TickCount64 - t} ms" + (b.SlowestMs > 500 ? $", longest {b.Slowest} {b.SlowestMs} ms" : "") + (b.Unread > 0 ? $" ({b.Unread} files could not be read: {b.UnreadWhy})" : ""));
                    if (playing && b.List.Count > before) _omsiNewBuses = true;
                }
                catch (Exception ex) { Log.Write("OMSI: the buses could not be read: " + ex.Message); }
            }, System.Threading.CancellationToken.None, System.Threading.Tasks.TaskCreationOptions.LongRunning, System.Threading.Tasks.TaskScheduler.Default);
            _omsiScan.ContinueWith(_ => BeginInvokeSafe(() => { if (!_pipe.Connected) RefreshGameStatus(); }));      // the plugin's list right away, not at the next check
            return false;
        }

        // Looking for the games reads the disk and the list of running programs, which can take most of a second. It runs beside the
        // main loop: done in it, the stalk and the dashboard stood still for that time every few seconds.
        private bool _statusBusy, _statusAgain;
        private void RefreshGameStatus()
        {
            if (_statusBusy) { _statusAgain = true; return; }
            _statusBusy = true;
            System.Threading.Tasks.Task.Run(() =>
            {
                object? st = null;
                try { st = ReadGameStatus(); }
                catch (Exception ex) { Log.Write("Game check: " + ex.Message); }
                BeginInvokeSafe(() =>
                {
                    _statusBusy = false;
                    if (st != null) _gamesStatus = st;
                    if (_statusAgain) { _statusAgain = false; RefreshGameStatus(); }
                });
            });
        }

        private object ReadGameStatus()
        {
            var bng = GameLocator.CheckBeamNg();
            // like the ETS2 / ATS plugin: put the BeamNG mod in place by itself (and update it after an app update)
            if (bng.Found && !bng.Current && _cfg.BeamNgEnabled && !_bngAutoTried)
            {
                _bngAutoTried = true;   // once per start; the setup card has a button for another try
                try
                {
                    string? dest = GameLocator.InstallBeamNg();
                    if (dest != null) { Log.Write("BeamNG mod installed to " + dest); bng = GameLocator.CheckBeamNg(); }
                }
                catch (Exception ex) { Log.Write("BeamNG mod could not be installed: " + ex.Message); }
            }
            // openOMSI keeps its own plugins folder: remember where it is the first time it runs
            if (_cfg.OmsiEnabled && string.IsNullOrEmpty(_cfg.OpenOmsiPath))
            {
                string? oo = GameLocator.OpenOmsiFolder();
                if (oo != null) { _cfg.OpenOmsiPath = oo; BeginInvokeSafe(() => { _cfg.OpenOmsiPath = oo; SaveQuiet(); }); Log.Write("openOMSI found: " + oo + " (the plugin goes to its plugins folder too - restart openOMSI once)"); _omsiAutoFor = "-"; }
            }
            var om = GameLocator.CheckOmsi(_cfg.OmsiPath, _cfg.OpenOmsiPath, OmsiCustomTriggers());
            // same as BeamNG: put the plugin in place by itself (OMSI keeps it locked while running, so try once)
            bool omsiRuns = GameLocator.OmsiRunning();
            bool busesRead = OmsiBusesRead();
            if (!omsiRuns) _omsiDllWaits &= om.Found && !om.Current;
            if (_omsiDllWaits && !_omsi.Connected) { _omsiTryAt = 0; _omsiAutoFor = ""; }     // closed, or only the launcher is open: now it can go in
            if (!omsiRuns && busesRead) GameLocator.OmsiLoadedOpl = GameLocator.OmsiNextOpl = null;
            if (!busesRead && om.Installed) om.Current = true;   // not known yet: do not call it out of date
            if (busesRead && om.Installed && !om.Current && _cfg.OmsiEnabled && Environment.TickCount64 >= _omsiTryAt)
            {
                try
                {
                    foreach (string omsiRoot in GameLocator.OmsiRoots(_cfg.OmsiPath, _cfg.OpenOmsiPath))
                    {
                        string? was = GameLocator.UpdateOmsiList(omsiRoot, OmsiCustomTriggers());
                        if (was == null) continue;
                        // until the game starts anew its plugin goes on with the list it has
                        if (omsiRuns && IsRunningOmsi(omsiRoot))
                        {
                            GameLocator.OmsiLoadedOpl ??= was;
                            GameLocator.OmsiNextOpl = File.ReadAllText(Path.Combine(omsiRoot, "plugins", GameLocator.OmsiOpl));
                        }
                        Log.Write("OMSI: the plugin's list was brought up to date in " + omsiRoot + (omsiRuns ? " (the game reads it when it starts the next time)" : ""));
                    }
                }
                catch (Exception ex) { Log.Write("OMSI: the plugin's list could not be written: " + ex.Message); _omsiTryAt = Environment.TickCount64 + 60000; }
                om = GameLocator.CheckOmsi(_cfg.OmsiPath, _cfg.OpenOmsiPath, OmsiCustomTriggers());
            }
            string omsiFor = "";
            try { if (om.Found) omsiFor = GameLocator.BuildOmsiOpl(OmsiCustomTriggers()); } catch { }
            if (busesRead && om.Found && !om.Current && _cfg.OmsiEnabled && _omsiAutoFor != omsiFor && Environment.TickCount64 >= _omsiTryAt)
            {
                _omsiAutoFor = omsiFor;
                try
                {
                    foreach (string omsiRoot in GameLocator.OmsiRoots(_cfg.OmsiPath, _cfg.OpenOmsiPath))
                    {
                        // (the game keeps the file locked once it has loaded it; while only its launcher is open this works)
                        if (GameLocator.CheckOmsiAt(omsiRoot, OmsiCustomTriggers()).Current) continue;
                        bool live = omsiRuns && IsRunningOmsi(omsiRoot), missing = !File.Exists(Path.Combine(omsiRoot, "plugins", GameLocator.OmsiDll));
                        try
                        {
                            Log.Write("OMSI plugin installed to " + GameLocator.InstallOmsi(omsiRoot, OmsiCustomTriggers()));
                            if (live || !omsiRuns) _omsiDllWaits = false;
                            // the very first time: a game that is open already has not loaded it
                            if (live && missing && _cfg.OmsiNotice) { var n = NoticeStrings(); BeginInvokeSafe(() => Notice(n[2], n[6], true)); }
                        }
                        catch (Exception ex) when (omsiRuns && ex is IOException or UnauthorizedAccessException)
                        {
                            if (!live || !GameLocator.OmsiDllIsOld(omsiRoot)) throw;
                            if (!_omsiDllWaits) Log.Write("OMSI: the plugin is in use by the running game, it is updated once the game is closed");
                            _omsiDllWaits = true;
                        }
                        om = GameLocator.CheckOmsi(_cfg.OmsiPath, _cfg.OpenOmsiPath, OmsiCustomTriggers());
                    }
                }
                catch (Exception ex) { Log.Write("OMSI plugin could not be installed: " + ex.Message); if (ex is IOException) { _omsiAutoFor = ""; _omsiTryAt = Environment.TickCount64 + 60000; } }
            }
            return new
            {
                ets2 = GameLocator.Check(GameLocator.Ets2Folder, "eurotrucks2.exe", _cfg.LastGamePath),
                ats = GameLocator.Check(GameLocator.AtsFolder, "amtrucks.exe", _cfg.LastGamePath),
                beamng = bng,
                beamngRunning = _cfg.BeamNgEnabled && GameLocator.BeamNgRunning(),
                beamngMods = GameLocator.BeamNgModsFolder() ?? "",
                omsi = om,
                openomsi = _cfg.OmsiEnabled ? OpenOmsi.Check(OpenOmsiFolder) : new OpenOmsi.State(),
                omsiRunning = _cfg.OmsiEnabled && GameLocator.OmsiRunning(),
                omsiFolder = GameLocator.FindOmsi(_cfg.OmsiPath) ?? "",
            };
        }

        private void Install(string game)
        {
            if (game == "omsi" || game == "omsiPick")
            {
                try
                {
                    var roots = game == "omsi" ? GameLocator.OmsiRoots(_cfg.OmsiPath, _cfg.OpenOmsiPath) : new List<string>();
                    if (roots.Count == 0)
                    {
                        // openOMSI or OMSI 2 outside Steam: let the user point at the game
                        using var dlg = new OpenFileDialog { Filter = "OMSI 2 / openOMSI|*.exe", Title = "Select Omsi.exe (or the openOMSI program)" };
                        if (dlg.ShowDialog(this) != DialogResult.OK) return;
                        string? picked = Path.GetDirectoryName(dlg.FileName);
                        if (string.IsNullOrEmpty(picked)) return;
                        if (Path.GetFileName(dlg.FileName).StartsWith("openomsi", StringComparison.OrdinalIgnoreCase)) _cfg.OpenOmsiPath = picked;
                        else _cfg.OmsiPath = picked;
                        SaveQuiet();
                        roots = GameLocator.OmsiRoots(_cfg.OmsiPath, _cfg.OpenOmsiPath);
                    }
                    foreach (string omsiRoot in roots)
                        Log.Write("OMSI plugin installed to " + GameLocator.InstallOmsi(omsiRoot, OmsiCustomTriggers()));
                    RefreshGameStatus();
                    ToastKey("tOmsiInstalled", "ok", "OMSI plugin installed. Restart the game if it is running.");
                }
                catch (IOException ex) { ToastKey("tCopyFail", "err", "Could not copy the plugin (is the game running?) " + ex.Message, new { msg = ex.Message }); }
                catch (Exception ex) { Toast(ex.Message, "err"); }
                return;
            }
            if (game == "beamng")
            {
                try
                {
                    string? dest = GameLocator.InstallBeamNg();
                    if (dest == null) { ToastKey("tBngNotFound", "err", "BeamNG.drive was not found - start it once, then try again."); return; }
                    Log.Write("BeamNG mod installed to " + dest);
                    RefreshGameStatus();
                    ToastKey("tBngInstalled", "ok", "BeamNG mod installed. If BeamNG is running, restart it once.");
                }
                catch (IOException ex) { ToastKey("tCopyFail", "err", "Could not copy the mod (is BeamNG running?) " + ex.Message, new { msg = ex.Message }); }
                catch (Exception ex) { Toast(ex.Message, "err"); }
                return;
            }
            string? root;
            string label;
            if (game == "ets2") { root = GameLocator.FindGame(GameLocator.Ets2Folder); label = "ETS2"; }
            else if (game == "ats") { root = GameLocator.FindGame(GameLocator.AtsFolder); label = "ATS"; }
            else
            {
                using var dlg = new OpenFileDialog { Filter = "Game executable|eurotrucks2.exe;amtrucks.exe", Title = "Select eurotrucks2.exe or amtrucks.exe" };
                if (dlg.ShowDialog(this) != DialogResult.OK) return;
                root = GameLocator.RootFromExe(dlg.FileName);
                label = "ETS2/ATS";
            }

            if (root == null)
            {
                ToastKey("tNotFound", "err", $"{label} was not found in your Steam libraries - use 'Choose game folder...'", new { game = label });
                return;
            }
            try
            {
                string dest = GameLocator.Install(root);
                _cfg.LastGamePath = root;
                SaveQuiet();
                Log.Write("Plugin installed to " + dest);
                RefreshGameStatus();
                ToastKey("tInstalled", "ok", $"Plugin installed for {label}. Restart the game and confirm the SDK dialog.", new { game = label });
            }
            catch (UnauthorizedAccessException)
            {
                ToastKey("tDenied", "err", "Access denied - close the game or run OpenStalk Bridge once as administrator.");
            }
            catch (IOException ex)
            {
                ToastKey("tCopyFail", "err", "Could not copy the plugin (is the game running?) " + ex.Message, new { msg = ex.Message });
            }
            catch (Exception ex)
            {
                Toast(ex.Message, "err");
            }
        }
    }
}
