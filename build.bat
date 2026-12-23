@echo off
echo ========================================
echo GHOSTWing - Automated Build System
echo ========================================
echo Version: 1.2.0
echo Target: Single-File Executable (win-x64)
echo.

dotnet publish GHOSTWing/GHOSTWing.csproj -r win-x64 -c Release -p:PublishSingleFile=true -p:SelfContained=false -p:IncludeNativeLibrariesForSelfExtract=true -p:DebugType=None -p:DebugSymbols=false -o publish\

echo.
echo ========================================
echo BUILD COMPLETE!
echo Output: publish\GHOSTWing.exe
echo ========================================
pause
