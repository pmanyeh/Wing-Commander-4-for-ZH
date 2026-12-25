@echo off
pushd "%~dp0..\build\game\WC4_Enhanced" || exit /b 1
start "" ".\wc4dvd.exe" -L0
popd
