param(
  [string]$Csv = "F:\Юфушка\диплом\NPC-behavior-module\docs\Результаты\runs\arena_rounds_aggressive_bot_squad8_roles.csv",
  [string]$Out = "F:\Юфушка\диплом\NPC-behavior-module\docs\Результаты\logs\roles_b10_analysis_2026-11-20.txt"
)
$inv = [System.Globalization.CultureInfo]::InvariantCulture
[System.Threading.Thread]::CurrentThread.CurrentCulture = $inv
$rows = Import-Csv $Csv
$n = $rows.Count
function D($r, $k) { [double]::Parse($r.$k, $inv) }
function I($r, $k) { [int]::Parse($r.$k, $inv) }
function SumD($k) { ($rows | ForEach-Object { D $_ $k } | Measure-Object -Sum).Sum }
function SumI($k) { ($rows | ForEach-Object { I $_ $k } | Measure-Object -Sum).Sum }
$lines = New-Object System.Collections.Generic.List[string]
function Say($s) { $lines.Add([string]$s); Write-Host $s }

Say "=== B10 роль-счётчики: Squad8x100 Roles, раундов: $n ==="
Say ""
Say "--- Проверка колонок ---"
$need = @(
  'roles_engager_time','roles_engager_gate','roles_engager_shots','roles_engager_hits','roles_engager_hits_taken','roles_engager_deaths',
  'roles_ambusher_time','roles_ambusher_gate','roles_ambusher_shots','roles_ambusher_hits','roles_ambusher_hits_taken','roles_ambusher_deaths',
  'roles_defender_time','roles_defender_gate','roles_defender_shots','roles_defender_hits','roles_defender_hits_taken','roles_defender_deaths',
  'roles_flank_arrived','roles_flank_fired','roles_flank_died','roles_flank_end_time','roles_flank_end_range','roles_flank_end_lost','roles_flank_end_wounded',
  'roles_flank_abort_timeout','roles_flank_abort_blocked','roles_flank_abort_near','roles_flank_abort_wounded','roles_flank_abort_other','roles_flank_round_over',
  'roles_sortie_fired','roles_sortie_died','roles_sortie_end_target_dead','roles_sortie_end_target_far','roles_sortie_end_other','roles_sortie_round_over',
  'roles_ambush_seen','roles_ambush_seen_path','roles_ambush_hit','roles_ambush_near','roles_ambush_passed')
$have = $rows[0].PSObject.Properties.Name
$missing = $need | Where-Object { $have -notcontains $_ }
if ($missing) { Say ("ОШИБКА, нет колонок: " + ($missing -join ', ')) } else { Say "Все 42 колонки roles_* присутствуют" }

Say ""
Say "--- Верификация сумм ---"
$sumTime = SumD 'time'
$ft = @( (SumD 'roles_engager_time'), (SumD 'roles_ambusher_time'), (SumD 'roles_defender_time') )
$gt = @( (SumD 'roles_engager_gate'), (SumD 'roles_ambusher_gate'), (SumD 'roles_defender_gate') )
$sh = @( (SumI 'roles_engager_shots'), (SumI 'roles_ambusher_shots'), (SumI 'roles_defender_shots') )
$hi = @( (SumI 'roles_engager_hits'), (SumI 'roles_ambusher_hits'), (SumI 'roles_defender_hits') )
$ht = @( (SumI 'roles_engager_hits_taken'), (SumI 'roles_ambusher_hits_taken'), (SumI 'roles_defender_hits_taken') )
$de = @( (SumI 'roles_engager_deaths'), (SumI 'roles_ambusher_deaths'), (SumI 'roles_defender_deaths') )
$ftAll = $ft[0] + $ft[1] + $ft[2]
$expect = 8 * $sumTime
Say ("Боец-секунды ролей: {0:0} против 8 x время = {1:0} (расхождение {2:0.00}%)" -f $ftAll, $expect, (100 * ($ftAll - $expect) / $expect))
$squadShots = SumI 'squad_shots'; $squadHits = SumI 'squad_hits'; $squadDeaths = SumI 'squad_deaths'
Say ("Выстрелы по ролям: {0} против squad_shots = {1} (разница {2})" -f ($sh[0]+$sh[1]+$sh[2]), $squadShots, ($sh[0]+$sh[1]+$sh[2]-$squadShots))
Say ("Попадания по ролям: {0} против squad_hits = {1} (разница {2})" -f ($hi[0]+$hi[1]+$hi[2]), $squadHits, ($hi[0]+$hi[1]+$hi[2]-$squadHits))
Say ("Потери по ролям: {0} против squad_deaths = {1} (разница {2})" -f ($de[0]+$de[1]+$de[2]), $squadDeaths, ($de[0]+$de[1]+$de[2]-$squadDeaths))
$zeroE = ($rows | Where-Object { (D $_ 'roles_engager_time') -le 0 }).Count
$zeroA = ($rows | Where-Object { (D $_ 'roles_ambusher_time') -le 0 }).Count
$zeroD = ($rows | Where-Object { (D $_ 'roles_defender_time') -le 0 }).Count
Say "Раундов с нулевым временем роли: давящие $zeroE, засадники $zeroA, защитники $zeroD (из $n)"

Say ""
Say "--- Таблица 1: право огня по ролям (гипотеза A1 «стреляют ~2») ---"
$names = @('Давящие', 'Засадники', 'Защитники')
$gateAll = $gt[0] + $gt[1] + $gt[2]
Say ("{0,-10} {1,12} {2,12} {3,14} {4,16}" -f 'Роль', 'Боец-с', 'Право-с', '% времени роли', 'Доля всего права')
for ($i = 0; $i -lt 3; $i++) {
  $pctRole = if ($ft[$i] -gt 0) { 100 * $gt[$i] / $ft[$i] } else { 0 }
  $pctAll = if ($gateAll -gt 0) { 100 * $gt[$i] / $gateAll } else { 0 }
  Say ("{0,-10} {1,12:0} {2,12:0} {3,13:0.0}% {4,15:0.0}%" -f $names[$i], $ft[$i], $gt[$i], $pctRole, $pctAll)
}
Say ("Среднее одновременных стрелков: {0:0.00} (сумма права огня / время раундов)" -f ($gateAll / $sumTime))
Say ("Право огня за раунд: {0:0.0} с; боец-секунды за раунд: {1:0.0}" -f ($gateAll / $n), ($ftAll / $n))

Say ""
Say "--- Таблица 2: выстрелы/попадания/точность по ролям (A2 защитник, A3 засадник) ---"
Say ("{0,-10} {1,9} {2,9} {3,9} {4,10} {5,10} {6,8} {7,12}" -f 'Роль', 'Выстрелы', 'Попадания', 'Точность', 'Выстр/раунд', 'Попад/раунд', 'Потери', 'Получено попад')
for ($i = 0; $i -lt 3; $i++) {
  $acc = if ($sh[$i] -gt 0) { 100 * $hi[$i] / $sh[$i] } else { 0 }
  $share = if ($squadShots -gt 0) { 100 * $sh[$i] / $squadShots } else { 0 }
  Say ("{0,-10} {1,9} {2,9} {3,8:0.0}% {4,10:0.0} {5,10:0.0} {6,8} {7,12}" -f $names[$i], $sh[$i], $hi[$i], $acc, ($sh[$i]/$n), ($hi[$i]/$n), $de[$i], $ht[$i])
  Say ("           доля выстрелов отряда: {0:0.0}%" -f $share)
}

Say ""
Say "--- Таблица 3: исходы обходов и вылазок (A4) ---"
$flStarted = SumI 'flanks'; $soStarted = SumI 'sorties'
$flArr = SumI 'roles_flank_arrived'; $flFired = SumI 'roles_flank_fired'; $flDied = SumI 'roles_flank_died'
$flEnd = @{ time=(SumI 'roles_flank_end_time'); range=(SumI 'roles_flank_end_range'); lost=(SumI 'roles_flank_end_lost'); wounded=(SumI 'roles_flank_end_wounded') }
$flAbort = @{ timeout=(SumI 'roles_flank_abort_timeout'); blocked=(SumI 'roles_flank_abort_blocked'); near=(SumI 'roles_flank_abort_near'); wounded=(SumI 'roles_flank_abort_wounded'); other=(SumI 'roles_flank_abort_other') }
$flOver = SumI 'roles_flank_round_over'
$flSum = $flDied + $flEnd.time + $flEnd.range + $flEnd.lost + $flEnd.wounded + $flAbort.timeout + $flAbort.blocked + $flAbort.near + $flAbort.wounded + $flAbort.other + $flOver
Say ("Обходы: начато {0} ({1:0.00}/раунд); дошёл {2} ({3:0.00}); стрелял {4} ({5:0.00}); погиб {6} ({7:0.00})" -f $flStarted, ($flStarted/$n), $flArr, ($flArr/$n), $flFired, ($flFired/$n), $flDied, ($flDied/$n))
Say ("  финиш: время {0}, игрок ушёл {1}, позиция потеряна/прочее {2}, ранен {3}" -f $flEnd.time, $flEnd.range, $flEnd.lost, $flEnd.wounded)
Say ("  отбой (не дошёл): 20с {0}, блок {1}, игрок вплотную {2}, ранен {3}, прочее {4}; раунд закончился раньше {5}" -f $flAbort.timeout, $flAbort.blocked, $flAbort.near, $flAbort.wounded, $flAbort.other, $flOver)
Say ("  сумма исходов {0} против начато {1} (расхождение {2})" -f $flSum, $flStarted, ($flSum - $flStarted))
$soFired = SumI 'roles_sortie_fired'; $soDied = SumI 'roles_sortie_died'
$soDead = SumI 'roles_sortie_end_target_dead'; $soFar = SumI 'roles_sortie_end_target_far'; $soOther = SumI 'roles_sortie_end_other'; $soOver = SumI 'roles_sortie_round_over'
$soSum = $soDied + $soDead + $soFar + $soOther + $soOver
Say ("Вылазки: начато {0} ({1:0.00}/раунд); стрелял {2} ({3:0.00}); погиб {4} ({5:0.00})" -f $soStarted, ($soStarted/$n), $soFired, ($soFired/$n), $soDied, ($soDied/$n))
Say ("  исход: цель погибла {0}, цель ушла {1}, прочее {2}, раунд закончился раньше {3}" -f $soDead, $soFar, $soOther, $soOver)
Say ("  сумма исходов {0} против начато {1} (расхождение {2})" -f $soSum, $soStarted, ($soSum - $soStarted))
$withFlDeath = $rows | Where-Object { (I $_ 'roles_flank_died') -gt 0 }
$noFlDeath = $rows | Where-Object { (I $_ 'roles_flank_died') -eq 0 }
if ($withFlDeath.Count -gt 0 -and $noFlDeath.Count -gt 0) {
  Say ("Потери отряда: раунды с гибелью флангового {0:0.0} (n={1}) против без {2:0.0} (n={3})" -f (($withFlDeath | ForEach-Object { I $_ 'squad_deaths' } | Measure-Object -Average).Average), $withFlDeath.Count, (($noFlDeath | ForEach-Object { I $_ 'squad_deaths' } | Measure-Object -Average).Average), $noFlDeath.Count)
}

Say ""
Say "--- Засады: причины срабатывания ---"
$ambTotal = SumI 'ambushes'
$reasons = @(
  @('игрок увидел', (SumI 'roles_ambush_seen')),
  @('заметили в пути', (SumI 'roles_ambush_seen_path')),
  @('попали', (SumI 'roles_ambush_hit')),
  @('игрок рядом', (SumI 'roles_ambush_near')),
  @('игрок прошёл мимо', (SumI 'roles_ambush_passed')))
$rsum = 0
foreach ($r in $reasons) { $rsum += $r[1]; Say ("  {0,-18} {1,5} ({2:0.00}/раунд)" -f $r[0], $r[1], ($r[1]/$n)) }
Say ("  сумма причин {0} против ambushes = {1}; всего {2:0.00}/раунд" -f $rsum, $ambTotal, ($ambTotal/$n))

Say ""
Say "--- Контекст серии ---"
$wins = ($rows | Where-Object { $_.outcome -eq 'отряд' }).Count
$draws = ($rows | Where-Object { $_.outcome -eq 'ничья' }).Count
$loss = ($rows | Where-Object { $_.outcome -eq 'игрок' }).Count
Say ("Победы отряда {0}/{1}, ничьи {2}, поражения {3}; среднее время {4:0.0} с; потери {5:0.0}/раунд" -f $wins, $n, $draws, $loss, ($sumTime/$n), ($squadDeaths/$n))

[System.IO.File]::WriteAllLines($Out, $lines, [System.Text.UTF8Encoding]::new($false))
Write-Host ""
Write-Host "Сохранено: $Out"
