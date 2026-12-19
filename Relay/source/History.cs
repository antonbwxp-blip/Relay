using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.IO;
using Map=System.Collections.Generic.Dictionary<string,object>;

namespace Relay {
// A legacy JSONL turn can lose its error when reconstructed as a completed turn.
// Accept only terminal control events that match the exact thread and turn.
internal static class History {
    internal static string SessionFile(Map thread){
            string id=thread.S("id"),file=thread.S("path");
            if(!J.Id(id)||file.Length<10)return null;
            string home=Environment.GetEnvironmentVariable("CODEX_HOME");
            if(String.IsNullOrEmpty(home))home=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile),".codex");
            string folder=Path.GetFullPath(Path.Combine(home,"sessions"))+Path.DirectorySeparatorChar;
            file=Path.GetFullPath(file);
            if(file.StartsWith(@"\\")||!file.StartsWith(folder,StringComparison.OrdinalIgnoreCase)||!Path.GetFileName(file).EndsWith("-"+id+".jsonl",StringComparison.OrdinalIgnoreCase)||file.IndexOf(':',2)>=0)return null;
            for(string part=file;part!=null&&part.Length>=folder.Length-1;part=Path.GetDirectoryName(part)){
                if((File.GetAttributes(part)&FileAttributes.ReparsePoint)!=0)return null;
            }
            return file;
    }
    internal static Map Read(Map thread,Map last){
        if(Rule.Limit(last))return last;
        try{
            string turn=last.S("id");
            if(!J.Id(turn)||!Rule.Quiet(thread)||last.S("status")!="completed"||last.V("error")!=null)return null;
            string file=SessionFile(thread);if(file==null)return null;
            using(var fs=new FileStream(file,FileMode.Open,FileAccess.Read,FileShare.ReadWrite|FileShare.Delete)){
                long size=fs.Length,offset=Math.Max(0,size-2097152);
                fs.Seek(offset,SeekOrigin.Begin);
                using(var sr=new StreamReader(fs,new UTF8Encoding(false,true))){
                    if(offset>0)sr.ReadLine();
                    string line;var events=new List<Map>();
                    while((line=sr.ReadLine())!=null){
                        if(line.Length==0)continue;
                        if(line.Length>262144){events.Clear();continue;}
                        Map x=J.Read(line);
                        if(x.S("type")=="event_msg")events.Add(x.M("payload"));else events.Clear();
                        if(events.Count>6)events.RemoveAt(0);
                    }
                    if(fs.Length!=size)return null;
                    return Terminal(events,turn,last.N("completedAt"));
                }
            }
        }catch{return null;}
    }
    internal static Map Terminal(List<Map> events,string turn,long at){
        if(events.Count<2 || !J.Id(turn)||at<=0)return null;
        Map end=events.Last(),error=events[events.Count-2];
        if(end.S("type")!="task_complete"||end.S("turn_id")!=turn||end.V("last_agent_message")!=null||
           end.N("completed_at",at)!=at||error.S("type")!="error"||(error.V("turn_id")!=null&&error.S("turn_id")!=turn))return null;
        string code=error.S("codex_error_info");
        if((code!="usage_limit_exceeded"&&code!="usageLimitExceeded")||!Rule.UsageNotice(error.S("message")))return null;
        return new Map{{"id",turn},{"status","failed"},{"completedAt",at},{"error",new Map{{"codexErrorInfo","usageLimitExceeded"},{"message",error.S("message")}}}};
    }
}
internal sealed class Receipts {
    readonly string root;
    internal Receipts(string dir){root=dir;Directory.CreateDirectory(root);}
    string PathFor(string id,string turn){return Path.Combine(root,J.Hash(id).Substring(0,24)+"-"+J.Hash(turn).Substring(0,24)+".stamp");}
    internal bool Done(string id,string turn){return File.Exists(PathFor(id,turn));}
    internal int Recent(string id,long seconds){
        return Directory.EnumerateFiles(root,J.Hash(id).Substring(0,24)+"-*.stamp").Count(file=>new FileInfo(file).Length==1&&(DateTime.UtcNow-File.GetLastWriteTimeUtc(file)).TotalSeconds<seconds);
    }
    internal bool Loop(string id){return Recent(id,3600)>=2;}
    internal bool Limited(string id){
        long now=J.Now;int count=0;
        foreach(var file in Directory.EnumerateFiles(root,J.Hash(id).Substring(0,24)+"-*.stamp")){
            if(new FileInfo(file).Length!=1)continue;
            long age=now-(long)(File.GetLastWriteTimeUtc(file)-J.Epoch).TotalSeconds;
            if(age<900 || (age<86400 && ++count>=5))return true;
        }
        return false;
    }
    internal bool Reserve(string id,string turn,bool skip){
        if(!J.Id(id)||!J.Id(turn))return false;
        try{
            using(var f=new FileStream(PathFor(id,turn),FileMode.CreateNew,FileAccess.Write,FileShare.None)){
                if(!skip)f.WriteByte(1);f.Flush(true);
            }
            return true;
        }catch(IOException){return false;}
    }
}
}
