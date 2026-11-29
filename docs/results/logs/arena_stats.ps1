# Wilson 95% CI + two-proportion z-test over arena csv files. ASCII-only source.
$ErrorActionPreference = 'Stop'
$dir = 'F:\' + [char]0x042E + [char]0x0444 + [char]0x0443 + [char]0x0448 + [char]0x043A + [char]0x0430 + '\' + [char]0x0434 + [char]0x0438 + [char]0x043F + [char]0x043B + [char]0x043E + [char]0x043C + '\NPC-behavior-module\docs\results'
$win = [string]::Join('', [char]0x043E, [char]0x0442, [char]0x0440, [char]0x044F, [char]0x0434)   # "otryad"
$out = Join-Path $dir 'stats_ci_2026-11_raw.md'

function Phi([double]$x) {
    # standard normal CDF via erf approximation (Abramowitz & Stegun 7.1.26)
    $sign = [Math]::Sign($x); $x = [Math]::Abs($x) / [Math]::Sqrt(2.0)
    $t = 1.0 / (1.0 + 0.3275911 * $x)
    $y = 1.0 - (((((1.061405429 * $t - 1.453152027) * $t) + 1.421413744) * $t - 0.284497733) * $t + 0.254829592) * $t * [Math]::Exp(-$x * $x)
    return 0.5 * (1.0 + $sign * $y)
}

function Wilson([int]$k, [int]$n) {
    $z = 1.959963985
    [double]$dn = $n
    [double]$p = [double]$k / $dn
    [double]$den = 1.0 + ($z * $z) / $dn
    [double]$ctr = ($p + ($z * $z) / (2.0 * $dn)) / $den
    [double]$rad = ($p * (1.0 - $p)) / $dn + ($z * $z) / (4.0 * $dn * $dn)
    [double]$hw = $z * [Math]::Sqrt($rad) / $den
    return @(($ctr - $hw), ($ctr + $hw))
}

$sets = [ordered]@{
    'aggressive_bot (4x30)' = 'arena_rounds_aggressive_bot.csv'
    'defensive_bot (4x30)'  = 'arena_rounds_defensive_bot.csv'
    'stealth (4x20)'        = 'arena_rounds_stealth.csv'
    'roles_aggressive (30)' = 'arena_rounds_aggressive_bot_roles.csv'
    'roles_defensive (30)'  = 'arena_rounds_defensive_bot_roles.csv'
    'roles_stealth (20)'    = 'arena_rounds_stealth_roles.csv'
    'squad8 (8x100)'        = 'arena_rounds_aggressive_bot_squad8.csv'
}

$sb = New-Object System.Text.StringBuilder
foreach ($label in $sets.Keys) {
    $path = Join-Path $dir $sets[$label]
    if (-not (Test-Path $path)) { [void]$sb.AppendLine("## $label : FILE MISSING"); continue }
    $rows = @(Import-Csv -Path $path -Encoding UTF8)
    [void]$sb.AppendLine("## $label")
    [void]$sb.AppendLine('')
    [void]$sb.AppendLine('| Tactic | wins/n | win rate | Wilson 95% CI |')
    [void]$sb.AppendLine('|---|---|---|---|')
    $stats = @{}
    foreach ($g in ($rows | Group-Object tactic)) {
        $n = $g.Count; $k = @($g.Group | Where-Object { $_.outcome -eq $win }).Count
        $ci = Wilson $k $n
        $stats[$g.Name] = @{ n = $n; k = $k; p = $k / [double]$n }
        [void]$sb.AppendLine("| $($g.Name) | $k/$n | $('{0:P0}' -f ($k / [double]$n)) | $('{0:P0}..{1:P0}' -f $ci[0], $ci[1]) |")
    }
    [void]$sb.AppendLine('')
    [void]$sb.AppendLine('Significant pairwise differences (two-proportion z-test, p<0.05):')
    [void]$sb.AppendLine('')
    $names = @($stats.Keys)
    $found = $false
    for ($i = 0; $i -lt $names.Count; $i++) {
        for ($j = $i + 1; $j -lt $names.Count; $j++) {
            $a = $stats[$names[$i]]; $b = $stats[$names[$j]]
            $pp = ($a.k + $b.k) / [double]($a.n + $b.n)
            $se = [Math]::Sqrt($pp * (1 - $pp) * (1 / [double]$a.n + 1 / [double]$b.n))
            if ($se -eq 0) { continue }
            $z = ($a.p - $b.p) / $se
            $pv = 2 * (1 - (Phi ([Math]::Abs($z))))
            if ($pv -lt 0.05) {
                $found = $true
                [void]$sb.AppendLine("- $($names[$i]) vs $($names[$j]): $('{0:P0}' -f $a.p) vs $('{0:P0}' -f $b.p), p = $('{0:F4}' -f $pv)")
            }
        }
    }
    if (-not $found) { [void]$sb.AppendLine('- none (all differences within noise at this n)') }
    [void]$sb.AppendLine('')
}
[System.IO.File]::WriteAllText($out, $sb.ToString(), [System.Text.Encoding]::UTF8)
Write-Output "written: $out"
