@echo off
setlocal
cd /d "%~dp0"
if exist "%~dp0bin\图片批量命名工具.exe" (
  start "" "%~dp0bin\图片批量命名工具.exe"
) else (
  powershell.exe -NoProfile -ExecutionPolicy Bypass -STA -File "%~dp0ImageBatchRenamer.ps1"
)
