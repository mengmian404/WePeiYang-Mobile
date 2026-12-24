@echo off
setlocal
cd /d "%~dp0"
title WePeiYang Android - Publish
powershell.exe -NoLogo -NoProfile -Command "$exe=(Get-Command pwsh.exe -ErrorAction SilentlyContinue | Select-Object -First 1).Source; if(!$exe){$exe=Get-AppxPackage -Name 'OpenAI.CodexPrimaryRuntime*' | Sort-Object Version -Descending | ForEach-Object {Join-Path $_.InstallLocation 'dependencies\native\powershell\pwsh.exe'} | Where-Object {Test-Path -LiteralPath $_} | Select-Object -First 1}; if(!$exe){Write-Host 'PowerShell 7.2+ required: https://aka.ms/powershell'; exit 1}; & $exe -NoLogo -NoProfile -File .\publish.ps1; exit $LASTEXITCODE"
set "result=%ERRORLEVEL%"
if not "%result%"=="0" echo Publishing did not finish. Check the output above before retrying.
pause
exit /b %result%
