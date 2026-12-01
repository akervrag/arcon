@echo off
dotnet publish Arcon.csproj -c Release -r win-x64 --self-contained true -p:PublishSingleFile=true -p:IncludeNativeLibrariesForSelfExtract=true -o publish
if errorlevel 1 (
  echo BUILD FAILED
  exit /b 1
)
echo Done: publish\Arcon.exe
