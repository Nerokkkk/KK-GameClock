@echo off
rem Builds dist\GameClock.exe (single file, self-contained, win-x64). Requires .NET 8 SDK.
setlocal
cd /d "%~dp0"

echo [1/2] Running tests...
dotnet test GameClock.Tests -nologo -v q
if errorlevel 1 (
    echo Tests failed. Aborting.
    exit /b 1
)

echo [2/2] Publishing single-file exe...
dotnet publish GameClock\GameClock.csproj -c Release -r win-x64 --self-contained true ^
    -p:PublishSingleFile=true -p:IncludeNativeLibrariesForSelfExtract=true -p:EnableCompressionInSingleFile=true -p:DebugType=none -p:DebugSymbols=false ^
    -o dist -nologo -v q
if errorlevel 1 (
    echo Publish failed.
    exit /b 1
)

echo.
echo Done: %~dp0dist\GameClock.exe
endlocal
