@echo off
cd /d "%~dp0"
dotnet publish src\TaskParser\TaskParser.csproj -c Release -r win-x64 --self-contained true -p:PublishSingleFile=true -o dist
if errorlevel 1 exit /b 1
echo Finished: dist\Program.exe
