---
name: Godot и dotnet для проекта zero на этой машине
description: Где лежит Godot 4.7.2 mono и как собирать/запускать проект zero в F:\Юфушка\диплом
type: project
category: environment_configuration
keywords:
  - "Godot 4.7.2 mono путь"
  - "headless прогон арены"
  - "dotnet build zero.csproj"
usage_scenarios:
  - "Сборка и запуск проекта zero"
  - "Автоматические прогоны тактик на арене"
---

Godot 4.7.2 .NET на этой машине:
`C:\Users\itspo\Downloads\Godot_v4.7.2-stable_mono_win64\Godot_v4.7.2-stable_mono_win64\Godot_v4.7.2-stable_mono_win64_console.exe`
(рядом обычный exe без console). В PATH godot нет. dotnet SDK установлен (`C:\Program Files\dotnet`),
проект `zero.csproj` (net10.0, Godot.NET.Sdk 4.7.2) собирается `dotnet build` без ошибок (проверено 18.11.2026).

**Why:** путь нестандартный (вложенная папка в Downloads), в README проекта его нет.
**How to apply:** прогоны без окна:
`Godot_v4.7.2-stable_mono_win64_console.exe --headless --path "F:\Юфушка\диплом\NPC-behavior-module" res://scenes/arena/ArenaExperiment.tscn --fixed-fps 60`;
результаты пишутся в docs/results. Стелс/роли/отряд8 — сцены ArenaStealthExperiment*, ArenaExperimentRoles*, ArenaExperimentSquad8.