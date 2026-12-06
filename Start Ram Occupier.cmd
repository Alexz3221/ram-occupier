@echo off
setlocal
set "RAM_OCCUPIER_DIR=%~dp0"
start "" /b powershell.exe -NoProfile -STA -WindowStyle Hidden -Command "$ErrorActionPreference = 'Stop'; Add-Type -AssemblyName System.Windows.Forms; try { Add-Type -Path (Join-Path $env:RAM_OCCUPIER_DIR 'RamOccupier.cs') -ReferencedAssemblies System.Windows.Forms,System.Drawing; [RamOccupier.Program]::Run() } catch { [void][System.Windows.Forms.MessageBox]::Show($_.Exception.GetBaseException().Message, 'RAM Occupier') }"
