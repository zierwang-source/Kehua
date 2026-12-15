$ErrorActionPreference='Stop'
Add-Type -AssemblyName UIAutomationClient,UIAutomationTypes
Add-Type @"
using System;
using System.Runtime.InteropServices;
public class Capture {
 [DllImport("user32.dll")] public static extern bool RegisterHotKey(IntPtr h,int id,uint mods,uint key);
 [DllImport("user32.dll")] public static extern bool UnregisterHotKey(IntPtr h,int id);
 [DllImport("user32.dll")] static extern int SetWindowCompositionAttribute(IntPtr h,ref Data d);
 [StructLayout(LayoutKind.Sequential)] struct Data {public int key;public IntPtr ptr;public int size;}
 [DllImport("gdi32.dll")] static extern IntPtr CreateRoundRectRgn(int left,int top,int right,int bottom,int width,int height);
 [DllImport("gdi32.dll")] static extern bool DeleteObject(IntPtr obj);
 [DllImport("user32.dll")] static extern int SetWindowRgn(IntPtr h,IntPtr region,bool repaint);
 // Clip the native backdrop as well as the WPF surface.
 public static void Round(IntPtr h,double scale){
  var r=new int[4];if(!GetWindowRect(h,r))return;
  int d=(int)Math.Round(54*scale);
  var region=CreateRoundRectRgn(0,0,r[2]-r[0]+1,r[3]-r[1]+1,d,d);
  if(region==IntPtr.Zero)return;
  if(SetWindowRgn(h,region,true)==0)DeleteObject(region);
 }
 public static bool Blur(IntPtr h){return Accent(h,4);}
 public static void ClearBlur(IntPtr h){Accent(h,0);}
 static bool Accent(IntPtr h,int mode){
  var d=new Data{key=19,ptr=Marshal.AllocHGlobal(16),size=16};
  try {Marshal.Copy(new int[]{mode,0,0x12ffffff,0},0,d.ptr,4);return SetWindowCompositionAttribute(h,ref d)!=0;}
  finally{Marshal.FreeHGlobal(d.ptr);}
 }
 public delegate bool Callback(IntPtr h,IntPtr arg);
 [DllImport("user32.dll")] public static extern bool EnumWindows(Callback callback,IntPtr arg);
 [DllImport("user32.dll")] public static extern bool IsWindowVisible(IntPtr h);
 [DllImport("user32.dll")] public static extern bool IsIconic(IntPtr h);
 [DllImport("user32.dll")] public static extern int GetWindowThreadProcessId(IntPtr h,out int pid);
 [DllImport("user32.dll")] public static extern bool GetWindowRect(IntPtr h,[Out] int[] rect);
 [DllImport("user32.dll")] public static extern bool SetProcessDPIAware();
}
"@
[void][Capture]::SetProcessDPIAware()

function FindCaption {
$ids=(Get-Process ima.copilot -ErrorAction SilentlyContinue).Id
$wins=[Collections.ArrayList]::new()
[void][Capture]::EnumWindows({param($h,$arg)
 $procId=0
 [void][Capture]::GetWindowThreadProcessId($h,[ref]$procId)
 if($ids -contains $procId -and [Capture]::IsWindowVisible($h)){
 $r=New-Object int[] 4
 [void][Capture]::GetWindowRect($h,$r)
 [void]$wins.Add([pscustomobject]@{id=$h.ToInt64();w=$r[2]-$r[0];height=$r[3]-$r[1];min=[Capture]::IsIconic($h)})
 }
 return $true
},[IntPtr]::Zero)
$targets=@($wins | Where-Object { !$_.min -and $_.w -ge 270 -and $_.w -le 960 -and $_.height -gt $_.w -and $_.height -lt 2.4*$_.w })
if($targets.Count -eq 1){return $targets[0]}
}
$cache=[Windows.Automation.CacheRequest]::new()
$cache.TreeScope=[Windows.Automation.TreeScope]::Subtree
$cache.TreeFilter=[Windows.Automation.Condition]::TrueCondition
$cache.Add([Windows.Automation.AutomationElement]::NameProperty)
$cache.Add([Windows.Automation.AutomationElement]::ClassNameProperty)
$cache.Add([Windows.Automation.AutomationElement]::ControlTypeProperty)
function FindTranscript($node) {
 if($node.Cached.ClassName -like '_contentWrapper_*'){return $node}
 foreach($child in $node.CachedChildren){
  if(!$child){continue}
  $found=FindTranscript $child
  if($found){return $found}
 }
}
function ReadText($node) {
 if($node.Cached.ControlType -eq [Windows.Automation.ControlType]::Text){return $node.Cached.Name}
 foreach($child in $node.CachedChildren){if($child){ReadText $child}}
}
function ReadCaption($win) {
 $root=[Windows.Automation.AutomationElement]::FromHandle([IntPtr]$win.id)
 $panel=FindTranscript ($root.GetUpdatedCache($cache))
 if(!$panel){return ''}
 # Only pair timestamps inside the transcript with their corresponding text.
 $stamp=''
 $lines=foreach($part in $panel.CachedChildren){
  if($part.Cached.ClassName -like '_time_*'){
   $stamp=((ReadText $part) -join '').Trim()
  }elseif($part.Cached.ClassName -like '_content_*' -and $stamp){
   $body=((ReadText $part) -join '').Trim() -replace '[\r\n]+',' '
   if($body){"$stamp $body"}
  }
 }
 return ($lines -join "`n")
}
Add-Type -AssemblyName PresentationFramework
$listener=New-Object Net.HttpListener
$listener.Prefixes.Add($env:MA_OVERLAY)
$listener.Start()
$window=[Windows.Markup.XamlReader]::Parse(@'
<Window xmlns:x="http://schemas.microsoft.com/winfx/2006/xaml" xmlns="http://schemas.microsoft.com/winfx/2006/xaml/presentation" Title="会议助手" Width="936" Height="455" MinWidth="690" MinHeight="365" WindowStyle="None" AllowsTransparency="True" Background="Transparent" Topmost="True" ResizeMode="CanResizeWithGrip" FontFamily="Microsoft YaHei" Foreground="#172536" FontSize="15" UseLayoutRounding="True" SnapsToDevicePixels="True" TextOptions.TextFormattingMode="Display" TextOptions.TextRenderingMode="Grayscale">
 <Window.Resources>
  <LinearGradientBrush x:Key="Rim" StartPoint="0,0" EndPoint="1,1">
   <GradientStop Color="#FFFFFFFF" Offset="0"/><GradientStop Color="#E4FFFFFF" Offset=".18"/>
   <GradientStop Color="#48FFFFFF" Offset=".45"/><GradientStop Color="#88E3F5FF" Offset=".68"/>
   <GradientStop Color="#FFFFFFFF" Offset="1"/>
  </LinearGradientBrush>
  <LinearGradientBrush x:Key="Capsule" StartPoint=".5,0" EndPoint=".5,1">
   <GradientStop Color="#CAFFFFFF"/><GradientStop Color="#66FFFFFF" Offset=".18"/>
   <GradientStop Color="#312F6491" Offset=".77"/><GradientStop Color="#8DEBFAFF" Offset="1"/>
  </LinearGradientBrush>
  <Style TargetType="Button">
   <Setter Property="Background" Value="Transparent"/><Setter Property="BorderThickness" Value="0"/>
   <Setter Property="Padding" Value="10,6"/><Setter Property="Cursor" Value="Hand"/>
   <Setter Property="FontFamily" Value="Microsoft YaHei"/><Setter Property="Foreground" Value="#14283D"/>
   <Setter Property="Template"><Setter.Value><ControlTemplate TargetType="Button">
    <Border Name="Face" CornerRadius="20" Background="{TemplateBinding Background}" BorderBrush="{TemplateBinding BorderBrush}" BorderThickness="{TemplateBinding BorderThickness}" RenderTransformOrigin=".5,.5">
     <Border Name="Hover" CornerRadius="20" Padding="{TemplateBinding Padding}"><ContentPresenter VerticalAlignment="Center" HorizontalAlignment="Center"/></Border>
    </Border>
    <ControlTemplate.Triggers>
     <Trigger Property="IsMouseOver" Value="True"><Setter TargetName="Hover" Property="Background" Value="#172563A1"/></Trigger>
     <Trigger Property="IsPressed" Value="True"><Setter TargetName="Face" Property="RenderTransform"><Setter.Value><ScaleTransform ScaleX=".97" ScaleY=".96"/></Setter.Value></Setter></Trigger>
    </ControlTemplate.Triggers>
   </ControlTemplate></Setter.Value></Setter>
  </Style>
  <Style x:Key="Bubble" TargetType="Button" BasedOn="{StaticResource {x:Type Button}}">
   <Setter Property="Template"><Setter.Value><ControlTemplate TargetType="Button">
    <Border Name="BubbleFace" CornerRadius="17,17,5,17" Background="{TemplateBinding Background}" Padding="{TemplateBinding Padding}">
     <ContentPresenter/>
    </Border>
    <ControlTemplate.Triggers>
     <Trigger Property="IsMouseOver" Value="True"><Setter TargetName="BubbleFace" Property="BorderBrush" Value="#604572A4"/><Setter TargetName="BubbleFace" Property="BorderThickness" Value="1"/><Setter TargetName="BubbleFace" Property="Padding" Value="14,10"/></Trigger>
     <Trigger Property="IsPressed" Value="True"><Setter TargetName="BubbleFace" Property="Opacity" Value=".84"/></Trigger>
    </ControlTemplate.Triggers>
   </ControlTemplate></Setter.Value></Setter>
  </Style>
  <Style TargetType="ScrollBar">
   <Setter Property="Width" Value="10"/>
   <Setter Property="Template"><Setter.Value><ControlTemplate TargetType="ScrollBar">
    <Grid Background="Transparent">
     <Track Name="PART_Track" IsDirectionReversed="True" Orientation="Vertical">
      <Track.DecreaseRepeatButton><RepeatButton Opacity="0" Command="ScrollBar.PageUpCommand"/></Track.DecreaseRepeatButton>
      <Track.Thumb><Thumb MinHeight="25"><Thumb.Template><ControlTemplate TargetType="Thumb"><Border Name="Grip" Margin="3,2" CornerRadius="2" Background="#66304860"/></ControlTemplate></Thumb.Template></Thumb></Track.Thumb>
      <Track.IncreaseRepeatButton><RepeatButton Opacity="0" Command="ScrollBar.PageDownCommand"/></Track.IncreaseRepeatButton>
     </Track>
    </Grid>
   </ControlTemplate></Setter.Value></Setter>
   <Setter Property="Opacity" Value="0"/>
   <Style.Triggers>
    <DataTrigger Binding="{Binding IsMouseOver, RelativeSource={RelativeSource AncestorType=ScrollViewer}}" Value="True"><Setter Property="Opacity" Value="1"/></DataTrigger>
    <Trigger Property="IsMouseCaptureWithin" Value="True"><Setter Property="Opacity" Value="1"/></Trigger>
   </Style.Triggers>
  </Style>
  <Style TargetType="TextBlock"><Setter Property="FontFamily" Value="Microsoft YaHei"/><Setter Property="TextWrapping" Value="Wrap"/></Style>
 </Window.Resources>
 <Border Name="Shell" CornerRadius="27" BorderThickness="1.5" BorderBrush="{StaticResource Rim}">
  <Border.Background><LinearGradientBrush StartPoint=".5,0" EndPoint=".5,1">
   <GradientStop Color="#B9FFFFFF"/><GradientStop Color="#88F6FBFF" Offset=".025"/>
   <GradientStop Color="#8BF7FBFF" Offset=".52"/><GradientStop Color="#80F3F9FF" Offset=".975"/>
   <GradientStop Color="#B3FFFFFF" Offset="1"/>
  </LinearGradientBrush></Border.Background>
  <Grid>
   <Border Name="Glint" CornerRadius="26" BorderThickness="2" IsHitTestVisible="False"/>
   <Grid Margin="3">
    <Grid.ColumnDefinitions><ColumnDefinition Width="5*"/><ColumnDefinition Width="8*"/></Grid.ColumnDefinitions>
    <Grid.RowDefinitions><RowDefinition Height="Auto" MinHeight="72"/><RowDefinition/></Grid.RowDefinitions>
    <Border Grid.RowSpan="2" BorderBrush="#30183650" BorderThickness="0,0,1,0"/>
    <Border Grid.Column="1" Grid.RowSpan="2" Background="#17FFFFFF" CornerRadius="0,23,23,0"/>
    <Border Name="Tabs" Width="212" Height="38" HorizontalAlignment="Left" Margin="16,0,0,0" CornerRadius="19" Background="{StaticResource Capsule}" BorderBrush="{StaticResource Rim}" BorderThickness="1">
     <Border.Effect><DropShadowEffect BlurRadius="8" ShadowDepth="2" Opacity=".14" Color="#12304F"/></Border.Effect>
     <Grid>
      <Border Name="Slider" Width="104" Margin="1,1,0,1" HorizontalAlignment="Left" CornerRadius="17" Background="#EBFFFFFF">
       <Border.RenderTransform><TranslateTransform X="104"/></Border.RenderTransform>
      </Border>
      <StackPanel Orientation="Horizontal" Margin="1,0">
       <Button Name="RawTab" Content="录音原文" Width="104" FontSize="14"/>
       <Button Name="ListTab" Content="问题识别" Width="104" FontSize="14"/>
      </StackPanel>
     </Grid>
    </Border>
    <Border Grid.Column="1" Margin="20,0,18,0" BorderBrush="#30244058" BorderThickness="0,0,0,1">
     <DockPanel Name="Bar" Background="Transparent" Margin="0,10,0,10">
      <Button DockPanel.Dock="Right" Name="CloseBtn" Width="36" Height="36" ToolTip="关闭" AutomationProperties.Name="关闭">
       <Path Data="M1,1 L12,12 M12,1 L1,12" Stroke="#14283D" StrokeThickness="1.7" StrokeStartLineCap="Round" StrokeEndLineCap="Round"/>
      </Button>
      <Button DockPanel.Dock="Right" Name="Fold" AutomationProperties.Name="收起" Content="—" Width="36" Height="36" ToolTip="收起"/>
      <Button DockPanel.Dock="Right" Name="Restore" AutomationProperties.Name="主窗口" Width="36" Height="36" ToolTip="主窗口"><Button.Content><Path Stroke="{Binding Foreground, RelativeSource={RelativeSource AncestorType=Button}}" StrokeThickness="1.5" Data="M1,8 L9,1 L17,8 M3,7 V16 H7 V11 H11 V16 H15 V7"/></Button.Content></Button>
      <Button DockPanel.Dock="Right" Name="Pause" Width="36" Height="36" ToolTip="暂停" AutomationProperties.Name="暂停">
       <Path Name="PauseIcon" Fill="#14283D" Data="M0,0 H4 V13 H0 Z M8,0 H12 V13 H8 Z"/>
      </Button>
      <TextBlock Name="Question" FontSize="18" FontWeight="Bold" LineHeight="25" VerticalAlignment="Center" MaxHeight="75" TextTrimming="CharacterEllipsis"/>
     </DockPanel>
    </Border>
    <DockPanel Grid.Row="1">
     <Button Name="Live" DockPanel.Dock="Bottom" HorizontalAlignment="Center" Background="{StaticResource Capsule}" BorderBrush="{StaticResource Rim}" BorderThickness="1" Padding="17,8" Margin="10,5,10,15" FontSize="14" Visibility="Collapsed">
      <Button.Effect><DropShadowEffect BlurRadius="9" ShadowDepth="2" Opacity=".18" Color="#193C57"/></Button.Effect>
      <StackPanel Orientation="Horizontal"><Path Data="M6,0 V12 M1,7 L6,12 L11,7" Stroke="#163E65" StrokeThickness="1.5" VerticalAlignment="Center" Margin="0,0,9,0"/><TextBlock Name="LiveText" Foreground="#163E65"/></StackPanel>
     </Button>
     <Grid>
      <ScrollViewer Name="ListScroll" VerticalScrollBarVisibility="Auto"><StackPanel Name="Questions" Margin="14,10,17,10"/></ScrollViewer>
      <TextBlock Name="Empty" Margin="19,17" Foreground="#2B4158" Text="暂未识别到问题" IsHitTestVisible="False"/>
      <ScrollViewer Name="SourceScroll" Visibility="Collapsed" VerticalScrollBarVisibility="Auto"><TextBlock Name="Raw" Margin="19,12" LineHeight="27"/></ScrollViewer>
     </Grid>
    </DockPanel>
    <DockPanel Grid.Column="1" Grid.Row="1" Margin="21,13,18,14">
     <TextBlock DockPanel.Dock="Bottom" Name="Status" FontSize="13" Foreground="#293F53"/>
     <Button DockPanel.Dock="Bottom" Name="Retry" Content="重试" HorizontalAlignment="Left" Background="#AFFFFFFF" Foreground="#154E91" Visibility="Collapsed"/>
      <StackPanel DockPanel.Dock="Top" Name="SourceMark" Orientation="Horizontal" Margin="0,0,0,6" Visibility="Collapsed">
       <Path Name="Mark" Stroke="#145244" StrokeThickness="1.35" VerticalAlignment="Center" Margin="0,0,6,0"/>
       <TextBlock Name="Origin" Foreground="#145244" FontSize="12"/>
      </StackPanel>
     <ScrollViewer VerticalScrollBarVisibility="Auto">
      <TextBlock Name="Answer" FontSize="17" LineHeight="31"/>
     </ScrollViewer>
    </DockPanel>
   </Grid>
  </Grid>
 </Border>
</Window>
'@)
foreach($n in 'Shell','Tabs','Glint','Slider','Bar','CloseBtn','Pause','PauseIcon','RawTab','ListTab','SourceMark','Mark','Origin','Live','LiveText','Retry','Questions','ListScroll','Empty','Status','Raw','Question','Answer','SourceScroll'){Set-Variable $n $window.FindName($n)}
$shine=[Windows.Media.RadialGradientBrush]::new([Windows.Media.Colors]::White,[Windows.Media.Color]::FromArgb(0,255,255,255))
$shine.RadiusX=.23
$shine.RadiusY=.46
$Glint.BorderBrush=$shine
$window.Add_MouseMove({
 $p=$_.GetPosition($window)
 $shine.Center=$shine.GradientOrigin=[Windows.Point]::new($p.X/$window.ActualWidth,$p.Y/$window.ActualHeight)
})
function ShowTab($reading){
 $opening=$reading -and $SourceScroll.Visibility -ne 'Visible'
 $SourceScroll.Visibility=if($reading){'Visible'}else{'Collapsed'}
 if($opening -and $script:followRaw){$SourceScroll.ScrollToEnd()}
 $ListScroll.Visibility=if($reading){'Collapsed'}else{'Visible'}
 $Empty.Visibility=if(!$reading -and !$Questions.Children.Count){'Visible'}else{'Collapsed'}
 $RawTab.FontWeight=if($reading){'Bold'}else{'Normal'}
 $ListTab.FontWeight=if($reading){'Normal'}else{'Bold'}
 if($accent){$RawTab.Foreground=if($reading){$accent}else{$state.theme.ink};$ListTab.Foreground=if($reading){$state.theme.ink}else{$accent}}
 $target=if($reading){0.0}else{104.0}
 $slide=$Slider.RenderTransform
 $from=$slide.X
 $slide.BeginAnimation([Windows.Media.TranslateTransform]::XProperty,$null)
 $slide.X=$target
 if($window.IsVisible -and [Windows.SystemParameters]::ClientAreaAnimation){
  $motion=[Windows.Media.Animation.DoubleAnimation]::new($from,$target,[Windows.Duration]::new([TimeSpan]::FromMilliseconds(150)))
  $motion.EasingFunction=[Windows.Media.Animation.QuadraticEase]::new()
  $motion.FillBehavior='Stop'
  $slide.BeginAnimation([Windows.Media.TranslateTransform]::XProperty,$motion)
 }
}
$RawTab.Add_Click({ShowTab $true})
$ListTab.Add_Click({ShowTab $false})
$Live.Add_Click({SendEvent 'latest' ''})
$Retry.Add_Click({SendEvent 'retry' ([string]$state.selected)})
$Bar.Add_MouseLeftButtonDown({if($_.LeftButton -eq 'Pressed'){$window.DragMove()}})
$window.Add_SourceInitialized({
 $script:handle=([Windows.Interop.WindowInteropHelper]::new($window)).Handle
 $window.Add_ContentRendered({
  [Capture]::Round($handle,[Windows.Media.VisualTreeHelper]::GetDpi($window).DpiScaleX)
  if(!$glassActive -and ![Capture]::Blur($handle)){$Shell.Background='#F2F7FAFF'}
 })
 $window.Add_SizeChanged({
  $scale=[Windows.Media.VisualTreeHelper]::GetDpi($window).DpiScaleX
  [Capture]::Round($handle,$scale)
 })
 $script:hook=[Windows.Interop.HwndSourceHook]{param($h,$msg,$w,$l,[ref]$handled)
  if($msg -eq 786){SendEvent 'ask' ''; $handled.Value=$true}
  return [IntPtr]::Zero
 }
 [Windows.Interop.HwndSource]::FromHwnd($handle).AddHook($hook)
})
. "$PSScriptRoot\glass\host.ps1"
function SendEvent($kind,$value){
 if(!$socket -or $socket.State -ne 'Open'){return}
 $bytes=[Text.Encoding]::UTF8.GetBytes((@{type=$kind;text=$value}|ConvertTo-Json -Compress))
 $socket.SendAsync([ArraySegment[byte]]::new($bytes),'Text',$true,[Threading.CancellationToken]::None).GetAwaiter().GetResult() | Out-Null
}
. "$PSScriptRoot/mini.ps1"
$Pause.Add_Click({SendEvent 'pause' ''})
$CloseBtn.Add_Click({SendEvent 'stop' '';Disconnect})
$window.Add_Closing({$_.Cancel=$true;SendEvent 'stop' '';Disconnect})
function Disconnect {
 StopLens
 $mini.Hide()
 $window.Hide()
 if($handle){[void][Capture]::UnregisterHotKey($handle,1)}
 if($socket){$socket.Dispose()}
 $script:socket=$null
 $script:receive=$null
 $script:state=$null
 $script:transcript=''
 $script:items=@{}
 $Questions.Children.Clear()
 $Raw.Text='';$Question.Text='';$Answer.Text=''
 $script:last=''
 $buffer.SetLength(0)
}
function Display($v){
 $changed=$v.theme.accent -and $v.theme.accent -ne $accent
 if($changed){SyncTheme $v}
 if($accent){$mini.FindName('Dot').Fill=if($v.paused){'#999999'}else{$accent}}
 if($v.questions){
  $id=[int]$v.questions[-1].id
  if($id -gt $latestId){
   $script:latestId=$id
   if(!$v.review -and !$v.paused){if($mini.IsVisible){ExpandPanel};ShowTab $false}
  }
 }
 if($v.update){
  if($SourceScroll.Visibility -eq 'Visible'){$script:followRaw=$SourceScroll.ScrollableHeight-$SourceScroll.VerticalOffset -lt 30}
  $script:transcript=$script:transcript.Substring(0,$v.update.offset)+$v.update.value
  $Raw.Text=if($transcript){$transcript}else{'等待录音原文'}
  if($followRaw){$SourceScroll.ScrollToEnd()}
 }
 if($null -ne $v.questions){
  $ids=@($v.questions | ForEach-Object {[string]$_.id})
  foreach($key in @($items.Keys)){
   if($key -notin $ids){$Questions.Children.Remove($items[$key].Parent);$items.Remove($key)}
  }
  foreach($q in $v.questions){
   $key=[string]$q.id
   if(!$items.ContainsKey($key)){
    $row=[Windows.Controls.StackPanel]::new()
    $row.Margin='0,0,0,18'
    $b=[Windows.Controls.Button]::new()
    $b.HorizontalAlignment='Right'
    $b.Style=$window.FindResource('Bubble')
    $b.Padding='15,11'
    $b.Tag=$key
    $b.Content=[Windows.Controls.TextBlock]::new()
    $b.Content.TextWrapping='Wrap'
    $b.Add_Click({param($sender,$evt) SendEvent 'select' $sender.Tag})
    $stamp=[Windows.Controls.TextBlock]::new()
    $stamp.Text=$q.stamp
    $stamp.FontSize=12
    $stamp.Foreground='#243C52'
    $stamp.HorizontalAlignment='Right'
    $stamp.Margin='0,5,6,0'
    [void]$row.Children.Add($b)
    [void]$row.Children.Add($stamp)
    [void]$Questions.Children.Add($row)
    $items[$key]=$b
   }
   $items[$key].Content.Text=$q.question
   [Windows.Automation.AutomationProperties]::SetName($items[$key],$q.question)
  }
  $Empty.Visibility=if(!$items.Count -and $ListScroll.Visibility -eq 'Visible'){'Visible'}else{'Collapsed'}
 }
 if($changed -or $null -ne $v.questions -or $selected -ne $v.selected){
  foreach($key in $items.Keys){
   $active=$key -eq [string]$v.selected
   $items[$key].Background=if($active){$v.theme.sel}else{'#98FFFFFF'}
   $items[$key].Content.Foreground=if($active){$accent}else{$v.theme.ink}
  }
  if(!$v.review -and $selected -ne $v.selected -and $v.selected){
   $ListScroll.UpdateLayout()
   $items[[string]$v.selected].Parent.BringIntoView()
  }
  $script:selected=$v.selected
 }
 $Live.Visibility=if($v.review){'Visible'}else{'Collapsed'}
 $LiveText.Text=if($v.newer){"回到最新 · $($v.newer)"}else{'回到最新'}
 [Windows.Automation.AutomationProperties]::SetName($Live,$LiveText.Text)
 $label=if($v.paused){'继续'}else{'暂停'}
 if($Pause.ToolTip -ne $label){
  $Pause.ToolTip=$label
  [Windows.Automation.AutomationProperties]::SetName($Pause,$label)
  $PauseIcon.Data=if($v.paused){'M0,0 L12,7 L0,14 Z'}else{'M0,0 H4 V13 H0 Z M8,0 H12 V13 H8 Z'}
 }
 $Status.Text=if($v.paused){'已暂停'}elseif($v.status -match '失败|无法|上限|超时|中断|未收到|已断开'){$v.status}elseif($v.status -match '展开 ima'){'未连接 ima'}else{''}
 $Retry.Visibility=if($v.retry -and !$v.paused){'Visible'}else{'Collapsed'}
 $SourceMark.Visibility=if($v.origin){'Visible'}else{'Collapsed'}
 if($Origin.Text -ne $v.origin){
  $Origin.Text=$v.origin
  $Mark.Data=if($v.origin -eq '知识库命中'){'M7,1 A6,6 0 1 1 6.99,1 M4,7 L6,9 L10,5'}else{'M7,1 Q8,6 13,7 Q8,8 7,13 Q6,8 1,7 Q6,6 7,1 Z'}
 }
 if($Question.Text -ne $v.question){$Question.Text=$v.question}
 $body=if($v.answer){$v.answer}elseif($v.retry){'回答生成失败'}elseif($v.question -and !$v.paused){'正在生成回答'}else{''}
 if($Answer.Text -ne $body){$Answer.Text=$body}
}
$buffer=[IO.MemoryStream]::new()
$bytes=New-Object byte[] 65536
$accept=$listener.GetContextAsync()
$nextRead=[datetime]::MinValue
$timer=[Windows.Threading.DispatcherTimer]::new()
$timer.Interval=[TimeSpan]::FromMilliseconds(35)
$timer.Add_Tick({
 try {
  if($accept.IsCompleted){
   $ctx=$accept.GetAwaiter().GetResult()
   $script:accept=$listener.GetContextAsync()
   if(!$ctx.Request.IsWebSocketRequest -or $ctx.Request.Headers['Origin'] -ne $env:MA_ORIGIN -or $socket){
    $ctx.Response.StatusCode=403;$ctx.Response.Close()
   }else{
    $script:socket=$ctx.AcceptWebSocketAsync([System.Management.Automation.Language.NullString]::Value).GetAwaiter().GetResult().WebSocket
    $script:items=@{}
    $script:followRaw=$true
    $script:selected=$null
    $script:transcript=''
    $Questions.Children.Clear()
    $Question.Text='';$Answer.Text='';$Raw.Text='等待录音原文'
    ShowTab $false
    $script:initialRead=$true
    [void]([Windows.Interop.WindowInteropHelper]::new($window)).EnsureHandle()
    $script:latestId=0
    $script:accent=''
    $mini.Show()
    SendEvent 'compact' ''
    [void][Capture]::RegisterHotKey($handle,1,16387,74)
   }
  }
  if(!$socket){return}
  if(!$receive){$script:receive=$socket.ReceiveAsync([ArraySegment[byte]]::new($bytes),[Threading.CancellationToken]::None)}
  if($receive.IsCompleted){
   $r=$receive.GetAwaiter().GetResult()
   $script:receive=$null
   if($r.MessageType -eq 'Close'){Disconnect;return}
   $buffer.Write($bytes,0,$r.Count)
   if($r.EndOfMessage){
    $priorCloud=$state.cloud
    $script:state=[Text.Encoding]::UTF8.GetString($buffer.ToArray())|ConvertFrom-Json
    $buffer.SetLength(0)
    if($priorCloud -and !$state.cloud){$script:last="";$script:initialRead=$true}
    Display $state
   }
  }
  if(!$state -or $state.cloud -or $state.paused -or [datetime]::Now -lt $nextRead){return}
  $script:nextRead=[datetime]::Now.AddMilliseconds(180)
  $win=FindCaption
  $kind='status'
  $value='请展开 ima 转写小窗，显示原文'
  if($win){
   try{$value=ReadCaption $win;$kind='transcript';if(!$value){$kind='status';$value='等待 ima 字幕'}}
   catch{$value='无法读取 ima 文字，请重新打开转写小窗'}
  }
  if($script:initialRead -and $kind -eq 'transcript'){$kind='snapshot'}
  $script:initialRead=$false
  if($value -ne $last){SendEvent $kind $value;$script:last=$value}
 }catch{
  [Console]::Error.WriteLine($_.Exception.Message+' '+$_.ScriptStackTrace)
  Disconnect
 }
})
$owner=[Diagnostics.Process]::GetProcessById([int]$env:MA_PARENT)
$ownerTimer=[Windows.Threading.DispatcherTimer]::new()
$ownerTimer.Interval=[TimeSpan]::FromSeconds(2)
$ownerTimer.Add_Tick({if($owner.HasExited){$window.Dispatcher.InvokeShutdown()}})
$ownerTimer.Start()
$timer.Start()
try{[Windows.Threading.Dispatcher]::Run()}finally{StopLens;$listener.Close()}
