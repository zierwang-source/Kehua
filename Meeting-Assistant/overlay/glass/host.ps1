$dll=Join-Path $PSScriptRoot 'MeetingGlass.dll'
$nativeReady=$true
try{
 Add-Type @"
using System;
using System.Runtime.InteropServices;
public static class MeetingLens {
 [DllImport(@"$dll")] public static extern int RenderGlass(IntPtr window,float[] controls);
 [DllImport(@"$dll")] public static extern void StopGlass();
 [DllImport(@"$dll")] public static extern uint GlassFrames();
}
"@
}catch{
 $nativeReady=$false
 [Console]::Error.WriteLine($_.Exception.Message)
}
$standardTint=$Shell.Background
$standardCapsule=$Tabs.Background
$glassActive=$false
$effectTimer=[Windows.Threading.DispatcherTimer]::new()
$effectTimer.Interval=[TimeSpan]::FromMilliseconds(33)
$controlBounds=New-Object single[] 8
$effectMenu=[Windows.Controls.ContextMenu]::new()
$effectMenu.FontFamily='Microsoft YaHei'
$effectToggle=[Windows.Controls.MenuItem]::new()
$effectToggle.Header='液态玻璃（本机屏幕采集）'
$effectToggle.IsCheckable=$true
$effectToggle.IsEnabled=$nativeReady
$effectToggle.IsChecked=$nativeReady -and $env:MEETING_GLASS -ne 'off'
[void]$effectMenu.Items.Add($effectToggle)
$Bar.ContextMenu=$effectMenu
$Bar.ToolTip='右键切换液态玻璃与原生磨砂'

function RestoreMaterial {
 if(!$glassActive){return}
 $script:glassActive=$false
 $Bar.ToolTip='右键切换液态玻璃与原生磨砂'
 $Shell.Background=$standardTint
 $Tabs.Background=$Live.Background=$standardCapsule
 if(![Capture]::Blur($handle)){$Shell.Background='#F2F7FAFF'}
}
function StopLens {
 $effectTimer.Stop()
 if($nativeReady){[MeetingLens]::StopGlass()}
 RestoreMaterial
}
function SyncLens {
 if(!$window.IsVisible -or $window.WindowState -eq 'Minimized' -or !$effectToggle.IsChecked){
  StopLens
  return
 }
 $effectTimer.Start()
}
function UpdateLens {
 if(!$effectTimer.IsEnabled){return}
 try{
  $result=[MeetingLens]::RenderGlass($handle,$controlBounds)
 }catch [System.Management.Automation.MethodInvocationException]{
  $script:nativeReady=$false
  $effectToggle.IsEnabled=$false
  $result=-1
  [Console]::Error.WriteLine($_.Exception.Message)
 }
 if($result -eq 1){
  if(!$glassActive){
   [Capture]::ClearBlur($handle)
   $Shell.Background='#01FFFFFF'
   $Tabs.Background=$Live.Background='#45FFFFFF'
   $Bar.ToolTip='液态玻璃正在本机采集，右键切换原生磨砂'
   $script:glassActive=$true
  }
  return
 }
 if($result -eq 3){return}
 RestoreMaterial
 if($result -eq 2){return}
 StopLens
 if($result -lt 0){
  $effectToggle.IsChecked=$false
  $Bar.ToolTip=('已使用原生磨砂，右键可重试液态玻璃（0x{0:X8}）' -f $result)
  [Console]::Error.WriteLine($Bar.ToolTip)
 }
}
function MeasureLensControls {
 foreach($c in $Tabs,$Live){
  $i=if($c -eq $Tabs){0}else{4}
  if(!$c.IsVisible){$controlBounds[$i+3]=0;continue}
  $p=$c.TranslatePoint([Windows.Point]::new(0,0),$window)
  $controlBounds[$i]=$p.X+$c.ActualWidth/2
  $controlBounds[$i+1]=$p.Y+$c.ActualHeight/2
  $controlBounds[$i+2]=$c.ActualWidth/2
  $controlBounds[$i+3]=$c.ActualHeight/2
 }
}
$effectTimer.Add_Tick({UpdateLens})
$effectToggle.Add_Click({SyncLens})
$window.Add_IsVisibleChanged({SyncLens})
$window.Add_StateChanged({SyncLens})
$window.Add_LocationChanged({UpdateLens})
$window.Add_SizeChanged({MeasureLensControls})
$Tabs.Add_SizeChanged({MeasureLensControls})
$Live.Add_SizeChanged({MeasureLensControls})
$Live.Add_IsVisibleChanged({MeasureLensControls})
$window.Add_ContentRendered({MeasureLensControls;SyncLens})


