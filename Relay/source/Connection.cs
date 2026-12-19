using System;
using System.IO;
using System.Linq;
using System.Text;
using System.Collections.Generic;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Threading;
using System.Threading.Tasks;
using System.Security.Cryptography;
using Map=System.Collections.Generic.Dictionary<string,object>;

namespace Relay {
internal static class Host {
    [DllImport("kernel32.dll",CharSet=CharSet.Unicode)] static extern int GetPackageFamilyName(IntPtr proc,ref uint length,StringBuilder family);
    [StructLayout(LayoutKind.Sequential)] struct Input {public uint size, tick;}
    [DllImport("user32.dll")] static extern bool GetLastInputInfo(ref Input li);
    internal static long Idle {get{Input li=new Input{size=8};return GetLastInputInfo(ref li)?unchecked((uint)Environment.TickCount-li.tick)/1000:0;}}
    internal static string Find(){
        int session=Process.GetCurrentProcess().SessionId;
        foreach(string name in new[]{"ChatGPT","Codex"})foreach(Process p in Process.GetProcessesByName(name)){
            using(p)try{
                if(p.SessionId!=session)continue;
                uint n=256;var b=new StringBuilder(256);
                if(GetPackageFamilyName(p.Handle,ref n,b)!=0)continue;
                if(b.ToString()!="OpenAI.Codex_2p2nqsd0c76g0"&&b.ToString()!="OpenAI.ChatGPT-Desktop_2p2nqsd0c76g0")continue;
                string dir=Path.GetDirectoryName(p.MainModule.FileName);
                if(!String.Equals(Path.GetFileName(dir),"app",StringComparison.OrdinalIgnoreCase))continue;
                string exe=Path.Combine(dir,@"resources\codex.exe");
                if(File.Exists(exe))return exe;
            }catch{}
        }
        return null;
    }
    internal static Process Start(string exe,string args){
        var psi=new ProcessStartInfo(exe,args){
            CreateNoWindow=true,UseShellExecute=false,RedirectStandardInput=true,RedirectStandardOutput=true,
            RedirectStandardError=true,StandardOutputEncoding=Encoding.UTF8,StandardErrorEncoding=Encoding.UTF8,
            WorkingDirectory=Environment.GetFolderPath(Environment.SpecialFolder.UserProfile)
        };
        psi.EnvironmentVariables["RUST_LOG"]="error";
        // Framework can prepend a UTF-8 BOM to redirected stdin on a UTF-8 console.
        // JSON-RPC and the proxy handshake must both start at byte zero.
        try{if(Console.InputEncoding.CodePage==65001&&Console.InputEncoding.GetPreamble().Length!=0)Console.InputEncoding=new UTF8Encoding(false);}catch(IOException){}
        var p=new Process{StartInfo=psi};p.Start();return p;
    }
    internal static string Queue(string exe,string id){
        if(!J.Id(id)||Find()!=exe)throw new InvalidOperationException();
        using(Process p=Start(exe,"queue --thread "+id+" --message \""+Rule.Message+"\" --resume")){
            p.StandardInput.Close();Task<string> output=p.StandardOutput.ReadToEndAsync(),err=p.StandardError.ReadToEndAsync();
            if(!p.WaitForExit(25000)){try{p.Kill();}catch{}return "Delivery uncertain. Check ChatGPT.";}
            if(p.ExitCode!=0)return "Queue failed. Check ChatGPT.";
            if(!Task.WaitAll(new Task[]{output,err},2000))return "Delivery uncertain. Check ChatGPT.";
            string both=(err.Result+" "+output.Result).ToLowerInvariant();
            return both.Contains("warn")||both.Contains("could not")||both.Contains("failed")||both.Contains("unable")?
                "Queued. Open the chat to check delivery.":"Queued. Waiting for a new turn.";
        }
    }
}
// Local control socket via the bundled CLI proxy. Streams never open a TCP listener.
internal class Wire {
    readonly Stream input,output;
    readonly bool ws;
    readonly StreamReader reader;
    readonly object gate=new object();
    const int Max=16*1024*1024;
    static string Accept(string key){using(var h=SHA1.Create())return Convert.ToBase64String(h.ComputeHash(Encoding.ASCII.GetBytes(key+"258EAFA5-E914-47DA-95CA-C5AB0DC85B11")));}
    internal Wire(Process p,bool shared){
        ws=shared;input=p.StandardOutput.BaseStream;output=p.StandardInput.BaseStream;
        if(!ws){reader=new StreamReader(input,Encoding.UTF8);return;}
        string key=Convert.ToBase64String(Guid.NewGuid().ToByteArray());
        byte[] bytes=Encoding.ASCII.GetBytes("GET / HTTP/1.1\r\nHost: localhost\r\nConnection: Upgrade\r\nUpgrade: websocket\r\nSec-WebSocket-Key: "+key+"\r\nSec-WebSocket-Version: 13\r\n\r\n");
        output.Write(bytes,0,bytes.Length);output.Flush();
        var response=new StringBuilder();
        for(int i=0;i<8192;i++){
            int b=Byte();response.Append((char)b);
            if(b==10 && response.Length>=4 && response.ToString(response.Length-4,4)=="\r\n\r\n")break;
        }
        var lines=response.ToString().Split(new[]{"\r\n"},StringSplitOptions.None);
        if(!lines[0].StartsWith("HTTP/1.1 101 ")||!lines.Any(x=>x.StartsWith("Sec-WebSocket-Accept:",StringComparison.OrdinalIgnoreCase)&&x.Substring(21).Trim()==Accept(key)))throw new IOException("Invalid local handshake");
    }
    int Byte(){int b=input.ReadByte();if(b<0)throw new EndOfStreamException();return b;}
    void WriteFrame(int kind,byte[] data){
        lock(gate){
            if(!ws){output.Write(data,0,data.Length);output.WriteByte(10);output.Flush();return;}
            if(data.Length>65535)throw new IOException();
            output.WriteByte((byte)(128|kind));
            if(data.Length<=125)output.WriteByte((byte)(128|data.Length));
            else{output.WriteByte(254);output.WriteByte((byte)(data.Length>>8));output.WriteByte((byte)data.Length);}
            byte[] mask=new byte[4];using(var rng=RandomNumberGenerator.Create())rng.GetBytes(mask);
            for(int i=0;i<data.Length;i++)data[i]^=mask[i%4];
            output.Write(mask,0,4);output.Write(data,0,data.Length);output.Flush();
        }
    }
    internal void Send(object msg){WriteFrame(1,Encoding.UTF8.GetBytes(J.Write(msg)));}
    internal string Next(){
        if(!ws){string line=reader.ReadLine();if(line==null||line.Length>Max)throw new EndOfStreamException();return line;}
        using(var ms=new MemoryStream()){
            while(true){
                int a=Byte(),b=Byte(),kind=a&15;long count=b&127;
                if((a&112)!=0 || (b&128)!=0 || kind==8)throw new IOException();
                int n=count==126?2:count==127?8:0;
                if(n>0){count=0;while(n-->0){count=count*256+Byte();if(count>Max)throw new IOException();}}
                if(count+ms.Length>Max)throw new IOException();
                byte[] buf=new byte[(int)count];int off=0;
                while(off<buf.Length){int k=input.Read(buf,off,buf.Length-off);if(k<=0)throw new IOException();off+=k;}
                if(kind==9){WriteFrame(10,buf);continue;}if(kind==10)continue;
                if(kind!=1&&kind!=0)throw new IOException();
                ms.Write(buf,0,buf.Length);
                if((a&128)!=0)return Encoding.UTF8.GetString(ms.ToArray());
            }
        }
    }
}
internal class RpcError:Exception {internal RpcError(string method):base(method){}}
internal interface IService:IDisposable {
    bool Shared{get;}
    bool Dead{get;}
    Map Call(string method,object parameters,int timeout=8500);
    Map[] Requests();
    bool Accept(Map m);
    Map Stopped(string thread,string turn);
}
internal class Rpc:IService {
    Process child;Wire wire;
    int serial;
    volatile bool dead;
    readonly Dictionary<long,TaskCompletionSource<Map>> waits=new Dictionary<long,TaskCompletionSource<Map>>();
    readonly Dictionary<string,Map> prompts=new Dictionary<string,Map>();
    readonly Dictionary<string,Map> stops=new Dictionary<string,Map>();
    readonly Dictionary<string,long> ticks=new Dictionary<string,long>();
    internal long LastActivity(string id){lock(prompts)return ticks.ContainsKey(id)?ticks[id]:0;}
    readonly Dictionary<string,Counts> counters=new Dictionary<string,Counts>();
    internal Counts Counters(string id){lock(prompts){Counts value;return counters.TryGetValue(id,out value)?value:null;}}
    public bool Shared{get;private set;}
    public bool Dead{get{return dead;}}
    internal static Rpc Open(string exe,bool shared){
        var rpc=new Rpc();rpc.Shared=shared;
        try{
            rpc.child=Host.Start(exe,shared?"app-server proxy":"app-server --stdio");
            #if TEST
            rpc.child.ErrorDataReceived+=(s,e)=>{if(e.Data!=null)Console.Error.WriteLine("CLI log: "+e.Data.Substring(0,Math.Min(240,e.Data.Length)));};
#endif
            rpc.child.BeginErrorReadLine();
            var t=Task.Run(()=>new Wire(rpc.child,shared));if(!t.Wait(3500))throw new TimeoutException();rpc.wire=t.Result;
            new Thread(rpc.Pump){IsBackground=true,Name="Relay read loop"}.Start();
            rpc.Call("initialize",new{clientInfo=new{name="relay_windows",title="Relay",version="2.1.0"},capabilities=new{experimentalApi=true,requestAttestation=false}},40000);
            rpc.wire.Send(new{method="initialized"});
            return rpc;
        }catch{rpc.Dispose();throw;}
    }
    void Pump(){
        try{
            while(!dead){
                string text=wire.Next();
#if TEST
                Console.WriteLine("RPC: "+text.Substring(0,Math.Min(110,text.Length)));
#endif
                Map m=J.Read(text);
                if(m.S("method")==""){
                    lock(waits){TaskCompletionSource<Map> reply;if(waits.TryGetValue(m.N("id",-1),out reply))reply.TrySetResult(m);}
                }else{
                    lock(prompts){
                        Map p=m.M("params");
                        if(J.Id(p.S("threadId"))&&(ticks.Count<128||ticks.ContainsKey(p.S("threadId"))))ticks[p.S("threadId")]=J.Now;
                        if(m.S("method")=="thread/tokenUsage/updated"){
                            Counts c=Counts.Read(p.M("tokenUsage").M("total"));
                            if(c!=null&&J.Id(p.S("threadId"))&&counters.Count<100)counters[p.S("threadId")]=c;
                        }
                        Observe(m);
                    }
                }
            }
        }catch{}finally{
            dead=true;lock(waits)foreach(var t in waits.Values)t.TrySetCanceled();
        }
    }
    readonly Dictionary<string,Map> finished=new Dictionary<string,Map>();
    internal Map TakeFinish(string id){
        lock(prompts){Map turn;if(!finished.TryGetValue(id,out turn))return null;finished.Remove(id);return turn;}
    }
    internal Action Changed;
    internal void Observe(Map m){
        lock(prompts){
            Map p=m.M("params");string id=p.S("threadId"),method=m.S("method");
            if(!J.Id(id))return;
            if(method=="turn/started"||method=="thread/closed")stops.Remove(id);
            if(method=="turn/started"||method=="error")finished.Remove(id);
            if(method=="turn/completed"){
                Map stopped=p.M("turn");
                finished.Remove(id);
                if(stopped.S("status")=="completed"&&stopped.V("error")==null&&stopped.S("id")!=""&&finished.Count<128&&!stops.ContainsKey(id))
                    finished[id]=new Map{{"id",stopped.S("id")},{"status","completed"},{"completedAt",stopped.N("completedAt")},{"received",J.Now}};
                if(Rule.Limit(stopped)&&stops.Count<128)
                    stops[id]=new Map{{"id",stopped.S("id")},{"status","failed"},{"error",stopped.M("error")},{"completedAt",stopped.N("completedAt",J.Now)}};
                else if(stopped.S("status")!="failed"||stopped.M("error").S("codexErrorInfo")!="")stops.Remove(id);
            }
            if(method=="error"&&false.Equals(p.V("willRetry"))&&stops.Count<128){
                var failed=new Map{{"id",p.S("turnId")},{"status","failed"},{"error",p.M("error")},{"completedAt",J.Now}};
                if(Rule.Limit(failed))stops[id]=failed;
            }
            if(method=="serverRequest/resolved"){
                string key=J.Write(p.V("requestId"));Map existing;
                if(prompts.TryGetValue(key,out existing)&&existing.M("params").S("threadId")==id)prompts.Remove(key);
            }
            if(method=="turn/completed"||method=="turn/started"||method=="thread/closed"||method=="item/completed"){
                foreach(var x in prompts.Where(y=>y.Value.M("params").S("threadId")==id).ToArray()){
                    Map data=x.Value.M("params");
                    string turn=p.M("turn").S("id");
                    if(method=="thread/closed"||
                       (method=="turn/started"&&data.S("turnId")!=turn)||
                       (method=="turn/completed"&&data.S("turnId")==turn)||
                       (method=="item/completed"&&p.S("turnId")==data.S("turnId")&&data.S("itemId")!=""&&p.M("item").S("id")==data.S("itemId")))prompts.Remove(x.Key);
                }
            }
            bool prompt=m.V("id")!=null&&new[]{"item/commandExecution/requestApproval","item/fileChange/requestApproval","item/permissions/requestApproval","mcpServer/elicitation/request","item/tool/requestUserInput","tool/requestUserInput","applyPatchApproval","execCommandApproval"}.Contains(method);
            if(prompt&&prompts.Count<96)prompts[J.Write(m.V("id"))]=m;
            if(prompt||method=="serverRequest/resolved"||method=="thread/status/changed"||method=="turn/completed"||method=="error"){
                Action wake=Changed;if(wake!=null)wake();
            }
        }
    }
    public Map Stopped(string thread,string turn){
        lock(prompts){Map value;return stops.TryGetValue(thread,out value)&&(turn==null||value.S("id")==turn)?value:null;}
    }
    public Map Call(string method,object parameters,int timeout=8500){
        if(dead)throw new IOException();
        int id=Interlocked.Increment(ref serial);var t=new TaskCompletionSource<Map>();
        lock(waits)waits.Add(id,t);
        try{
            wire.Send(new{id=id,method=method,@params=parameters});
            if(!t.Task.Wait(timeout))throw new TimeoutException();
            Map answer=t.Task.Result;
            if(answer.M("result")==null)throw new RpcError(method);
            return answer.M("result");
        }finally{lock(waits)waits.Remove(id);}
    }
    public Map[] Requests(){lock(prompts)return prompts.Values.ToArray();}
    public bool Accept(Map m){
        lock(prompts){
            string key=J.Write(m.V("id"));Map current;
            if(!Shared||dead||m.S("method")!="item/commandExecution/requestApproval"||!prompts.TryGetValue(key,out current)||current!=m)return false;
            prompts.Remove(key);wire.Send(new{id=m.V("id"),result=new{decision="accept"}});return true;
        }
    }
    public void Dispose(){
        dead=true;
        if(child!=null){
            try{child.StandardInput.Close();if(!child.WaitForExit(900))child.Kill();}catch{}
            try{child.Dispose();}catch{}
        }
    }
}
}
