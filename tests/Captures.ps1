$ErrorActionPreference = 'Stop'
Add-Type -AssemblyName System.Drawing
$exe = (Resolve-Path "$PSScriptRoot\..\dist\FlowRecorder.exe").Path
$assembly = [Reflection.Assembly]::Load([IO.File]::ReadAllBytes($exe))
$dir = Join-Path ([IO.Path]::GetTempPath()) ([guid]::NewGuid().ToString('N'))
[void][IO.Directory]::CreateDirectory($dir)
$bits = [Drawing.Bitmap]::new(32,16)
try {
    $logger = [Activator]::CreateInstance($assembly.GetType("FlowRecorder.RunLogger"),[object[]]@("$dir\run.log"))
    $type = $assembly.GetType("FlowRecorder.Captures")
    $flags = [Reflection.BindingFlags]"NonPublic,Instance"
    $images = [Activator]::CreateInstance($type,$flags,$null,[object[]]@($logger),$null)
    $save = $type.GetMethod('Save',$flags)
    $read = $type.GetMethod('Read',$flags)
    $id = $save.Invoke($images,@($bits,$false))
    if (!$id) { throw "No image saved" }
    $loaded = $read.Invoke($images,@($id))
    if (!$loaded -or $loaded.Width -ne 32) { throw "Cannot load screenshot" }
    $loaded.Dispose()
    $annotate = $type.GetMethod('Annotate',$flags)
    $source = [Drawing.Bitmap]::new(320,180)
    try {
        $drawing = [Drawing.Graphics]::FromImage($source)
        try { $drawing.Clear([Drawing.Color]::Black) } finally { $drawing.Dispose() }
        $refId = $save.Invoke($images,@($source,$false))
        foreach($ellipse in $false,$true) {
            $region = [FlowRecorder.ClickRegion]@{X=965;Y=644;Width=100;Height=52;Ellipse=$ellipse}
            # Cropped near the bottom right. The top of both shapes is at (215,104).
            $marked = $annotate.Invoke($images,@($refId,1120,720,1030,670,$region,$false))
            try {
                if($marked.GetPixel(215,104).R -lt 180 -or $marked.GetPixel(240,130).G -lt 150){throw 'Incorrect marker position'}
                if(($marked.GetPixel(165,104).R -ge 150) -eq $ellipse){throw 'Incorrect region shape'}
            } finally { $marked.Dispose() }
        }
        $clean = $read.Invoke($images,@($refId))
        try { if($clean.GetPixel(215,104).R -gt 10){throw 'Saved pixels changed'} } finally { $clean.Dispose() }
    } finally { $source.Dispose() }
    if ($read.Invoke($images,@("..\test"))) { throw "Invalid image path allowed" }
    1..32 | ForEach-Object { if (!$save.Invoke($images,@($bits,$true))) {throw "Failure screenshot failed"} }
    if (@(Get-ChildItem "$dir\screenshots\failures" -File).Count -ne 30) {throw "Retention limit failed"}
    $task = [FlowRecorder.TaskDefinition]::new()
    $task.Steps.Add([FlowRecorder.Step]@{X=50;Y=50;PreviewId=$id})
    $pack = [FlowRecorder.TaskPackage]@{Format='FlowRecorder';Version=1;Executable='Example.exe'}
    $pack.Tasks = New-Object 'System.Collections.Generic.List[FlowRecorder.TaskDefinition]'
    $pack.Tasks.Add($task)
    $pack.Save("$dir\test.flow.json")
    if ([IO.File]::ReadAllText("$dir\test.flow.json").Contains($id) -or $task.Steps[0].PreviewId -ne $id) {throw 'Export leaked or removed local ID'}
    $store = [Activator]::CreateInstance($assembly.GetType('FlowRecorder.TaskStore'),[object[]]@("$dir\tasks.json"))
    $store.Save($pack.Tasks)
    if ($store.Load()[0].Steps[0].PreviewId -ne $id) {throw 'Local screenshot link lost'}
    [IO.File]::Copy($exe,"$dir\Standalone.exe")
    $process = Start-Process -FilePath "$dir\Standalone.exe" -ArgumentList '--self-test' -WindowStyle Hidden -PassThru -Wait
    if ($process.ExitCode -ne 0) { throw 'Standalone UI test failed' }
    'Local preview, retention, export privacy and standalone tests passed.'
} finally {
    $bits.Dispose()
    $tempRoot = [IO.Path]::GetFullPath([IO.Path]::GetTempPath()).TrimEnd('\')
    $actual = (Resolve-Path -LiteralPath $dir).Path
    if ([IO.Path]::GetDirectoryName($actual) -eq $tempRoot -and [IO.Path]::GetFileName($actual) -match '^[0-9a-f]{32}$') {
        Remove-Item -LiteralPath $actual -Force -Recurse
    }
}
