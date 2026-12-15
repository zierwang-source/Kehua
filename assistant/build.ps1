param([string]$Output="可划.exe",[switch]$Distribute)
$ErrorActionPreference='Stop'
$fw="$env:windir\Microsoft.NET\Framework64\v4.0.30319"
$refs=@('WindowsBase','PresentationCore','PresentationFramework')|ForEach-Object{"/r:$fw\WPF\$_.dll"}
Add-Type -AssemblyName System.Drawing
$iconPath=Join-Path $env:TEMP "kehua-build.ico"
Add-Type -AssemblyName PresentationCore,WindowsBase
# The tray needs fewer date marks than the full-size app icon.
$sizes=16,20,24,32,40,48,64,96,128,256
$frames=foreach($size in $sizes){
    $visual=[Windows.Media.DrawingVisual]::new()
    $dc=$visual.RenderOpen()
    $dc.PushTransform([Windows.Media.ScaleTransform]::new($size/100,$size/100))
    $white=[Windows.Media.Brushes]::White
    $blue=[Windows.Media.LinearGradientBrush]::new([Windows.Media.ColorConverter]::ConvertFromString('#55C6FF'),[Windows.Media.ColorConverter]::ConvertFromString('#2376FF'),90)
    $dark=[Windows.Media.SolidColorBrush]::new([Windows.Media.ColorConverter]::ConvertFromString('#222831'))
    $dc.DrawGeometry($dark,$null,[Windows.Media.Geometry]::Parse('M50,1 C76,1 85,1 92,8 S99,24 99,50 S99,85 92,92 S76,99 50,99 S15,99 8,92 S1,76 1,50 S1,15 8,8 S24,1 50,1 Z'))
    $dc.DrawGeometry($white,$null,[Windows.Media.Geometry]::Parse('M26,23 V31 C20,31 19,35 19,41 V66 Q19,77 30,77 H42 L50,85 H29 Q11,85 11,67 V41 Q11,23 26,23 Z M39,23 H54 V31 H39 Z M67,23 Q82,23 82,38 L74,45 V39 Q74,31 67,31 Z M82,62 V68 Q82,85 64,85 H59 L68,77 Q74,76 74,70 Z'))
    foreach($x in 29,57){$dc.DrawRoundedRectangle($white,$null,[Windows.Rect]::new($x,15,7,18),3.5,3.5)}
    if($size -ge 32){
        foreach($x in 27,39){foreach($y in 41,53){$dc.DrawRoundedRectangle($white,$null,[Windows.Rect]::new($x,$y,6,6),1.6,1.6)}}
        $dc.DrawRoundedRectangle($blue,$null,[Windows.Rect]::new(51,41,6,6),1.6,1.6)
    } else {
        $dc.DrawRoundedRectangle($blue,$null,[Windows.Rect]::new(29,42,10,10),2,2)
    }
    $dc.DrawGeometry($blue,$null,[Windows.Media.Geometry]::Parse('M35,66 Q40,57 47,63 L53,69 L79,42 L87,50 L59,78 Q53,84 47,78 L40,70 Q37,67 35,66 Z'))
    $dc.DrawGeometry($white,$null,[Windows.Media.Geometry]::Parse('M81,40 Q89,32 93,36 Q97,40 89,48 Z'))
    $dc.Pop()
    $dc.Close()
    $bmp=[Windows.Media.Imaging.RenderTargetBitmap]::new($size,$size,96,96,[Windows.Media.PixelFormats]::Pbgra32)
    $bmp.Render($visual)
    $png=[Windows.Media.Imaging.PngBitmapEncoder]::new()
    $png.Frames.Add([Windows.Media.Imaging.BitmapFrame]::Create($bmp))
    $stream=[IO.MemoryStream]::new()
    $png.Save($stream)
    ,$stream.ToArray()
    $stream.Dispose()
}
$ico=[IO.BinaryWriter]::new([IO.File]::Create($iconPath))
try {
    $ico.Write([uint16]0);$ico.Write([uint16]1);$ico.Write([uint16]$sizes.Count)
    $offset=6+16*$sizes.Count
    for($i=0;$i -lt $sizes.Count;$i++){
        $side=[byte]($sizes[$i]%256)
        $ico.Write([byte[]]@($side,$side,0,0))
        $ico.Write([uint16]1);$ico.Write([uint16]32)
        $ico.Write([int]$frames[$i].Length);$ico.Write([int]$offset)
        $offset+=$frames[$i].Length
    }
    foreach($frame in $frames){$ico.Write([byte[]]$frame)}
} finally { $ico.Dispose() }
$appDir=Split-Path -Parent ([IO.Path]::GetFullPath($Output))
$meetingSource=Join-Path $PSScriptRoot '..\Meeting-Assistant\out'
$meetingDir=Join-Path $appDir 'MeetingDesk'
New-Item $meetingDir -ItemType Directory -Force|Out-Null
foreach($name in 'MeetingDesk.exe','MeetingDesk.exe.config','*.dll','overlay','www','prompts','licenses','LICENSE'){
    Copy-Item (Join-Path $meetingSource $name) $meetingDir -Force -Recurse
}
foreach($name in 'Microsoft.Web.WebView2.Core.dll','Microsoft.Web.WebView2.Wpf.dll','WebView2Loader.dll'){
    Copy-Item (Join-Path $meetingSource $name) $appDir -Force
}
$refs+=@("/r:$appDir\Microsoft.Web.WebView2.Core.dll","/r:$appDir\Microsoft.Web.WebView2.Wpf.dll")
$defines=if($Distribute){"/define:DISTRIBUTE"}else{"/define:DEVELOPMENT"}
$skins=Get-ChildItem (Join-Path $PSScriptRoot 'Skins') -File | ForEach-Object { "/resource:$($_.FullName),$($_.Name)" }
& "$fw\csc.exe" /nologo $defines /codepage:65001 /target:winexe /platform:x64 /optimize+ "/win32icon:$iconPath" /resource:MeetingTheme.css,MeetingTheme.css /resource:Theme.xaml,Theme.xaml /resource:Lucide-LICENSE.txt,Lucide-LICENSE.txt /resource:almanac.txt,almanac "/out:$Output" /r:System.Xaml.dll /r:System.Web.Extensions.dll /r:System.Drawing.dll /r:System.Windows.Forms.dll @refs @skins Meeting.cs Journal.cs Skins.cs 可划.cs Calendar.cs Motion.cs CalendarFlight.cs
exit $LASTEXITCODE
