# Run interactively. Only the test form is sampled. No mouse or keyboard input is sent.
param([string]$Exe = "$PSScriptRoot\..\dist\FlowRecorder.exe")
$ErrorActionPreference='Stop'
Add-Type -AssemblyName System.Windows.Forms
$assembly=[Reflection.Assembly]::Load([IO.File]::ReadAllBytes((Resolve-Path $Exe)))
[void][FlowRecorder.Windows.Native]::SetThreadDpiAwarenessContext([FlowRecorder.Windows.Native]::PerMonitorAwareV2)
$form=[Windows.Forms.Form]::new()
$form.Text='FlowRecorder - capture test'
$form.StartPosition='CenterScreen'
$form.ClientSize=[Drawing.Size]::new(420,250)
$form.TopMost=$true
$form.BackColor=[Drawing.Color]::MidnightBlue
$menu=[Windows.Forms.Panel]::new()
$menu.Bounds=[Drawing.Rectangle]::new(45,30,330,200)
$menu.Visible=$false
$form.Controls.Add($menu)
try {
    $form.Show()
    $form.BringToFront()
    $form.Activate()
    [Windows.Forms.Application]::DoEvents()
    $reason=''
    $w=[FlowRecorder.Windows.Native]::FindWindowByHandle($form.Handle,[Diagnostics.Process]::GetCurrentProcess().MainModule.FileName,[ref]$reason)
    for($i=0; $i -lt 12 -and ![FlowRecorder.Windows.Native]::IsReady($w);$i++){
        [Windows.Forms.Application]::DoEvents()
        Start-Sleep -Milliseconds 50
    }
    if(!$w -or ![FlowRecorder.Windows.Native]::IsReady($w)){throw "Test form not in foreground: $reason active=$($form.ContainsFocus) layout=$([FlowRecorder.Windows.Native]::HasLayout($w)) handle=$($w.Handle)"}
    $grab=$assembly.GetType('FlowRecorder.Captures').GetMethod('Grab',[Reflection.BindingFlags]'Static,NonPublic')
    $sample=$assembly.GetType('FlowRecorder.ScreenProbe').GetMethod('TrySample')
    foreach($name in 'MidnightBlue','SeaGreen','OrangeRed'){
        $color=[Drawing.Color]::FromName($name)
        $menu.BackColor=$color
        $menu.Visible=$name -ne 'MidnightBlue'
        $form.Refresh()
        [Windows.Forms.Application]::DoEvents()
        Start-Sleep -Milliseconds 100
        $frame=$grab.Invoke($null,@($w,210,125,$false))
        if (!$frame) {throw 'Empty capture'}
        try {
            $a=[object[]]@($w,210,125,24,0)
            if(!$sample.Invoke($null,$a)){throw 'Sampling failed'}
            $pixel=$frame.GetPixel(160,90).ToArgb() -band 0xffffff
            if($a[4] -ne $pixel -or $pixel -ne ($color.ToArgb() -band 0xffffff)){throw "Incorrect frame $name $pixel vs $($a[4])"}
            "Preview and sample match: $name"
        } finally {$frame.Dispose()}
    }
} finally {$form.Dispose()}
