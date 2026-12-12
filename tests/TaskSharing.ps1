$ErrorActionPreference = 'Stop'
. "$PSScriptRoot\..\FlowRecorder.ps1" -CompileOnly

function Assert-Result($condition, $message) {
    if (-not $condition) { throw $message }
}
$dir = Join-Path ([IO.Path]::GetTempPath()) ([guid]::NewGuid().ToString('N'))
[void][IO.Directory]::CreateDirectory($dir)
$file = Join-Path $dir 'sample.flow.json'
try {
    $task = [FlowRecorder.TaskDefinition]@{
        Name = 'Example'; WindowWidth = 1920; WindowHeight = 1080; WindowDpi = 144
        LoopRuns = 3; LoopStart = 1; LoopEnd = 2; LoopIntervalMs = 900
        StartCheck = [FlowRecorder.ScreenCheck]@{Enabled=$true; X=12; Y=12; Color=123}
    }
    $task.Steps.Add([FlowRecorder.Step]@{X=960; Y=540; Region=[FlowRecorder.ClickRegion]@{
        Ellipse=$true; X=900; Y=510; Width=120; Height=60
    }; PreCheck=$task.StartCheck.Copy()})
    $task.Steps.Add([FlowRecorder.Step]@{X=60; Y=30; X2=1919; Y2=1079; DragMs=500; Check=$task.StartCheck.Copy()})
    $task.Steps.Add([FlowRecorder.Step]@{X=0; Y=0; WheelDelta=-240})
    $pack = [FlowRecorder.TaskPackage]@{Format='FlowRecorder'; Version=1; Executable='Example.exe'}
    $pack.Tasks = New-Object 'System.Collections.Generic.List[FlowRecorder.TaskDefinition]'
    $pack.Tasks.Add($task)
    $pack.Save($file)
    $pack.Save($file)
    $loaded = [FlowRecorder.TaskPackage]::Load($file)
    $copy = [FlowRecorder.TaskPackage]::Adapt($loaded.Tasks[0],1280,720,96)
    Assert-Result ($copy.Steps[0].X -eq 640 -and $copy.Steps[0].Y -eq 360 -and $copy.WindowDpi -eq 96) 'click'
    Assert-Result ($copy.Steps[0].Region.Ellipse -and $copy.Steps[0].Region.Width -eq 80) 'region'
    Assert-Result ($copy.Steps[1].X2 -eq 1279 -and $copy.Steps[1].Y2 -eq 719 -and $copy.Steps[1].DragMs -eq 500) 'drag'
    Assert-Result ($copy.Steps[2].WheelDelta -eq -240 -and $copy.LoopRuns -eq 3 -and $copy.LoopIntervalMs -eq 900) 'wheel and loop'
    Assert-Result ($copy.StartCheck.Size -eq 16 -and $copy.Steps[0].PreCheck.X -eq 8 -and $copy.Steps[1].Check.Color -eq 123) 'checks'
    Assert-Result ($loaded.Tasks[0].StartCheck.Size -eq 24 -and $loaded.Tasks[0].Enabled -and !$copy.Enabled) 'source changed'
    Assert-Result (![FlowRecorder.TaskPackage]::CanScale($task,1024,768)) 'aspect ratio'
    $merged = [FlowRecorder.TaskPackage]::Merge($pack.Tasks,$loaded.Tasks)
    Assert-Result ($merged.Count -eq 2 -and $merged[1].Name -eq 'Example (2)' -and !$merged[1].Enabled) 'merge'
    $raw = [IO.File]::ReadAllText($file)
    foreach ($bad in @($raw.Replace('"Version":1','"Version":99'), $raw.Replace('Example.exe','../Example.exe'), $raw.Replace('"X":960','"X":1920'), '{}')) {
        [IO.File]::WriteAllText($file,$bad)
        $rejected = $false
        try { [void][FlowRecorder.TaskPackage]::Load($file) } catch { $rejected=$true }
        Assert-Result $rejected 'invalid package accepted'
    }
    $task.Steps[0].RightClick = $true
    $pack.Version = 2
    $pack.Save($file)
    $loaded = [FlowRecorder.TaskPackage]::Load($file)
    $adapted = [FlowRecorder.TaskPackage]::Adapt($loaded.Tasks[0],1280,720,96)
    Assert-Result ($adapted.Steps[0].RightClick -and !$adapted.Steps[1].RightClick) 'right click not preserved'
    foreach ($index in 1,2) {
        $task.Steps[$index].RightClick = $true
        $rejected = $false
        try { $task.Validate() } catch { $rejected = $true }
        Assert-Result $rejected 'right click combined with drag or wheel'
        $task.Steps[$index].RightClick = $false
    }
    $pack.Version = 3
    $task.Steps[0].Alternative = $task.StartCheck.Copy()
    $task.Steps[0].SkipIfAbsent = $true
    $pack.Save($file)
    $loaded = [FlowRecorder.TaskPackage]::Load($file)
    $adapted = [FlowRecorder.TaskPackage]::Adapt($loaded.Tasks[0],1280,720,96)
    Assert-Result ($adapted.Steps[0].SkipIfAbsent -and $adapted.Steps[0].Alternative.Size -eq 16) 'optional step lost'
    $pack.Version = 4
    $task.Steps[0].AlternativeTarget = 2
    $task.Steps[0].NextTarget = 3
    $task.Steps.Add([FlowRecorder.Step]@{Key='Space'})
    $pack.Save($file)
    $loaded = [FlowRecorder.TaskPackage]::Load($file)
    $adapted = [FlowRecorder.TaskPackage]::Adapt($loaded.Tasks[0],1280,720,96)
    Assert-Result ($adapted.Steps[0].NextTarget -eq 3 -and $adapted.Steps[0].AlternativeTarget -eq 2 -and $adapted.Steps[3].Key -eq 'Space') 'key or branch lost'
    $task.Steps[3].Key = 'Unknown'
    $rejected = $false
    try { $task.Validate() } catch { $rejected = $true }
    Assert-Result $rejected 'unknown key accepted'
    'Task sharing tests passed.'
} finally {
    [IO.File]::Delete($file)
    [IO.Directory]::Delete($dir)
}
