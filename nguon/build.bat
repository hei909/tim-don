@echo off
rem Dung TimDon.exe tu ma nguon, chi can Windows co san .NET Framework 4
setlocal
cd /d "%~dp0"
set "CSC=%WINDIR%\Microsoft.NET\Framework64\v4.0.30319\csc.exe"
"%CSC%" /nologo /codepage:65001 /target:winexe /optimize+ /warn:0 /win32icon:TimDon.ico /win32manifest:app.manifest /r:System.dll /r:System.Core.dll /r:System.Drawing.dll /r:System.Windows.Forms.dll /r:System.Xml.dll /res:thuvien\pdfium.dll.gz,pdfium.dll.gz /res:fonts\TimDonViet-400.ttf,TimDonViet-400.ttf /res:fonts\TimDonViet-500.ttf,TimDonViet-500.ttf /res:fonts\TimDonViet-600.ttf,TimDonViet-600.ttf /res:fonts\TimDonViet-700.ttf,TimDonViet-700.ttf /out:TimDon.exe *.cs
if errorlevel 1 (echo   Chua dung duoc, xem loi o tren.) else (echo   Xong: %~dp0TimDon.exe)
pause
