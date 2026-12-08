import asyncio, ctypes, datetime, os, threading, time, urllib.request, webbrowser
import psutil, pyautogui, pyperclip
from aiogram import Bot, Dispatcher, types, F
from aiogram.filters import Command
from aiogram.types import ReplyKeyboardMarkup, KeyboardButton, InlineKeyboardMarkup, InlineKeyboardButton, FSInputFile

def build_keyboard(mods):
    rows = []
    r1 = []
    if mods.get("screen", True): r1.append(KeyboardButton(text="Скриншот"))
    if mods.get("cam", True): r1.append(KeyboardButton(text="Камера"))
    if r1: rows.append(r1)

    r2 = []
    if mods.get("stats", True): r2.append(KeyboardButton(text="ПК"))
    if mods.get("ram", True): r2.append(KeyboardButton(text="Очистить ОЗУ"))
    if mods.get("procs", True): r2.append(KeyboardButton(text="Процессы"))
    if r2: rows.append(r2)

    r3 = []
    if mods.get("clip", True): r3.append(KeyboardButton(text="Буфер"))
    if mods.get("apps", True): r3.append(KeyboardButton(text="Программы"))
    if r3: rows.append(r3)

    if mods.get("media", True):
        rows.append([KeyboardButton(text="Тише"), KeyboardButton(text="Mute"), KeyboardButton(text="Громче")])
        rows.append([KeyboardButton(text="Пауза"), KeyboardButton(text="След. трек")])

    if mods.get("power", True):
        rows.append([KeyboardButton(text="Экран выкл"), KeyboardButton(text="Блок"), KeyboardButton(text="Таймер")])
        rows.append([KeyboardButton(text="Сон"), KeyboardButton(text="Ребут"), KeyboardButton(text="Выкл")])

    return ReplyKeyboardMarkup(keyboard=rows, resize_keyboard=True) if rows else None

def setup_handlers(dp: Dispatcher, bot: Bot, cfg: dict, data_dir: str, dl_dir: str, log_fn, tray_fn):
    ids = {int(x.strip()) for x in cfg.get("ids", "").split(",") if x.strip().isdigit()}
    mods = cfg.get("mods", {})
    kb = build_keyboard(mods)

    @dp.message(~F.from_user.id.in_(ids))
    async def deny(m: types.Message):
        log_fn(f"Чужой ID: {m.from_user.id}")
        tray_fn(f"Доступ от ID {m.from_user.id}")

    @dp.message(Command("start"))
    async def start(m: types.Message):
        await m.answer("Пульт управления ПК готов! Включенные модули на кнопках.", reply_markup=kb)

    @dp.message(F.text == "Скриншот")
    async def scr(m: types.Message):
        if not mods.get("screen", True): return
        p = os.path.join(data_dir, "s.png")
        pyautogui.screenshot(p); await m.answer_photo(FSInputFile(p)); os.remove(p)

    @dp.message(F.text == "Камера")
    async def cam(m: types.Message):
        if not mods.get("cam", True): return
        import cv2
        c = cv2.VideoCapture(0); ok, fr = c.read(); c.release()
        if ok:
            p = os.path.join(data_dir, "c.jpg")
            cv2.imwrite(p, fr); await m.answer_photo(FSInputFile(p)); os.remove(p)
        else: await m.answer("Камера недоступна")

    @dp.message(F.text == "ПК")
    async def stat(m: types.Message):
        if not mods.get("stats", True): return
        up = str(datetime.timedelta(seconds=int(time.time() - psutil.boot_time())))
        await m.answer(f"CPU: {psutil.cpu_percent(1)}% | RAM: {psutil.virtual_memory().percent}%\nДиск C: {psutil.disk_usage('/').percent}% | Uptime: {up}")

    @dp.message(F.text == "Очистить ОЗУ")
    async def clean_ram(m: types.Message):
        if not mods.get("ram", True): return
        b = psutil.virtual_memory().used / 1048576
        for p in psutil.process_iter(["pid"]):
            try:
                h = ctypes.windll.kernel32.OpenProcess(0x001F0FFF, False, p.info["pid"])
                if h: ctypes.windll.psapi.EmptyWorkingSet(h); ctypes.windll.kernel32.CloseHandle(h)
            except Exception: pass
        freed = max(0, int(b - psutil.virtual_memory().used / 1048576))
        log_fn(f"Очищено ОЗУ: {freed} МБ")
        await m.answer(f"ОЗУ очищена! Освобождено ~{freed} МБ (Занято: {psutil.virtual_memory().percent}%)")
    @dp.message(F.text == "Процессы")
    async def procs(m: types.Message):
        if not mods.get("procs", True): return
        ps = sorted([(p.info["pid"], p.info["name"], p.info["memory_info"].rss // 1048576) for p in psutil.process_iter(["pid", "name", "memory_info"]) if p.info["memory_info"]], key=lambda x: x[2], reverse=True)[:8]
        await m.answer("Топ процессов:", reply_markup=InlineKeyboardMarkup(inline_keyboard=[[InlineKeyboardButton(text=f"{n} ({mem} МБ)", callback_data=f"k_{pid}")] for pid, n, mem in ps]))

    @dp.callback_query(F.data.startswith("k_"))
    async def kill_p(c: types.CallbackQuery):
        try: psutil.Process(int(c.data[2:])).kill(); await c.answer("Закрыто"); await c.message.delete()
        except Exception as e: await c.answer(str(e), show_alert=True)

    @dp.message(F.text == "Программы")
    async def apps(m: types.Message):
        if not mods.get("apps", True): return
        ap = cfg.get("apps", {})
        if not ap: return await m.answer("Список программ пуст.")
        await m.answer("Запуск:", reply_markup=InlineKeyboardMarkup(inline_keyboard=[[InlineKeyboardButton(text=k, callback_data=f"r_{k}")] for k in ap]))

    @dp.callback_query(F.data.startswith("r_"))
    async def run_a(c: types.CallbackQuery):
        p = cfg.get("apps", {}).get(c.data[2:])
        if p and os.path.exists(p): os.startfile(p); await c.answer("Запущено!")

    @dp.message(F.text == "Буфер")
    async def gclip(m: types.Message):
        if mods.get("clip", True): await m.answer(pyperclip.paste()[:3500] or "Пусто")

    @dp.message(Command("clip"))
    async def sclip(m: types.Message):
        if mods.get("clip", True): pyperclip.copy(m.text[5:].strip()); await m.answer("Скопировано")

    @dp.message(Command("msg"))
    async def pmsg(m: types.Message):
        threading.Thread(target=lambda: ctypes.windll.user32.MessageBoxW(0, m.text[4:].strip(), "Telegram", 0x1040), daemon=True).start()
        await m.answer("Показано")

    @dp.message(F.document | F.photo)
    async def rfile(m: types.Message):
        if not mods.get("files", True): return
        fid = m.document.file_id if m.document else m.photo[-1].file_id
        fn = m.document.file_name if m.document else f"img_{int(time.time())}.jpg"
        sp = os.path.join(dl_dir, fn)
        await bot.download_file((await bot.get_file(fid)).file_path, sp)
        await m.answer(f"Сохранено: {sp}", reply_markup=InlineKeyboardMarkup(inline_keyboard=[[InlineKeyboardButton(text="Открыть", callback_data=f"o_{fn}")]]))

    @dp.callback_query(F.data.startswith("o_"))
    async def ofile(c: types.CallbackQuery):
        p = os.path.join(dl_dir, c.data[2:])
        if os.path.exists(p): os.startfile(p); await c.answer("Открыто")

    @dp.message(F.text == "Таймер")
    async def tmr(m: types.Message):
        if mods.get("power", True):
            await m.answer("Таймер:", reply_markup=InlineKeyboardMarkup(inline_keyboard=[[InlineKeyboardButton(text="30м", callback_data="t_1800"), InlineKeyboardButton(text="1ч", callback_data="t_3600"), InlineKeyboardButton(text="Отмена", callback_data="t_0")]]))

    @dp.callback_query(F.data.startswith("t_"))
    async def stmr(c: types.CallbackQuery):
        s = int(c.data[2:]); os.system("shutdown /a")
        if s: os.system(f"shutdown /s /t {s}"); await c.message.edit_text(f"Выкл через {s//60} мин")
        else: await c.message.edit_text("Отменено")

    media_acts = {"Громче": lambda: [pyautogui.press("volumeup") for _ in range(5)], "Тише": lambda: [pyautogui.press("volumedown") for _ in range(5)], "Mute": lambda: pyautogui.press("volumemute"), "Пауза": lambda: pyautogui.press("playpause"), "След. трек": lambda: pyautogui.press("nexttrack")}
    power_acts = {"Экран выкл": lambda: ctypes.windll.user32.SendMessageW(0xFFFF, 0x0112, 0xF170, 2), "Блок": lambda: os.system("rundll32.exe user32.dll,LockWorkStation"), "Сон": lambda: os.system("rundll32.exe powrprof.dll,SetSuspendState 0,1,0"), "Ребут": lambda: os.system("shutdown /r /t 5"), "Выкл": lambda: os.system("shutdown /s /t 5")}

    @dp.message(F.text.in_(media_acts.keys()))
    async def do_m(m: types.Message):
        if mods.get("media", True): media_acts[m.text](); await m.answer("ОК")

    @dp.message(F.text.in_(power_acts.keys()))
    async def do_p(m: types.Message):
        if mods.get("power", True): power_acts[m.text](); await m.answer("ОК")

    @dp.message(F.text.startswith("http"))
    async def ourl(m: types.Message):
        webbrowser.open(m.text.strip()); await m.answer("Открыто в браузере")

    @dp.message(Command("update"))
    async def cmd_update(m: types.Message):
        await m.answer("Проверяю обновления на GitHub...")
        if cfg.get("_update_cb"): cfg["_update_cb"]()

    return kb
