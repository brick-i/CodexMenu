@echo off
setlocal
cd /d "%~dp0" || exit /b 1
set "CSC=%SystemRoot%\Microsoft.NET\Framework\v4.0.30319\csc.exe"
if not exist "%CSC%" exit /b 1
set "FLAGS=/nologo /codepage:65001 /optimize+ /r:System.Drawing.dll /warnaserror+"
if not exist obj mkdir obj || exit /b 1
"%CSC%" %FLAGS% /target:exe /out:obj\MakeIcon.exe Brand.cs MakeIcon.cs || exit /b 1
obj\MakeIcon.exe obj\Menu.ico || exit /b 1
set "WPF=%SystemRoot%\Microsoft.NET\Framework\v4.0.30319\WPF"
set "COMMON=%FLAGS% /r:System.Xaml.dll /r:System.Net.Http.dll /r:System.Runtime.Serialization.dll /r:"%WPF%\PresentationCore.dll" /r:"%WPF%\WindowsBase.dll" /win32manifest:app.manifest /win32icon:obj\Menu.ico Version.cs Core.cs Profile.cs ChatProfile.cs AvatarCache.cs"
"%CSC%" /target:exe /out:obj\Menu.exe %COMMON% Menu.cs || exit /b 1
"%CSC%" /target:winexe /out:obj\Setup.exe /r:System.Windows.Forms.dll /r:System.Web.Extensions.dll /r:Accessibility.dll /r:"%WPF%\UIAutomationClient.dll" /r:"%WPF%\UIAutomationTypes.dll" %COMMON% ProfilePage.cs Brand.cs Ui.cs Project.cs ProjectDialog.cs Setup.cs Worker.cs Cards.cs CornerHost.cs CornerAccounts.cs CornerPaint.cs CornerForm.cs CornerSession.cs WindowEvents.cs CodexTheme.cs ThemeReader.cs WindowProfiles.cs ProfileNetwork.cs WindowRuntime.cs SavedLaunch.cs CornerWindows.cs AccountPicker.cs ChatServer.cs ChatHistory.cs ChatTransfer.cs ChatMenu.cs || exit /b 1
copy /y "obj\Menu.exe" "..\Menu.exe" >nul || exit /b 1
copy /y "obj\Setup.exe" "..\Setup.exe" >nul || exit /b 1
copy /y "obj\Setup.exe" "..\CodexMenu.exe" >nul || exit /b 1
echo Built CodexMenu.exe, Menu.exe and Setup.exe
exit /b 0
