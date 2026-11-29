# Squad8 x100 split runner: 5 scenes (one tactic each), sequential, logs into project.
$ErrorActionPreference = 'Continue'
$root = 'F:\' + [char]0x042E + [char]0x0444 + [char]0x0443 + [char]0x0448 + [char]0x043A + [char]0x0430 + '\' + [char]0x0434 + [char]0x0438 + [char]0x043F + [char]0x043B + [char]0x043E + [char]0x043C + '\NPC-behavior-module'
$godot = 'C:\Users\itspo\Downloads\Godot_v4.7.2-stable_mono_win64\Godot_v4.7.2-stable_mono_win64\Godot_v4.7.2-stable_mono_win64_console.exe'
$logdir = Join-Path $root 'docs\results\logs'
foreach ($s in @('rush','bo','flank','cover','roles')) {
    $scene = "res://scenes/arena/ArenaExperimentSquad8x100_$s.tscn"
    $log = Join-Path $logdir "squad8x100_$s.log"
    Write-Output ("=== START " + $s + ' ' + (Get-Date -Format 'HH:mm:ss'))
    & $godot --headless --path $root $scene --fixed-fps 60 2>&1 | Out-File -FilePath $log -Encoding UTF8
    Write-Output ("=== END " + $s + ' exit=' + $LASTEXITCODE + ' ' + (Get-Date -Format 'HH:mm:ss'))
}
Write-Output 'ALL_DONE'
