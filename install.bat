@echo off
chcp 65001 > nul
python -m pip install aiogram customtkinter pyautogui psutil pillow pystray opencv-python pyperclip pyinstaller
python -m PyInstaller --noconfirm --onefile --windowed --collect-all customtkinter --hidden-import=pyautogui --hidden-import=pyperclip --hidden-import=cv2 --name "PC_Control_Pro" app.py
copy /y "dist\PC_Control_Pro.exe" "%USERPROFILE%\Desktop\PC_Control_Pro.exe"
echo ГОТОВО! PC_Control_Pro.exe на Рабочем столе.
pause
