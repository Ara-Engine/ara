# On the PC, in the copied folder: powershell -File bench.ps1 STEP [STEP ...]. Steps: truth unity-pipeline unity-scenes unity-bake unity-player unity-sky unity-run unreal-build unreal-fields unreal-shots unreal-times ara
# Each needs hall.glb, hall.json and sky.hdr here (hall.py build) and writes to out\ and one line to out\log.txt. Run it on the signed-in desktop, not over SSH: without a screen Unity and Unreal stop at once. An editor waits up to ten minutes until 6 GB of memory are free.
param([Parameter(ValueFromRemainingArguments=$true)][string[]]$steps)
$ErrorActionPreference='Continue'; Set-Location $PSScriptRoot; New-Item -ItemType Directory -Force out | Out-Null
$unity='C:\Program Files\Unity\Hub\Editor\6000.7.0f1\Editor\Unity.exe'; $ue='C:\Program Files\Epic Games\UE_5.7\Engine\Binaries\Win64\UnrealEditor-Cmd.exe'
$env:PYTHONUTF8='1'; ${env:UE-LocalDataCachePath}="$PSScriptRoot\ddc"; $env:UPM_CACHE_ROOT="$PSScriptRoot\upm"; $env:TEMP="$PSScriptRoot\temp"; $env:TMP=$env:TEMP; New-Item -ItemType Directory -Force $env:TEMP | Out-Null
function Say($t){ $l="$(Get-Date -Format HH:mm:ss) $t"; $l; Add-Content out\log.txt $l }
function Free { [math]::Round((Get-CimInstance Win32_OperatingSystem).FreePhysicalMemory/1MB,1) }
function Run($what,$minutes,$exe,[string[]]$a){
  $w=[Diagnostics.Stopwatch]::StartNew(); $p=Start-Process $exe -ArgumentList $a -PassThru -WindowStyle $(if($what -eq 'unity-run'){'Normal'}else{'Hidden'}) -WorkingDirectory $PSScriptRoot -RedirectStandardOutput "out\$what.o.txt" -RedirectStandardError "out\$what.e.txt"; $null=$p.Handle
  if(-not $p.WaitForExit($minutes*60000)){ taskkill /PID $p.Id /T /F | Out-Null; Say "$what STOPPED after $minutes min"; return }
  Say "$what exit $($p.ExitCode) after $([int]$w.Elapsed.TotalSeconds) s"
}
function Unity($m,$minutes){ Run "unity-$m" $minutes $unity @('-batchmode','-quit','-projectPath',"$PSScriptRoot\unity",'-buildTarget','Win64','-executeMethod',"Make.$m",'-logFile',"$PSScriptRoot\out\unity-$m.log"); Select-String -Path "out\unity-$m.log" -Pattern '^MAKE|error CS|^Exception|Exception:' | select -First 12 | % { Say "   $($_.Line)" } }
function Clocks { Start-Process nvidia-smi -ArgumentList '--query-gpu=timestamp,clocks.gr,clocks.mem,utilization.gpu,power.draw,memory.used','--format=csv,noheader','-l','2' -PassThru -WindowStyle Hidden -RedirectStandardOutput "out\clocks-$args.csv" }
foreach($s in $steps){
  $need=$(if($s -in 'unity-run','ara'){4}else{6}); for($i=0; $i -lt 60 -and (Free) -lt $need; $i++){ Start-Sleep 10 }
  if((Free) -lt $need){ Say "$s not started: only $(Free) GB of memory free"; break }
  Say "$s starts, $(Free) GB free"
  switch($s){
    'truth' { $env:CARD='OPTIX'; Run 'truth' 60 'C:\Program Files\Blender Foundation\Blender 5.1\blender.exe' @('-b','--factory-startup','-P',"$PSScriptRoot\hall.py",'--','render','all','4096') }
    'unity-pipeline' { Unity 'Pipeline' 25 }
    'unity-scenes' { Unity 'Scenes' 25 }
    'unity-bake' { Unity 'Bake' 30 }
    'unity-player' { Unity 'Player' 45 }
    'unity-sky' { Run 'unity-run' 15 "$PSScriptRoot\unity\Player\Hall.exe" @('-out',"$PSScriptRoot\out\unity-sky",'-ways','rt0,rt1,rt2,rt3,rt5','-measure','0','-screen-fullscreen','0','-screen-width','640','-screen-height','360','-logFile',"$PSScriptRoot\out\unity-sky.log") }   # which share of the plain sky suits Unity's rays best, see HallRun.cs
    'unity-run' { $c=Clocks 'unity'; Run 'unity-run' 30 "$PSScriptRoot\unity\Player\Hall.exe" @('-out',"$PSScriptRoot\out\unity",'-width','2560','-height','1440','-screen-fullscreen','0','-screen-width','640','-screen-height','360','-logFile',"$PSScriptRoot\out\unity-run.log"); $c | Stop-Process }
    'unreal-build' { if(Test-Path unreal\Content){ Remove-Item unreal\Content -Recurse }; Run 'unreal-build' 45 $ue @("$PSScriptRoot\unreal\Hall.uproject",'-RenderOffscreen',"-ExecutePythonScript=$PSScriptRoot\unreal\build.py",'-unattended','-nosplash','-NoSound','-stdout','-FullStdOutLogOutput',"-abslog=$PSScriptRoot\out\unreal-build.log"); Get-Content unreal\build.txt | select -Last 6 | % { Say "   $_" } }
    'unreal-fields' { Run 'unreal-fields' 30 $ue @("$PSScriptRoot\unreal\Hall.uproject",'-RenderOffscreen',"-ExecutePythonScript=$PSScriptRoot\unreal\fields.py",'-unattended','-nosplash','-NoSound',"-abslog=$PSScriptRoot\out\unreal-fields.log"); Get-Content unreal\fields.txt | select -Last 1 | % { Say "   $_" }; Say "   left undone: $(@(Select-String -Path out\unreal-fields.log -Pattern 'Abandoning remaining').Count)" }
    'unreal-shots' { foreach($way in 'high','highrt','epic','epicrt'){ $env:WAY=$way; $env:OUT="$PSScriptRoot\out\unreal"; New-Item -ItemType Directory -Force $env:OUT | Out-Null; $x=@(); if($way -notlike '*rt'){ $x=@('-noraytracing') }; Run "unreal-shots-$way" 15 $ue (@("$PSScriptRoot\unreal\Hall.uproject","-ExecutePythonScript=$PSScriptRoot\unreal\shots.py",'-unattended','-nosplash','-NoSound','-RenderOffscreen',"-abslog=$PSScriptRoot\out\unreal-shots-$way.log")+$x) } }
    'unreal-times' { New-Item -ItemType Directory -Force out\unreal | Out-Null; $c=Clocks 'unreal'; Run 'unreal-times' 50 'python' @("$PSScriptRoot\unreal\times.py","$PSScriptRoot\out\unreal",'2560','1440'); $c | Stop-Process }
    'ara' {
      New-Item -ItemType Directory -Force out\ara | Out-Null; $c=Clocks 'ara'
      foreach($q in 'high','norays','ultra','medium','low'){ foreach($l in 'day','night'){
        $set=@('--quality',$(if($q -eq 'norays'){'high'}else{$q})); if($q -eq 'norays'){ $env:ARA_RAYS='0' }; if($q -notin 'medium','low'){ $set+='--set','Most=0' }   # every pixel is drawn
        Run "ara-$q-$l" 3 "$PSScriptRoot\ara\Hall.exe" (@('--shot',"$PSScriptRoot\out\ara\$q-$l.png",'--size','1280x720','--at','3,6,9,12,15','--buffer','hdr')+$set+@('--',$l,'all'))
        foreach($v in 'hall','statue','table','court','lion'){ Run "ara-$q-$l-$v" 2 "$PSScriptRoot\ara\Hall.exe" (@('--shot',"$PSScriptRoot\out\ara\t.png",'--size','2560x1440','--at','6','--stats')+$set+@('--',$l,$v)); $t=Select-String -Path "out\ara-$q-$l-$v.o.txt","out\ara-$q-$l-$v.e.txt" -Pattern 'gpu [0-9.]+' | select -First 1; Say "   $($t.Line)"; Add-Content out\ara\times.txt "$l,$q,$v,2560,1440,$($t.Matches.Value -replace 'gpu ','')" }
        $env:ARA_RAYS=$null } }
      $c | Stop-Process }
  }
}
Say 'end'
