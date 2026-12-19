@echo off
cd /d "%~dp0"
set "engine=%USERPROFILE%\Downloads\Godot_v4.7.2-stable_mono_win64\Godot_v4.7.2-stable_mono_win64\Godot_v4.7.2-stable_mono_win64.exe"
if not exist "%engine%" set "engine=godot"
start "" "%engine%" --path . res://tools/godot/Armory.tscn
