import asyncio, datetime, importlib.util, json, os, subprocess, sys, threading, urllib.request, webbrowser, winreg
import tkinter as tk
from tkinter import filedialog
import psutil, pystray
from PIL import Image, ImageDraw
import customtkinter as ctk
from aiogram import Bot, Dispatcher

APP_NAME, APP_VER = "PCRemoteControlPro", "3.0"
DATA_DIR = os.path.join(os.environ.get("APPDATA", os.path.expanduser("~")), "PC_Control_Pro")
DL_DIR = os.path.join(DATA_DIR, "Downloads")
CFG_FILE = os.path.join(DATA_DIR, "config.json")
CORE_FILE = os.path.join(DATA_DIR, "bot_core.py")
os.makedirs(DL_DIR, exist_ok=True)

MODULES = [
    ("screen", "Скриншот экрана"), ("cam", "Веб-камера"), ("stats", "Состояние ПК"),
    ("ram", "Очистка ОЗУ"), ("procs", "Диспетчер процессов"), ("clip", "Буфер обмена"),
    ("apps", "Быстрый запуск программ"), ("media", "Звук и плеер"),
    ("power", "Питание, сон и экран"), ("files", "Обмен файлами")
]

class PCControlApp(ctk.CTk):
    def __init__(self):
        super().__init__()
        self.title(f"PC Control Pro v{APP_VER}")
        self.geometry("740x520")
        self.cfg = self.load_cfg()
        ctk.set_appearance_mode(self.cfg.get("theme", "Dark"))
        self.protocol("WM_DELETE_WINDOW", lambda: self.withdraw() if self.cfg.get("tray", True) else self.quit_app())
        self.bind_all("<Control-KeyPress>", self.paste_fix)
        self.running = False
        self.loop = self.bot = self.dp = self.tray = None
        self.grid_columnconfigure(1, weight=1)
        self.grid_rowconfigure(0, weight=1)

        sb = ctk.CTkFrame(self, width=170, corner_radius=0)
        sb.grid(row=0, column=0, sticky="nsew")
        sb.grid_rowconfigure(5, weight=1)
        ctk.CTkLabel(sb, text=f"PC CONTROL\nv{APP_VER}", font=("Arial", 16, "bold")).grid(row=0, column=0, pady=15)

        self.nav_btns = {}
        tabs_info = [("home", "Главная"), ("mods", "Модули"), ("apps", "Программы"), ("cfg", "Настройки")]
        for i, (k, txt) in enumerate(tabs_info, 1):
            b = ctk.CTkButton(sb, text=txt, anchor="w", fg_color="transparent", command=lambda x=k: self.tab(x))
            b.grid(row=i, column=0, padx=12, pady=4, sticky="ew")
            self.nav_btns[k] = b

        self.st_lbl = ctk.CTkLabel(sb, text="ОФЛАЙН", text_color="#ff5555", font=("Arial", 13, "bold"))
        self.st_lbl.grid(row=6, column=0, pady=15)

        right = ctk.CTkFrame(self, fg_color="transparent")
        right.grid(row=0, column=1, sticky="nsew", padx=12, pady=(12, 4))
        right.grid_rowconfigure(0, weight=1)
        right.grid_columnconfigure(0, weight=1)

        self.tabs = {
            "home": ctk.CTkFrame(right, fg_color="transparent"),
            "mods": ctk.CTkScrollableFrame(right, fg_color="transparent"),
            "apps": ctk.CTkFrame(right, fg_color="transparent"),
            "cfg": ctk.CTkScrollableFrame(right, fg_color="transparent")
        }
        self.ui_home()
        self.ui_mods()
        self.ui_apps()
        self.ui_cfg()

        lnk = ctk.CTkLabel(right, text="https://t.me", font=("Arial", 11, "underline"), text_color="#4da6ff", cursor="hand2")
        lnk.grid(row=1, column=0, sticky="e", pady=(2, 0))
        lnk.bind("<Button-1>", lambda e: webbrowser.open("https://t.me"))

        self.tab("home")
        self.init_tray()
        self.hw_loop()
        if self.cfg.get("min"): self.after(100, self.withdraw)
        if self.cfg.get("auto_bot") and self.cfg.get("token"): self.after(500, self.toggle_bot)

    def ui_home(self):
        t = self.tabs["home"]
        t.grid_columnconfigure(0, weight=1)
        t.grid_rowconfigure(2, weight=1)
        c = ctk.CTkFrame(t)
        c.grid(row=0, column=0, sticky="ew", pady=(0, 8))
        c.grid_columnconfigure((0, 1, 2), weight=1)
        self.hw_lbls = [ctk.CTkLabel(c, text="...", font=("Arial", 13, "bold")) for _ in range(3)]
        for i, l in enumerate(self.hw_lbls): l.grid(row=0, column=i, pady=10)

        r = ctk.CTkFrame(t, fg_color="transparent")
        r.grid(row=1, column=0, sticky="ew", pady=(0, 8))
        self.btn_start = ctk.CTkButton(r, text="Запустить бота", fg_color="#28a745", height=38, font=("Arial", 14, "bold"), command=self.toggle_bot)
        self.btn_start.pack(side="left", fill="x", expand=True, padx=(0, 5))
        ctk.CTkButton(r, text="Очистить", width=110, height=38, fg_color="#444", command=lambda: self.logs.delete("1.0", "end")).pack(side="right")

        self.logs = ctk.CTkTextbox(t, font=("Consolas", 12))
        self.logs.grid(row=2, column=0, sticky="nsew")
        self.log("Готово. Модули настраиваются во вкладке «Модули».")

    def ui_mods(self):
        t = self.tabs["mods"]
        ctk.CTkLabel(t, text="Включенные функции Telegram-бота:", font=("Arial", 15, "bold")).pack(anchor="w", pady=(0, 8))
        self.mod_vars = {}
        saved_mods = self.cfg.get("mods", {})
        for key, label in MODULES:
            var = ctk.BooleanVar(value=saved_mods.get(key, True))
            self.mod_vars[key] = var
            ctk.CTkCheckBox(t, text=label, variable=var).pack(anchor="w", pady=4)
        ctk.CTkButton(t, text="Применить модули (перезапустит бота)", fg_color="#28a745", command=self.apply_mods).pack(anchor="w", pady=12)

    def apply_mods(self):
        self.save_cfg()
        if self.running:
            self.toggle_bot()
            self.after(600, self.toggle_bot)
    def ui_home(self):
        t = self.tabs["home"]
        t.grid_columnconfigure(0, weight=1)
        t.grid_rowconfigure(2, weight=1)
        c = ctk.CTkFrame(t)
        c.grid(row=0, column=0, sticky="ew", pady=(0, 8))
        c.grid_columnconfigure((0, 1, 2), weight=1)
        self.hw_lbls = [ctk.CTkLabel(c, text="...", font=("Arial", 13, "bold")) for _ in range(3)]
        for i, l in enumerate(self.hw_lbls): l.grid(row=0, column=i, pady=10)

        r = ctk.CTkFrame(t, fg_color="transparent")
        r.grid(row=1, column=0, sticky="ew", pady=(0, 8))
        self.btn_start = ctk.CTkButton(r, text="Запустить бота", fg_color="#28a745", height=38, font=("Arial", 14, "bold"), command=self.toggle_bot)
        self.btn_start.pack(side="left", fill="x", expand=True, padx=(0, 5))
        ctk.CTkButton(r, text="Очистить", width=110, height=38, fg_color="#444", command=lambda: self.logs.delete("1.0", "end")).pack(side="right")

        self.logs = ctk.CTkTextbox(t, font=("Consolas", 12))
        self.logs.grid(row=2, column=0, sticky="nsew")
        self.log("Готово. Модули настраиваются во вкладке «Модули».")

    def ui_mods(self):
        t = self.tabs["mods"]
        ctk.CTkLabel(t, text="Включенные функции Telegram-бота:", font=("Arial", 15, "bold")).pack(anchor="w", pady=(0, 8))
        self.mod_vars = {}
        saved_mods = self.cfg.get("mods", {})
        for key, label in MODULES:
            var = ctk.BooleanVar(value=saved_mods.get(key, True))
            self.mod_vars[key] = var
            ctk.CTkCheckBox(t, text=label, variable=var).pack(anchor="w", pady=4)
        ctk.CTkButton(t, text="Применить модули (перезапустит бота)", fg_color="#28a745", command=self.apply_mods).pack(anchor="w", pady=12)

    def apply_mods(self):
        self.save_cfg()
        if self.running:
            self.toggle_bot()
            self.after(600, self.toggle_bot)

    def ui_apps(self):
        t = self.tabs["apps"]
        t.grid_columnconfigure(0, weight=1)
        t.grid_rowconfigure(1, weight=1)
        top = ctk.CTkFrame(t)
        top.grid(row=0, column=0, sticky="ew", pady=(0, 8))
        top.grid_columnconfigure(1, weight=1)
        self.e_aname = ctk.CTkEntry(top, placeholder_text="Имя", width=120)
        self.e_aname.grid(row=0, column=0, padx=5, pady=8)
        self.e_apath = ctk.CTkEntry(top, placeholder_text="Путь к .exe")
        self.e_apath.grid(row=0, column=1, padx=5, pady=8, sticky="ew")
        ctk.CTkButton(top, text="...", width=40, command=self.pick_exe).grid(row=0, column=2, padx=3)
        ctk.CTkButton(top, text="+", width=40, fg_color="#28a745", command=self.add_app).grid(row=0, column=3, padx=5)
        self.apps_box = ctk.CTkScrollableFrame(t)
        self.apps_box.grid(row=1, column=0, sticky="nsew")
        self.render_apps()

    def ui_cfg(self):
        t = self.tabs["cfg"]
        tf = ctk.CTkFrame(t, fg_color="transparent")
        tf.pack(fill="x", pady=3)
        self.e_tok = ctk.CTkEntry(tf, placeholder_text="BOT TOKEN", show="*")
        self.e_tok.pack(side="left", fill="x", expand=True, padx=(0, 5))
        self.e_tok.insert(0, self.cfg.get("token", ""))
        ctk.CTkButton(tf, text="*", width=40, command=lambda: self.e_tok.configure(show="" if self.e_tok.cget("show") == "*" else "*")).pack(side="right")

        self.e_id = ctk.CTkEntry(t, placeholder_text="Telegram ID (через запятую)")
        self.e_id.pack(fill="x", pady=3)
        self.e_id.insert(0, self.cfg.get("ids", ""))

        self.v_win = ctk.BooleanVar(value=self.is_win_auto())
        ctk.CTkCheckBox(t, text="Запускать с Windows", variable=self.v_win, command=self.set_win_auto).pack(anchor="w", pady=3)
        self.v_bot = ctk.BooleanVar(value=self.cfg.get("auto_bot", False))
        ctk.CTkCheckBox(t, text="Автостарт бота при открытии", variable=self.v_bot).pack(anchor="w", pady=3)
        self.v_min = ctk.BooleanVar(value=self.cfg.get("min", False))
        ctk.CTkCheckBox(t, text="Запуск свернутым в трей", variable=self.v_min).pack(anchor="w", pady=3)
        self.v_tray = ctk.BooleanVar(value=self.cfg.get("tray", True))
        ctk.CTkCheckBox(t, text="Сворачивать по крестику", variable=self.v_tray).pack(anchor="w", pady=3)
        self.v_boot = ctk.BooleanVar(value=self.cfg.get("boot", True))
        ctk.CTkCheckBox(t, text="Уведомлять в Telegram о запуске ПК", variable=self.v_boot).pack(anchor="w", pady=3)

        row = ctk.CTkFrame(t, fg_color="transparent")
        row.pack(fill="x", pady=6)
        self.m_theme = ctk.CTkOptionMenu(row, values=["Dark", "Light", "System"], command=ctk.set_appearance_mode)
        self.m_theme.set(self.cfg.get("theme", "Dark"))
        self.m_theme.pack(side="left")
        ctk.CTkButton(row, text="Папка данных", fg_color="#555", command=lambda: os.startfile(DATA_DIR)).pack(side="right")

        self.e_upd = ctk.CTkEntry(t, placeholder_text="Raw-ссылка на bot_core.py с GitHub")
        self.e_upd.pack(fill="x", pady=4)
        self.e_upd.insert(0, self.cfg.get("core_url", ""))

        brow = ctk.CTkFrame(t, fg_color="transparent")
        brow.pack(fill="x", pady=10)
        ctk.CTkButton(brow, text="Сохранить", fg_color="#28a745", command=self.save_cfg).pack(side="left", fill="x", expand=True, padx=(0, 4))
        ctk.CTkButton(brow, text="Обновить модули (bot_core.py)", fg_color="#1f6aa5", command=lambda: threading.Thread(target=self.update_core, daemon=True).start()).pack(side="right", fill="x", expand=True, padx=(4, 0))
    def tab(self, k):
        for x, f in self.tabs.items():
            f.grid_forget()
            self.nav_btns[x].configure(fg_color="transparent")
        self.tabs[k].grid(row=0, column=0, sticky="nsew")
        self.nav_btns[k].configure(fg_color=["#3B8ED0", "#1F6AA5"])

    def log(self, s):
        tm = datetime.datetime.now().strftime("%H:%M:%S")
        self.after(0, lambda: (self.logs.insert("end", f"[{tm}] {s}\n"), self.logs.see("end")))

    def paste_fix(self, e):
        if e.keycode == 86 and e.state & 4:
            try:
                self.focus_get().insert("insert", self.clipboard_get())
                return "break"
            except Exception:
                pass

    def hw_loop(self):
        try:
            self.hw_lbls[0].configure(text=f"CPU: {psutil.cpu_percent()}%")
            self.hw_lbls[1].configure(text=f"RAM: {psutil.virtual_memory().percent}%")
            self.hw_lbls[2].configure(text=f"Диск C: {psutil.disk_usage('/').percent}%")
        except Exception:
            pass
        self.after(2000, self.hw_loop)

    def load_cfg(self):
        try:
            with open(CFG_FILE, "r", encoding="utf-8") as f:
                return json.load(f)
        except Exception:
            return {}

    def save_cfg(self):
        self.cfg.update({
            "token": self.e_tok.get().strip(),
            "ids": self.e_id.get().strip(),
            "auto_bot": self.v_bot.get(),
            "min": self.v_min.get(),
            "tray": self.v_tray.get(),
            "boot": self.v_boot.get(),
            "theme": self.m_theme.get(),
            "core_url": self.e_upd.get().strip(),
            "mods": {k: v.get() for k, v in self.mod_vars.items()}
        })
        with open(CFG_FILE, "w", encoding="utf-8") as f:
            json.dump(self.cfg, f, indent=2, ensure_ascii=False)
        self.log("Настройки и модули сохранены.")

    def pick_exe(self):
        p = filedialog.askopenfilename(filetypes=[("Программы", "*.exe;*.bat;*.lnk"), ("Все", "*.*")])
        if p:
            self.e_apath.delete(0, "end")
            self.e_apath.insert(0, p)
            if not self.e_aname.get():
                self.e_aname.insert(0, os.path.splitext(os.path.basename(p))[0])

    def add_app(self):
        n, p = self.e_aname.get().strip(), self.e_apath.get().strip()
        if n and p:
            self.cfg.setdefault("apps", {})[n] = p
            self.save_cfg()
            self.render_apps()
            self.e_aname.delete(0, "end")
            self.e_apath.delete(0, "end")

    def render_apps(self):
        for w in self.apps_box.winfo_children():
            w.destroy()
        for n, p in self.cfg.get("apps", {}).items():
            r = ctk.CTkFrame(self.apps_box)
            r.pack(fill="x", pady=2)
            ctk.CTkLabel(r, text=n, font=("Arial", 12, "bold")).pack(side="left", padx=8)
            ctk.CTkButton(r, text="X", width=30, fg_color="#dc3545", command=lambda x=n: (self.cfg["apps"].pop(x), self.save_cfg(), self.render_apps())).pack(side="right", padx=5, pady=3)

    def init_tray(self):
        img = Image.new("RGB", (64, 64), (25, 25, 35))
        ImageDraw.Draw(img).ellipse((10, 10, 54, 54), fill=(40, 167, 69))
        menu = pystray.Menu(pystray.MenuItem("Открыть", lambda: self.after(0, self.deiconify), default=True), pystray.MenuItem("Выход", self.quit_app))
        self.tray = pystray.Icon("pcc", img, "PC Control Pro", menu)
        threading.Thread(target=self.tray.run, daemon=True).start()

    def quit_app(self):
        if self.tray:
            self.tray.stop()
        os._exit(0)

    def is_win_auto(self):
        try:
            k = winreg.OpenKey(winreg.HKEY_CURRENT_USER, r"Software\Microsoft\Windows\CurrentVersion\Run", 0, winreg.KEY_READ)
            winreg.QueryValueEx(k, APP_NAME)
            winreg.CloseKey(k)
            return True
        except Exception:
            return False

    def set_win_auto(self):
        try:
            k = winreg.OpenKey(winreg.HKEY_CURRENT_USER, r"Software\Microsoft\Windows\CurrentVersion\Run", 0, winreg.KEY_SET_VALUE)
            if self.v_win.get():
                winreg.SetValueEx(k, APP_NAME, 0, winreg.REG_SZ, f'"{os.path.abspath(sys.argv[0])}"')
            else:
                winreg.DeleteValue(k, APP_NAME)
            winreg.CloseKey(k)
        except Exception as e:
            self.log(f"Ошибка реестра: {e}")

    def update_core(self):
        url = self.e_upd.get().strip() or self.cfg.get("core_url", "")
        if not url:
            return self.log("Укажите Raw-ссылку на bot_core.py в Настройках!")
        self.log("Скачиваю свежий bot_core.py с GitHub...")
        try:
            req = urllib.request.Request(url, headers={"User-Agent": "Mozilla/5.0"})
            code = urllib.request.urlopen(req, timeout=10).read().decode("utf-8")
            with open(CORE_FILE, "w", encoding="utf-8") as f:
                f.write(code)
            self.log("Модули успешно обновлены! Перезапускаю бота...")
            if self.running:
                self.after(0, self.toggle_bot)
                self.after(800, self.toggle_bot)
        except Exception as e:
            self.log(f"Ошибка обновления: {e}")

    def toggle_bot(self):
        if not self.running:
            self.save_cfg()
            tok = self.cfg.get("token", "")
            ids = {int(x.strip()) for x in self.cfg.get("ids", "").split(",") if x.strip().isdigit()}
            if not tok or not ids:
                self.log("Заполните Token и ID!")
                return self.tab("cfg")
            if not os.path.exists(CORE_FILE):
                self.log("Файл bot_core.py не найден — пробую скачать с GitHub...")
                self.update_core()
                if not os.path.exists(CORE_FILE):
                    return
            self.running = True
            self.btn_start.configure(text="Остановить бота", fg_color="#dc3545")
            self.st_lbl.configure(text="ОНЛАЙН", text_color="#28a745")
            threading.Thread(target=self.run_bot, args=(tok, ids), daemon=True).start()
        else:
            self.running = False
            if self.loop and self.dp:
                asyncio.run_coroutine_threadsafe(self.dp.stop_polling(), self.loop)
            self.btn_start.configure(text="Запустить бота", fg_color="#28a745")
            self.st_lbl.configure(text="ОФЛАЙН", text_color="#ff5555")
            self.log("Бот остановлен.")

    def run_bot(self, token, ids):
        self.loop = asyncio.new_event_loop()
        asyncio.set_event_loop(self.loop)
        self.bot, self.dp = Bot(token=token), Dispatcher()
        try:
            spec = importlib.util.spec_from_file_location("bot_core", CORE_FILE)
            core = importlib.util.module_from_spec(spec)
            spec.loader.exec_module(core)
            kb = core.build_keyboard(self.cfg.get("mods", {}))
            core.setup_handlers(
                self.dp, self.bot, self.cfg, DATA_DIR, DL_DIR, self.log,
                lambda msg: self.tray.notify(msg, "Безопасность") if self.tray else None
            )
            async def boot():
                if self.cfg.get("boot", True):
                    for u in ids:
                        try:
                            await self.bot.send_message(u, f"ПК в сети! (v{APP_VER})", reply_markup=kb)
                        except Exception:
                            pass
            self.log(f"Бот v{APP_VER} запущен!")
            self.loop.run_until_complete(boot())
            self.loop.run_until_complete(self.dp.start_polling(self.bot))
        except Exception as e:
            self.log(f"Ошибка ядра: {e}")

if __name__ == "__main__":
    PCControlApp().mainloop()
