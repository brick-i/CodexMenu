@echo off
setlocal
cd /d "%~dp0" || exit /b 1
set "CSC=%SystemRoot%\Microsoft.NET\Framework\v4.0.30319\csc.exe"
if not exist obj mkdir obj || exit /b 1
set "WPF=%SystemRoot%\Microsoft.NET\Framework\v4.0.30319\WPF"
"%CSC%" /nologo /codepage:65001 /warnaserror+ /target:exe /main:Tests /define:MENU_TESTS /out:obj\Tests.exe /win32manifest:app.manifest /r:System.Drawing.dll /r:System.Windows.Forms.dll /r:System.Xaml.dll /r:System.Net.Http.dll /r:System.Runtime.Serialization.dll /r:"%WPF%\PresentationCore.dll" /r:"%WPF%\WindowsBase.dll" /r:"%WPF%\UIAutomationClient.dll" /r:"%WPF%\UIAutomationTypes.dll" ProfilePage.cs Version.cs Core.cs Profile.cs ChatProfile.cs AvatarCache.cs Brand.cs Ui.cs Project.cs ProjectDialog.cs Setup.cs Worker.cs Cards.cs CornerHost.cs CornerAccounts.cs CornerPaint.cs CornerForm.cs CornerSession.cs WindowEvents.cs CodexTheme.cs ThemeReader.cs WindowProfiles.cs ProfileNetwork.cs WindowRuntime.cs SavedLaunch.cs CornerWindows.cs AccountPicker.cs Menu.cs tests\Tests.cs tests\Preview.cs tests\ChatTests.cs tests\CornerTests.cs tests\ThemeTests.cs tests\WindowTests.cs || exit /b 1
obj\Tests.exe %*
exit /b %errorlevel%
