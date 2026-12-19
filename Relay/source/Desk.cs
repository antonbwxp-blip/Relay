using System;
using System.IO;
using System.Reflection;
using System.Linq;
using System.Collections.Generic;
using System.Globalization;
using System.Text.RegularExpressions;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Markup;
using System.Threading.Tasks;
using System.Windows.Input;

namespace Relay {
internal static class Look {
    static readonly string[] light={"#F5F6F2","#142D31","#203D40","#536966","#5D716E","#DDECE6","#FFFFFF","#E0E6E0","#526967","#DCE3DF","#627371","#006B5A","#455F60","#00655C","#467369","#905609","#E0EEE7","#114B43","#284E48","#BFD7C9","#DCEDE5","#005F52","#BCCAC4","#405957","#1B3437","#5C6D6B","#536D68","#006251","#E8F3EB"};
    static readonly string[] dark={"#161E21","#F0F7F5","#E3F0EB","#AEC3C2","#9AB8B2","#2A4D47","#202D31","#344548","#BDC9C4","#344548","#A3BBB7","#8FE0C4","#CDDFD8","#89DFC2","#99D3CC","#F6C683","#233B36","#BAF6DB","#CBDFD7","#3F6056","#23483E","#A0EACF","#394E4B","#BBD0CF","#EAF7F3","#A7BDBB","#ACC9C3","#A2EBD1","#24463C"};
    internal static Brush Ink(string code){return (Brush)new BrushConverter().ConvertFromString(code);}
    internal static Window Load(string name,int mode){
        string xml;
        using(var s=Assembly.GetExecutingAssembly().GetManifestResourceStream(name))using(var r=new StreamReader(s))xml=r.ReadToEnd();
        for(int i=0;i<light.Length;i++)xml=xml.Replace("\""+light[i]+"\"","\"{DynamicResource ink"+i+"}\"");
        if(name=="Panel.xaml")xml=xml.Replace("Background=\"White\" BorderBrush=","Background=\"{DynamicResource ink6}\" BorderBrush=");
        Window window=(Window)XamlReader.Parse(xml);
        Theme(window,mode);return window;
    }
    internal static void Theme(Window window,int mode){
        var colors=Desktop.Dark(mode)?dark:light;
        for(int i=0;i<colors.Length;i++)window.Resources["ink"+i]=Ink(colors[i]);
    }
}
internal class Desk {
    internal Window W;
    readonly Watcher watcher;
    readonly Planner plan;
    readonly Sharing share;
    readonly Action theme;
    readonly HashSet<string> chosen=new HashSet<string>();
    readonly Dictionary<string,TextBlock> detail=new Dictionary<string,TextBlock>();
    string identity="",key="",contextKey="";
    List<string> context=new List<string>();
    bool loaded,edited;
    T C<T>(string name)where T:class{return (T)W.FindName(name);}
    Button B(string n){return C<Button>(n);}
    CheckBox Check(string n){return C<CheckBox>(n);}
    TextBox Box(string n){return C<TextBox>(n);}
    TextBlock Text(string n){return C<TextBlock>(n);}
    ComboBox Combo(string n){return C<ComboBox>(n);}
    void Tell(string s){Text("Status").Text=s;}
    void Copy(string s){try{if(String.IsNullOrEmpty(s))return;Clipboard.SetText(s);Tell("Copied to clipboard.");}catch{Tell("Clipboard busy. Try again.");}}
    void UpdatePhone(){
        bool on=plan.Topic!="";
        B("EnablePhone").Content=on?"Disable alerts":"Enable alerts";B("CopyTopic").IsEnabled=B("TestPhone").IsEnabled=on;
        Box("Topic").Text=plan.Topic;Box("Topic").Visibility=on?Visibility.Visible:Visibility.Collapsed;
        Text("PhoneHelp").Text=on?"Subscribe to this exact topic in the ntfy app, then press Test. Alerts are limited to one every five minutes.":"Off. No notifications leave this computer.";
    }
    async void Install(bool remove){
        if(MessageBox.Show(W,remove?"Remove relay@relay-local and its local catalog from Codex?":"Register Relay's local catalog and install its MCP plugin in Codex for this Windows user? Keep the extracted folder in place.","Relay",MessageBoxButton.OKCancel)!=MessageBoxResult.OK)return;
        B("Remove").IsEnabled=B("Install").IsEnabled=false;Tell("Waiting for the Codex plugin manager...");
        string msg=await Task.Run(()=>Desktop.Install(remove));
        B("Remove").IsEnabled=B("Install").IsEnabled=true;Tell(msg);
    }
    internal Desk(Watcher watch,Sharing sharing,Action apply){
        watcher=watch;plan=watch.Plan;share=sharing;theme=apply;
        W=Look.Load("Desk.xaml",plan.Theme);
        W.MaxHeight=Math.Max(400,SystemParameters.WorkArea.Height-12);
        W.KeyDown+=(s,e)=>{if(e.Key==Key.Escape)W.Close();};
        Combo("Budget").ItemsSource=Enumerable.Range(0,96).Select(x=>x+"%").ToArray();Combo("Budget").SelectedIndex=plan.Reserve;
        Combo("Budget").SelectionChanged+=(s,e)=>{if(loaded){plan.Reserve=Combo("Budget").SelectedIndex;watch.Kick();}};
        Combo("Theme").ItemsSource=new[]{"Windows","Light","Dark"};Combo("Theme").SelectedIndex=plan.Theme;
        Combo("Theme").SelectionChanged+=(s,e)=>{if(loaded){plan.Theme=Combo("Theme").SelectedIndex;theme();}};
        Check("Dock").IsChecked=plan.Dock;Check("Dock").Click+=(s,e)=>plan.Dock=Check("Dock").IsChecked==true;
        Check("Auto").IsChecked=Desktop.Auto;Check("Auto").Click+=(s,e)=>{
            try{Desktop.Auto=Check("Auto").IsChecked==true;plan.StartupSet=true;Tell("Startup setting updated.");}
            catch{Check("Auto").IsChecked=Desktop.Auto;Tell("Windows could not save startup settings.");}
        };
        foreach(string n in new[]{"Feedback","Finished"}){
            bool ask=n=="Feedback";
            var slider=C<Slider>(n+"Volume");slider.Value=plan.Volume(ask);
            slider.ValueChanged+=(s,e)=>plan.Volume(ask,(int)slider.Value);
            B(n+"Play").Click+=(s,e)=>Chime.Play(ask,plan.Volume(ask));
        }
        int[] delays={30,60,120,300};Combo("Delay").ItemsSource=new[]{"30 seconds","1 minute","2 minutes","5 minutes"};
        Combo("Delay").SelectedIndex=Array.IndexOf(delays,plan.Delay);
        Combo("Delay").SelectionChanged+=(s,e)=>{int index=Combo("Delay").SelectedIndex;if(loaded&&index>=0){plan.Delay=delays[index];watch.Kick();}};
        Check("Transient").IsChecked=plan.Network;Check("Transient").Click+=(s,e)=>{plan.Network=Check("Transient").IsChecked==true;watch.Retry=true;watch.Kick();};
        B("StartNight").Click+=(s,e)=>StartNight();
        B("Day").Click+=(s,e)=>{plan.Day();edited=false;Tell("Day mode. All eligible chats can resume unless set to Hold.");watch.Kick();};
        Combo("Focus").ItemsSource=new[]{"Auto","Code","Research","Writing"};Combo("Focus").SelectedIndex=0;
        B("Optimize").Click+=(s,e)=>{
            var v=watch.Screen;int i=Combo("Context").SelectedIndex;
            var f=i>0&&i<=context.Count?v.Insights.FirstOrDefault(x=>x.Id==context[i-1]):null;
            string raw=Box("Input").Text;
            string result=Coach.Optimize(raw,Combo("Focus").Text,f);Box("Output").Text=result;
            Text("Diff").Text=result==""?"Paste a prompt above.":raw.Length+" to "+result.Length+" characters. Review the draft. Nothing was sent.";
        };
        B("CopyDraft").Click+=(s,e)=>Copy(Box("Output").Text);
        B("Clear").Click+=(s,e)=>{Box("Input").Clear();Box("Output").Clear();Text("Diff").Text="";};
        B("CopyReport").Click+=(s,e)=>Copy(Text("Attention").Text+"\n\n"+Box("Journal").Text);
        B("RefreshReport").Click+=(s,e)=>Report(watch.Screen);
        C<TabControl>("Tabs").SelectionChanged+=(s,e)=>{if(loaded&&e.Source==C<TabControl>("Tabs"))Report(watch.Screen);};
        B("EnablePhone").Click+=(s,e)=>{
            if(plan.Topic==""){
                if(MessageBox.Show(W,"Send generic attention alerts through ntfy.sh? The service receives your IP, topic and alert time. Anyone with your topic can read or spoof alerts. Chat text and titles stay out of notifications.","Relay",MessageBoxButton.OKCancel)!=MessageBoxResult.OK)return;
                plan.Topic="relay-"+Guid.NewGuid().ToString("N");
            }else plan.Topic="";
            UpdatePhone();
        };
        B("TestPhone").Click+=async(s,e)=>{
            string topic=plan.Topic;B("TestPhone").IsEnabled=false;
            bool ok=await Task.Run(()=>Desktop.Push(topic,true));
            UpdatePhone();Tell(ok?"Test accepted by ntfy. Check your phone.":"Test failed. Check connectivity.");
        };
        B("CopyTopic").Click+=(s,e)=>Copy(plan.Topic);UpdatePhone();
        B("Install").Click+=(s,e)=>Install(false);B("Remove").Click+=(s,e)=>Install(true);
        Check("Share").Click+=(s,e)=>{share.Clear();share.On=Check("Share").IsChecked==true;share.Sync(watch.Screen,plan);Refresh(watch.Screen);};
        Check("Titles").IsChecked=share.Titles;Check("Titles").Click+=(s,e)=>{bool on=share.On;share.Clear();share.Titles=Check("Titles").IsChecked==true;share.On=on;share.Sync(watch.Screen,plan);};
        B("Proposal").Click+=(s,e)=>Proposal();
        loaded=true;Refresh(watch.Screen);Report(watch.Screen);
    }
    void Proposal(){
        var d=share.Draft;
        var item=watcher.Screen.Chats.FirstOrDefault(x=>x.Id==share.DraftId);
        if(item==null||d==null||J.Now-d.N("at")>300||plan.Owner!=identity){share.Draft=null;Tell("Proposal expired.");return;}
        int rank=(int)d.N("priority"),reserve=(int)d.N("reserve");
        string time=d.N("untilHour").ToString("00")+":00";
        string question="Set "+item.Name+" to "+Ranks[rank]+" and set the global reserve to "+reserve+"% now?"+(rank==0?"":"\n\nThis selects it for a new plan ending at "+time+". Click Start overnight separately to activate that plan.");
        share.Draft=null;
        if(MessageBox.Show(W,question,"Review proposal",MessageBoxButton.OKCancel)!=MessageBoxResult.OK)return;
        if(identity!=plan.Owner)return;
        plan.Rank(item.Id,rank);Combo("Budget").SelectedIndex=reserve;Box("Cutoff").Text=time;
        chosen.Clear();if(rank!=0)chosen.Add(item.Id);key="";edited=true;Refresh(watcher.Screen);watcher.Kick();
    }
    void Report(View v){
        var issues=v.Chats.Where(x=>x.Needs).Select(x=>x.Name+" · "+x.Status).ToArray();
        Text("Attention").Text=!v.Online?"Live status unavailable.":issues.Length>0?String.Join("\n",issues):v.Active+" active    /    "+v.Waiting+" waiting    /    No open review flags";
        Box("Journal").Text=plan.Report(v.Chats);
    }
    void StartNight(){
        DateTime clock;
        if(!DateTime.TryParseExact(Box("Cutoff").Text,"HH:mm",CultureInfo.InvariantCulture,DateTimeStyles.None,out clock)){Tell("Use 24-hour local time, for example 07:30.");return;}
        DateTime end=DateTime.Today.Add(clock.TimeOfDay);
        if(end<=DateTime.Now)end=end.AddDays(1);
        var v=watcher.Screen;
        if(!v.Online||v.Account!=identity||!v.Chats.Any(x=>chosen.Contains(x.Id)&&plan.Rank(x.Id)>0)){Tell("Select at least one connected chat with a priority above Hold.");return;}
        if(plan.Start(identity,v.Chats.Where(x=>chosen.Contains(x.Id)).Select(x=>x.Id),(long)(end.ToUniversalTime()-J.Epoch).TotalSeconds)){
            edited=false;Tell("Overnight active. Check Report when you return.");watcher.Kick();Refresh(v);
        }else Tell("Could not start. Verify the connection, selection and saved settings.");
    }
    static readonly string[] Ranks={"Hold","Low","Normal","High"};
    void Queue(View v){
        string token=String.Join(",",v.Chats.Select(x=>x.Id+x.Name).OrderBy(x=>x));
        if(token!=key||!loaded||C<StackPanel>("Queue").Children.Count==0){
            key=token;var list=C<StackPanel>("Queue");list.Children.Clear();detail.Clear();
            if(v.Chats.Count==0)list.Children.Add(new TextBlock{Text="Waiting for a supported local Work or Codex chat.",Margin=new Thickness(0,10,0,14)});
            foreach(var x in v.Chats){
                string id=x.Id;
                var line=new Grid{Margin=new Thickness(0,4,0,6)};
                var tick=new CheckBox{IsChecked=chosen.Contains(id),HorizontalAlignment=HorizontalAlignment.Left,VerticalAlignment=VerticalAlignment.Center,ToolTip="Include in overnight plan"};
                tick.Click+=(s,e)=>{if(tick.IsChecked==true)chosen.Add(id);else chosen.Remove(id);edited=true;Tell("Click Start overnight to apply the selection.");};
                line.Children.Add(tick);
                var name=new TextBlock{Text=x.Name,TextWrapping=TextWrapping.NoWrap,TextTrimming=TextTrimming.CharacterEllipsis,FontWeight=FontWeights.SemiBold};
                var desc=new TextBlock{FontSize=12,TextWrapping=TextWrapping.NoWrap,TextTrimming=TextTrimming.CharacterEllipsis};
                desc.SetResourceReference(TextBlock.ForegroundProperty,"ink3");detail[id]=desc;
                var box=new StackPanel{Margin=new Thickness(26,0,112,0),Cursor=Cursors.Hand,ToolTip="Open "+x.Name+" in Codex"};
                box.MouseLeftButtonUp+=(s,e)=>Desktop.Open(id);
                box.Children.Add(name);box.Children.Add(desc);line.Children.Add(box);
                var priority=new ComboBox{ItemsSource=Ranks,SelectedIndex=plan.Rank(id),VerticalAlignment=VerticalAlignment.Center,VerticalContentAlignment=VerticalAlignment.Center,HorizontalAlignment=HorizontalAlignment.Right,Width=100,Height=31};
                priority.SelectionChanged+=(s,e)=>{if(plan.Owner==identity){plan.Rank(id,priority.SelectedIndex);watcher.Kick();Tell("Priority saved. Hold also prevents away approvals.");}};
                line.Children.Add(priority);list.Children.Add(line);
            }
        }
        foreach(var x in v.Chats)detail[x.Id].Text=(plan.Locked&&plan.Selected(x.Id)?"Tonight   /   ":"")+x.Status;
    }
    internal void Refresh(View v){
        if(v.Account!=identity){
            identity=v.Account;chosen.Clear();edited=false;key="";contextKey="";Box("Input").Clear();Box("Output").Clear();Report(v);
        }
        if(!edited&&plan.Locked)foreach(var x in v.Chats)if(plan.Selected(x.Id))chosen.Add(x.Id);
        Text("Banner").Text=plan.Ended?"ON HOLD":plan.Locked?"UNTIL  "+J.When(plan.Until):"DAY MODE";
        Text("Summary").Text=v.Online?v.Active+" active    /    "+v.Waiting+" waiting    /    "+v.Needs+" need review\n"+v.Forecast:v.State;
        Queue(v);
        B("Proposal").Visibility=share.Draft!=null?Visibility.Visible:Visibility.Collapsed;
        B("StartNight").Content=plan.Locked?"Restart overnight":"Start overnight";
        B("Day").IsEnabled=plan.Locked||plan.SaveError;
        Check("Share").IsChecked=share.On;
        if(plan.SaveError)Tell("Cannot save settings. Automatic actions are paused.");
        else if(share.Status!="")Tell(share.Status);
        Text("Pattern").Text=Coach.Pattern(v.Insights);
        string order=String.Join(",",v.Insights.Select(x=>x.Id));
        if(order!=contextKey||Combo("Context").ItemsSource==null){
            int sel=Combo("Context").SelectedIndex;
            string old=sel>0&&sel<=context.Count?context[sel-1]:"";
            context=v.Insights.Select(x=>x.Id).ToList();
            Combo("Context").ItemsSource=new[]{"No chat context"}.Concat(v.Insights.Select(x=>x.Name)).ToArray();
            Combo("Context").SelectedIndex=context.IndexOf(old)+1;
            contextKey=order;
        }
    }
}
}