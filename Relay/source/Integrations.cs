using System;
using System.IO;
using System.Text;
using System.Net;
using System.Diagnostics;
using System.Threading.Tasks;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;
using System.Runtime.InteropServices;
using Microsoft.Win32;
using System.Windows;
using System.Windows.Interop;
using Map=System.Collections.Generic.Dictionary<string,object>;

namespace Relay {
internal static class Desktop {
    internal static string App{get{return System.Reflection.Assembly.GetExecutingAssembly().Location;}}
    const string Key=@"Software\Microsoft\Windows\CurrentVersion\Run";
    internal static bool Auto {
        get{try{return (string)Registry.GetValue(@"HKEY_CURRENT_USER\"+Key,"RelayForChatGPT","")==("\""+App+"\" --tray");}catch{return false;}}
        set{using(var k=Registry.CurrentUser.CreateSubKey(Key)){
            if(value)k.SetValue("RelayForChatGPT","\""+App+"\" --tray");else k.DeleteValue("RelayForChatGPT",false);
        }}
    }
    internal static bool Dark(int mode){
        if(mode!=0)return mode==2;
        try{return Convert.ToInt32(Registry.GetValue(@"HKEY_CURRENT_USER\Software\Microsoft\Windows\CurrentVersion\Themes\Personalize","AppsUseLightTheme",1))==0;}catch{return false;}
    }
    internal static void Open(string id){
        if(!J.Id(id))return;
        try{Process.Start(new ProcessStartInfo("codex://threads/"+id){UseShellExecute=true});}
        catch{MessageBox.Show("This desktop app did not register local Codex links. Open the conversation in ChatGPT.","Relay");}
    }
    [StructLayout(LayoutKind.Sequential)]struct Bounds{public int X,Y,R,B;}
    [DllImport("user32.dll")]static extern bool GetWindowRect(IntPtr wnd,out Bounds bounds);
    [DllImport("user32.dll")]static extern bool IsIconic(IntPtr wnd);
    [DllImport("user32.dll")]static extern bool IsWindowVisible(IntPtr wnd);
    [DllImport("user32.dll")]static extern IntPtr GetForegroundWindow();
    internal static IntPtr Target(){
        string cli=Host.Find();if(cli==null)return IntPtr.Zero;
        string path=Path.GetDirectoryName(Path.GetDirectoryName(cli));
        IntPtr handle=IntPtr.Zero;
        foreach(string name in new[]{"ChatGPT","Codex"})foreach(Process p in Process.GetProcessesByName(name)){
            using(p)try{
                var h=p.MainWindowHandle;
                if(h==IntPtr.Zero||!IsWindowVisible(h)||!String.Equals(Path.GetDirectoryName(p.MainModule.FileName),path,StringComparison.OrdinalIgnoreCase))continue;
                if(h==GetForegroundWindow())return h;
                if(handle==IntPtr.Zero||IsIconic(handle))handle=h;
            }catch{}
        }
        return handle;
    }
    internal static bool Dock(Window w,IntPtr h){
        Bounds b;if(h==IntPtr.Zero||IsIconic(h)||!IsWindowVisible(h)||!GetWindowRect(h,out b))return false;
        var src=PresentationSource.FromVisual(w);if(src==null)return false;
        var area=System.Windows.Forms.Screen.FromHandle(h).WorkingArea;
        var m=src.CompositionTarget.TransformFromDevice;
        int width=(int)Math.Ceiling(w.ActualWidth/m.M11),height=(int)Math.Ceiling(w.ActualHeight/m.M22);
        int x=b.R+4+width<area.Right?b.R+4:b.X-width-4>area.Left?b.X-width-4:b.R-width-16;
        int y=b.Y+44;
        w.Left=Math.Max(area.Left,Math.Min(x,area.Right-width))*m.M11;
        w.Top=Math.Max(area.Top,Math.Min(y,area.Bottom-height))*m.M22;
        return true;
    }
    internal static bool Push(string topic,bool test){
        if(topic==null||!Regex.IsMatch(topic,@"\Arelay-[a-f0-9]{32}\z"))return false;
        try{
            ServicePointManager.SecurityProtocol|=SecurityProtocolType.Tls12;
            var http=(HttpWebRequest)WebRequest.Create("https://ntfy.sh/"+topic);
            http.Method="POST";http.AllowAutoRedirect=false;http.Timeout=9000;http.ReadWriteTimeout=9000;
            http.ContentType="text/plain";http.Headers["Title"]="Relay";
            byte[] data=Encoding.UTF8.GetBytes(test?"Phone alerts are connected.":"A desktop task needs attention. Check Relay or ChatGPT Remote.");
            http.ContentLength=data.Length;using(var s=http.GetRequestStream())s.Write(data,0,data.Length);
            using(var res=(HttpWebResponse)http.GetResponse())return res.StatusCode==HttpStatusCode.OK;
        }catch{return false;}
    }
    static void Run(string exe,string args){
        using(var p=Host.Start(exe,args)){
            p.StandardInput.Close();p.BeginOutputReadLine();p.BeginErrorReadLine();
            if(!p.WaitForExit(20000)){try{p.Kill();}catch{}throw new TimeoutException();}
            if(p.ExitCode!=0)throw new IOException();
        }
    }
    internal static string Catalog(string root,string exe){
        string plugin=Path.Combine(root,"plugins","relay");
        Bridge.Put(Path.Combine(root,".agents","plugins","marketplace.json"),J.Write(new{name="relay-local",@interface=new{displayName="Relay for Windows"},plugins=new[]{new{name="relay",source=new{source="local",path="./plugins/relay"},policy=new{installation="AVAILABLE",authentication="ON_INSTALL"},category="Productivity"}}}));
        Bridge.Put(Path.Combine(plugin,".codex-plugin","plugin.json"),J.Write(new{name="relay",version="2.1.0",description="Check local Relay usage and propose an overnight plan.",mcpServers="./.mcp.json",@interface=new{displayName="Relay",shortDescription="Usage and overnight planning"}}));
        Bridge.Put(Path.Combine(plugin,".mcp.json"),J.Write(new{mcpServers=new{relay=new{command=exe,args=new string[0]}}}));
        return root;
    }
    internal static string Install(bool remove){
        var cli=Host.Find();if(cli==null)return "Open ChatGPT for Windows first.";
        try{
            if(remove){
                Run(cli,"plugin remove relay@relay-local");
                Run(cli,"plugin marketplace remove relay-local");
                return "Local plugin removed. Start a new chat.";
            }
            string exe=Path.Combine(Path.GetDirectoryName(App),"RelayBridge.exe");
            if(!File.Exists(exe))return "Extract RelayBridge.exe beside Relay.exe.";
            string dir=Catalog(Path.Combine(Planner.Root,"catalog-v2"),exe);
            Run(cli,"plugin marketplace add \""+dir+"\"");
            Run(cli,"plugin add relay@relay-local");
            return "Installed. Enable sharing and start a new local Codex chat.";
        }catch{return "Check Plugins in Codex. This build or workspace may restrict local plugins. See README for manual setup.";}
    }
}
internal sealed class Sharing {
    internal bool On,Titles;
    internal string[] Ids=new string[0];
    string session="",owner="";
    long published;
    internal Map Draft;
    internal string DraftId="";
    internal string Status="";
    internal void Clear(){
        On=false;Draft=null;Ids=new string[0];session="";Status="";
        try{File.Delete(Path.Combine(Bridge.Root,"status.json"));File.Delete(Path.Combine(Bridge.Root,"proposal.json"));}catch{}
    }
    internal void Sync(View v,Planner plan){
        if(!On)return;
        if(!v.Online||v.Checked<J.Now-35||v.Account!=plan.Owner||v.Account==""){Clear();Status="Sharing stopped. Reconnect and turn it back on.";return;}
        try{
            var ids=v.Chats.Take(32).Select(x=>x.Id).ToArray();
            if(owner!=v.Account){if(owner!=""){Clear();owner="";return;}owner=v.Account;}
            if(session==""||!ids.SequenceEqual(Ids)){Ids=ids;session=Guid.NewGuid().ToString("D");published=0;Draft=null;}
            if(J.Now-published>=5){
                var summary=new{state=v.State,forecast=v.Forecast,percentLeft=Planner.Left(v.Usage),reserve=plan.Reserve,overnight=plan.Locked,stopped=plan.Ended,localTasks=v.Chats.Take(32).Select((x,i)=>new{task=i+1,label=Titles?x.Name:"Chat "+(i+1),state=x.Status,priority=plan.Rank(x.Id)}).ToArray()};
                var insights=v.Insights.Where(f=>ids.Contains(f.Id)).Select(f=>new{task=Array.IndexOf(ids,f.Id)+1,tokens=f.Tokens==null?-1:f.Tokens.Total,signal=f.Heading,why=f.Explanation,tip=f.Prompt}).ToArray();
                Bridge.Put(Path.Combine(Bridge.Root,"status.json"),J.Write(new{at=J.Now,session=session,count=Ids.Length,summary=summary,insights=insights}));published=J.Now;
            }
            string file=Path.Combine(Bridge.Root,"proposal.json");
            if(File.Exists(file)){
                Map d=Bridge.Load(file);File.Delete(file);
                int index=(int)d.N("task")-1;
                if(d.S("session")==session&&d.N("at")>=J.Now-120&&index>=0&&index<Ids.Length&&d.N("priority",-1)>=0&&d.N("priority")<=3&&d.N("reserve",-1)>=0&&d.N("reserve")<=95&&d.N("untilHour",-1)>=0&&d.N("untilHour")<24){
                    Draft=d;DraftId=Ids[index];
                }
            }
        }catch{Clear();Status="Could not share local status.";}
    }
}
}