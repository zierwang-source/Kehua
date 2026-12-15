$window.ShowActivated=$false
$window.ShowInTaskbar=$false
$mini=[Windows.Markup.XamlReader]::Parse(@'
<Window xmlns="http://schemas.microsoft.com/winfx/2006/xaml/presentation" Title="展开会议助手" WindowStyle="None" ResizeMode="NoResize" Width="60" Height="60" ShowActivated="False" ShowInTaskbar="False" Topmost="True" AllowsTransparency="True" Background="Transparent" FontFamily="Microsoft YaHei">
 <Border Name="Orb" Margin="2" CornerRadius="28" BorderBrush="#EDFFFFFF" BorderThickness="1.5" Cursor="Hand" ToolTip="点击展开，拖动移动，右键打开主窗口">
 <Grid><Path Name="Signal" HorizontalAlignment="Center" VerticalAlignment="Center" Stroke="#192D49" StrokeThickness="3" StrokeStartLineCap="Round" StrokeEndLineCap="Round" Data="M1,10 V15 M7,6 V19 M13,1 V24 M19,5 V20 M25,10 V15"/><Ellipse Name="Dot" Width="10" Height="10" HorizontalAlignment="Right" VerticalAlignment="Top" Fill="#145AD2" Stroke="White"/></Grid>
 </Border>
</Window>
'@)
$mini.Left=[Windows.SystemParameters]::WorkArea.Left+20
$mini.Top=[Windows.SystemParameters]::WorkArea.Top+20
$mini.Add_Closing({$_.Cancel=$true;SendEvent 'restore' ''})
function ExpandPanel {
 $area=[Windows.SystemParameters]::WorkArea
 $window.Left=[Math]::Max($area.Left,[Math]::Min($mini.Left,$area.Right-$window.Width))
 $window.Top=[Math]::Max($area.Top,[Math]::Min($mini.Top,$area.Bottom-$window.Height))
 $mini.Hide()
 $window.Show()
}
$mini.Add_MouseLeftButtonDown({$script:point=$_.GetPosition($mini);[void]$mini.CaptureMouse()})
$mini.Add_MouseMove({
 if($point -and $_.LeftButton -eq 'Pressed'){
  $pos=$_.GetPosition($mini)
  if([Math]::Abs($pos.X-$point.X)+[Math]::Abs($pos.Y-$point.Y) -gt 5){
   $script:point=$null;$mini.ReleaseMouseCapture();$mini.DragMove()
  }
 }
})
$mini.Add_MouseLeftButtonUp({$mini.ReleaseMouseCapture();if($point){$script:point=$null;ExpandPanel}})
$mini.Add_MouseRightButtonUp({SendEvent 'restore' ''})
$window.FindName('Fold').Add_Click({$window.Hide();$mini.Show();SendEvent 'compact' ''})
$window.FindName('Restore').Add_Click({SendEvent 'restore' ''})
function SyncTheme($v){
 $script:accent=$v.theme.accent
 $mini.FindName('Signal').Stroke=$accent
 $brush=[Windows.Media.LinearGradientBrush]::new()
 $brush.StartPoint='0,0';$brush.EndPoint='.6,1'
 $brush.GradientStops.Add([Windows.Media.GradientStop]::new('#FAFFFFFF',0))
 $brush.GradientStops.Add([Windows.Media.GradientStop]::new(('#CF'+$v.theme.sel.Substring(1)),.65))
 $brush.GradientStops.Add([Windows.Media.GradientStop]::new('#F2FFFFFF',1))
 $mini.FindName('Orb').Background=$brush
 $Origin.Foreground=$accent
 ShowTab ($SourceScroll.Visibility -eq "Visible")
 $Mark.Stroke=$accent
 $Question.Foreground=$Answer.Foreground=$Raw.Foreground=$v.theme.ink
 $Slider.Background=$v.theme.sel
}
