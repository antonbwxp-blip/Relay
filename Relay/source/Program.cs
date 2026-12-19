using System;
using System.IO;
using System.Reflection;
using System.Threading;
using System.Linq;
using System.Collections.Generic;
using System.Windows;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Controls;
using System.Windows.Markup;
using System.Windows.Threading;
using Forms=System.Windows.Forms;
using Drawing=System.Drawing;

[assembly:AssemblyTitle("Relay for ChatGPT")]
[assembly:AssemblyDescription("Local task and usage monitor for Windows")]
[assembly:AssemblyVersion("2.3.0.0")]
[assembly:AssemblyFileVersion("2.3.0.0")]

namespace Relay {
internal sealed class Panel {
    readonly Watcher watch;
    Desk desk;
    readonly Sharing share=new Sharing();
    bool dark;
    readonly Chime chime=new Chime();
    IntPtr target;
    long tick,lastPush;
    string alert="",lastSent="";
    bool wasStopped;
    void Theme(){
        dark=Desktop.Dark(watch.Plan.Theme);
        Look.Theme(w,watch.Plan.Theme);
        if(desk!=null)Look.Theme(desk.W,watch.Plan.Theme);
        feedKey="";Paint(watch.Screen);
    }
    void PlannerWindow(){
        if(desk==null){
            desk=new Desk(watch,share,Theme);
            desk.W.Topmost=w.Topmost;
            desk.W.Closed+=(s,e)=>{desk=null;};
            desk.W.Show();
        }
        if(desk.W.WindowState==WindowState.Minimized)desk.W.WindowState=WindowState.Normal;
        desk.W.Activate();
    }
    void Sync(View v){
        tick++;
        if(tick%5==1){
            if(Desktop.Dark(watch.Plan.Theme)!=dark)Theme();
            if(watch.Plan.Dock&&w.IsVisible)target=Desktop.Target();
        }
        if(!watch.Pause&&v.Online){
            if(chime.Feedback(v))Chime.Play(true,watch.Plan.Volume(true));
            if(Interlocked.Exchange(ref watch.Finished,0)>0){
                Chime.Play(false,watch.Plan.Volume(false));
                tray.ShowBalloonTip(3500,"Relay","Task finished",Forms.ToolTipIcon.None);
            }
        }
        if(watch.Plan.Dock&&w.IsVisible)Desktop.Dock(w,target);
        bool proposal=share.Draft!=null;
        share.Sync(v,watch.Plan);
        if(!proposal&&share.Draft!=null)tray.ShowBalloonTip(6000,"Relay","Review the proposed plan in Planner.",Forms.ToolTipIcon.Info);
        if(desk!=null&&(v!=prior||proposal!=(share.Draft!=null)||tick%5==0))desk.Refresh(v);
        if(watch.Plan.Ended&&!wasStopped){tray.ShowBalloonTip(6000,"Relay","Overnight actions are on hold. Your report is ready.",Forms.ToolTipIcon.Info);watch.Kick();}
        wasStopped=watch.Plan.Ended;
        if(!v.Online)return;
        string key=String.Join(",",v.Chats.Where(x=>x.Needs).Select(x=>x.Id+x.Status).OrderBy(x=>x));
        if(key==""){alert=lastSent="";return;}
        if(v.Checked+20<J.Now)return;
        if(key!=alert){alert=key;tray.ShowBalloonTip(5500,"Relay","A desktop task needs your attention.",Forms.ToolTipIcon.Info);}
        var topic=watch.Plan.Topic;
        if(topic!=""&&lastSent!=key&&J.Now-lastPush>=300){
            lastSent=key;
            lastPush=J.Now;
            System.Threading.Tasks.Task.Run(()=>{if(watch.Plan.Topic==topic&&!Desktop.Push(topic,false))watch.Events.Enqueue("Phone alert failed. Check Connect.");});
        }
    }
    readonly Window w;
    readonly Forms.NotifyIcon tray=new Forms.NotifyIcon();
    readonly DispatcherTimer timer=new DispatcherTimer();
    readonly List<string> history=new List<string>();
    bool compact,help,insights;
    string feedKey="";
    View prior;
    T Get<T>(string name) where T:class{return (T)w.FindName(name);}
    Button B(string name){return Get<Button>(name);}
    TextBlock T(string name){return Get<TextBlock>(name);}
    static SolidColorBrush Color(string s){return (SolidColorBrush)new BrushConverter().ConvertFromString(s);}
    void Visible(string name,bool show){Get<FrameworkElement>(name).Visibility=show?Visibility.Visible:Visibility.Collapsed;}
    void Fold(){
        compact=!compact;Visible("Hero",!compact);w.Width=compact?320:402;Visible("Expanded",!compact);Visible("UsageBox",!compact&&!insights);watch.InsightsOpen=insights&&!compact;
        T("Tag").Text=compact?Small(watch.Screen):"for ChatGPT";
        B("Fold").Content=compact?"\uE70D":"\uE70E";B("Fold").ToolTip=compact?"Full view":"Compact view";Fit();
    }
    string Small(View v){int left=Planner.Left(v.Usage);return watch.Pause?"Paused":watch.Plan.Ended?"Hold":v.Needs>0?"Review":left<0?"Offline":left+"% left";}
    void Fit(){
        var r=SystemParameters.WorkArea;
        Get<ScrollViewer>("AllScroll").MaxHeight=Math.Max(120,r.Height-18);
        double height=Math.Max(65,r.Height-500);
        Get<ScrollViewer>("FeedScroll").MaxHeight=Math.Min(156,height);
        Get<ScrollViewer>("HelpScroll").MaxHeight=Math.Max(90,Math.Min(r.Height-315,365));
        Get<ScrollViewer>("StatsScroll").MaxHeight=Math.Max(120,Math.Min(r.Height-305,495));
        w.UpdateLayout();
        if(!watch.Plan.Dock&&w.IsVisible && w.Top+w.ActualHeight>r.Bottom && w.Top>=r.Top && w.Top<=r.Bottom)w.Top=Math.Max(r.Top,r.Bottom-w.ActualHeight-5);
    }
    internal Panel(){
        #if TEST
        watch=new Watcher();
#else
        watch=new Watcher(new Planner(Path.Combine(Planner.Root,"planner-v2.json")));
#endif
        w=Look.Load("Panel.xaml",watch.Plan.Theme);dark=Desktop.Dark(watch.Plan.Theme);
        B("Plan").Click+=(s,e)=>PlannerWindow();
        Get<Grid>("Drag").MouseLeftButtonDown+=(s,e)=>{if(e.ClickCount==2)Fold();else if(e.LeftButton==MouseButtonState.Pressed){var x=w.Left;var y=w.Top;w.DragMove();if(watch.Plan.Dock&&(Math.Abs(x-w.Left)>4||Math.Abs(y-w.Top)>4))watch.Plan.Dock=false;}};
        B("Pin").Click+=(s,e)=>{w.Topmost=!w.Topmost;if(w.Topmost)B("Pin").SetResourceReference(Button.BackgroundProperty,"ink5");else B("Pin").Background=Brushes.Transparent;B("Pin").ToolTip=w.Topmost?"Unpin":"Keep on top";};
        B("Fold").Click+=(s,e)=>Fold();
        B("HideBtn").Click+=(s,e)=>w.Hide();
        B("Quit").Click+=(s,e)=>w.Hide();B("Quit").ToolTip="Keep running in tray";
        B("Pause").Click+=(s,e)=>Pause();
        B("Refresh").Click+=(s,e)=>{watch.Retry=true;watch.Kick();T("CheckedAt").Text="Checking...";};
        B("Reconnect").Click+=(s,e)=>{if(watch.Pause){T("Debug").Text="Resume monitoring first.";return;}watch.Reconnect=true;watch.Retry=true;watch.Kick();T("Debug").Text="Reconnecting...";};
        B("CopyStatus").Click+=(s,e)=>{try{Clipboard.SetText(Diagnostic(prior??watch.Screen));B("CopyStatus").Content="Copied";}catch{B("CopyStatus").Content="Try again";}};
        B("Info").Click+=(s,e)=>Navigate(!help,false);
        B("Learn").Click+=(s,e)=>Navigate(false,!insights);
        B("Prev").Click+=(s,e)=>Change(-1);
        B("Next").Click+=(s,e)=>Change(1);
        B("Copy").Click+=(s,e)=>{
            if(T("Hint").Text=="")return;
            try{Clipboard.SetText(T("Hint").Text);B("Copy").Content="Copied";}
            catch{B("Copy").Content="Clipboard busy. Try again";}
        };
        Get<CheckBox>("Away").IsChecked=watch.Approvals;
        Get<CheckBox>("Away").Click+=(s,e)=>{watch.Approvals=Get<CheckBox>("Away").IsChecked==true;watch.Plan.Away=watch.Approvals;watch.Kick();};
        w.KeyDown+=(s,e)=>{if(e.Key==Key.Escape){if(help||insights)Navigate(false,false);else w.Hide();}};
        w.Closed+=(s,e)=>{timer.Stop();watch.Stop();if(share.On)share.Clear();if(desk!=null)desk.W.Close();tray.Visible=false;tray.Dispose();};
        w.SizeChanged+=(s,e)=>{if(w.IsVisible)Fit();};
        Fit();
    }
    void Navigate(bool guide,bool stats){
        help=guide;insights=stats;watch.InsightsOpen=stats&&!compact;
        Visible("Main",!guide&&!stats);Visible("Help",guide);Visible("Insights",stats);Visible("UsageBox",!compact&&!stats);
        B("Info").Content=guide?"Back":"Help";
        if(!stats)watch.Selected="";
        Get<ScrollViewer>("StatsScroll").ScrollToTop();Paint(prior??watch.Screen);Fit();watch.Kick();
    }
    void Change(int direction){
        if(prior==null||prior.Insights.Count<2)return;
        int n=prior.Insights.Count,i=Math.Max(0,prior.Insights.FindIndex(x=>x.Id==watch.Selected));
        watch.Selected=prior.Insights[(i+direction+n)%n].Id;
        Get<ScrollViewer>("StatsScroll").ScrollToTop();PaintStats(prior);watch.Kick();
    }
    void PaintStats(View v){
        int tips=v.Insights.Count(x=>x.Severity>0);
        B("Learn").Content=insights?"Back to monitor":tips==0?"Usage insights":"Usage insights   "+tips;
        if(!insights)return;
        int n=v.Insights.Count,i=Math.Max(0,v.Insights.FindIndex(x=>x.Id==watch.Selected));
        Finding f=n==0?null:v.Insights[i];
        T("Page").Text=n==0?"":(i+1)+" / "+n;
        Visible("Prev",n>1);Visible("Next",n>1);
        T("Chat").Text=n==0?"No usage data yet":f.Name;
        T("Chat").ToolTip=T("Chat").Text;
        T("Scope").Text=n==0?"Open a recent local Work or Codex task.":f.Detail().Trim(' ','/');
        Counts c=f==null?null:f.Tokens;
        Visible("Measured",c!=null);
        if(c!=null){
            T("Total").Text=Finding.Amount(c.Total);
            long[] parts={c.Cache<0?c.Input:c.Fresh,Math.Max(0,c.Cache),c.Output};
            for(int k=0;k<3;k++)Get<Grid>("Mix").ColumnDefinitions[k].Width=new GridLength((double)parts[k]/c.Total,GridUnitType.Star);
            T("NewLabel").Text=c.Cache<0?"All input":"New input";
            T("Fresh").Text=Finding.Amount(parts[0]);T("Cached").Text=Finding.Amount(c.Cache);T("Generated").Text=Finding.Amount(c.Output);
            Visible("Reason",c.Reason>=0);T("Reason").Text="Output includes "+Finding.Amount(c.Reason)+" reasoning tokens.";
        }
        TurnLoad biggest=f==null?null:f.Largest();
        Visible("Largest",biggest!=null);
        T("Big").Text=biggest==null?"":"Largest measured request   /   "+Finding.Amount(biggest.Count.Total)+" tokens";
        T("Snippet").Text=biggest==null?"":(biggest.Time>0?J.When(biggest.Time)+"   ":"")+(biggest.Label==""?"Request text unavailable":biggest.Label+(biggest.Chars>90?"...":""));
        T("Diagnose").Text=f==null?"Waiting for a reading":f.Heading;
        T("Why").Text=f==null?"Relay uses available token counts and tool activity to help you refine your next prompt.":f.Explanation;
        if(T("Hint").Text!=(f==null?"":f.Prompt))B("Copy").Content="Copy suggestion";
        T("Hint").Text=f==null?"":f.Prompt;Visible("Suggestion",T("Hint").Text!="");
        T("MeasureNote").Text=(f!=null&&f.Partial?"Only part of the chat was available for request analysis. ":"")+"Up to 8 recently updated chats, ranked by total tokens. Tokens indicate activity. Actual compute and plan usage can differ.";
    }
    void Pause(){
        watch.Pause=!watch.Pause;B("Pause").Content=watch.Pause?"Resume":"Pause";
        B("Refresh").IsEnabled=!watch.Pause;
        if(watch.Pause&&share.On)share.Clear();if(watch.Pause)watch.Screen=new View{State="Monitoring paused",Sub="Resume to check usage and tasks.",Mode="Paused",Permission="All automatic actions are paused."};
        watch.Kick();Paint(watch.Screen);
    }
    void Bring(){w.ShowActivated=true;w.Show();w.Activate();Fit();}
#if TEST
    internal void TestPanel(Application app){
        tray.Icon=Drawing.Icon.ExtractAssociatedIcon(Assembly.GetExecutingAssembly().Location);
        tray.Visible=true;
        w.Show();
        Paint(watch.Screen);
        View sampleReview=new View{Shared=true,Online=true,Mode="Shared session",State="Review needed",Needs=1,Feed=1,Subscriptions=1};
        sampleReview.Rows.Add(new Row{Id="019abcd1-12a4-7890-9345-000000000002",Name="Private title",Detail="Network request needs your review",Action="Open"});
        Paint(sampleReview);string report=Diagnostic(sampleReview);
        if(report.Contains("Private title")||report.Contains("019abcd1")||!report.Contains("Network request"))throw new Exception("Diagnostic privacy");
        Paint(watch.Screen);
        double full=w.ActualHeight;
        Fold();if(w.ActualHeight>=full)throw new Exception("Compact view did not resize");
        Fold();B("Info").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        if(!Get<StackPanel>("Help").IsVisible)throw new Exception("Help did not appear");
        B("Info").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        View sample=new View();sample.Insights.Add(SampleFinding());sample.Insights.Add(new Finding{Id="b",Name="Compare"});
        Paint(sample);B("Learn").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        if(!insights || T("Total").Text!="137,200" || T("Fresh").Text!="35,200" || T("Hint").Text=="")throw new Exception("Usage breakdown failed");
        Change(1);if(T("Chat").Text!="Compare")throw new Exception("Next chat failed");
        Change(-1);if(T("Chat").Text!="Audio editor")throw new Exception("Previous chat failed");
        Navigate(false,false);
        B("HideBtn").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        if(w.IsVisible||!tray.Visible)throw new Exception("Tray failed");
        Bring();if(!w.IsVisible)throw new Exception("Restore failed");
        PlannerWindow();
        var tabs=(TabControl)desk.W.FindName("Tabs");
        for(int i=0;i<4;i++){tabs.SelectedIndex=i;desk.W.UpdateLayout();}
        ((TextBox)desk.W.FindName("Input")).Text="Fix an app bug";
        ((Button)desk.W.FindName("Optimize")).RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        if(!((TextBox)desk.W.FindName("Output")).Text.Contains("component"))throw new Exception("Coach preview failed");
        watch.Plan.Theme=2;Theme();w.UpdateLayout();desk.W.UpdateLayout();
        desk.W.Close();
        Console.WriteLine("PASS: planner, report, coach editing, integrations and dark mode");
        Pause();if(!watch.Pause)throw new Exception("Pause failed");
        w.Close(); Console.WriteLine("PASS: usage insights and navigation, compact view, help, tray hide and restore, pause, exit");
    }
#endif
    internal void Run(Application app,bool trayOnly){
        if(!watch.Plan.StartupSet&&!watch.Plan.SaveError){
            try{Desktop.Auto=true;watch.Plan.StartupSet=true;}
            catch{Log("Startup unavailable. See Connect.");}
        }
        tray.Icon=Drawing.Icon.ExtractAssociatedIcon(Assembly.GetExecutingAssembly().Location);
        tray.Text="Relay for ChatGPT";
        var menu=new Forms.ContextMenuStrip();
        menu.Items.Add("Planner and report",null,(s,e)=>PlannerWindow());menu.Items.Add("Show Relay",null,(s,e)=>Bring());menu.Items.Add("Pause / resume",null,(s,e)=>Pause());
        menu.Items.Add("Exit Relay",null,(s,e)=>w.Close());tray.ContextMenuStrip=menu;
        tray.MouseClick+=(s,e)=>{if(e.Button==Forms.MouseButtons.Left)Bring();};tray.BalloonTipClicked+=(s,e)=>Bring();
        tray.Visible=true;
        timer.Interval=TimeSpan.FromSeconds(1);timer.Tick+=(s,e)=>{
            string line;
            while(watch.Events.TryDequeue(out line)){
                Log(line);
                if(!w.IsVisible&&(line.Contains("pause found")||line.Contains("Check ChatGPT")||line.Contains("for you")||line.Contains("Queued.")))tray.ShowBalloonTip(5000,"Relay",line,Forms.ToolTipIcon.Info);
            }
            var v=watch.Screen;
            Sync(v);
            if(v!=prior || v.Rows.Any(x=>x.Due>0))Paint(v);
        };
        timer.Start();Paint(watch.Screen);watch.Launch();
        app.MainWindow=w;
        if(!trayOnly)w.Show();
        app.Run();
    }
    void MeterView(int n,Meter meter){
        T("Label"+n).Text=meter==null?(n==1?"5 hour":"Weekly"):meter.Label;
        T("Left"+n).Text=meter==null?"N/A":(100-meter.Used)+"% left";
        T("Reset"+n).Text=meter==null?"No reading":meter.Reset>0?"Resets "+J.When(meter.Reset):"No reset time";
        var bar=Get<Border>("Bar"+n);bar.Width=meter==null?0:(100-meter.Used)*1.56;
        bar.Background=Color(meter!=null&&meter.Used>89?"#FFCA8A":"#7FE5BE");
    }
    static TextBlock Label(string s,int size,bool bold,string color){
        var t=new TextBlock{Text=s,FontSize=size,FontWeight=bold?FontWeights.SemiBold:FontWeights.Normal,TextTrimming=TextTrimming.CharacterEllipsis,ToolTip=s};
        t.SetResourceReference(TextBlock.ForegroundProperty,color=="#405957"?"ink23":color=="#1B3437"?"ink24":"ink26");return t;
    }
    void Log(string s){
        history.Insert(0,DateTime.Now.ToString("HH:mm")+"    "+s);
        if(history.Count>3)history.RemoveAt(3);Activity();
    }
    void Activity(){
        var a=Get<StackPanel>("Activity");a.Children.Clear();
        foreach(string line in history.Count==0?new[]{"New events will appear here."}:history.ToArray()){
            var item=Label(line,12,false,"#405957");item.Margin=new Thickness(0,2,0,4);a.Children.Add(item);
        }
    }
    internal string Diagnostic(View v){
        return "Relay 2.3   /   "+v.Mode+"   /   "+v.State+"\n"+
            "Desktop chats "+v.Chats.Count+"   •   filtered "+v.Excluded+"   •   active "+v.Active+"\n"+
            "Live subscriptions "+v.Subscriptions+"   •   requests "+v.Feed+"\n"+
            "Away approvals "+(watch.Approvals?"on":"off")+"   •   delay "+watch.Plan.Delay+"s\n"+
            "Waiting for usage "+v.Waiting+"   •   review "+v.Needs+"\n"+
            "Last finish   "+watch.LastFinish+"   /   Volume "+watch.Plan.Volume(false)+"%\n"+
            "Last review   "+(v.LastReview==""?"None this session":v.LastReview)+"\n"+
            (v.Online?(v.Shared?"Shared service connected.":"Local only. Live approvals unavailable."):v.Sub)+
            String.Concat(v.Rows.Where(r=>r.Action=="Open").Take(5).Select(r=>"\n• "+r.Detail));
    }
    void Paint(View v){
        T("Debug").Text=Diagnostic(v);
        prior=v;PaintStats(v);
        T("Tag").Text=compact?Small(v):"for ChatGPT";
        T("Counts").Text=v.Online?v.Active+" active   /   "+v.Waiting+" waiting   /   "+v.Needs+" for review\n"+v.Forecast:"";
        Visible("Counts",v.Online);
        T("State").Text=v.State;T("Sub").Text=v.Sub;T("Mode").Text=v.Mode.ToUpperInvariant();
        T("CheckedAt").Text=v.Checked>0?"Checked "+J.Epoch.AddSeconds(v.Checked).ToLocalTime().ToString("HH:mm:ss"):"";
        T("Policy").Text=watch.Approvals?v.Permission:"Automatic checks are off.";
        bool enabled=v.Online&&v.Shared&&!watch.Pause;
        var box=Get<CheckBox>("Away");box.Opacity=enabled?1:0.55;
        box.ToolTip=enabled?"Approve only verified, read-only commands after two idle minutes":"Preference for verified shared sessions";
        Get<System.Windows.Shapes.Ellipse>("Beacon").Fill=Color(!v.Online?"#F2C686":v.Usage==null||v.Usage.Blocked?"#FFD395":"#83EDC8");
        MeterView(1,v.Usage==null?null:v.Usage.First);MeterView(2,v.Usage==null?null:v.Usage.Second);
        T("Tasks").Text="TASKS"+(v.Rows.Count>0?"    "+v.Rows.Count:"");
        string key=String.Join("|",v.Rows.Select(x=>x.Id+x.Turn+x.Name+x.Detail+x.Action+(x.Due>J.Now?J.TimeLeft(x.Due):"")))+v.Mode;
        if(key!=feedKey || feedKey==""){
            feedKey=key;var host=Get<StackPanel>("Feed");host.Children.Clear();
            if(v.Rows.Count==0){
                var empty=new StackPanel{Margin=new Thickness(1,7,0,9)};
                empty.Children.Add(Label(v.Online?"No pending tasks":"No live task data",14,true,"#1B3437"));
                var note=Label(v.Online?"Usage pauses will appear here.":"Waiting for the desktop connection.",12,false,"#5C6D6B");
                note.Margin=new Thickness(0,3,0,0);empty.Children.Add(note);host.Children.Add(empty);
            }
            foreach(Row row in v.Rows.OrderBy(x=>x.Action=="Watch"?1:0)){
                var grid=new Grid{Margin=new Thickness(1,7,0,8)};
                var content=new StackPanel{Margin=new Thickness(0,0,row.Action==""?0:65,0)};
                if(J.Id(row.Id)){string id=row.Id;content.Cursor=Cursors.Hand;content.ToolTip="Open the local conversation";content.MouseLeftButtonUp+=(s,e)=>Desktop.Open(id);}
                content.Children.Add(Label(row.Name,14,true,"#1B3437"));
                string detail=row.Detail+(row.Due>J.Now?"  ·  "+J.TimeLeft(row.Due):"");
                var note=Label(detail,12,false,"#536D68");note.TextWrapping=TextWrapping.Wrap;note.Margin=new Thickness(0,3,0,0);
                content.Children.Add(note);grid.Children.Add(content);
                if(row.Action!=""){
                    var b=new Button{Content=row.Action,Foreground=Color("#006251"),Background=Color("#E8F3EB"),FontSize=12,VerticalAlignment=VerticalAlignment.Center,HorizontalAlignment=HorizontalAlignment.Right};
                    Row captured=row.Copy();
                    b.Click+=(s,e)=>{if(captured.Action=="Open"){Desktop.Open(captured.Id);return;}watch.Commands.Enqueue(captured);watch.Kick();b.IsEnabled=false;};
                    grid.Children.Add(b);
                }
                host.Children.Add(grid);
            }
        }
        Activity();
        if(tray.Visible)tray.Text="Relay | "+v.State;
    }
#if TEST
    internal static Finding SampleFinding(){
        var f=new Finding{Id="a",Name="Audio editor",Source="Recorded tokens",Tokens=new Counts{Input=127800,Cache=92600,Output=9400,Reason=4200}};
        f.Turns.Add(new TurnLoad{Time=J.Now-4620,Label="Add automatic EQ to the recording window.",Count=new Counts{Input=49500,Cache=11000,Output=3900,Reason=1900},Steps=12});
        f.Explain();return f;
    }
    internal void Sample(string path,bool demo,bool stats){
        View v=new View{Online=true,Shared=true,Mode=demo?"Demo   /   Shared session":"Local session",State=demo?"1 task waiting":"Watching for pauses",Sub=demo?"Relay checks usage again before resuming.":"Watching new usage stops in local chats.",Permission=demo?"Ready after 2 minutes away.":"No shared approval feed. Use ChatGPT review.",Checked=J.Now};
        v.Usage=new Quota{First=new Meter{Used=demo?100:24,Minutes=300,Reset=J.Now+2430},Second=new Meter{Used=32,Minutes=10080,Reset=J.Now+221400},Blocked=demo};
        if(demo)v.Rows.Add(new Row{Name="Audio editor",Detail="Reset at "+J.When(J.Now+2430),Due=J.Now+2430,Action="Skip"});
        Log("Connected through the local Codex tools.");if(demo)Log("Usage pause found. Waiting for capacity.");
        if(stats){v.Insights.Add(SampleFinding());v.Insights.Add(new Finding{Id="b",Name="Another task"});}
        Paint(v);if(stats)Navigate(false,true);
        var root=Get<StackPanel>("Base");
        root.Measure(new Size(400,Double.PositiveInfinity));int h=(int)Math.Ceiling(root.DesiredSize.Height);root.Arrange(new Rect(0,0,400,h));root.UpdateLayout();
        var bitmap=new RenderTargetBitmap(800,2*h,192,192,PixelFormats.Pbgra32);
        bitmap.Render(root);var png=new PngBitmapEncoder();png.Frames.Add(BitmapFrame.Create(bitmap));using(var stream=File.Create(path))png.Save(stream);
    }
#endif
}
internal class Program {
    [STAThread]static int Main(string[] args){
#if TEST
        if(args.Length==1&&args[0]=="--self-test")return Checks.Run();
        if(args.Length==3&&args[0]=="--catalog"){
            Desktop.Catalog(args[1],args[2]);return 0;
        }
        if(args.Length==2&&args[0]=="--protocol"){
            using(var rpc=Rpc.Open(args[1],false)){
                if(rpc.Call("account/read",new{refreshToken=false}).M("account")!=null)throw new Exception("Expected an empty profile");
                var rows=rpc.Call("thread/list",new{archived=false,currentAccountOnly=true,sortKey="updated_at",limit=32});
                if(rows.A("data")==null)throw new Exception("No thread list");
                Console.WriteLine("PASS: actual Codex stdio and thread list in blank profile");
            }
            return 0;
        }
        if(args.Length==1&&args[0]=="--probe")return Checks.Probe();
        if(args.Length==1&&args[0]=="--check-panel"){
            try{var hostApp=new Application();new Panel().TestPanel(hostApp);return 0;}
            catch(Exception ex){Console.Error.WriteLine(ex);return 1;}
        }
#endif
        var app=new Application{ShutdownMode=ShutdownMode.OnMainWindowClose};
#if TEST
        if(args.Length==2&&(args[0]=="--preview"||args[0]=="--normal-preview"||args[0]=="--stats")){
            new Panel().Sample(args[1],args[0]!="--normal-preview",args[0]=="--stats");return 0;
        }
#endif
        bool first;using(var mutex=new Mutex(true,@"Local\RelayForChatGPT_1",out first)){
            if(!first){MessageBox.Show("Relay is already running. Click its icon in the system tray.","Relay");return 0;}
            try{new Panel().Run(app,args.Contains("--tray"));return 0;}
            catch(Exception){MessageBox.Show("Relay could not start. Check that Windows desktop components are available.","Relay");return 1;}
        }
    }
}
}
