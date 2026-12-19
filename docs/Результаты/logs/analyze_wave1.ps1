param(
  [string]$Baseline = "F:\Юфушка\диплом\NPC-behavior-module\docs\Результаты\backup-2026-11-20\arena_rounds_aggressive_bot_squad8_roles_baseline_b10.csv",
  [string]$New = "F:\Юфушка\диплом\NPC-behavior-module\docs\Результаты\runs\arena_rounds_aggressive_bot_squad8_roles.csv",
  [string]$Out = "F:\Юфушка\диплом\NPC-behavior-module\docs\Результаты\logs\wave1_analysis_2026-11-20.txt"
)
$inv = [System.Globalization.CultureInfo]::InvariantCulture
[System.Threading.Thread]::CurrentThread.CurrentCulture = $inv
$lines = New-Object System.Collections.Generic.List[string]
function Say($s) { $lines.Add([string]$s); Write-Host $s }

function Load($path) {
  $rows = Import-Csv $path
  $n = $rows.Count
  $h = @{}
  $h.n = $n
  $h.time = ($rows | ForEach-Object { [double]::Parse($_.time, $inv) } | Measure-Object -Sum).Sum
  $h.engaged = ($rows | ForEach-Object { [double]::Parse($_.engaged, $inv) } | Measure-Object -Sum).Sum
  $h.shots = ($rows | ForEach-Object { [int]::Parse($_.squad_shots) } | Measure-Object -Sum).Sum
  $h.hits = ($rows | ForEach-Object { [int]::Parse($_.squad_hits) } | Measure-Object -Sum).Sum
  $h.dmg = ($rows | ForEach-Object { [double]::Parse($_.damage_to_player, $inv) } | Measure-Object -Sum).Sum
  $h.deaths = ($rows | ForEach-Object { [int]::Parse($_.squad_deaths) } | Measure-Object -Sum).Sum
  $h.wins = ($rows | Where-Object { $_.outcome -eq 'отряд' }).Count
  $h.draws = ($rows | Where-Object { $_.outcome -eq 'ничья' }).Count
  $h.loss = ($rows | Where-Object { $_.outcome -eq 'игрок' }).Count
  $h.gate = ($rows | ForEach-Object { [double]::Parse($_.roles_engager_gate, $inv) + [double]::Parse($_.roles_ambusher_gate, $inv) + [double]::Parse($_.roles_defender_gate, $inv) } | Measure-Object -Sum).Sum
  $h.ft = ($rows | ForEach-Object { [double]::Parse($_.roles_engager_time, $inv) + [double]::Parse($_.roles_ambusher_time, $inv) + [double]::Parse($_.roles_defender_time, $inv) } | Measure-Object -Sum).Sum
  $h.rsh = @(0,0,0); $h.rhi = @(0,0,0); $h.rde = @(0,0,0)
  $names = @('engager','ambusher','defender')
  for ($i = 0; $i -lt 3; $i++) {
    $k = $names[$i]
    $h.rsh[$i] = ($rows | ForEach-Object { [int]::Parse($_."roles_${k}_shots") } | Measure-Object -Sum).Sum
    $h.rhi[$i] = ($rows | ForEach-Object { [int]::Parse($_."roles_${k}_hits") } | Measure-Object -Sum).Sum
    $h.rde[$i] = ($rows | ForEach-Object { [int]::Parse($_."roles_${k}_deaths") } | Measure-Object -Sum).Sum
  }
  $h.flStarted = ($rows | ForEach-Object { [int]::Parse($_.flanks) } | Measure-Object -Sum).Sum
  $h.flArr = ($rows | ForEach-Object { [int]::Parse($_.roles_flank_arrived) } | Measure-Object -Sum).Sum
  $h.flFired = ($rows | ForEach-Object { [int]::Parse($_.roles_flank_fired) } | Measure-Object -Sum).Sum
  $h.flDied = ($rows | ForEach-Object { [int]::Parse($_.roles_flank_died) } | Measure-Object -Sum).Sum
  $h.soStarted = ($rows | ForEach-Object { [int]::Parse($_.sorties) } | Measure-Object -Sum).Sum
  $h.soFired = ($rows | ForEach-Object { [int]::Parse($_.roles_sortie_fired) } | Measure-Object -Sum).Sum
  $h.soDied = ($rows | ForEach-Object { [int]::Parse($_.roles_sortie_died) } | Measure-Object -Sum).Sum
  $h.amb = ($rows | ForEach-Object { [int]::Parse($_.ambushes) } | Measure-Object -Sum).Sum
  $h.ambPath = ($rows | ForEach-Object { [int]::Parse($_.roles_ambush_seen_path) } | Measure-Object -Sum).Sum
  $h.ambPassed = ($rows | ForEach-Object { [int]::Parse($_.roles_ambush_passed) } | Measure-Object -Sum).Sum
  $hasSupport = $rows[0].PSObject.Properties.Name -contains 'roles_support_shots'
  if ($hasSupport) {
    $h.supSh = ($rows | ForEach-Object { [int]::Parse($_.roles_support_shots) } | Measure-Object -Sum).Sum
    $h.supHi = ($rows | ForEach-Object { [int]::Parse($_.roles_support_hits) } | Measure-Object -Sum).Sum
    $h.silAvg = ($rows | ForEach-Object { [double]::Parse($_.roles_max_silence, $inv) } | Measure-Object -Average).Average
    $h.silMax = ($rows | ForEach-Object { [double]::Parse($_.roles_max_silence, $inv) } | Measure-Object -Maximum).Maximum
    $h.silOver2 = ($rows | Where-Object { [double]::Parse($_.roles_max_silence, $inv) -gt 2 }).Count
  } else { $h.supSh = 0; $h.supHi = 0; $h.silAvg = 0; $h.silMax = 0; $h.silOver2 = 0 }
  $h.rows = $rows
  return $h
}

$b = Load $Baseline
$a = Load $New

Say "=== Волна 1 (B1/B5/B8): до/после, Squad8x100 Roles ==="
Say ("База: {0} (n={1}); после: {2} (n={3})" -f (Split-Path $Baseline -Leaf), $b.n, (Split-Path $New -Leaf), $a.n)
Say ""
Say "--- Верификация после ---"
Say ("выстрелы по ролям {0} vs squad_shots {1}; попадания {2} vs {3}; потери {4} vs {5}" -f ($a.rsh[0]+$a.rsh[1]+$a.rsh[2]), $a.shots, ($a.rhi[0]+$a.rhi[1]+$a.rhi[2]), $a.hits, ($a.rde[0]+$a.rde[1]+$a.rde[2]), $a.deaths)
Say ("прикрывающие: выстрелы {0} (<= squad_shots: {1}), попадания {2} (<= squad_hits: {3})" -f $a.supSh, ($a.supSh -le $a.shots), $a.supHi, ($a.supHi -le $a.hits))
Say ("боец-секунды ролей {0:0} vs fighter_time {1:0}" -f $a.ft, (($a.rows | ForEach-Object { [double]::Parse($_.fighter_time, $inv) } | Measure-Object -Sum).Sum))
Say ""
Say "--- Главные метрики (до -> после) ---"
Say ("Победы/ничьи/поражения: {0}/{1}/{2} -> {3}/{4}/{5}" -f $b.wins, $b.draws, $b.loss, $a.wins, $a.draws, $a.loss)
Say ("Среднее время раунда, с: {0:0.0} -> {1:0.0}" -f ($b.time/$b.n), ($a.time/$a.n))
Say ("Потери отряда за раунд: {0:0.0} -> {1:0.0}" -f ($b.deaths/$b.n), ($a.deaths/$a.n))
Say ("Одновременных стрелков (гейт): {0:0.00} -> {1:0.00}" -f ($b.gate/$b.time), ($a.gate/$a.time))
Say ("Выстрелов/с контакта (engaged): {0:0.00} -> {1:0.00}" -f ($b.shots/$b.engaged), ($a.shots/$a.engaged))
Say ("DPS на секунду контакта: {0:0.0} -> {1:0.0}" -f ($b.dmg/$b.engaged), ($a.dmg/$a.engaged))
Say ("Точность отряда: {0:0.0}% -> {1:0.0}%" -f (100*$b.hits/$b.shots), (100*$a.hits/$a.shots))
Say ("Выстрелов за раунд: {0:0} -> {1:0}" -f ($b.shots/$b.n), ($a.shots/$a.n))
Say ""
Say "--- Прикрывающий огонь (B1) и тишина (C3), после ---"
Say ("Прикрывающие выстрелы: {0} ({1:0.0}% отряда), попадания {2}, точность {3:0.0}%" -f $a.supSh, (100*$a.supSh/$a.shots), $a.supHi, $(if ($a.supSh -gt 0) {100*$a.supHi/$a.supSh} else {0}))
Say ("Макс. окно тишины в engaged: среднее {0:0.0} с, худшее {1:0.0} с; раундов с тишиной >2 с: {2}/{3}" -f $a.silAvg, $a.silMax, $a.silOver2, $a.n)
Say ""
Say "--- Доли выстрелов по ролям (до -> после) ---"
$names = @('Давящие', 'Засадники', 'Защитники')
for ($i = 0; $i -lt 3; $i++) {
  $accB = if ($b.rsh[$i] -gt 0) { 100*$b.rhi[$i]/$b.rsh[$i] } else { 0 }
  $accA = if ($a.rsh[$i] -gt 0) { 100*$a.rhi[$i]/$a.rsh[$i] } else { 0 }
  Say ("{0,-10}: {1} ({2:0.0}%), точн {3:0.0}% -> {4} ({5:0.0}%), точн {6:0.0}%; потери {7} -> {8}" -f $names[$i], $b.rsh[$i], (100*$b.rsh[$i]/$b.shots), $accB, $a.rsh[$i], (100*$a.rsh[$i]/$a.shots), $accA, $b.rde[$i], $a.rde[$i])
}
Say ""
Say "--- Обходы/вылазки/засады (до -> после, всего за серию) ---"
Say ("Обходы: начато {0}->{1}, дошёл {2}->{3}, стрелял {4}->{5}, погиб {6}->{7}" -f $b.flStarted, $a.flStarted, $b.flArr, $a.flArr, $b.flFired, $a.flFired, $b.flDied, $a.flDied)
Say ("Вылазки: начато {0}->{1}, стрелял {2}->{3}, погиб {4}->{5}" -f $b.soStarted, $a.soStarted, $b.soFired, $a.soFired, $b.soDied, $a.soDied)
Say ("Засады: сработало {0}->{1}, раскрытие в пути {2}->{3}, 'прошёл мимо' {4}->{5}" -f $b.amb, $a.amb, $b.ambPath, $a.ambPath, $b.ambPassed, $a.ambPassed)

[System.IO.File]::WriteAllLines($Out, $lines, [System.Text.UTF8Encoding]::new($false))
Write-Host ""
Write-Host "Сохранено: $Out"
