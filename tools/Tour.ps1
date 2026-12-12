param([string]$Exe = '.\dist\FlowRecorder.exe')
$ProgressPreference='SilentlyContinue'
$ErrorActionPreference='Stop'
Add-Type -AssemblyName System.Windows.Forms
[void][Reflection.Assembly]::LoadFrom((Resolve-Path $Exe))
$assembly=[FlowRecorder.PanelApp].Assembly
$dir=Join-Path $env:TEMP ([guid]::NewGuid().ToString("N"))
function New-PanelTestType($n,$params){[Activator]::CreateInstance($assembly.GetType("FlowRecorder.$n"),[object[]]$params)}
$store=New-PanelTestType TaskStore @("$dir\tasks.json")
$settings=New-PanelTestType SettingsStore @("$dir\settings.json")
$log=New-PanelTestType RunLogger @("$dir\run.log")
[Windows.Forms.Application]::EnableVisualStyles()
function Read-Control($form,$field){,$form.GetType().GetField($field,[Reflection.BindingFlags]'NonPublic,Instance').GetValue($form)}
function Invoke-Method($form,$method,$arguments){$form.GetType().GetMethod($method,[Reflection.BindingFlags]'NonPublic,Instance').Invoke($form,$arguments)}
function Render-Form($form,$name){
[Windows.Forms.Application]::DoEvents()
$bmp=New-Object Drawing.Bitmap $form.ClientSize.Width,$form.ClientSize.Height
$form.Controls[0].DrawToBitmap($bmp,(New-Object Drawing.Rectangle 0,0,$bmp.Width,$bmp.Height))
$bmp.Save((Join-Path (Resolve-Path docs) "$name.png"),[Drawing.Imaging.ImageFormat]::Png)
$bmp.Dispose()
}
$panel=New-PanelTestType PanelForm @('C:\Games\Demo\Adventure.exe',$store,$settings,$log)
try {
$panel.Opacity=0
$panel.ShowInTaskbar=$false
$panel.Show()
[Windows.Forms.Application]::DoEvents()
$tasks=Read-Control $panel tasks
$task=[FlowRecorder.TaskDefinition]@{Name='竞技场 · 结算与返回'; Notes='从主界面开始，自动等待胜负结算。'; WindowWidth=1280;WindowHeight=720;WindowDpi=96}
$names='进入竞技场','选择挑战','确认出战','启用自动战斗','胜利 · 领取奖励','失败 · 返回大厅','关闭结算','回到主界面'
foreach ($name in $names) {
$i=$task.Steps.Count
$task.Steps.Add([FlowRecorder.Step]@{Name=$name;X=900-$i*53;Y=500-$i*21;WaitMs=1200+$i*200})
}
$task.Steps[0].Check=[FlowRecorder.ScreenCheck]@{Enabled=$true;X=850;Y=500;Color=0x28260E}
$step=$task.Steps[4]
$step.PreCheck=[FlowRecorder.ScreenCheck]@{Enabled=$true;X=640;Y=470;Color=0xF0A712;TimeoutMs=240000}
$step.Alternative=[FlowRecorder.ScreenCheck]@{Enabled=$true;X=521;Y=358;Color=0x192A48}
$step.NextTarget=7
$step.AlternativeTarget=6
$task.Steps[6].Key='Esc'
$images=Read-Control $panel captures
$flags=[Reflection.BindingFlags]'NonPublic,Instance'
for ($i=0; $i -lt $task.Steps.Count; $i++){
    $item=$task.Steps[$i]
    $img=[Drawing.Bitmap]::new(320,180)
    $g=[Drawing.Graphics]::FromImage($img)
    $font=[Drawing.Font]::new('Microsoft YaHei UI',14)
    try {
        $g.Clear([Drawing.Color]::FromArgb(37,57+12*$i,111))
        $g.FillRectangle([Drawing.Brushes]::SteelBlue,12,12,296,156)
        $g.FillRectangle([Drawing.Brushes]::MidnightBlue,40,58,240,64)
        $g.DrawString($item.Name,$font,[Drawing.Brushes]::White,47,18)
        $item.PreviewId=Invoke-Method $images Save @($img,$false)
        if(!$item.PreviewId){throw 'Failed to save demo preview'}
        if($i -in 0,4){$item.Region=[FlowRecorder.ClickRegion]@{X=$item.X-110;Y=$item.Y-28;Width=220;Height=56;Ellipse=($i -eq 0)}}
    }finally{$g.Dispose();$img.Dispose();$font.Dispose()}
}
$tasks.Add($task)
foreach($name in '领取每日登录奖励','收取邮件','领取好友赠礼'){
$t=[FlowRecorder.TaskDefinition]@{Name=$name;Enabled=($tasks.Count -lt 3)}
$t.Steps.Add([FlowRecorder.Step]@{X=230;Y=240})
$tasks.Add($t)
}
$panel.GetType().GetField('keysReady',[Reflection.BindingFlags]'NonPublic,Instance').SetValue($panel,$true)
Invoke-Method $panel ReloadTasks @([int]0)
(Read-Control $panel stepList).Items[4].Selected=$true
Invoke-Method $panel ShowStatus @("示例任务  ·  选中步骤后可单独测试，或从此步开始重放。",$false)
Render-Form $panel 'panel'
$steps=Read-Control $panel stepList
foreach($i in 0,3,4,6,7){
    foreach($selected in @($steps.SelectedItems)){$selected.Selected=$false}
    $steps.Items[$i].Selected=$true
    $steps.Items[$i].EnsureVisible()
    Invoke-Method $panel ShowStatus @(("示例重放  ·  第 "+($i+1)+" / 8 步   "+$names[$i]),$false)
    Render-Form $panel "demo$i"
}
$pick=[Action[int,Action[int,int,int],Action[string,bool]]]{}
$editor=New-PanelTestType TaskEditor @($task,"编辑任务",[Action[FlowRecorder.TaskDefinition]]{param($value)},$pick,$null,$true,$null)
$editor.GetType().GetProperty('Images',$flags).SetValue($editor,$images)
$editor.GetType().GetField('InitialStep',$flags).SetValue($editor,4)
try {
$editor.Opacity=0
$editor.ShowInTaskbar=$false
$editor.Show()
$grid=Read-Control $editor grid
[Windows.Forms.Application]::DoEvents()
if($grid.CurrentRow.Index -ne 4 -or !$grid.CurrentRow.Cells['Preview'].Value -or $steps.Items[4].ImageIndex -lt 0){throw 'Selected step or thumbnail missing'}
$tabs=$editor.Controls[0].GetControlFromPosition(0,2)
foreach($idx in 0,1,2){
$tabs.SelectedIndex=$idx
Render-Form $editor @('task','editor','check')[$idx]
}
# Exercise reordering and clearing a region against a private copy in the editor.
Invoke-Method $editor MoveRow @(-1)
if($grid.CurrentRow.Index -ne 3 -or !$grid.CurrentRow.Cells['Preview'].Value -or $grid.CurrentRow.Tag.PreviewId -ne $step.PreviewId){throw 'Step preview detached on move'}
Invoke-Method $editor ClearClickRegion @()
if($grid.CurrentRow.Tag.Region -or !$step.Region -or !$grid.CurrentRow.Cells['Preview'].Value){throw 'Clearing the draft mutated the source'}
}finally{$editor.Close();$editor.Dispose()}
} finally {
$panel.Close()
$panel.Dispose()
foreach($name in 'tasks.json','tasks.json.bak','settings.json','run.log'){[IO.File]::Delete((Join-Path $dir $name))}
if(Test-Path $dir){
    $actual=(Resolve-Path -LiteralPath $dir).Path
    if([IO.Path]::GetDirectoryName($actual) -eq [IO.Path]::GetFullPath($env:TEMP).TrimEnd('\') -and [IO.Path]::GetFileName($actual) -match '^[0-9a-f]{32}$'){
        Remove-Item -LiteralPath $actual -Force -Recurse
    }
}
}
Add-Type -AssemblyName PresentationCore
$encoder = New-Object Windows.Media.Imaging.GifBitmapEncoder
foreach($entry in 'panel','task','editor','check','demo0','demo3','demo4','demo6','demo7'){
    $bmp = New-Object Drawing.Bitmap 1120,700
    $g = [Drawing.Graphics]::FromImage($bmp)
    $g.Clear([Drawing.Color]::FromArgb(239,243,251))
    $img = [Drawing.Image]::FromFile((Resolve-Path "docs/$entry.png"))
    $g.DrawImageUnscaled($img,[int]((1120-$img.Width)/2),[int]((700-$img.Height)/2))
    $img.Dispose()
    $g.Dispose()
    $stream=New-Object IO.MemoryStream
    $bmp.Save($stream,[Drawing.Imaging.ImageFormat]::Png)
    $bmp.Dispose()
    $stream.Position=0
    $frame=[Windows.Media.Imaging.BitmapFrame]::Create($stream,[Windows.Media.Imaging.BitmapCreateOptions]::None,[Windows.Media.Imaging.BitmapCacheOption]::OnLoad)
    $stream.Dispose()
    $meta=New-Object Windows.Media.Imaging.BitmapMetadata 'gif'
    $delay=if($entry.StartsWith('demo')){115}else{260}
    $meta.SetQuery('/grctlext/Delay',[uint16]$delay)
    $encoder.Frames.Add([Windows.Media.Imaging.BitmapFrame]::Create($frame,$null,$meta,$null))
}
$buffer=New-Object IO.MemoryStream
$encoder.Save($buffer)
$bytes=$buffer.ToArray()
$buffer.Dispose()
$offset=13
if($bytes[10] -band 128){$offset+=3*(2 -shl ($bytes[10] -band 7))}
# WIC may ignore frame delay metadata. Walk real block boundaries before adding the loop extension.
$pos=$offset
$count=0
while($pos -lt $bytes.Length -and $bytes[$pos] -ne 59){
    if($bytes[$pos] -eq 33){
        if($bytes[$pos+1] -eq 249){
            $delay=if($count -lt 4){260}else{115}
            [BitConverter]::GetBytes([uint16]$delay).CopyTo($bytes,$pos+4)
            $count++
        }
        $pos+=2
    } elseif($bytes[$pos] -eq 44) {
        $flags=$bytes[$pos+9]
        $pos+=10
        if($flags -band 128){$pos+=3*(2 -shl ($flags -band 7))}
        $pos++
    } else {throw "Bad GIF block $pos"}
    while ($bytes[$pos]){$pos+=1+$bytes[$pos]}
    $pos++
}
if($count -ne 9){throw "Missing frame delays"}
[byte[]]$loop=@(33,255,11)+[Text.Encoding]::ASCII.GetBytes('NETSCAPE2.0')+@(3,1,0,0,0)
$out=[IO.File]::Create((Join-Path (Resolve-Path docs) 'tour.gif'))
try{
    $out.Write($bytes,0,$offset)
    $out.Write($loop,0,$loop.Length)
    $out.Write($bytes,$offset,$bytes.Length-$offset)
}finally{$out.Dispose()}
$anim=[Drawing.Image]::FromFile((Resolve-Path 'docs/tour.gif'))
try{
    if($anim.GetFrameCount([Drawing.Imaging.FrameDimension]::Time) -ne 9){throw 'Bad GIF'}
    "Tour length in hundredths: $([BitConverter]::ToUInt32($anim.GetPropertyItem(20736).Value,0)) first frame"
}finally{$anim.Dispose()}
foreach($name in 'demo0','demo3','demo4','demo6','demo7'){Remove-Item -LiteralPath "docs/$name.png"}
