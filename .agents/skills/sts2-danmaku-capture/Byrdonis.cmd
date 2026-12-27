@echo off
setlocal
chcp 65001 >nul
python -B -X utf8 "%~dp0scripts\byrdonis.py" --reveal %*
if errorlevel 1 (
    pause
    exit /b 1
)
endlocal
