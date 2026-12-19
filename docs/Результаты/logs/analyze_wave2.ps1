param(
  [string]$Baseline = "F:\Юфушка\диплом\NPC-behavior-module\docs\Результаты\backup-2026-11-20\arena_rounds_aggressive_bot_squad8_roles_wave1_final.csv",
  [string]$New = "F:\Юфушка\диплом\NPC-behavior-module\docs\Результаты\runs\arena_rounds_aggressive_bot_squad8_roles.csv",
  [string]$Out = "F:\Юфушка\диплом\NPC-behavior-module\docs\Результаты\logs\wave2_analysis_2026-11-21.txt"
)
$inv = [System.Globalization.CultureInfo]::InvariantCulture
[System.Threading.Thread]::CurrentThread.CurrentCulture = $inv
$lines = New-Object System.Collections.Generic.List[string]
function Say($s) { $lines.Add([string]$s); Write-Host $s }

function Load($path) {
  $rows = Import-Csv $path
  $n = $rows.Count
  $cols = $rows[0].PSObject.Properties.Name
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
  $h.rsh = @(0,0,0); $h.rhi = @(0,0,0); $h.rde = @(0,0,0); $h.rdist = @(0.0,0.0,0.0)
  $names = @('engager','ambusher','defender')
  for ($i = 0; $i -lt 3; $i++) {
    $k = $names[$i]
    $h.rsh[$i] = ($rows | ForEach-Object { [int]::Parse($_."roles_${k}_shots") } | Measure-Object -Sum).Sum
    $h.rhi[$i] = ($rows | ForEach-Object { [int]::Parse($_."roles_${k}_hits") } | Measure-Object -Sum).Sum
    $h.rde[$i] = ($rows | ForEach-Object { [int]::Parse($_."roles_${k}_deaths") } | Measure-Object -Sum).Sum
    if ($cols -contains "roles_${k}_shot_dist") {
      $h.rdist[$i] = ($rows | ForEach-Object { [double]::Parse($_."roles_${k}_shot_dist", $inv) } | Measure-Object -Sum).Sum
    }
  }
  $h.flStarted = ($rows | ForEach-Object { [int]::Parse($_.flanks) } | Measure-Object -Sum).Sum
  $h.flArr = ($rows | ForEach-Object { [int]::Parse($_.roles_flank_arrived) } | Measure-Object -Sum).Sum
  $h.flFired = ($rows | ForEach-Object { [int]::Parse($_.roles_flank_fired) } | Measure-Object -Sum).Sum
  $h.flDied = ($rows | ForEach-Object { [int]::Parse($_.roles_flank_died) } | Measure-Object -Sum).Sum
  $h.soStarted = ($rows | ForEach-Object { [int]::Parse($_.sorties) } | Measure-Object -Sum).Sum
  $h.soFired = ($rows | ForEach-Object { [int]::Parse($_.roles_sortie_fired) } | Measure-Object -Sum).Sum
  $h.soDied = ($rows | ForEach-Object { [int]::Parse($_.roles_sortie_died) } | Measure-Object -Sum).Sum
  $h.soDead = ($rows | ForEach-Object { [int]::Parse($_.roles_sortie_end_target_dead) } | Measure-Object -Sum).Sum
  $h.soFar = ($rows | ForEach-Object { [int]::Parse($_.roles_sortie_end_target_far) } | Measure-Object -Sum).Sum
  $h.soOther = ($rows | ForEach-Object { [int]::Parse($_.roles_sortie_end_other) } | Measure-Object -Sum).Sum
  $h.soOver = ($rows | ForEach-Object { [int]::Parse($_.roles_sortie_round_over) } | Measure-Object -Sum).Sum
  $h.amb = ($rows | ForEach-Object { [int]::Parse($_.ambushes) } | Measure-Object -Sum).Sum
  $h.ambPath = ($rows | ForEach-Object { [int]::Parse($_.roles_ambush_seen_path) } | Measure-Object -Sum).Sum
  $h.supSh = ($rows | ForEach-Object { [int]::Parse($_.roles_support_shots) } | Measure-Object -Sum).Sum
  $h.supHi = ($rows | ForEach-Object { [int]::Parse($_.roles_support_hits) } | Measure-Object -Sum).Sum
  $h.silAvg = ($rows | ForEach-Object { [double]::Parse($_.roles_max_silence, $inv) } | Measure-Object -Average).Average
  $h.silMax = ($rows | ForEach-Object { [double]::Parse($_.roles_max_silence, $inv) } | Measure-Object -Maximum).Maximum
  $h.silOver2 = ($rows | Where-Object { [double]::Parse($_.roles_max_silence, $inv) -gt 2 }).Count
  $h.silOver3 = ($rows | Where-Object { [double]::Parse($_.roles_max_silence, $inv) -gt 3 }).Count
  # волна 2 (есть только в новых csv)
  $h.w2 = $cols -contains 'roles_sortie_end_wounded'
  if ($h.w2) {
    $h.soWounded = ($rows | ForEach-Object { [int]::Parse($_.roles_sortie_end_wounded) } | Measure-Object -Sum).Sum
    $h.soPartnerDied = ($rows | ForEach-Object { [int]::Parse($_.roles_sortie_partner_died) } | Measure-Object -Sum).Sum
    $h.pressNoShot = ($rows | ForEach-Object { [int]::Parse($_.roles_pressure_noshot) } | Measure-Object -Sum).Sum
    $h.flLeft = ($rows | ForEach-Object { [int]::Parse($_.roles_flank_abort_left) } | Measure-Object -Sum).Sum
    $h.flEndSum = ($rows | ForEach-Object { [int]::Parse($_.roles_flank_died) + [int]::Parse($_.roles_flank_end_time) + [int]::Parse($_.roles_flank_end_range) + [int]::Parse($_.roles_flank_end_lost) + [int]::Parse($_.roles_flank_end_wounded) + [int]::Parse($_.roles_flank_abort_timeout) + [int]::Parse($_.roles_flank_abort_blocked) + [int]::Parse($_.roles_flank_abort_near) + [int]::Parse($_.roles_flank_abort_left) + [int]::Parse($_.roles_flank_abort_wounded) + [int]::Parse($_.roles_flank_abort_other) + [int]::Parse($_.roles_flank_round_over) } | Measure-Object -Sum).Sum
  } else { $h.soWounded = 0; $h.soPartnerDied = 0; $h.pressNoShot = 0; $h.flLeft = 0; $h.flEndSum = 0 }
  $h.soEndSum = $h.soDied + $h.soDead + $h.soWounded + $h.soFar + $h.soOther + $h.soOver
  return $h
}

$b = Load $Baseline
$a = Load $New

Say "=== Волна 2 (B4/B7/B2): после волны 1 -> после волны 2, Squad8x100 Roles ==="
Say ("База: {0} (n={1}); после: {2} (n={3})" -f (Split-Path $Baseline -Leaf), $b.n, (Split-Path $New -Leaf), $a.n)
Say ""
Say "--- Верификация после ---"
Say ("выстрелы по ролям {0} vs squad_shots {1}; попадания {2} vs {3}; потери {4} vs {5}" -f ($a.rsh[0]+$a.rsh[1]+$a.rsh[2]), $a.shots, ($a.rhi[0]+$a.rhi[1]+$a.rhi[2]), $a.hits, ($a.rde[0]+$a.rde[1]+$a.rde[2]), $a.deaths)
Say ("исходы вылазок: сумма {0} vs начато {1}; исходы обходов: сумма {2} vs начато {3}" -f $a.soEndSum, $a.soStarted, $a.flEndSum, $a.flStarted)
Say ("прикрывающие {0} <= squad_shots {1}; попадания прикрытия {2} <= squad_hits {3}" -f $a.supSh, $a.shots, $a.supHi, $a.hits)
Say ""
Say "--- Главные метрики (волна 1 -> волна 2) ---"
Say ("Победы/ничьи/поражения: {0}/{1}/{2} -> {3}/{4}/{5}" -f $b.wins, $b.draws, $b.loss, $a.wins, $a.draws, $a.loss)
Say ("Среднее время раунда, с: {0:0.0} -> {1:0.0}" -f ($b.time/$b.n), ($a.time/$a.n))
Say ("Потери отряда за раунд: {0:0.0} -> {1:0.0}" -f ($b.deaths/$b.n), ($a.deaths/$a.n))
Say ("Одновременных стрелков (гейт): {0:0.00} -> {1:0.00}" -f ($b.gate/$b.time), ($a.gate/$a.time))
Say ("Выстрелов/с контакта: {0:0.00} -> {1:0.00}" -f ($b.shots/$b.engaged), ($a.shots/$a.engaged))
Say ("DPS на секунду контакта: {0:0.0} -> {1:0.0}" -f ($b.dmg/$b.engaged), ($a.dmg/$a.engaged))
Say ("Точность отряда: {0:0.0}% -> {1:0.0}%" -f (100*$b.hits/$b.shots), (100*$a.hits/$a.shots))
Say ("Тишина max в engaged: среднее {0:0.0} -> {1:0.0} с, худшее {2:0.0} -> {3:0.0} с; >2 с: {4} -> {5}/100; >3 с: {6} -> {7}/100" -f $b.silAvg, $a.silAvg, $b.silMax, $a.silMax, $b.silOver2, $a.silOver2, $b.silOver3, $a.silOver3)
Say ("Прикрытие: {0} ({1:0.0}%) -> {2} ({3:0.0}%), точность {4:0.0}% -> {5:0.0}%" -f $b.supSh, (100*$b.supSh/$b.shots), $a.supSh, (100*$a.supSh/$a.shots), $(if($b.supSh){100*$b.supHi/$b.supSh}else{0}), $(if($a.supSh){100*$a.supHi/$a.supSh}else{0}))
Say ""
Say "--- B4: вылазки (цель: смертность <60%) ---"
Say ("Начато: {0} -> {1}; стрелял: {2} -> {3}; погиб: {4} -> {5}" -f $b.soStarted, $a.soStarted, $b.soFired, $a.soFired, $b.soDied, $a.soDied)
Say ("Смертность: {0:0.0}% -> {1:0.0}%" -f $(if($b.soStarted){100*$b.soDied/$b.soStarted}else{0}), $(if($a.soStarted){100*$a.soDied/$a.soStarted}else{0}))
Say ("Исходы после: цель погибла {0}, отбой по ранению {1}, цель ушла {2}, прочее {3}, раунд раньше {4}; напарников погибло {5}" -f $a.soDead, $a.soWounded, $a.soFar, $a.soOther, $a.soOver, $a.soPartnerDied)
Say ""
Say "--- B4: обходы (результативность) ---"
Say ("Начато: {0} -> {1}; дошёл: {2} -> {3}; стрелял: {4} -> {5} ({6:0.0}% -> {7:0.0}%); погиб: {8} -> {9}" -f $b.flStarted, $a.flStarted, $b.flArr, $a.flArr, $b.flFired, $a.flFired, $(if($b.flStarted){100*$b.flFired/$b.flStarted}else{0}), $(if($a.flStarted){100*$a.flFired/$a.flStarted}else{0}), $b.flDied, $a.flDied)
Say ("Отбой 'игрок ушёл по пути' (после перенацелки): {0}" -f $a.flLeft)
Say ""
Say "--- B7: триггер давления ---"
Say ("Запусков по суммарному NoShotTime (без кемпер-таймера): {0} ({1:0.00}/раунд)" -f $a.pressNoShot, ($a.pressNoShot/$a.n))
Say ""
Say "--- B2: роли и дистанции выстрелов ---"
$names = @('Давящие', 'Засадники', 'Защитники')
for ($i = 0; $i -lt 3; $i++) {
  $accB = if ($b.rsh[$i] -gt 0) { 100*$b.rhi[$i]/$b.rsh[$i] } else { 0 }
  $accA = if ($a.rsh[$i] -gt 0) { 100*$a.rhi[$i]/$a.rsh[$i] } else { 0 }
  $distB = if ($b.rsh[$i] -gt 0) { $b.rdist[$i]/$b.rsh[$i] } else { 0 }
  $distA = if ($a.rsh[$i] -gt 0) { $a.rdist[$i]/$a.rsh[$i] } else { 0 }
  Say ("{0,-10}: доля {1:0.0}% -> {2:0.0}%, точн {3:0.0}% -> {4:0.0}%, ср.дистанция {5:0.0} -> {6:0.0} м, потери {7} -> {8}" -f $names[$i], (100*$b.rsh[$i]/$b.shots), (100*$a.rsh[$i]/$a.shots), $accB, $accA, $distB, $distA, $b.rde[$i], $a.rde[$i])
}
Say ""
Say "--- Засады ---"
Say ("Сработало: {0} -> {1}; раскрытие в пути: {2} -> {3}" -f $b.amb, $a.amb, $b.ambPath, $a.ambPath)

[System.IO.File]::WriteAllLines($Out, $lines, [System.Text.UTF8Encoding]::new($false))
Write-Host ""
Write-Host "Сохранено: $Out"
