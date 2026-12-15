using System;
using System.IO;
using System.Diagnostics;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using Microsoft.Web.WebView2.Core;
using Microsoft.Web.WebView2.Wpf;

partial class Kehua
{
    static DockPanel meetingPage;
    static WebView2 meetingWeb;
    static Process meetingService;
    static bool leavingMeeting;

    static Button MeetingButton()
    {
        var b=Btn("会议助手",OpenMeeting,true);
        b.VerticalAlignment=VerticalAlignment.Center;
        b.Height=34;
        b.Margin=new Thickness(3,0,5,0);
        b.ToolTip="会议助手";
        return b;
    }

    static void OpenMeetingFromWidget()
    {
        if(meetingPage==null)
        {
            detail=null;
            Open("日历",true);
            OpenMeeting();
        }
        else
        {
            if(large.WindowState==WindowState.Minimized)large.WindowState=WindowState.Normal;
            large.Activate();
            OpenMeeting();
        }
    }

    static async void OpenMeeting()
    {
        if(meetingPage!=null)
        {
            meetingPage.Visibility=Visibility.Visible;
            CalendarHost.Visibility=Visibility.Collapsed;
            if(meetingWeb!=null && meetingWeb.CoreWebView2!=null)await ApplyMeetingAppearance();
            return;
        }
        var page=new DockPanel { Background=C(Wash), Margin=CalendarHost.Margin };
        meetingPage=page;
        var host=(ModalHost)large.Content;
        host.Children.Insert(1,page);
        CalendarHost.Visibility=Visibility.Collapsed;
        if(Notebook)BindPage(page);
        var nav=Row();
        nav.Margin=new Thickness(18,6,18,8);
        Add(nav,Btn("‹　返回日历",async ()=>await LeaveMeeting()));
        Add(nav,T("会议助手",20,Ink,true)).Margin=new Thickness(14,0,0,0);
        DockTo(page,nav,Dock.Top);
        var loading=Add(page,T("正在打开会议助手…",15,Mut));
        try
        {
            var path=Path.Combine(AppDomain.CurrentDomain.BaseDirectory,"MeetingDesk","MeetingDesk.exe");
            var info=new ProcessStartInfo(path,"--embedded"){WorkingDirectory=Path.GetDirectoryName(path),
                UseShellExecute=false,CreateNoWindow=true,RedirectStandardInput=true,RedirectStandardOutput=true};
            var process=meetingService=Process.Start(info);
            string prefix=await process.StandardOutput.ReadLineAsync();
            if(meetingPage!=page)return;
            if(String.IsNullOrEmpty(prefix))throw new InvalidOperationException("会议服务未启动。请先关闭独立运行的会议助手，再重新进入。");
            var web=meetingWeb=new WebView2();
            page.Children.Remove(loading);
            Add(page,web);
            string data=Environment.GetEnvironmentVariable("MEETING_HOME") ?? Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"MeetingDesk","Data");
            string profile=Path.Combine(data,"WebView");
            var env=await CoreWebView2Environment.CreateAsync(null,profile);
            if(meetingPage!=page)return;
            await web.EnsureCoreWebView2Async(env);
            if(meetingPage!=page)return;
            var core=web.CoreWebView2;
            core.Settings.AreDevToolsEnabled=false;
            core.Settings.AreDefaultContextMenusEnabled=false;
            core.PermissionRequested+=(o,e)=>e.State=CoreWebView2PermissionState.Deny;
            core.NewWindowRequested+=(o,e)=>e.Handled=true;
            core.NavigationStarting+=(o,e)=>e.Cancel=!e.Uri.StartsWith(prefix,StringComparison.Ordinal);
            core.WebMessageReceived+=(o,e)=>{
                string cmd=e.TryGetWebMessageAsString();
                if(cmd=="compact")large.WindowState=WindowState.Minimized;
                if(cmd=="restore"){large.WindowState=WindowState.Normal;large.Activate();}
            };
            core.NavigationCompleted+=async (o,e)=>{
                if(meetingPage!=page)return;
                if(!e.IsSuccess){Warn("会议页面加载失败。"+e.WebErrorStatus);return;}
                await ApplyMeetingAppearance();
                string title=await core.ExecuteScriptAsync("document.querySelector('main h1')?.textContent");
                if(meetingPage==page && title!="null")System.Windows.Automation.AutomationProperties.SetName(web,
                    "会议页面 · "+new System.Web.Script.Serialization.JavaScriptSerializer().Deserialize<string>(title));
            };
            if(meetingPage==page)core.Navigate(prefix+"#/records");
        }
        catch(Exception ex)
        {
            if(meetingPage==page){CloseMeetingPage();Warn("会议助手打开失败。"+ex.Message);}
        }
    }

    static Task ApplyMeetingAppearance()
    {
        Func<string,string> hex=role=>"#"+((SolidColorBrush)C(role)).Color.ToString().Substring(3);
        string css=":root,.salesUI,.salesUI aside{--side:"+hex(Wash)+"!important;--base:"+hex(Soft)+"!important;--ink:"+hex(Ink)+"!important;--text:"+hex(Ink)+"!important;--fg:"+hex(On)+"!important;--accent:"+hex(TextAccent)+"!important;--btn:"+hex(A)+"!important;--end:"+hex(A)+"!important;--sel:"+hex(Soft)+"!important;--row:"+hex(Wash)+"!important;--hint:"+hex(Mut)+"!important;--muted:"+hex(Mut)+"!important;--mark:"+hex(A)+"!important}body,button,input,select,textarea{font-family:Microsoft YaHei,sans-serif!important}.salesUI main,.salesUI dialog{background:"+hex(White)+";color:"+hex(Ink)+"}.salesUI footer button[aria-expanded]{display:none}";
        using(var reader=new StreamReader(typeof(Kehua).Assembly.GetManifestResourceStream("MeetingTheme.css")))
            css+=reader.ReadToEnd();
        string[] starts={"scale(.985)","translateY(8px)","translateY(7px) scale(.97)","translateX(9px)"};
        css+=":root{--entry:"+starts[StyleIndex]+";--duration:"+(Motion?Pace:0)+"ms;--mid:"+(Playful?"scale(1.018)":"none")+";--paper:"+hex(White)+";--edge:"+hex(Hair)+"}";
        meetingWeb.DefaultBackgroundColor=System.Drawing.ColorTranslator.FromHtml(hex(Wash));
        string value=new System.Web.Script.Serialization.JavaScriptSerializer().Serialize(css);
        return meetingWeb.CoreWebView2.ExecuteScriptAsync("(()=>{let s=document.getElementById('kehua-style');if(!s){s=document.createElement('style');s.id='kehua-style';document.head.append(s)}s.textContent="+value+"})()");
    }

    static async Task<bool> LeaveMeeting()
    {
        if(leavingMeeting)return false;
        leavingMeeting=true;
        try{
            var core=meetingWeb==null?null:meetingWeb.CoreWebView2;
            if(core!=null){
                await core.ExecuteScriptAsync("void window.finishMeeting?.()");
                for(int i=0;i<100 && await core.ExecuteScriptAsync("!!window.finishing")=="true";i++)await Task.Delay(100);
                if(await core.ExecuteScriptAsync("!!(window.finishing||window.saveFailed)")=="true"){
                    Warn("会议原文仍待保存，请在会议页确认保存后再返回。");return false;
                }
            }
            CloseMeetingPage();return true;
        }catch(Exception ex){Warn("退出会议页失败。"+ex.Message);return false;}
        finally{leavingMeeting=false;}
    }

    static void CloseMeetingPage()
    {
        if(meetingPage==null)return;
        ((ModalHost)large.Content).Children.Remove(meetingPage);
        meetingPage=null;
        if(meetingWeb!=null){meetingWeb.Dispose();meetingWeb=null;}
        if(meetingService!=null){meetingService.StandardInput.Close();meetingService.Dispose();meetingService=null;}
        CalendarHost.Visibility=Visibility.Visible;
    }
}
