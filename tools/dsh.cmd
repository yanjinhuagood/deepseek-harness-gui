@echo off
setlocal
if exist "%~dp0node\node.exe" if exist "%~dp0node_modules\@deepseek-ai\dsh\lib\bin.js" (
    set "DSH_RUNTIME=%~dp0"
    goto run
)
set "DSH_ROOT=%~dp0"
if not exist "%DSH_ROOT%runtime\package-lock.json" if not exist "%DSH_ROOT%runtime\node\node.exe" set "DSH_ROOT=%~dp0..\"
set "DSH_RUNTIME=%DSH_ROOT%runtime"
if exist "%DSH_RUNTIME%\node\node.exe" if exist "%DSH_RUNTIME%\node_modules\@deepseek-ai\dsh\lib\bin.js" goto run
if not exist "%DSH_ROOT%runtime\package-lock.json" goto missing
for /f "delims=" %%H in ('powershell.exe -NoProfile -NonInteractive -Command "(Get-FileHash -LiteralPath (Join-Path $env:DSH_ROOT 'runtime\package-lock.json') -Algorithm SHA256).Hash.ToLowerInvariant()"') do set "DSH_HASH=%%H"
if not defined DSH_HASH goto missing
set "DSH_RUNTIME=%LOCALAPPDATA%\deepseek-harness-gui\runtime\v24.14.0-%DSH_HASH%"
if not exist "%DSH_RUNTIME%\node\node.exe" goto missing
if not exist "%DSH_RUNTIME%\node_modules\@deepseek-ai\dsh\lib\bin.js" goto missing
:run
set "PATH=%DSH_RUNTIME%\node;%DSH_RUNTIME%\node_modules\.bin;%PATH%"
"%DSH_RUNTIME%\node\node.exe" "%DSH_RUNTIME%\node_modules\@deepseek-ai\dsh\lib\bin.js" %*
exit /b %ERRORLEVEL%
:missing
echo Runtime not installed. Start deepseek-harness-gui.exe first and wait for setup to finish. 1>&2
exit /b 1
