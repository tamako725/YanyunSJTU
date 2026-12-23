@echo off
chcp 65001 >nul
cd /d "%~dp0"
echo ======================================================
echo   YanyunForge Agent Hub - Web Workbench (:17891)
echo ======================================================
echo Starting FastAPI server at http://127.0.0.1:17891 ...
start "" http://127.0.0.1:17891
python -m yanyun_forge.cli serve --port 17891
pause
