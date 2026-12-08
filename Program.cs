using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Imaging;
using System.IO;
using System.Linq;
using System.Net.Http;
using System.Runtime.InteropServices;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Forms;
using Microsoft.Win32;
using Telegram.Bot;
using Telegram.Bot.Polling;
using Telegram.Bot.Types;
using Telegram.Bot.Types.Enums;
using Telegram.Bot.Types.ReplyMarkups;
using Color = System.Drawing.Color;
using File = System.IO.File;

namespace PCControlPro
{
    static class Program
    {
        public const string AppVersion = "1.0.1";
        public const string GithubRepo = "Yumekovs/PC-Control-Pro";
        public static string DataDir = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "PC_Control_Pro");
        public static string CfgFile = Path.Combine(DataDir, "config.json");

        [STAThread]
        static void Main()
        {
            Directory.CreateDirectory(DataDir);
            ApplicationConfiguration.Initialize();
            Application.Run(new MainForm());
        }
    }

    public class AppConfig
    {
        public string Token { get; set; } = "";
        public string Ids { get; set; } = "";
        public bool AutoBot { get; set; } = false;
        public bool StartMin { get; set; } = false;
        public bool CloseTray { get; set; } = true;
        public bool AutoUpdate { get; set; } = true;
        public int RamMinutes { get; set; } = 0;
        public Dictionary<string, bool> Mods { get; set; } = new()
        {
            ["screen"] = true, ["stats"] = true, ["ram"] = true,
            ["procs"] = true, ["media"] = true, ["power"] = true
        };
    }

    public class MainForm : Form
    {
        [DllImport("psapi.dll")] static extern bool EmptyWorkingSet(IntPtr hProcess);
        [DllImport("user32.dll")] static extern void keybd_event(byte bVk, byte bScan, uint dwFlags, UIntPtr dwExtraInfo);
        [DllImport("user32.dll")] static extern bool LockWorkStation();
        [DllImport("user32.dll")] static extern IntPtr SendMessage(IntPtr hWnd, uint Msg, IntPtr wParam, IntPtr lParam);
        [DllImport("dwmapi.dll")] static extern int DwmSetWindowAttribute(IntPtr hwnd, int attr, ref int attrValue, int attrSize);

        [StructLayout(LayoutKind.Sequential)]
        struct MEMORYSTATUSEX { public uint dwLength, dwMemoryLoad; public ulong ullTotalPhys, ullAvailPhys, ullTotalPageFile, ullAvailPageFile, ullTotalVirtual, ullAvailVirtual, ullAvailExtendedVirtual; }
        [DllImport("kernel32.dll")] static extern bool GlobalMemoryStatusEx(ref MEMORYSTATUSEX lpBuffer);

        private AppConfig cfg;
        private TelegramBotClient bot;
        private CancellationTokenSource cts;
        private bool isRunning = false;

        private Panel pnlHome, pnlMods, pnlCfg;
        private Button btnNavHome, btnNavMods, btnNavCfg, btnStart;
        private TextBox txtToken, txtIds, txtLogs;
        private CheckBox chkWin, chkAutoBot, chkMin, chkTray, chkAutoUpd;
        private ComboBox cmbRam;
        private Label lblStatus, lblRam, lblUp;
        private NotifyIcon tray;
        private Dictionary<string, CheckBox> modChecks = new();
        private System.Windows.Forms.Timer ramTimer = new(), uiTimer = new();
        private Point dragOffset;

        public MainForm()
        {
            cfg = LoadConfig();
            Text = $"PC Control Pro v{Program.AppVersion}";
            Size = new Size(780, 520);
            StartPosition = FormStartPosition.CenterScreen;
            BackColor = Color.FromArgb(15, 17, 21);
            ForeColor = Color.White;
            FormBorderStyle = FormBorderStyle.None;

            BuildUI();
            SetupTray();
            SetupTimers();

            if (cfg.AutoUpdate) Task.Run(() => CheckUpdatesAsync(true));
            if (cfg.AutoBot && !string.IsNullOrWhiteSpace(cfg.Token)) _ = ToggleBotAsync();
        }

        protected override void OnLoad(EventArgs e)
        {
            base.OnLoad(e);
            Region = Region.FromHrgn(CreateRoundRectRgn(0, 0, Width, Height, 18, 18));
            if (cfg.StartMin) Hide();
        }

        [DllImport("gdi32.dll")] static extern IntPtr CreateRoundRectRgn(int nLeftRect, int nTopRect, int nRightRect, int nBottomRect, int nWidthEllipse, int nHeightEllipse);

        private void RoundControl(Control c, int radius) =>
            c.Region = Region.FromHrgn(CreateRoundRectRgn(0, 0, c.Width, c.Height, radius, radius));

        private Button MakeBtn(string text, Color bg, Color hover, Point loc, Size sz)
        {
            var b = new Button
            {
                Text = text, BackColor = bg, ForeColor = Color.White,
                FlatStyle = FlatStyle.Flat, Font = new Font("Segoe UI", 9.5f, FontStyle.Bold),
                Location = loc, Size = sz, Cursor = Cursors.Hand
            };
            b.FlatAppearance.BorderSize = 0;
            b.MouseEnter += (s, e) => { if (b.BackColor != Color.FromArgb(46, 52, 68)) b.BackColor = hover; };
            b.MouseLeave += (s, e) => { if (b.BackColor != Color.FromArgb(46, 52, 68)) b.BackColor = bg; };
            RoundControl(b, 10);
            return b;
        }

        private void BuildUI()
        {
            var topBar = new Panel { Dock = DockStyle.Top, Height = 38, BackColor = Color.FromArgb(20, 22, 28) };
            var lblTitle = new Label { Text = $"  ⚡  PC Control Pro  •  v{Program.AppVersion}", Font = new Font("Segoe UI", 9.5f, FontStyle.Bold), ForeColor = Color.Silver, Location = new Point(12, 9), AutoSize = true };
            var btnMin = MakeBtn("—", Color.Transparent, Color.FromArgb(40, 44, 55), new Point(700, 4), new Size(34, 30));
            var btnClose = MakeBtn("✕", Color.Transparent, Color.FromArgb(218, 54, 51), new Point(738, 4), new Size(34, 30));
            btnMin.Click += (s, e) => WindowState = FormWindowState.Minimized;
            btnClose.Click += (s, e) => Close();

            topBar.MouseDown += (s, e) => { if (e.Button == MouseButtons.Left) dragOffset = e.Location; };
            topBar.MouseMove += (s, e) => { if (e.Button == MouseButtons.Left) Location = new Point(Left + e.X - dragOffset.X, Top + e.Y - dragOffset.Y); };
            lblTitle.MouseDown += (s, e) => { if (e.Button == MouseButtons.Left) dragOffset = e.Location; };
            lblTitle.MouseMove += (s, e) => { if (e.Button == MouseButtons.Left) Location = new Point(Left + e.X - dragOffset.X, Top + e.Y - dragOffset.Y); };
            topBar.Controls.AddRange(new Control[] { lblTitle, btnMin, btnClose });

            var sidebar = new Panel { Dock = DockStyle.Left, Width = 190, BackColor = Color.FromArgb(20, 22, 28) };
            btnNavHome = MakeBtn("🏠   Главная", Color.FromArgb(46, 52, 68), Color.FromArgb(35, 39, 50), new Point(14, 20), new Size(162, 40));
            btnNavMods = MakeBtn("🧩   Модули", Color.Transparent, Color.FromArgb(35, 39, 50), new Point(14, 68), new Size(162, 40));
            btnNavCfg = MakeBtn("⚙️   Настройки", Color.Transparent, Color.FromArgb(35, 39, 50), new Point(14, 116), new Size(162, 40));
            btnNavHome.TextAlign = btnNavMods.TextAlign = btnNavCfg.TextAlign = ContentAlignment.MiddleLeft;
            btnNavHome.Padding = btnNavMods.Padding = btnNavCfg.Padding = new Padding(14, 0, 0, 0);

            btnNavHome.Click += (s, e) => SwitchTab(pnlHome, btnNavHome);
            btnNavMods.Click += (s, e) => SwitchTab(pnlMods, btnNavMods);
            btnNavCfg.Click += (s, e) => SwitchTab(pnlCfg, btnNavCfg);

            var statusCard = new Panel { BackColor = Color.FromArgb(27, 30, 38), Location = new Point(14, 415), Size = new Size(162, 44) };
            RoundControl(statusCard, 10);
            lblStatus = new Label { Text = "●  ОФЛАЙН", ForeColor = Color.FromArgb(248, 81, 73), Font = new Font("Segoe UI", 10, FontStyle.Bold), Location = new Point(16, 12), AutoSize = true };
            statusCard.Controls.Add(lblStatus);

            sidebar.Controls.AddRange(new Control[] { btnNavHome, btnNavMods, btnNavCfg, statusCard });

            var mainArea = new Panel { Dock = DockStyle.Fill };
            pnlHome = new Panel { Dock = DockStyle.Fill };
            pnlMods = new Panel { Dock = DockStyle.Fill, Visible = false };
            pnlCfg = new Panel { Dock = DockStyle.Fill, Visible = false };

            var cardRam = new Panel { BackColor = Color.FromArgb(24, 27, 35), Location = new Point(20, 18), Size = new Size(265, 74) };
            RoundControl(cardRam, 12);
            lblRam = new Label { Text = "ОЗУ (RAM): ...%", Font = new Font("Segoe UI", 13, FontStyle.Bold), ForeColor = Color.FromArgb(88, 166, 255), Location = new Point(16, 23), AutoSize = true };
            cardRam.Controls.Add(lblRam);

            var cardUp = new Panel { BackColor = Color.FromArgb(24, 27, 35), Location = new Point(300, 18), Size = new Size(265, 74) };
            RoundControl(cardUp, 12);
            lblUp = new Label { Text = "Аптайм: ...", Font = new Font("Segoe UI", 12.5f, FontStyle.Bold), ForeColor = Color.FromArgb(63, 185, 80), Location = new Point(16, 24), AutoSize = true };
            cardUp.Controls.Add(lblUp);

            btnStart = MakeBtn("▶  Запустить бота", Color.FromArgb(35, 134, 54), Color.FromArgb(46, 160, 67), new Point(20, 106), new Size(230, 42));
            btnStart.Click += async (s, e) => await ToggleBotAsync();

            var btnRam = MakeBtn("🧹  Очистить ОЗУ", Color.FromArgb(31, 111, 235), Color.FromArgb(56, 139, 253), new Point(262, 106), new Size(170, 42));
            btnRam.Click += (s, e) => CleanRam(false);

            var btnClr = MakeBtn("Очистить", Color.FromArgb(45, 50, 62), Color.FromArgb(60, 66, 82), new Point(444, 106), new Size(121, 42));
            btnClr.Click += (s, e) => txtLogs.Clear();

            var logWrap = new Panel { BackColor = Color.FromArgb(22, 24, 31), Location = new Point(20, 162), Size = new Size(545, 270), Padding = new Padding(10) };
            RoundControl(logWrap, 12);
            txtLogs = new TextBox { Multiline = true, ReadOnly = true, Dock = DockStyle.Fill, BorderStyle = BorderStyle.None, ScrollBars = ScrollBars.Vertical, BackColor = Color.FromArgb(22, 24, 31), ForeColor = Color.Gainsboro, Font = new Font("Consolas", 9.5f) };
            logWrap.Controls.Add(txtLogs);
            pnlHome.Controls.AddRange(new Control[] { cardRam, cardUp, btnStart, btnRam, btnClr, logWrap });
            // --- Вкладка Модули ---
            pnlMods.Controls.Add(new Label { Text = "Активные модули Telegram-бота:", Font = new Font("Segoe UI", 12, FontStyle.Bold), Location = new Point(22, 18), AutoSize = true });
            var modList = new (string key, string title)[] {
                ("screen", "📸  Скриншот экрана"), ("stats", "📊  Состояние ПК"),
                ("ram", "🧹  Очистка ОЗУ"), ("procs", "⚙️  Диспетчер процессов"),
                ("media", "🔊  Управление звуком и плеером"), ("power", "🔌  Питание, сон и гашение экрана")
            };
            int y = 60;
            foreach (var m in modList)
            {
                var chk = new CheckBox { Text = m.title, Checked = cfg.Mods.GetValueOrDefault(m.key, true), ForeColor = Color.White, Font = new Font("Segoe UI", 10.5f), Location = new Point(24, y), AutoSize = true };
                modChecks[m.key] = chk;
                pnlMods.Controls.Add(chk);
                y += 38;
            }
            var btnSaveMods = MakeBtn("💾  Применить модули", Color.FromArgb(35, 134, 54), Color.FromArgb(46, 160, 67), new Point(22, y + 12), new Size(210, 40));
            btnSaveMods.Click += (s, e) => { SaveConfig(); Log("Модули сохранены. Перезапустите бота."); };
            pnlMods.Controls.Add(btnSaveMods);

            // --- Вкладка Настройки ---
            pnlCfg.Controls.Add(new Label { Text = "BOT TOKEN (@BotFather):", ForeColor = Color.Silver, Location = new Point(22, 16), AutoSize = true });
            txtToken = new TextBox { Text = cfg.Token, UseSystemPasswordChar = true, BackColor = Color.FromArgb(28, 31, 39), ForeColor = Color.White, BorderStyle = BorderStyle.FixedSingle, Font = new Font("Segoe UI", 10), Location = new Point(22, 38), Width = 485 };
            var btnEye = MakeBtn("👁", Color.FromArgb(45, 50, 62), Color.FromArgb(60, 66, 82), new Point(515, 37), new Size(45, 27));
            btnEye.Click += (s, e) => txtToken.UseSystemPasswordChar = !txtToken.UseSystemPasswordChar;

            pnlCfg.Controls.Add(new Label { Text = "Ваш Telegram ID (через запятую):", ForeColor = Color.Silver, Location = new Point(22, 75), AutoSize = true });
            txtIds = new TextBox { Text = cfg.Ids, BackColor = Color.FromArgb(28, 31, 39), ForeColor = Color.White, BorderStyle = BorderStyle.FixedSingle, Font = new Font("Segoe UI", 10), Location = new Point(22, 98), Width = 538 };

            chkWin = new CheckBox { Text = "Запускать с Windows", Checked = IsWinAuto(), ForeColor = Color.White, Location = new Point(22, 140), AutoSize = true };
            chkWin.CheckedChanged += (s, e) => SetWinAuto(chkWin.Checked);
            chkAutoBot = new CheckBox { Text = "Автостарт бота при открытии", Checked = cfg.AutoBot, ForeColor = Color.White, Location = new Point(22, 170), AutoSize = true };
            chkMin = new CheckBox { Text = "Запускать свернутым в трей", Checked = cfg.StartMin, ForeColor = Color.White, Location = new Point(22, 200), AutoSize = true };
            chkTray = new CheckBox { Text = "Сворачивать по крестику", Checked = cfg.CloseTray, ForeColor = Color.White, Location = new Point(22, 230), AutoSize = true };
            chkAutoUpd = new CheckBox { Text = "Автообновление с GitHub", Checked = cfg.AutoUpdate, ForeColor = Color.White, Location = new Point(22, 260), AutoSize = true };

            pnlCfg.Controls.Add(new Label { Text = "Автоочистка ОЗУ:", ForeColor = Color.Silver, Location = new Point(320, 142), AutoSize = true });
            cmbRam = new ComboBox { DropDownStyle = ComboBoxStyle.DropDownList, BackColor = Color.FromArgb(28, 31, 39), ForeColor = Color.White, FlatStyle = FlatStyle.Flat, Location = new Point(320, 166), Width = 240 };
            cmbRam.Items.AddRange(new object[] { "Выкл", "Каждые 15 мин", "Каждые 30 мин", "Каждый 1 час", "Каждые 2 часа" });
            cmbRam.SelectedIndex = cfg.RamMinutes switch { 15 => 1, 30 => 2, 60 => 3, 120 => 4, _ => 0 };

            var btnSave = MakeBtn("💾  Сохранить", Color.FromArgb(35, 134, 54), Color.FromArgb(46, 160, 67), new Point(22, 310), new Size(165, 40));
            btnSave.Click += (s, e) => { SaveConfig(); Log("Настройки сохранены."); };

            var btnUpd = MakeBtn("🔄  Обновления", Color.FromArgb(31, 111, 235), Color.FromArgb(56, 139, 253), new Point(200, 310), new Size(175, 40));
            btnUpd.Click += async (s, e) => await CheckUpdatesAsync(false);

            var btnDir = MakeBtn("📂  AppData", Color.FromArgb(45, 50, 62), Color.FromArgb(60, 66, 82), new Point(388, 310), new Size(172, 40));
            btnDir.Click += (s, e) => Process.Start("explorer.exe", Program.DataDir);

            pnlCfg.Controls.AddRange(new Control[] { txtToken, btnEye, txtIds, chkWin, chkAutoBot, chkMin, chkTray, chkAutoUpd, cmbRam, btnSave, btnUpd, btnDir });

            var link = new LinkLabel { Text = "t.me/Yumekovs", LinkColor = Color.FromArgb(88, 166, 255), Location = new Point(470, 445), AutoSize = true };
            link.LinkClicked += (s, e) => Process.Start(new ProcessStartInfo("https://" + "t.me/Yumekovs") { UseShellExecute = true });

            mainArea.Controls.AddRange(new Control[] { pnlHome, pnlMods, pnlCfg, link });
            Controls.AddRange(new Control[] { mainArea, sidebar, topBar });
            Log($"PC Control Pro v{Program.AppVersion} готов к работе.");
        }

        private void SwitchTab(Panel target, Button activeBtn)
        {
            pnlHome.Visible = pnlMods.Visible = pnlCfg.Visible = false;
            btnNavHome.BackColor = btnNavMods.BackColor = btnNavCfg.BackColor = Color.Transparent;
            target.Visible = true;
            activeBtn.BackColor = Color.FromArgb(46, 52, 68);
        }

        private void SetupTray()
        {
            tray = new NotifyIcon { Icon = SystemIcons.Application, Text = "PC Control Pro", Visible = true };
            var menu = new ContextMenuStrip();
            menu.Items.Add("Открыть", null, (s, e) => { Show(); WindowState = FormWindowState.Normal; });
            menu.Items.Add("Выход", null, (s, e) => { tray.Visible = false; Environment.Exit(0); });
            tray.ContextMenuStrip = menu;
            tray.DoubleClick += (s, e) => { Show(); WindowState = FormWindowState.Normal; };
        }

        protected override void OnFormClosing(FormClosingEventArgs e)
        {
            if (cfg.CloseTray && e.CloseReason == CloseReason.UserClosing) { e.Cancel = true; Hide(); }
            base.OnFormClosing(e);
        }

        private void SetupTimers()
        {
            ramTimer.Tick += (s, e) => CleanRam(true);
            UpdateRamInterval();

            uiTimer.Interval = 2000;
            uiTimer.Tick += (s, e) =>
            {
                var mem = new MEMORYSTATUSEX { dwLength = (uint)Marshal.SizeOf(typeof(MEMORYSTATUSEX)) };
                if (GlobalMemoryStatusEx(ref mem)) lblRam.Text = $"ОЗУ (RAM): {mem.dwMemoryLoad}%";
                var up = TimeSpan.FromMilliseconds(Environment.TickCount64);
                lblUp.Text = $"Аптайм: {up.Days}д {up.Hours:D2}:{up.Minutes:D2}";
            };
            uiTimer.Start();
        }

        private void UpdateRamInterval()
        {
            ramTimer.Stop();
            if (cfg.RamMinutes > 0)
            {
                ramTimer.Interval = cfg.RamMinutes * 60000;
                ramTimer.Start();
            }
        }

        private long CleanRam(bool silent)
        {
            long c = 0;
            foreach (var p in Process.GetProcesses())
            {
                try { if (EmptyWorkingSet(p.Handle)) c++; }
                catch { }
            }
            if (!silent) Log($"🧹 ОЗУ очищена (процессов: {c}).");
            return c;
        }

        private void Log(string m)
        {
            if (txtLogs.InvokeRequired) { txtLogs.Invoke(new Action(() => Log(m))); return; }
            txtLogs.AppendText($"[{DateTime.Now:HH:mm:ss}] {m}\r\n");
        }

        private AppConfig LoadConfig()
        {
            try
            {
                if (File.Exists(Program.CfgFile))
                    return JsonSerializer.Deserialize<AppConfig>(File.ReadAllText(Program.CfgFile)) ?? new();
            }
            catch { }
            return new();
        }

        private void SaveConfig()
        {
            if (!string.IsNullOrWhiteSpace(txtToken.Text)) cfg.Token = txtToken.Text.Trim();
            if (!string.IsNullOrWhiteSpace(txtIds.Text)) cfg.Ids = txtIds.Text.Trim();
            cfg.AutoBot = chkAutoBot.Checked;
            cfg.StartMin = chkMin.Checked;
            cfg.CloseTray = chkTray.Checked;
            cfg.AutoUpdate = chkAutoUpd.Checked;
            cfg.RamMinutes = cmbRam.SelectedIndex switch { 1 => 15, 2 => 30, 3 => 60, 4 => 120, _ => 0 };
            foreach (var kv in modChecks) cfg.Mods[kv.Key] = kv.Value.Checked;
            File.WriteAllText(Program.CfgFile, JsonSerializer.Serialize(cfg, new JsonSerializerOptions { WriteIndented = true }));
            UpdateRamInterval();
        }

        private bool IsWinAuto()
        {
            using var k = Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\Run", false);
            return k?.GetValue("PCControlPro") != null;
        }

        private void SetWinAuto(bool on)
        {
            using var k = Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\Run", true);
            if (on) k?.SetValue("PCControlPro", $"\"{Environment.ProcessPath}\"");
            else k?.DeleteValue("PCControlPro", false);
        }

        private async Task CheckUpdatesAsync(bool silent)
        {
            if (!silent) Log("🔍 Проверка обновлений...");
            try
            {
                using var http = new HttpClient();
                http.DefaultRequestHeaders.UserAgent.ParseAdd("PCControlPro");
                string host = "api" + ".github.com";
                var json = await http.GetStringAsync($"https://{host}/repos/{Program.GithubRepo}/releases/latest");
                using var doc = JsonDocument.Parse(json);
                string tag = doc.RootElement.GetProperty("tag_name").GetString()?.TrimStart('v') ?? "";
                if (string.IsNullOrEmpty(tag) || tag == Program.AppVersion)
                {
                    if (!silent) Log($"✅ Актуальная версия (v{Program.AppVersion}).");
                    return;
                }

                string dl = "";
                foreach (var a in doc.RootElement.GetProperty("assets").EnumerateArray())
                    if ((a.GetProperty("name").GetString() ?? "").EndsWith(".exe", StringComparison.OrdinalIgnoreCase))
                    {
                        dl = a.GetProperty("browser_download_url").GetString() ?? "";
                        break;
                    }
                if (string.IsNullOrEmpty(dl)) return;

                Log($"🚀 Скачиваю v{tag}...");
                string cur = Environment.ProcessPath!, tmp = Path.Combine(Program.DataDir, "update.exe"), bat = Path.Combine(Program.DataDir, "upd.bat");
                await File.WriteAllBytesAsync(tmp, await http.GetByteArrayAsync(dl));
                File.WriteAllText(bat, $"@echo off\r\ntimeout /t 2 /nobreak >nul\r\nmove /y \"{tmp}\" \"{cur}\"\r\nstart \"\" \"{cur}\"\r\ndel \"%~f0\"");
                Process.Start(new ProcessStartInfo(bat) { CreateNoWindow = true, UseShellExecute = true });
                tray.Visible = false;
                Environment.Exit(0);
            }
            catch (Exception ex) { if (!silent) Log($"⚠️ Ошибка: {ex.Message}"); }
        }

        private async Task ToggleBotAsync()
        {
            if (!isRunning)
            {
                SaveConfig();
                var ids = cfg.Ids.Split(',').Select(s => long.TryParse(s.Trim(), out var id) ? id : 0).Where(id => id != 0).ToHashSet();
                if (string.IsNullOrWhiteSpace(cfg.Token) || ids.Count == 0)
                {
                    Log("❌ Заполните Token и ID во вкладке «Настройки»!");
                    return;
                }

                isRunning = true;
                btnStart.Text = "⏹  Остановить бота";
                btnStart.BackColor = Color.FromArgb(218, 54, 51);
                lblStatus.Text = "●  ОНЛАЙН";
                lblStatus.ForeColor = Color.FromArgb(63, 185, 80);

                cts = new CancellationTokenSource();
                bot = new TelegramBotClient(cfg.Token);

                var rows = new List<KeyboardButton[]>();
                var r1 = new List<KeyboardButton>();
                if (cfg.Mods.GetValueOrDefault("screen", true)) r1.Add(new("📸 Скриншот"));
                if (cfg.Mods.GetValueOrDefault("stats", true)) r1.Add(new("📊 ПК"));
                if (cfg.Mods.GetValueOrDefault("ram", true)) r1.Add(new("🧹 Очистить ОЗУ"));
                if (r1.Count > 0) rows.Add(r1.ToArray());

                if (cfg.Mods.GetValueOrDefault("procs", true))
                    rows.Add(new[] { new KeyboardButton("⚙️ Процессы") });

                if (cfg.Mods.GetValueOrDefault("media", true))
                {
                    rows.Add(new[] { new KeyboardButton("🔉 Тише"), new KeyboardButton("🔇 Mute"), new KeyboardButton("🔊 Громче") });
                    rows.Add(new[] { new KeyboardButton("⏯ Пауза"), new KeyboardButton("⏭ След. трек") });
                }

                if (cfg.Mods.GetValueOrDefault("power", true))
                {
                    rows.Add(new[] { new KeyboardButton("🌑 Экран выкл"), new KeyboardButton("🔒 Блок"), new KeyboardButton("💤 Сон") });
                    rows.Add(new[] { new KeyboardButton("🔄 Ребут"), new KeyboardButton("🔌 Выкл") });
                }

                var kb = new ReplyKeyboardMarkup(rows) { ResizeKeyboard = true };

                bot.StartReceiving(async (c, u, ct) =>
                {
                    if (u.Message is not { } m || m.From is null || !ids.Contains(m.From.Id)) return;
                    string t = m.Text ?? "";
                    if (t == "/start")
                        await c.SendTextMessageAsync(m.Chat.Id, $"🖥 PC Control Pro v{Program.AppVersion}\nКоманды: /msg текст, или отправьте ссылку.", replyMarkup: kb, cancellationToken: ct);
                    else if (t == "📸 Скриншот")
                    {
                        var b = Screen.PrimaryScreen!.Bounds;
                        using var bmp = new Bitmap(b.Width, b.Height);
                        using (var g = Graphics.FromImage(bmp)) g.CopyFromScreen(Point.Empty, Point.Empty, b.Size);
                        string p = Path.Combine(Program.DataDir, "s.png");
                        bmp.Save(p, ImageFormat.Png);
                        await using var fs = File.OpenRead(p);
                        await c.SendPhotoAsync(m.Chat.Id, InputFile.FromStream(fs, "s.png"), cancellationToken: ct);
                        fs.Close();
                        File.Delete(p);
                    }
                    else if (t == "📊 ПК")
                    {
                        var up = TimeSpan.FromMilliseconds(Environment.TickCount64);
                        await c.SendTextMessageAsync(m.Chat.Id, $"📊 Процессов: {Process.GetProcesses().Length}\n⏱ Аптайм: {up.Days}д {up.Hours}ч {up.Minutes}м", cancellationToken: ct);
                    }
                    else if (t == "🧹 Очистить ОЗУ")
                    {
                        long cnt = CleanRam(false);
                        await c.SendTextMessageAsync(m.Chat.Id, $"🧹 ОЗУ очищена (процессов: {cnt})", cancellationToken: ct);
                    }
                    else if (t == "⚙️ Процессы")
                    {
                        var top = Process.GetProcesses().OrderByDescending(p => p.WorkingSet64).Take(10)
                            .Select(p => $"• {p.ProcessName} ({p.WorkingSet64 / 1048576} МБ)");
                        await c.SendTextMessageAsync(m.Chat.Id, string.Join("\n", top), cancellationToken: ct);
                    }
                    else if (t == "🔊 Громче") { for (int i = 0; i < 5; i++) keybd_event(0xAF, 0, 0, UIntPtr.Zero); await c.SendTextMessageAsync(m.Chat.Id, "🔊", cancellationToken: ct); }
                    else if (t == "🔉 Тише") { for (int i = 0; i < 5; i++) keybd_event(0xAE, 0, 0, UIntPtr.Zero); await c.SendTextMessageAsync(m.Chat.Id, "🔉", cancellationToken: ct); }
                    else if (t == "🔇 Mute") { keybd_event(0xAD, 0, 0, UIntPtr.Zero); await c.SendTextMessageAsync(m.Chat.Id, "🔇", cancellationToken: ct); }
                    else if (t == "⏯ Пауза") { keybd_event(0xB3, 0, 0, UIntPtr.Zero); await c.SendTextMessageAsync(m.Chat.Id, "⏯", cancellationToken: ct); }
                    else if (t == "⏭ След. трек") { keybd_event(0xB0, 0, 0, UIntPtr.Zero); await c.SendTextMessageAsync(m.Chat.Id, "⏭", cancellationToken: ct); }
                    else if (t == "🌑 Экран выкл") { SendMessage((IntPtr)0xFFFF, 0x0112, (IntPtr)0xF170, (IntPtr)2); await c.SendTextMessageAsync(m.Chat.Id, "🌑", cancellationToken: ct); }
                    else if (t == "🔒 Блок") { LockWorkStation(); await c.SendTextMessageAsync(m.Chat.Id, "🔒", cancellationToken: ct); }
                    else if (t == "💤 Сон") { await c.SendTextMessageAsync(m.Chat.Id, "💤", cancellationToken: ct); Application.SetSuspendState(PowerState.Suspend, false, false); }
                    else if (t == "🔄 Ребут") { await c.SendTextMessageAsync(m.Chat.Id, "🔄", cancellationToken: ct); Process.Start("shutdown", "/r /t 5"); }
                    else if (t == "🔌 Выкл") { await c.SendTextMessageAsync(m.Chat.Id, "🔌", cancellationToken: ct); Process.Start("shutdown", "/s /t 5"); }
                    else if (t.StartsWith("/msg "))
                    {
                        string msg = t[5..].Trim();
                        _ = Task.Run(() => MessageBox.Show(msg, "Telegram", MessageBoxButtons.OK, MessageBoxIcon.Information));
                        await c.SendTextMessageAsync(m.Chat.Id, "✅", cancellationToken: ct);
                    }
                    else if (t.StartsWith("http"))
                    {
                        Process.Start(new ProcessStartInfo(t.Trim()) { UseShellExecute = true });
                        await c.SendTextMessageAsync(m.Chat.Id, "🌐", cancellationToken: ct);
                    }
                },
                (c, e, ct) => { Log($"Ошибка: {e.Message}"); },
                new ReceiverOptions { AllowedUpdates = Array.Empty<UpdateType>() },
                cts.Token);

                Log($"✅ Бот v{Program.AppVersion} запущен!");
            }
            else
            {
                isRunning = false;
                cts?.Cancel();
                btnStart.Text = "▶  Запустить бота";
                btnStart.BackColor = Color.FromArgb(35, 134, 54);
                lblStatus.Text = "●  ОФЛАЙН";
                lblStatus.ForeColor = Color.FromArgb(248, 81, 73);
                Log("🛑 Остановлено.");
            }
        }
    }
}
