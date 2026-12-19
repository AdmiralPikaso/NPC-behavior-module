$ErrorActionPreference = 'Stop'
$root = Join-Path (Split-Path $PSScriptRoot -Parent) 'runs'
$outFile = Join-Path $PSScriptRoot 'squad8x100_analysis_2026-11-19.txt'
$inv = [System.Globalization.CultureInfo]::InvariantCulture

function Num([string]$s) { [double]::Parse($s, $inv) }

function LoadRows([string]$path) {
  @(Import-Csv $path | Where-Object { $_.tactic -and $_.round } | ForEach-Object {
    [pscustomobject]@{
      tactic = $_.tactic; outcome = $_.outcome
      time = Num $_.time; shots = Num $_.squad_shots; hits = Num $_.squad_hits
      pshots = Num $_.player_shots; phits = Num $_.player_hits
      deaths = Num $_.squad_deaths; dmgP = Num $_.damage_to_player; dmgS = Num $_.damage_to_squad
      cross = Num $_.crossfire; eng = Num $_.engaged; hpLeft = Num $_.player_hp_left
      flanks = Num $_.flanks; ambushes = Num $_.ambushes; sorties = Num $_.sorties
    }
  })
}

function Mean($rows, [string]$p) {
  $a = @($rows); if ($a.Count -eq 0) { return 0.0 }
  [double](($a | Measure-Object -Property $p -Average).Average)
}
function Median($rows, [string]$p) {
  $a = @($rows | ForEach-Object { $_.$p } | Sort-Object)
  if ($a.Count -eq 0) { return 0.0 }
  $a[[int][Math]::Floor(($a.Count - 1) / 2)]
}
function MinOf($rows, [string]$p) { $a = @($rows); if ($a.Count -eq 0) { return 0.0 }; [double](($a | Measure-Object -Property $p -Minimum).Minimum) }
function MaxOf($rows, [string]$p) { $a = @($rows); if ($a.Count -eq 0) { return 0.0 }; [double](($a | Measure-Object -Property $p -Maximum).Maximum) }
function F1([double]$x) { $x.ToString('0.0', $inv) }
function F2([double]$x) { $x.ToString('0.00', $inv) }

# outcome classification without locale literals: win = bot dead (hpLeft=0), draw = timeout 120s
function Wins($r) { @($r | Where-Object { $_.hpLeft -le 0 }) }
function Draws($r) { @($r | Where-Object { $_.time -ge 119.9 -and $_.hpLeft -gt 0 }) }
function Losses($r) { @($r | Where-Object { $_.hpLeft -gt 0 -and $_.time -lt 119.9 }) }

$names = [ordered]@{ Rush = 'rush'; BoundingOverwatch = 'bo'; Flank = 'flank'; DefensiveCover = 'cover'; Roles = 'roles' }
$data = [ordered]@{}
foreach ($k in $names.Keys) {
  $data[$k] = LoadRows (Join-Path $root ('arena_rounds_aggressive_bot_squad8_' + $names[$k] + '.csv'))
}

$sb = [System.Text.StringBuilder]::new()
function W([string]$s) { [void]$sb.AppendLine($s) }

W 'Squad8 x100 per-round analysis (19.11.2026 csv). Shooter estimate uses NPC FireCooldown 0.8s (ActorBody.cs:49).'
W 'engaged = seconds with >=1 fighter having clear line to player (Squad.cs:348-362); crossfire% = cross/engaged.'
W ''

function GroupStats($g, [string]$label) {
  $n = @($g).Count
  W ("--- {0}: n={1}" -f $label, $n)
  if ($n -eq 0) { return }
  W ("  time: mean={0} med={1} min={2} max={3}" -f (F1 (Mean $g 'time')), (F1 (Median $g 'time')), (F1 (MinOf $g 'time')), (F1 (MaxOf $g 'time')))
  $acc = 100 * (Mean $g 'hits') / [Math]::Max(1, (Mean $g 'shots'))
  $bacc = 100 * (Mean $g 'phits') / [Math]::Max(1, (Mean $g 'pshots'))
  W ("  squad shots={0} hits={1} acc={2}% | bot shots={3} hits={4} acc={5}%" -f (F1 (Mean $g 'shots')), (F1 (Mean $g 'hits')), (F1 $acc), (F1 (Mean $g 'pshots')), (F1 (Mean $g 'phits')), (F1 $bacc))
  W ("  deaths={0} dmgToPlayer={1} dmgToSquad={2} hpLeft={3}" -f (F1 (Mean $g 'deaths')), (F1 (Mean $g 'dmgP')), (F1 (Mean $g 'dmgS')), (F1 (Mean $g 'hpLeft')))
  $engFrac = 100 * (Mean $g 'eng') / [Math]::Max(1, (Mean $g 'time'))
  $crossPct = 100 * (Mean $g 'cross') / [Math]::Max(0.001, (Mean $g 'eng'))
  $spe = @($g | Where-Object { $_.eng -gt 0 } | ForEach-Object { $_.shots / $_.eng })
  $speMean = if ($spe.Count) { [double](($spe | Measure-Object -Average).Average) } else { 0.0 }
  W ("  engaged={0}s ({1}% of round) crossfire={2}% | shots/engaged={3} -> ~{4} shooters" -f (F1 (Mean $g 'eng')), (F1 $engFrac), (F1 $crossPct), (F2 $speMean), (F2 ($speMean * 0.8)))
  W ("  flanks={0} ambushes={1} sorties={2}" -f (F2 (Mean $g 'flanks')), (F2 (Mean $g 'ambushes')), (F2 (Mean $g 'sorties')))
  $wipe = @($g | Where-Object { $_.deaths -ge 8 }).Count
  $lowAbs = @($g | Where-Object { $_.shots -lt 50 }).Count
  $low100 = @($g | Where-Object { $_.shots -lt 100 }).Count
  $lowRate = @($g | Where-Object { $_.eng -gt 0 -and $_.shots / $_.eng -lt 1.0 }).Count
  W ("  wipe(deaths=8)={0}/{1} | shots<50: {2}/{1}, shots<100: {3}/{1}, shots/engaged<1.0: {4}/{1}" -f $wipe, $n, $lowAbs, $low100, $lowRate)
}

foreach ($k in $data.Keys) {
  $r = $data[$k]
  $w = Wins $r; $l = Losses $r; $d = Draws $r
  W ("=== {0}: n={1} wins={2} losses={3} draws={4}" -f $k, @($r).Count, @($w).Count, @($l).Count, @($d).Count)
  GroupStats $r 'all rounds'
  GroupStats $w 'wins only'
  $b1 = @($w | Where-Object { $_.time -lt 30 }).Count
  $b2 = @($w | Where-Object { $_.time -ge 30 -and $_.time -lt 60 }).Count
  $b3 = @($w | Where-Object { $_.time -ge 60 -and $_.time -lt 90 }).Count
  $b4 = @($w | Where-Object { $_.time -ge 90 }).Count
  W ("  win time buckets: <30s={0} 30-60={1} 60-90={2} >=90={3}" -f $b1, $b2, $b3, $b4)
  W ''
}

$r = $data['Roles']
W '=== ROLES breakdown by outcome ==='
GroupStats (Wins $r) 'Roles wins'
GroupStats (Losses $r) 'Roles losses'
GroupStats (Draws $r) 'Roles draws'
W ''

$w = Wins $r; $l = Losses $r; $d = Draws $r
W 'Roles extra:'
$lateLoss = @($l | Where-Object { $_.time -ge 110 }).Count
W ("  losses with time>=110s: {0}/{1}; losses deaths/time={2} deaths/s; wins deaths/time={3}" -f $lateLoss, @($l).Count, (F2 ((Mean $l 'deaths') / [Math]::Max(1, (Mean $l 'time')))), (F2 ((Mean $w 'deaths') / [Math]::Max(1, (Mean $w 'time')))))
W ("  draws: hpLeft min={0} max={1}; deaths min={2} max={3}; dmgToPlayer min={4} max={5}" -f (F1 (MinOf $d 'hpLeft')), (F1 (MaxOf $d 'hpLeft')), (F1 (MinOf $d 'deaths')), (F1 (MaxOf $d 'deaths')), (F1 (MinOf $d 'dmgP')), (F1 (MaxOf $d 'dmgP')))
$drawHeavy = @($d | Where-Object { $_.deaths -ge 7 }).Count
W ("  draws with deaths>=7: {0}/{1}" -f $drawHeavy, @($d).Count)
W ("  squad DPS on bot (dmgP/engaged): wins={0} losses={1} draws={2}; bot DPS (dmgS/time): wins={3} losses={4} draws={5}" -f (F2 ((Mean $w 'dmgP') / [Math]::Max(0.001, (Mean $w 'eng')))), (F2 ((Mean $l 'dmgP') / [Math]::Max(0.001, (Mean $l 'eng')))), (F2 ((Mean $d 'dmgP') / [Math]::Max(0.001, (Mean $d 'eng')))), (F2 ((Mean $w 'dmgS') / [Math]::Max(0.001, (Mean $w 'time')))), (F2 ((Mean $l 'dmgS') / [Math]::Max(0.001, (Mean $l 'time')))), (F2 ((Mean $d 'dmgS') / [Math]::Max(0.001, (Mean $d 'time')))))

foreach ($col in @('ambushes', 'flanks', 'sorties')) {
  W ("  Roles win rate by {0}:" -f $col)
  $buckets = if ($col -eq 'sorties') { @(0, 1, 2) } else { @(0, 1, 2, 3) }
  foreach ($b in $buckets) {
    $hi = if ($b -eq ($buckets | Measure-Object -Maximum).Maximum) { 99 } else { $b }
    $g = @($r | Where-Object { $_.$col -ge $b -and $_.$col -le $hi })
    $gw = @(Wins $g).Count
    $lab = if ($hi -eq 99) { "$b+" } else { "$b" }
    if (@($g).Count -gt 0) { W ("    {0}={1}: {2}/{3} wins ({4}%)" -f $col, $lab, $gw, @($g).Count, (F1 (100 * $gw / @($g).Count))) }
  }
}

$merged = LoadRows (Join-Path $root 'arena_rounds_aggressive_bot_squad8.csv')
W ''
W ("merged csv rows: {0}" -f @($merged).Count)
$merged | Group-Object tactic | ForEach-Object { W ("  {0}: {1}" -f $_.Name, $_.Count) }

$txt = $sb.ToString()
[System.IO.File]::WriteAllText($outFile, $txt, [System.Text.UTF8Encoding]::new($false))
Write-Host $txt
