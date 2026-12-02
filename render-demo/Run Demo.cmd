@echo off
dotnet run --project "%~dp0RenderDemo.csproj" --configuration Release
if errorlevel 1 pause
