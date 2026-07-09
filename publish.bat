@echo off
echo Building portable DiceWidget.exe ...
dotnet publish -c Release -r win-x64 --self-contained true -p:PublishSingleFile=true -p:IncludeNativeLibrariesForSelfExtract=true -o publish
echo.
echo Done. Find DiceWidget.exe in the "publish" folder.
pause
