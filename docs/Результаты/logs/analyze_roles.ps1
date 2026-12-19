# Consolidated roles analyzer: -Baseline <csv> -New <csv> -Out <txt>
# Computes C-proxy metrics (density/silence/tempo/role-shares/entropy) for both files.
# ASCII-only source; Cyrillic literals built via [char].
param(
    [string]$Baseline = '',
    [string]$New = '',
    [string]$Out = ''
)
$ErrorActionPreference = 'Stop'
$dir = Split-Path -Parent $PSScriptRoot   # docs/Результаты
$runs = Join-Path $dir 'runs'
if (-not $Baseline) { $Baseline = Join-Path $runs 'arena_rounds_aggressive_bot_squad8_roles_baseline_b10.csv'; if (-not (Test-Path $Baseline)) { $Baseline = Join-Path (Join-Path $dir 'backup-2026-11-20') 'arena_rounds_aggressive_bot_squad8_roles_baseline_b10.csv' } }
if (-not $New)      { $New = Join-Path $runs 'arena_rounds_aggressive_bot_squad8_roles.csv' }
if (-not $Out)      { $Out = Join-Path $dir ('roles_proxies_' + (Get-Date -Format 'yyyy-MM-dd') + '.txt') }
$win = [string]::Join('', [char]0x043E, [char]0x0442, [char]0x0440, [char]0x044F, [char]0x0434)
$pl  = [string]::Join('', [char]0x0438, [char]0x0433, [char]0x0440, [char]0x043E, [char]0x043A)

function ColSum($rows, $name) {
    if (-not ($rows[0].PSObject.Properties.Name -contains $name)) { return $null }
    $s = 0.0
    foreach ($x in $rows) {
        $v = 0.0
        if ([double]::TryParse([string]$x.$name, [Globalization.NumberStyles]::Float, [Globalization.CultureInfo]::InvariantCulture, [ref]$v)) { $s += $v }
    }
    return $s
}
function Has($rows, $name) { return ($rows[0].PSObject.Properties.Name -contains $name) }

function Report($path, $label) {
    $rows = @(Import-Csv -Path $path -Encoding UTF8)
    $n = $rows.Count
    $sb = New-Object System.Text.StringBuilder
    [void]$sb.AppendLine('=== ' + $label + ' :: ' + (Split-Path -Leaf $path) + ' (n=' + $n + ') ===')
    $wins  = @($rows | Where-Object { $_.outcome -eq $win }).Count
    $draws = @($rows | Where-Object { $_.outcome -ne $win -and $_.outcome -ne $pl }).Count
    $loss  = $n - $wins - $draws
    [void]$sb.AppendLine(('outcome win/draw/loss: {0}/{1}/{2}' -f $wins, $draws, $loss))
    $time = ColSum $rows 'time'; $eng = ColSum $rows 'engaged'; $shots = ColSum $rows 'squad_shots'
    $dmg  = ColSum $rows 'damage_to_player'; $deaths = ColSum $rows 'squad_deaths'
    $fl = ColSum $rows 'flanks'; $so = ColSum $rows 'sorties'; $am = ColSum $rows 'ambushes'
    [void]$sb.AppendLine(('avg round: {0:F1} s; avg engaged: {1:F1} s; engaged share: {2:P0}' -f ($time/$n), ($eng/$n), ($eng/$time)))
    [void]$sb.AppendLine(('C3 tempo: {0:F2} shots/s engaged; DPS: {1:F1}' -f ($shots/$eng), ($dmg/$eng)))
    [void]$sb.AppendLine(('events/round: flanks {0:F2}, sorties {1:F2}, ambushes {2:F2}' -f ($fl/$n), ($so/$n), ($am/$n)))
    if (Has $rows 'roles_ambush_volley') { [void]$sb.AppendLine(('volley: {0:F2}/round' -f ((ColSum $rows 'roles_ambush_volley')/$n))) }
    if (Has $rows 'roles_ambush_no_point') { [void]$sb.AppendLine(('ambush placement refusals: {0:F2}/round' -f ((ColSum $rows 'roles_ambush_no_point')/$n))) }
    if (Has $rows 'roles_support_shots') { $sup = ColSum $rows 'roles_support_shots'; [void]$sb.AppendLine(('support shots share: {0:P1}' -f ($sup/$shots))) }
    if (Has $rows 'roles_max_silence') { $sil = @($rows | ForEach-Object { [double]$_.roles_max_silence }); $avgS = ($sil | Measure-Object -Average).Average; $mx = ($sil | Measure-Object -Maximum).Maximum; $over2 = @($sil | Where-Object { $_ -gt 2 }).Count; $over3 = @($sil | Where-Object { $_ -gt 3 }).Count; [void]$sb.AppendLine(('C2 silence: avg {0:F1} s, worst {1:F1} s, >2s {2}/{4}, >3s {3}/{4}' -f $avgS, $mx, $over2, $over3, $n)) }
    # wave 4: C4 amplitude via 5-second shot/hit windows
    if (Has $rows 'roles_win5_windows') {
        $w5w = ColSum $rows 'roles_win5_windows'; $w5e = ColSum $rows 'roles_win5_empty'
        $w5m = @($rows | ForEach-Object { [double]$_.roles_win5_max_shots })
        $w5h = @($rows | ForEach-Object { [double]$_.roles_win5_max_hits })
        [void]$sb.AppendLine(('C4 amplitude 5s windows: peak shots avg {0:F1} worst {1:F0}; empty windows {2:F0}/{3:F0} ({4:P1}); peak hits avg {5:F1}' -f (($w5m | Measure-Object -Average).Average), (($w5m | Measure-Object -Maximum).Maximum), $w5e, $w5w, ($w5e/[Math]::Max(1,$w5w)), (($w5h | Measure-Object -Average).Average)))
    }
    # C1 density: events per combat-minute
    $vol = 0.0; if (Has $rows 'roles_ambush_volley') { $vol = ColSum $rows 'roles_ambush_volley' }
    $dens = (($fl + $so + $am + $vol) / $time) * 60.0
    [void]$sb.AppendLine(('C1 event density: {0:F1} events/min of combat' -f $dens))
    # role shares + C5 entropy (shots-based)
    $es = $null; $as = $null; $ds = $null
    if (Has $rows 'roles_engager_shots') { $es = ColSum $rows 'roles_engager_shots'; $as = ColSum $rows 'roles_ambusher_shots'; $ds = ColSum $rows 'roles_defender_shots' }
    if ($es -ne $null) {
        $tot = $es + $as + $ds; if (Has $rows 'roles_support_shots') { } # support counted within role columns already
        $p1 = $es/$tot; $p2 = $as/$tot; $p3 = $ds/$tot
        $H = 0.0; foreach ($p in @($p1,$p2,$p3)) { if ($p -gt 0) { $H -= $p * [Math]::Log($p,2) } }
        [void]$sb.AppendLine(('C4 role shot shares eng/amb/def: {0:P1}/{1:P1}/{2:P1}; C5 entropy: {3:F2} bit (max {4:F2})' -f $p1,$p2,$p3,$H,1.585))
        $te = ColSum $rows 'roles_engager_time'; $ta = ColSum $rows 'roles_ambusher_time'; $td = ColSum $rows 'roles_defender_time'
        $ge = ColSum $rows 'roles_engager_gate'; $ga = ColSum $rows 'roles_ambusher_gate'; $gd = ColSum $rows 'roles_defender_gate'
        [void]$sb.AppendLine(('gate time share of own role time: eng {0:P1}, amb {1:P1}, def {2:P1}; total gate {3:F0} s' -f ($ge/$te), ($ga/$ta), ($gd/$td), ($ge+$ga+$gd)))
        $he = ColSum $rows 'roles_engager_hits'; $ha = ColSum $rows 'roles_ambusher_hits'; $hd = ColSum $rows 'roles_defender_hits'
        if ($es -gt 0) { [void]$sb.AppendLine(('accuracy eng/amb/def: {0:P1}/{1:P1}/{2:P1}' -f ($he/$es), ($ha/$as), ($hd/$ds))) }
        # sortie/flank outcomes
        if (Has $rows 'roles_sortie_died') { [void]$sb.AppendLine(('sortie died: {0} of {1} ({2:P1})' -f (ColSum $rows 'roles_sortie_died'), $so, ((ColSum $rows 'roles_sortie_died')/[Math]::Max(1,$so)))) }
        if (Has $rows 'roles_flank_fired') { $fa = ColSum $rows 'roles_flank_arrived'; $ff = ColSum $rows 'roles_flank_fired'; $fd = ColSum $rows 'roles_flank_died'; [void]$sb.AppendLine(('flank arrived {0:F0} ({1:P0}), fired {2:F0} ({3:P0} of arrived), died {4}' -f $fa, ($fa/$fl), $ff, ($ff/[Math]::Max(1,$fa)), $fd)) }
    }
    # draws detail
    $dr = @($rows | Where-Object { $_.outcome -ne $win -and $_.outcome -ne $pl })
    if ($dr.Count -gt 0) { $drHp = ColSum $dr 'player_hp_left'; $drDea = ColSum $dr 'squad_deaths'; [void]$sb.AppendLine(('draw rounds: bot hp avg {0:F0}/500, squad deaths avg {1:F1}' -f ($drHp/$dr.Count), ($drDea/$dr.Count))) }
    [void]$sb.AppendLine(('losses/round: {0:F2}' -f ($deaths/$n)))
    return $sb.ToString()
}

$res = (Report $Baseline 'BASELINE') + "`n" + (Report $New 'CURRENT')
[System.IO.File]::WriteAllText($Out, $res, (New-Object System.Text.UTF8Encoding($false)))
Write-Output $res
Write-Output ('written: ' + $Out)
