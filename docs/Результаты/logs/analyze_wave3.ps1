param(
  [string]$B10 = "F:\Юфушка\диплом\NPC-behavior-module\docs\Результаты\backup-2026-11-20\arena_rounds_aggressive_bot_squad8_roles_baseline_b10.csv",
  [string]$W2 = "F:\Юфушка\диплом\NPC-behavior-module\docs\Результаты\backup-2026-11-20\arena_rounds_aggressive_bot_squad8_roles_wave2_final.csv",
  [string]$New = "F:\Юфушка\диплом\NPC-behavior-module\docs\Результаты\runs\arena_rounds_aggressive_bot_squad8_roles.csv",
  [string]$Out = "F:\Юфушка\диплом\NPC-behavior-module\docs\Результаты\logs\wave3_analysis_2026-11-23.txt"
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
  $h.ff = ($rows | ForEach-Object { [int]::Parse($_.friendly_hits) } | Measure-Object -Sum).Sum
  $h.wins = ($rows | Where-Object { $_.outcome -eq 'отряд' }).Count
  $h.draws = ($rows | Where-Object { $_.outcome -eq 'ничья' }).Count
  $h.loss = ($rows | Where-Object { $_.outcome -eq 'игрок' }).Count
  $h.gate = ($rows | ForEach-Object { [double]::Parse($_.roles_engager_gate, $inv) + [double]::Parse($_.roles_ambusher_gate, $inv) + [double]::Parse($_.roles_defender_gate, $inv) } | Measure-Object -Sum).Sum
  $h.rsh = @(0,0,0); $h.rhi = @(0,0,0); $h.rde = @(0,0,0); $h.rdist = @(0.0,0.0,0.0); $h.rgt = @(0.0,0.0,0.0)
  $names = @('engager','ambusher','defender')
  for ($i = 0; $i -lt 3; $i++) {
    $k = $names[$i]
    $h.rsh[$i] = ($rows | ForEach-Object { [int]::Parse($_."roles_${k}_shots") } | Measure-Object -Sum).Sum
    $h.rhi[$i] = ($rows | ForEach-Object { [int]::Parse($_."roles_${k}_hits") } | Measure-Object -Sum).Sum
    $h.rde[$i] = ($rows | ForEach-Object { [int]::Parse($_."roles_${k}_deaths") } | Measure-Object -Sum).Sum
    if ($cols -contains "roles_${k}_shot_dist") { $h.rdist[$i] = ($rows | ForEach-Object { [double]::Parse($_."roles_${k}_shot_dist", $inv) } | Measure-Object -Sum).Sum }
    $h.rgt[$i] = ($rows | ForEach-Object { [double]::Parse($_."roles_${k}_gate", $inv) } | Measure-Object -Sum).Sum
  }
  $h.flStarted = ($rows | ForEach-Object { [int]::Parse($_.flanks) } | Measure-Object -Sum).Sum
  $h.flFired = ($rows | ForEach-Object { [int]::Parse($_.roles_flank_fired) } | Measure-Object -Sum).Sum
  $h.soStarted = ($rows | ForEach-Object { [int]::Parse($_.sorties) } | Measure-Object -Sum).Sum
  $h.soDied = ($rows | ForEach-Object { [int]::Parse($_.roles_sortie_died) } | Measure-Object -Sum).Sum
  $h.soWounded = $(if ($cols -contains 'roles_sortie_end_wounded') { ($rows | ForEach-Object { [int]::Parse($_.roles_sortie_end_wounded) } | Measure-Object -Sum).Sum } else { 0 })
  $h.amb = ($rows | ForEach-Object { [int]::Parse($_.ambushes) } | Measure-Object -Sum).Sum
  $h.ambSeen = ($rows | ForEach-Object { [int]::Parse($_.roles_ambush_seen) } | Measure-Object -Sum).Sum
  $h.ambPath = ($rows | ForEach-Object { [int]::Parse($_.roles_ambush_seen_path) } | Measure-Object -Sum).Sum
  $h.ambHit = ($rows | ForEach-Object { [int]::Parse($_.roles_ambush_hit) } | Measure-Object -Sum).Sum
  $h.ambNear = ($rows | ForEach-Object { [int]::Parse($_.roles_ambush_near) } | Measure-Object -Sum).Sum
  $h.ambPassed = ($rows | ForEach-Object { [int]::Parse($_.roles_ambush_passed) } | Measure-Object -Sum).Sum
  $h.ambVolley = $(if ($cols -contains 'roles_ambush_volley') { ($rows | ForEach-Object { [int]::Parse($_.roles_ambush_volley) } | Measure-Object -Sum).Sum } else { 0 })
  $h.ambNoPoint = $(if ($cols -contains 'roles_ambush_no_point') { ($rows | ForEach-Object { [int]::Parse($_.roles_ambush_no_point) } | Measure-Object -Sum).Sum } else { 0 })
  $h.ambRetreat = $(if ($cols -contains 'roles_ambush_retreat') { ($rows | ForEach-Object { [int]::Parse($_.roles_ambush_retreat) } | Measure-Object -Sum).Sum } else { 0 })
  $h.ambFired = $(if ($cols -contains 'roles_ambush_fired') { ($rows | ForEach-Object { [int]::Parse($_.roles_ambush_fired) } | Measure-Object -Sum).Sum } else { 0 })
  $h.supSh = ($rows | ForEach-Object { [int]::Parse($_.roles_support_shots) } | Measure-Object -Sum).Sum
  $h.silAvg = ($rows | ForEach-Object { [double]::Parse($_.roles_max_silence, $inv) } | Measure-Object -Average).Average
  $h.silMax = ($rows | ForEach-Object { [double]::Parse($_.roles_max_silence, $inv) } | Measure-Object -Maximum).Maximum
  $h.pressNoShot = $(if ($cols -contains 'roles_pressure_noshot') { ($rows | ForEach-Object { [int]::Parse($_.roles_pressure_noshot) } | Measure-Object -Sum).Sum } else { 0 })
  return $h
}

$b = Load $B10
$w = Load $W2
$a = Load $New

Say "=== Волна 3 (B3б/в/г + эпизод + B8-приоритет): B10 -> волна 2 -> волна 3, Squad8x100 Roles ==="
Say ("n: B10 {0}, волна 2 {1}, волна 3 {2}" -f $b.n, $w.n, $a.n)
Say ""
Say "--- Верификация волны 3 ---"
Say ("роли-суммы: выстрелы {0}={1}, попадания {2}={3}, потери {4}={5}" -f ($a.rsh[0]+$a.rsh[1]+$a.rsh[2]), $a.shots, ($a.rhi[0]+$a.rhi[1]+$a.rhi[2]), $a.hits, ($a.rde[0]+$a.rde[1]+$a.rde[2]), $a.deaths)
$reasonSum = $a.ambSeen + $a.ambPath + $a.ambHit + $a.ambNear + $a.ambPassed + $a.ambVolley
Say ("причины засад + залпы: {0} vs ambushes {1} (разница {2})" -f $reasonSum, $a.amb, ($reasonSum - $a.amb))
Say ("friendly hits: {0} (граница ~10)" -f $a.ff)
Say ""
Say "--- Главные метрики (B10 | волна 2 | волна 3) ---"
Say ("Победы/ничьи/поражения: {0}/{1}/{2} | {3}/{4}/{5} | {6}/{7}/{8}" -f $b.wins, $b.draws, $b.loss, $w.wins, $w.draws, $w.loss, $a.wins, $a.draws, $a.loss)
Say ("Среднее время раунда, с: {0:0.0} | {1:0.0} | {2:0.0}" -f ($b.time/$b.n), ($w.time/$w.n), ($a.time/$a.n))
Say ("Потери/раунд: {0:0.0} | {1:0.0} | {2:0.0}" -f ($b.deaths/$b.n), ($w.deaths/$w.n), ($a.deaths/$a.n))
Say ("Гейт-стрелков одновременно: {0:0.00} | {1:0.00} | {2:0.00}" -f ($b.gate/$b.time), ($w.gate/$w.time), ($a.gate/$a.time))
Say ("Выстрелов/с контакта: {0:0.00} | {1:0.00} | {2:0.00}" -f ($b.shots/$b.engaged), ($w.shots/$w.engaged), ($a.shots/$a.engaged))
Say ("DPS контакта: {0:0.0} | {1:0.0} | {2:0.0}" -f ($b.dmg/$b.engaged), ($w.dmg/$w.engaged), ($a.dmg/$a.engaged))
Say ("Тишина max: сред {0:0.0} | {1:0.0} | {2:0.0} с; худш {3:0.0} | {4:0.0} | {5:0.0} с" -f $b.silAvg, $w.silAvg, $a.silAvg, $b.silMax, $w.silMax, $a.silMax)
Say ""
Say "--- Засады (B3б/в/г) ---"
Say ("Сработало: {0} ({1:0.00}/р) | {2} ({3:0.00}/р) | {4} ({5:0.00}/р)" -f $b.amb, ($b.amb/$b.n), $w.amb, ($w.amb/$w.n), $a.amb, ($a.amb/$a.n))
Say ("Причины волна2 -> волна3: увидел {0}->{1}; в пути {2}->{3} ({4:0}%->{5:0}%); попали {6}->{7}; рядом {8}->{9}; прошёл мимо {10}->{11} ({12:0.0}%->{13:0.0}%); залп напарника ->{14}" -f `
  $w.ambSeen, $a.ambSeen, $w.ambPath, $a.ambPath, $(if($w.amb){100*$w.ambPath/$w.amb}else{0}), $(if($a.amb){100*$a.ambPath/$a.amb}else{0}), `
  $w.ambHit, $a.ambHit, $w.ambNear, $a.ambNear, $w.ambPassed, $a.ambPassed, $(if($w.amb){100*$w.ambPassed/$w.amb}else{0}), $(if($a.amb){100*$a.ambPassed/$a.amb}else{0}), $a.ambVolley)
Say ("Постановка (волна 3): отказов без прострела {0} ({1:0.00}/р); тыловых точек {2} ({3:0.00}/р)" -f $a.ambNoPoint, ($a.ambNoPoint/$a.n), $a.ambRetreat, ($a.ambRetreat/$a.n))
Say ("Успех (сработало и стреляло): {0}/{1} = {2:0}%" -f $a.ambFired, $a.amb, $(if($a.amb){100*$a.ambFired/$a.amb}else{0}))
Say ""
Say "--- Роли (доля выстрелов / точность / потери) ---"
$names = @('Давящие', 'Засадники', 'Защитники')
for ($i = 0; $i -lt 3; $i++) {
  $accW = if ($w.rsh[$i] -gt 0) { 100*$w.rhi[$i]/$w.rsh[$i] } else { 0 }
  $accA = if ($a.rsh[$i] -gt 0) { 100*$a.rhi[$i]/$a.rsh[$i] } else { 0 }
  $distW = if ($w.rsh[$i] -gt 0) { $w.rdist[$i]/$w.rsh[$i] } else { 0 }
  $distA = if ($a.rsh[$i] -gt 0) { $a.rdist[$i]/$a.rsh[$i] } else { 0 }
  Say ("{0,-10}: доля {1:0.0}% -> {2:0.0}%; точн {3:0.0}% -> {4:0.0}%; дист {5:0.0} -> {6:0.0} м; потери {7} -> {8}" -f $names[$i], (100*$w.rsh[$i]/$w.shots), (100*$a.rsh[$i]/$a.shots), $accW, $accA, $distW, $distA, $w.rde[$i], $a.rde[$i])
}
Say ""
Say "--- Обходы/вылазки/давление (волна 2 -> волна 3) ---"
Say ("Обходы: начато {0} -> {1}, стрелял {2} -> {3} ({4:0.0}% -> {5:0.0}%)" -f $w.flStarted, $a.flStarted, $w.flFired, $a.flFired, $(if($w.flStarted){100*$w.flFired/$w.flStarted}else{0}), $(if($a.flStarted){100*$a.flFired/$a.flStarted}else{0}))
Say ("Вылазки: начато {0} -> {1}, погибло {2} -> {3}, отбой по ранению -> {4}" -f $w.soStarted, $a.soStarted, $w.soDied, $a.soDied, $a.soWounded)
Say ("B7 запусков по NoShotTime: {0} -> {1}; прикрытие выстрелов: {2} -> {3}" -f $w.pressNoShot, $a.pressNoShot, $w.supSh, $a.supSh)

[System.IO.File]::WriteAllLines($Out, $lines, [System.Text.UTF8Encoding]::new($false))
Write-Host ""
Write-Host "Сохранено: $Out"
