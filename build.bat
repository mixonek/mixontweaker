@echo off
setlocal EnableExtensions
rem Builds, tests and packages MixonTweaks.
rem Output: MixonTweaks\ (release folder), MixonTweaks.zip (self-contained, about 60 MB)
rem and MixonTweaks-light.zip (needs the .NET 8 Desktop Runtime, about 2 MB) next to this file.
rem Requires the .NET 8 SDK (https://dotnet.microsoft.com/download/dotnet/8.0).

cd /d "%~dp0"
set "ROOT=%~dp0"
set "PUBLISH=%ROOT%artifacts\publish"
set "RELEASE=%ROOT%MixonTweaks"
set "ZIP=%ROOT%MixonTweaks.zip"
set "LIGHTPUB=%ROOT%artifacts\publish-light"
set "LIGHTDIR=%ROOT%artifacts\light\MixonTweaks"
set "LIGHTZIP=%ROOT%MixonTweaks-light.zip"
set "DOTNET_CLI_TELEMETRY_OPTOUT=1"
set "DOTNET_NOLOGO=1"

where dotnet >nul 2>&1
if errorlevel 1 (
    echo The .NET 8 SDK was not found. Install it from https://dotnet.microsoft.com/download/dotnet/8.0
    goto :fail
)

echo.
echo [1/8] Restoring packages
dotnet restore MixonTweaks.sln
if errorlevel 1 goto :fail

echo.
echo [2/8] Building (warnings are errors)
dotnet build MixonTweaks.sln -c Release --no-restore
if errorlevel 1 goto :fail

echo.
echo [3/8] Running tests
dotnet test tests\MixonTweaks.Tests\MixonTweaks.Tests.csproj -c Release --no-build
if errorlevel 1 goto :fail

echo.
echo [4/8] Publishing single-file MixonTweaks.exe
if exist "%PUBLISH%" rmdir /s /q "%PUBLISH%"
dotnet publish src\MixonTweaks\MixonTweaks.csproj -c Release -r win-x64 --self-contained true ^
    -p:PublishSingleFile=true -p:IncludeNativeLibrariesForSelfExtract=true -p:EnableCompressionInSingleFile=true ^
    -p:DebugType=embedded -o "%PUBLISH%"
if errorlevel 1 goto :fail
if not exist "%PUBLISH%\MixonTweaks.exe" (
    echo Publish did not produce MixonTweaks.exe
    goto :fail
)

echo.
echo [5/8] Assembling the release folder
if exist "%RELEASE%" rmdir /s /q "%RELEASE%"
mkdir "%RELEASE%"
copy /y "%PUBLISH%\MixonTweaks.exe" "%RELEASE%\" >nul
if errorlevel 1 goto :fail
for %%F in (README.txt LICENSE.txt) do (
    copy /y "release-files\%%F" "%RELEASE%\" >nul
    if errorlevel 1 goto :fail
)

echo.
echo [6/8] Creating %ZIP%
if exist "%ZIP%" del /q "%ZIP%"
set "MT_SRC=%RELEASE%"
set "MT_ZIP=%ZIP%"
powershell -NoProfile -ExecutionPolicy Bypass -Command "$ErrorActionPreference='Stop'; Compress-Archive -Path $env:MT_SRC -DestinationPath $env:MT_ZIP -CompressionLevel Optimal; Add-Type -AssemblyName System.IO.Compression.FileSystem; $z=[IO.Compression.ZipFile]::OpenRead($env:MT_ZIP); $files=@($z.Entries | Where-Object { $_.Name -ne '' }); $z.Dispose(); if ($files.Count -ne 3) { Write-Error ('Expected 3 files in the zip, found ' + $files.Count) }; $files | ForEach-Object { '  ' + $_.FullName }"
if errorlevel 1 goto :fail

echo.
echo [7/8] Publishing the light MixonTweaks.exe (uses the installed .NET 8 Desktop Runtime)
if exist "%LIGHTPUB%" rmdir /s /q "%LIGHTPUB%"
dotnet publish src\MixonTweaks\MixonTweaks.csproj -c Release -r win-x64 --self-contained false ^
    -p:PublishSingleFile=true -p:DebugType=embedded -o "%LIGHTPUB%"
if errorlevel 1 goto :fail
if not exist "%LIGHTPUB%\MixonTweaks.exe" (
    echo Publish did not produce the light MixonTweaks.exe
    goto :fail
)
if exist "%ROOT%artifacts\light" rmdir /s /q "%ROOT%artifacts\light"
mkdir "%LIGHTDIR%"
copy /y "%LIGHTPUB%\MixonTweaks.exe" "%LIGHTDIR%\" >nul
if errorlevel 1 goto :fail
copy /y "release-files\README-light.txt" "%LIGHTDIR%\README.txt" >nul
if errorlevel 1 goto :fail
for %%F in (LICENSE.txt) do (
    copy /y "release-files\%%F" "%LIGHTDIR%\" >nul
    if errorlevel 1 goto :fail
)

echo.
echo [8/8] Creating %LIGHTZIP%
if exist "%LIGHTZIP%" del /q "%LIGHTZIP%"
set "MT_SRC=%LIGHTDIR%"
set "MT_ZIP=%LIGHTZIP%"
powershell -NoProfile -ExecutionPolicy Bypass -Command "$ErrorActionPreference='Stop'; Compress-Archive -Path $env:MT_SRC -DestinationPath $env:MT_ZIP -CompressionLevel Optimal; Add-Type -AssemblyName System.IO.Compression.FileSystem; $z=[IO.Compression.ZipFile]::OpenRead($env:MT_ZIP); $files=@($z.Entries | Where-Object { $_.Name -ne '' }); $z.Dispose(); if ($files.Count -ne 3) { Write-Error ('Expected 3 files in the zip, found ' + $files.Count) }; $files | ForEach-Object { '  ' + $_.FullName }"
if errorlevel 1 goto :fail

echo.
echo Done.
echo   Release folder: %RELEASE%
echo   Zip file:       %ZIP%
echo   Light zip:      %LIGHTZIP%
exit /b 0

:fail
echo.
echo BUILD FAILED.
exit /b 1
