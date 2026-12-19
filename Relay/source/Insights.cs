using System;
using System.Collections.Generic;
using System.Linq;
using System.IO;
using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;
using Map=System.Collections.Generic.Dictionary<string,object>;

namespace Relay {
internal sealed class Counts {
    internal long Input,Cache,Output,Reason;
    internal long Total{get{return Input+Output;}}
    internal long Fresh{get{return Cache<0?-1:Input-Cache;}}
    internal static Counts Read(Map m){
        if(m==null)return null;
        long i=m.N("inputTokens",m.N("input_tokens",-1)),o=m.N("outputTokens",m.N("output_tokens",-1)),
          c=m.N("cachedInputTokens",m.N("cached_input_tokens",-1)),r=m.N("reasoningOutputTokens",m.N("reasoning_output_tokens",-1));
        if(i<0||o<0||i>1000000000000L||o>1000000000000L||i+o==0||c>i||r>o||r< -1||c< -1)return null;
        return new Counts{Input=i,Output=o,Cache=c,Reason=r};
    }
    internal static Counts Groups(Map result,string id){
        Map usage=result.M("threadUsage");
        if(usage.S("threadId")!=id||!J.Id(id))return null;
        var groups=usage.A("groups");if(groups==null||groups.Length==0||groups.Length>200)return null;
        var sum=new Counts{Reason=-1};
        foreach(var group in groups){
            var v=Read(group as Map);if(v==null)return null;
            sum.Input+=v.Input;sum.Output+=v.Output;sum.Cache=v.Cache<0||sum.Cache<0?-1:sum.Cache+v.Cache;
        }
        return sum;
    }
    internal Counts Since(Counts previous){
        if(previous==null||previous.Input>Input||previous.Output>Output||previous.Total>=Total)return null;
        long freshInput=Input-previous.Input,generated=Output-previous.Output;
        return new Counts{Input=freshInput,Output=generated,
            Cache=previous.Cache>=0&&Cache>=previous.Cache&&Cache-previous.Cache<=freshInput?Cache-previous.Cache:-1,
            Reason=previous.Reason>=0&&Reason>=previous.Reason&&Reason-previous.Reason<=generated?Reason-previous.Reason:-1};
    }
}
internal sealed class TurnLoad {
    internal long Time;
    internal int Steps,Repeats,Failures,Chars,Calls,Searches,ReReads;
    internal Counts Count;
    internal string Label="",Finger="";
}
internal sealed class Finding {
    internal string Id,Name,Source="",Heading="",Explanation="",Prompt="",Model="";
    internal long Stamp,Updated,Credits=-1;
    internal Counts Tokens;
    internal List<TurnLoad> Turns=new List<TurnLoad>();
    internal bool Partial;
    internal int Severity;
    internal static string Amount(long n){return n<0?"Unknown":n.ToString("N0",CultureInfo.InvariantCulture);}
    internal string Detail(){
        string label=Source;
        if(Credits>0)label+="   /   "+(Credits<1000?"<0.001":(Credits/1000000.0).ToString("0.###",CultureInfo.InvariantCulture))+" credits est.";
        if(Model!="")label+="   /   Top model by estimated credits · "+Model;
        return label;
    }
    internal void Explain(){
        Heading="";Explanation="";Prompt="";Severity=0;
        TurnLoad top=Turns.Where(x=>x.Count!=null).OrderByDescending(x=>x.Count.Total).FirstOrDefault();
        TurnLoad loop=Turns.OrderByDescending(x=>x.Repeats+x.Failures).FirstOrDefault();
        TurnLoad big=Turns.OrderByDescending(x=>x.Chars).FirstOrDefault();
        var repeated=Turns.Where(x=>x.Finger!="").GroupBy(x=>x.Finger).OrderByDescending(x=>x.Count()).FirstOrDefault();
        Counts mix=top!=null && top.Count.Total>=12000?top.Count:Tokens;
        string context=mix==Tokens?"This chat":"The largest measured request";
        if(loop!=null && (loop.Repeats>=3 || loop.Failures>=3)){
            Heading="Repeated tool work";Severity=3;
            Explanation="One request had "+loop.Steps+" tool calls, including "+loop.Repeats+" exact repeats. "+loop.Failures+" commands failed. Check whether the retries were necessary.";
            Prompt="If the same step fails twice, diagnose the cause before retrying. Reuse successful results and run the relevant checks after the fix.";
        }else if(Turns.Any(x=>x.ReReads>=2)){
            Heading="Repeated file reads";Severity=2;
            Explanation="One request repeated the same file-reading operation at least twice. A fresh read after an edit can still be necessary.";
            Prompt="Keep the useful findings from each file. Reopen only the changed sections or lines needed for verification.";
        }else if(Turns.Any(x=>x.Searches>=8)){
            Heading="Many searches";Severity=1;
            Explanation="One request included "+Turns.Max(x=>x.Searches)+" search calls. Extensive research can be appropriate. Check whether the question needs this much breadth.";
            Prompt="Start with the two most relevant primary sources and expand only when claims are disputed or evidence is missing.";
        }else if(repeated!=null&&repeated.Count()>=3){
            Heading="Repeated instructions";Severity=2;
            Explanation="The same substantial request appeared "+repeated.Count()+" times. State what should change in the next pass.";
            Prompt="Keep the accepted parts. Change only [specific issue]. The result is ready when [test or example] passes. Tell me what changed.";
        }else if(big!=null&&big.Chars>=6000){
            Heading="A long prompt";Severity=2;
            Explanation="One message contained "+Amount(big.Chars)+" characters. If much of it was reference material, identify the relevant section and the exact question.";
            Prompt="Use [file or section] to answer [question]. Focus on [specific evidence]. Check adjacent material only if it changes the conclusion.";
        }else if(mix!=null && mix.Reason>=4000 && mix.Reason>=mix.Output*0.65){
            Heading="A lot of reasoning";Severity=2;
            Explanation=context+" used "+Amount(mix.Reason)+" reasoning tokens within "+Amount(mix.Output)+" output tokens. For simple follow-ups, specify the one decision you need.";
            Prompt="Resolve [one question] using the evidence already available. Give your conclusion, the strongest reason and any important uncertainty.";
        }else if(mix!=null && mix.Fresh>=30000 && mix.Fresh>mix.Output*6){
            Heading="Large uncached input";Severity=2;
            Explanation=context+" processed "+Amount(mix.Fresh)+" uncached input tokens. That can include tool results and earlier context, even with a short prompt.";
            Prompt="Work on [deliverable] only. Start with [relevant files or sections]. Expand the search if needed to verify the result. Leave unrelated work unchanged.";
        }else if(top!=null && top.Steps>=15 && top.Count.Total>=20000){
            Heading="Many steps in one request";Severity=1;
            Explanation="The largest measured request involved "+top.Steps+" tool calls. A clear acceptance test can help the agent know when to stop.";
            Prompt="Complete [specific change]. Verify it with [test]. Keep the existing behavior elsewhere and stop when the test passes and the change is reviewed.";
        }else if(mix!=null && mix.Reason>=0 && mix.Output-mix.Reason>=4000){
            Heading="Large generated output";Severity=1;
            Explanation=context+" produced "+Amount(mix.Output-mix.Reason)+" non-reasoning output tokens. This can include code and tool calls as well as the answer.";
            Prompt="Put the complete result in [deliverable]. In chat give me just the link, what you verified and any unresolved issues.";
        }else if(Tokens==null){
            Heading="Token counts unavailable";
            Explanation="This chat has no usable token breakdown yet. Relay will check again as new activity arrives.";
        }else{
            Heading="No clear waste detected";
            Explanation=Tokens.Cache>=0&&Tokens.Cache>0.75*Tokens.Input?
            "Most input was cached. A large token count alone is a poor reason to shorten a useful conversation.":
            "There is no strong signal that a shorter prompt would help. Keep important details and the criteria for a good result.";
        }
    }
    internal Finding Snapshot(){return (Finding)MemberwiseClone();}
    internal TurnLoad Largest(){return Turns.Where(x=>x.Count!=null).OrderByDescending(x=>x.Count.Total).FirstOrDefault();}
    internal void Estimate(Map r){
        var c=Counts.Groups(r,Id);Map u=r.M("threadUsage");
        if(u.S("threadId")!=Id)return;
        Credits=u.N("estimatedUsageCreditsMicros",-1);
        if(c!=null&&Tokens==null){Tokens=c;Source="Chat estimate";}
        var groups=(u.A("groups")??new object[0]).OfType<Map>().Where(x=>x.N("estimatedUsageCreditsMicros")>0).OrderByDescending(x=>x.N("estimatedUsageCreditsMicros")).ToList();
        if(groups.Count>0){
            var g=groups[0];string model=g.S("model");
            if(Regex.IsMatch(model,@"\A[a-zA-Z0-9_.-]{1,40}\z"))Model=model;
        }
    }
    internal void Scan(TextReader sr,bool clipped){
        Partial=clipped;
        Counts total=clipped?null:new Counts(),baseline=null;
        TurnLoad now=null;string line;
        var calls=new HashSet<string>();
        while((line=sr.ReadLine())!=null){
            if(line.Length<10)continue;
            if(line.Length>400000){Partial=true;continue;}
            if(!(line.Contains("\"event_msg\"")||line.Contains("\"response_item\"")))continue;
            if(line.Contains("\"response_item\"")&&!line.Contains("\"function_call\"")&&!line.Contains("\"custom_tool_call\"")&&!line.Contains("\"web_search_call\""))continue;
            Map record;try{record=J.Read(line);}catch{Partial=true;continue;}
            Map p=record.M("payload");string kind=p.S("type");
            if(record.S("type")=="event_msg"){
                if(kind=="task_started"||kind=="turn_started"){
                    if(now!=null&&now.Calls==0)total=null;
                    now=new TurnLoad{Time=p.N("started_at")};Turns.Add(now);baseline=total;calls.Clear();
                }else if(kind=="user_message"&&now!=null){
                    string text=p.S("message").Trim();
                    if(text.StartsWith("<environment_context>")||text.StartsWith("# AGENTS.md")||text==Rule.Message)continue;
                    now.Chars+=text.Length;
                    if(now.Label==""&&text.Length>0){
                        now.Label=Regex.IsMatch(text,@"(?i)(?:\b(?:password|api[_ -]?key|access[_ -]?token|secret)\b|\bsk-[a-z0-9_-]{12,})")?"Prompt hidden":Regex.Replace(text.Substring(0,Math.Min(text.Length,90)),@"[\p{Cc}\p{Cf}\s]+"," ");
                        if(text.Length>60)now.Finger=J.Hash(text);
                    }
                }else if(kind=="exec_command_end"&&now!=null&&p.N("exit_code")!=0)now.Failures++;
                else if(kind=="token_count"){
                    Counts next=Counts.Read(p.M("info").M("total_token_usage"));
                    if(next==null)continue;
                    if(now!=null){
                        if(total==null||next.Total>total.Total)now.Calls++;
                        if(total!=null&&(next.Input<total.Input||next.Output<total.Output)){baseline=null;now.Count=null;Partial=true;}
                        if(baseline!=null)now.Count=next.Since(baseline);
                    }
                    total=next;Tokens=next;Source="Recorded tokens";
                }else if(kind=="task_complete"||kind=="turn_aborted"){
                    if(now!=null&&now.Count==null&&now.Calls==0&&now.Chars>0)total=null;
                    now=null;
                }
            }else if(record.S("type")=="response_item"&&now!=null&&(kind=="function_call"||kind=="custom_tool_call"||kind=="web_search_call")){
                now.Steps++;
                string args=p.S("arguments")+p.S("input");
                string name=p.S("name").ToLowerInvariant();
                if(kind=="web_search_call"||name.Contains("web_search")||name.Contains("web_run"))now.Searches++;
                if(args.Length>0&&!calls.Add(J.Hash(name+"\n"+args))){
                    now.Repeats++;
                    if(name.Contains("read_file")||name.Contains("fetch_file")||Regex.IsMatch(args,@"(?i)\b(Get-Content|cat|head|tail)\s"))now.ReReads++;
                }
            }
        }
    }
    internal static Finding FromFile(Map thread,string name){
        var f=new Finding{Id=thread.S("id"),Name=name,Updated=thread.N("updatedAt"),Stamp=J.Now};
        try{
            string file=History.SessionFile(thread);if(file==null)return f;
            using(var fs=new FileStream(file,FileMode.Open,FileAccess.Read,FileShare.ReadWrite|FileShare.Delete)){
                long start=Math.Max(0,fs.Length-8388608L);fs.Position=start;
                using(var sr=new StreamReader(fs,Encoding.UTF8)){
                    if(start>0)sr.ReadLine();
                    f.Scan(sr,start>0);
                }
            }
        }catch{f.Partial=true;}
        return f;
    }
}
internal sealed class Analyst {
    readonly Dictionary<string,Finding> cache=new Dictionary<string,Finding>();
    readonly Dictionary<string,long> fetched=new Dictionary<string,long>();
    internal void Clear(){cache.Clear();fetched.Clear();}
    internal List<Finding> Read(IService rpc,IEnumerable<Map> threads,Func<Map,string> title,bool open,string wanted){
        var list=new List<Finding>();long now=J.Now;
        var rows=threads.Where(x=>x.N("updatedAt")>=now-604800).OrderByDescending(x=>x.N("updatedAt")).Take(8).ToList();
        foreach(string id in cache.Keys.Where(k=>!rows.Any(x=>x.S("id")==k)).ToList()){cache.Remove(id);fetched.Remove(id);}
        int allowance=open?3:1;
        foreach(Map t in rows){
            string id=t.S("id");Finding f;
            if(!cache.TryGetValue(id,out f)|| (now-f.Stamp>=(open?20:55)&&(f.Updated!=t.N("updatedAt")||t.M("status").S("type")=="active"))){
                if(allowance-->0){f=Finding.FromFile(t,title(t));cache[id]=f;fetched.Remove(id);}
            }
            if(f==null)continue;
            var server=rpc as Rpc;Counts live=server==null?null:server.Counters(id);
            if(live!=null&&(f.Tokens==null||live.Total>=f.Tokens.Total)){f.Tokens=live;f.Source="Live tokens";}
            list.Add(f);
        }
        if(open&&list.Count>0){
            Finding take=list.FirstOrDefault(x=>x.Id==wanted)??list.OrderByDescending(x=>x.Tokens==null?0:x.Tokens.Total).First();
            long stamp;
            if(!fetched.TryGetValue(take.Id,out stamp)||now-stamp>=100){
                fetched[take.Id]=now;
                try{take.Estimate(rpc.Call("account/usage/read",new{threadId=take.Id},4500));}catch{}
            }
        }
        foreach(var f in list)f.Explain();
        return list.OrderByDescending(x=>x.Tokens==null?0:x.Tokens.Total).ThenByDescending(x=>x.Updated).Select(x=>x.Snapshot()).ToList();
    }
}
}
