using System;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using System.Collections.Generic;
using Map=System.Collections.Generic.Dictionary<string,object>;

namespace Relay {
internal class TaskInfo {
    internal string Id,Name,Status;
    internal bool Running,Needs;
}
internal class Pace {
    public long At,End;
    public int Used,Window,Seconds,Delta;
    public string Owner;
    public bool Active;
}
internal class Entry {
    public long At;
    public string Owner,Key,Line;
}
internal class Profile {
    public Dictionary<string,int> Priority=new Dictionary<string,int>();
    public List<Pace> Samples=new List<Pace>();
    public List<Entry> Journal=new List<Entry>();
    public int Reserve,Theme,Delay=120,Finish=65,Feedback=72;
    public bool StartupSet;
    public bool Follow=true,RetryConnection,Locked,Away=true;
    public long Begin,End;
    public string Topic="";
}
internal class Planner {
    internal static string Root{get{return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"RelayForChatGPT");}}
    readonly object gate=new object();
    readonly string path;
    Profile p=new Profile();
    string account="";
    HashSet<string> chosen=new HashSet<string>();
    internal volatile bool SaveError;
    internal Planner(string file=null){
        path=file;
        if(path!=null&&File.Exists(path)){
            try{
                var v=new System.Web.Script.Serialization.JavaScriptSerializer().Deserialize<Profile>(File.ReadAllText(path));
                if(v==null||v.Journal==null||v.Samples==null||v.Priority==null||v.Reserve<0||v.Reserve>95)throw new IOException();
                p=v;
            }catch{p.Locked=true;SaveError=true;}
        }
    }
    void Save(){
        if(path==null)return;
        try{
            Directory.CreateDirectory(Path.GetDirectoryName(path));
            string tmp=path+"."+Guid.NewGuid().ToString("N");
            File.WriteAllText(tmp,J.Write(p));
            if(File.Exists(path))File.Replace(tmp,path,null);else File.Move(tmp,path);
            SaveError=false;
        }catch{SaveError=true;}
    }
    internal void Bind(string who){lock(gate){
        if(who!=account){account=who;chosen.Clear();}
    }}
    internal string Owner{get{lock(gate)return account;}}
    string Key(string id){return J.Hash(account+"/"+id).Substring(0,24);}
    internal bool Dock{get{lock(gate)return p.Follow;}set{lock(gate){p.Follow=value;Save();}}}
    internal int Theme{get{lock(gate)return p.Theme;}set{lock(gate){p.Theme=value;Save();}}}
    internal int Reserve{get{lock(gate)return p.Reserve;}set{lock(gate){p.Reserve=Math.Max(0,Math.Min(95,value));Save();}}}
    internal string Topic{get{lock(gate)return p.Topic??"";}set{lock(gate){p.Topic=value;Save();}}}
    internal bool StartupSet{get{lock(gate)return p.StartupSet;}set{lock(gate){p.StartupSet=value;Save();}}}
    internal int Volume(bool ask){lock(gate)return ask?p.Feedback:p.Finish;}
    internal void Volume(bool ask,int level){lock(gate){if(ask)p.Feedback=level;else p.Finish=level;Save();}}
    internal int Delay{get{lock(gate)return new[]{30,60,120,300}.Contains(p.Delay)?p.Delay:120;}set{lock(gate){p.Delay=value;Save();}}}
    internal bool Away{get{lock(gate)return p.Away;}set{lock(gate){p.Away=value;Save();}}}
    internal bool Network{get{lock(gate)return p.RetryConnection;}set{lock(gate){p.RetryConnection=value;Save();}}}
    internal int Rank(string id){lock(gate){int r;return p.Priority.TryGetValue(Key(id),out r)?r:2;}}
    internal void Rank(string id,int rank){lock(gate){if(J.Id(id)&&rank>=0&&rank<=3&&account!=""){p.Priority[Key(id)]=rank;Save();}}}
    internal bool Locked{get{lock(gate)return p.Locked;}}
    internal long Until{get{lock(gate)return p.End;}}
    internal bool Selected(string id){lock(gate)return chosen.Contains(id);}
    internal bool Ended{get{lock(gate)return p.Locked&&(p.End<=J.Now||chosen.Count==0);}}
    internal bool Start(string who,IEnumerable<string> ids,long end){
        lock(gate){
            var pick=new HashSet<string>(ids.Where(i=>J.Id(i)&&Rank(i)>0));
            if(who==""||account!=who||!pick.Any()||end<=J.Now||end>J.Now+90000)return false;
            chosen=pick;p.Locked=true;p.Begin=J.Now;p.End=end;Record("","Overnight plan started for "+chosen.Count+" chat(s).");
            return !SaveError;
        }
    }
    internal void Day(){lock(gate){p.Locked=false;chosen.Clear();Record("","Normal schedule restored.");Save();}}
    internal bool Permit(string id){lock(gate)return !SaveError&&Rank(id)>0&&(!p.Locked||(J.Now<p.End&&chosen.Contains(id)));}
    internal static int Left(Quota q){
        if(q==null||(q.First==null&&q.Second==null))return -1;
        return 100-Math.Max(q.First==null?0:q.First.Used,q.Second==null?0:q.Second.Used);
    }
    internal string Block(string id,Quota q){
        lock(gate){
            if(SaveError)return "Settings unavailable. Actions paused.";
            if(Ended)return "Plan stopped. Review the report.";
            if(Rank(id)==0)return "On hold in the planner";
            if(!Permit(id))return "Outside tonight's selection";
            if(p.Reserve>0&&Left(q)<=p.Reserve)return "Holding "+p.Reserve+"% in reserve";
            return "";
        }
    }
    internal void Record(string id,string line){
        lock(gate){
            if(account=="")return;
            p.Journal.Add(new Entry{At=J.Now,Owner=account,Key=Key(id),Line=line});
            p.Journal=p.Journal.Where(x=>x.At>J.Now-7*86400).Reverse().Take(500).Reverse().ToList();
            Save();
        }
    }
    internal string Report(IEnumerable<TaskInfo> rows){
        lock(gate){
            var names=rows.GroupBy(x=>Key(x.Id)).ToDictionary(g=>g.Key,g=>g.First().Name);
            long start=p.Begin>J.Now-86400?p.Begin:J.Now-86400;
            var lines=new List<string>();
            foreach(var e in p.Journal.Where(x=>x.Owner==account&&x.At>=start).Reverse()){
                string name;
                lines.Add(J.When(e.At)+"   "+(names.TryGetValue(e.Key,out name)?name+"   /   ":e.Key==Key("")?"":"Chat "+e.Key.Substring(0,5)+"   /   ")+e.Line);
            }
            return (start==p.Begin?"Since the plan started":"Last 24 hours")+"   •   "+lines.Count+" events\n\n"+
                (lines.Count==0?"No events recorded for this account yet.":String.Join("\n\n",lines));
        }
    }
    internal void Observe(Quota q,bool busy){
        if(q==null||q.ReadAt<=0)return;
        lock(gate){
            bool changed=false;
            foreach(var m in new[]{q.First,q.Second}){
                if(m==null||m.Minutes<=0||m.Reset<=q.ReadAt)continue;
                var last=p.Samples.LastOrDefault(x=>x.Owner==account&&x.Window==m.Minutes);
                if(last!=null&&q.ReadAt-last.At<20)continue;
                var s=new Pace{Owner=account,At=q.ReadAt,Used=m.Used,End=m.Reset,Window=m.Minutes,Active=busy};
                if(last!=null&&last.Active&&last.End==s.End&&last.Used<=s.Used&&s.At-last.At<=200){
                    s.Delta=s.Used-last.Used;s.Seconds=(int)(s.At-last.At);
                }
                if(s.Seconds==0&&last!=null&&!busy&&!last.Active&&s.At-last.At<180)continue;
                p.Samples.Add(s);changed=true;
            }
            if(changed){
                p.Samples=p.Samples.Where(x=>x.At>q.ReadAt-604800).Reverse().Take(4500).Reverse().ToList();
                Save();
            }
        }
    }
    internal string Forecast(Quota q){
        if(q==null)return "Waiting for usage readings";
        if(q.Blocked)return q.WaitUntil>J.Now?"Reset in "+J.TimeLeft(q.WaitUntil):"Waiting for available usage";
        if(Left(q)<=Reserve)return "Reserve reached";
        lock(gate){
            int best=Int32.MaxValue;string label="";
            foreach(var m in new[]{q.First,q.Second}){
                if(m==null)continue;
                var series=p.Samples.Where(x=>x.Owner==account&&x.Window==m.Minutes&&x.Seconds>0&&x.At>q.ReadAt-604800).Reverse().Take(180).ToArray();
                int sec=series.Sum(x=>x.Seconds),delta=series.Sum(x=>x.Delta);
                if(sec<300||delta<2||series.Length<3)continue;
                int minutes=Math.Max(1,(int)Math.Round((100-m.Used-p.Reserve)*sec/(60.0*delta)));
                if(minutes<best){best=minutes;label=m.Label;}
            }
            if(best==Int32.MaxValue)return "Learning your active usage pace";
            return "Est. "+(best<60?best+" min":(best/60.0).ToString("0.#")+" h")+" to "+(p.Reserve==0?"limit":"reserve")+" at recent pace · "+label;
        }
    }
}
internal static class Coach {
    internal static string Optimize(string raw,string focus,Finding chat){
        if(String.IsNullOrWhiteSpace(raw))return "";
        var seen=new HashSet<string>();
        var original=raw.Trim().Replace("\r\n","\n").Split('\n');
        var lines=new List<string>();
        bool literal=raw.IndexOfAny(new[]{'{' ,'}','\x60','<','>'})>=0;
        foreach(string line in original){
            if(!literal&&line.Length>60&&line.Trim()==line&&!seen.Add(line))continue;
            lines.Add(line);
        }
        var goals=new List<string>();
        if(focus=="Code"||(focus=="Auto"&&Regex.IsMatch(raw,@"(?i)\b(fix|app|compile|code|test|build|bug)\b")))
            goals.Add("Isolate the affected component first. Reuse passing results, test the change in isolation, then verify the final build.");
        if(focus=="Research"||(focus=="Auto"&&Regex.IsMatch(raw,@"(?i)\b(research|sources|study|compare|investigate)\b")))
            goals.Add("Start with the most relevant primary evidence. Expand only for unresolved questions and flag uncertainties.");
        if(focus=="Writing"||(focus=="Auto"&&Regex.IsMatch(raw,@"(?i)\b(rewrite|write|article|essay|edit)\b")))
            goals.Add("Preserve my voice and accepted passages. Revise only what the request requires. Return one polished version.");
        if(chat!=null&&chat.Severity>=2){
            if(chat.Heading=="Repeated tool work")goals.Add("If the same operation fails twice, diagnose the cause before trying again.");
            if(chat.Heading=="Large uncached input"||chat.Heading=="A long prompt")goals.Add("Read the relevant sections first and reuse verified context.");
            if(chat.Heading=="A lot of reasoning")goals.Add("Focus on the decision and the evidence that could change it.");
        }
        if(goals.Count==0)goals.Add("Use existing results first. Keep the answer focused on the requested outcome and mention any unresolved issue.");
        return String.Join(Environment.NewLine,lines)+Environment.NewLine+Environment.NewLine+"Working preferences (only where compatible with my request)"+Environment.NewLine+String.Join(Environment.NewLine,goals.Select(s=>"• "+s).ToArray());
    }
    internal static string Pattern(List<Finding> chats){
        var measured=chats.Where(x=>x.Tokens!=null).ToList();
        if(measured.Count==0)return "Open local conversations to build a personal usage profile.";
        var top=measured.OrderByDescending(x=>x.Tokens.Total).First();
        int share=(int)Math.Round(100.0*top.Tokens.Total/measured.Sum(x=>x.Tokens.Total));
        int loops=chats.Count(x=>x.Turns.Any(y=>y.Failures>=3||y.Repeats>=3));
        return top.Name+" accounts for "+share+"% of tokens in "+measured.Count+" measured chat(s), including cached input. "+(loops>0?loops+" show repeated tool work. Try smaller checks before rebuilding.":top.Explanation);
    }
}
}