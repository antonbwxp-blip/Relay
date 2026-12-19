using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using System.Web.Script.Serialization;
using Map = System.Collections.Generic.Dictionary<string,object>;

namespace Relay {
internal static class J {
    static JavaScriptSerializer Json(){ return new JavaScriptSerializer { MaxJsonLength=16777216, RecursionLimit=100 }; }
    internal static Map Read(string s){return Json().DeserializeObject(s) as Map;}
    internal static string Write(object o){return Json().Serialize(o);}
    internal static object V(this Map m,string k){object o;return m!=null && m.TryGetValue(k,out o)?o:null;}
    internal static Map M(this Map m,string k){return m.V(k) as Map;}
    internal static string S(this Map m,string k){return m.V(k) as string ?? "";}
    internal static long N(this Map m,string k,long no=0){object v=m.V(k);return v is long || v is int ? Convert.ToInt64(v) : no;}
    internal static bool Yes(this Map m,string k){return true.Equals(m.V(k));}
    internal static object[] A(this Map m,string k){return m.V(k) as object[];}
    internal static bool Id(string id){Guid g;return Guid.TryParseExact(id,"D",out g) && g!=Guid.Empty && id==g.ToString("D");}
    internal static string Hash(string s){using(var h=SHA256.Create()) return BitConverter.ToString(h.ComputeHash(Encoding.UTF8.GetBytes(s))).Replace("-","");}
    internal static readonly DateTime Epoch=new DateTime(1970,1,1,0,0,0,DateTimeKind.Utc);
    internal static long Now {get{return (long)(DateTime.UtcNow-Epoch).TotalSeconds;}}
    internal static string When(long t){if(t<1||t>4102444800L)return "Time unknown";DateTime d=Epoch.AddSeconds(t).ToLocalTime();return d.ToString(d.Date==DateTime.Today?"HH:mm":"ddd d MMM, HH:mm",CultureInfo.InvariantCulture);}
    internal static string TimeLeft(long t){long n=Math.Max(0,t-Now);return n>=86400?n/86400+"d "+n/3600%24+"h":n>=3600?n/3600+"h "+n/60%60+"m":n>=60?n/60+"m "+n%60+"s":n+"s";}
}
internal class Meter {
    internal int Used,Minutes;
    internal long Reset;
    internal string Label {get{return Minutes==10080?"Weekly":Minutes==1440?"Daily":Minutes%60==0&&Minutes>0?Minutes/60+" hour":Minutes>0?Minutes+" min":"Usage";}}
    internal static Meter From(Map m){
        long used=m.N("usedPercent",-1),minutes=m.N("windowDurationMins");
        if(used<0||used>100||minutes<0||minutes>1000000)return null;
        return new Meter{Used=(int)used,Minutes=(int)minutes,Reset=m.N("resetsAt")};
    }
}
internal class Quota {
    internal Meter First,Second;
    internal long ReadAt,WaitUntil;
    internal bool Blocked,Allowed;
    internal string Account="";
    internal static Quota Parse(Map r,long now){
        Map buckets=r.M("rateLimitsByLimitId"),b=buckets.M("codex")??r.M("rateLimits");
        var q=new Quota {ReadAt=now,Account=r.S("accountId"),First=Meter.From(b.M("primary")),Second=Meter.From(b.M("secondary"))};
        bool invalid=b==null || (q.First==null && q.Second==null) || (b.V("primary")!=null&&q.First==null) || (b.V("secondary")!=null&&q.Second==null);
        q.Blocked=b.Yes("spendControlReached") || b.V("rateLimitReachedType")!=null || false.Equals(r.V("ordinaryUsageAllowed"));
        foreach(var window in new[]{q.First,q.Second}){
            if(window!=null && window.Used>=100){
                q.Blocked=true;
                if(window.Reset>now && window.Reset<now+32*86400)q.WaitUntil=Math.Max(q.WaitUntil,window.Reset);
            }
        }
        q.Allowed=!invalid && r.Yes("ordinaryUsageAllowed") && !q.Blocked;
        return q;
    }
}
internal static class Rule {
    internal const string Message="Please continue the unfinished task from the last interruption. Keep the original scope and permissions. Check what is already done before acting. Do not repeat completed actions or treat this as permission for new actions. If finished, stop.";
    internal static bool Desktop(Map t){
        if(!J.Id(t.S("id")) || t.Yes("ephemeral") || t.V("parentThreadId")!=null || t.V("attachedToThreadId")!=null || t.S("modelProvider")!="openai")return false;
        string origin=t.S("originator").ToLowerInvariant();
        return (t.S("source")=="vscode"||t.S("source")=="appServer"||t.M("source")!=null)
            && (origin.Contains("desktop") || origin=="codex_app" || origin=="chatgpt" || origin=="codex_windows" || origin=="codex_atlas" || origin=="codex_electron");
    }
    internal static bool Limit(Map turn){
        if(!J.Id(turn.S("id")) || turn.S("status")!="failed")return false;
        Map e=turn.M("error");string code=e.S("codexErrorInfo");
        return code=="usageLimitExceeded" || (code=="rateLimitExceeded"&&UsageNotice(e.S("message")));
    }
    internal static bool UsageNotice(string s){
        return s!=null && s.Length<=1800 && Regex.IsMatch(s,@"\A(?:Turn error:\s*)?(?:you(?:'|’)?ve (?:hit|reached) your (?:codex |chatgpt )?(?:usage|weekly|5-hour) limit|you have (?:hit|reached) your usage limit|(?:codex |chatgpt )?usage limit reached|you(?:'|’)?ve run out of (?:codex |chatgpt )?usage)\b",RegexOptions.IgnoreCase|RegexOptions.CultureInvariant);
    }
    internal static long Reset(string s,long basis){
        if(String.IsNullOrEmpty(s)||s.Length>1800||basis<1||basis>4102444800L)return 0;
        var m=Regex.Match(s,@"(?:try again|resets?|resetting|available again|until)\s*(?:at |on |in |: )?(?<v>(?:today |tomorrow )?(?:(?:[A-Z][a-z]{2,8} \d{1,2}(?:st|nd|rd|th)?(?:,? \d{4})?|\d{1,2} [A-Z][a-z]{2,8}(?: \d{4})?|\d{4}-\d\d-\d\d)[, ]+)?(?:at )?\d{1,2}:\d\d(?::\d\d)?(?:\s?[ap]\.?m\.?)?)(?!\d)",RegexOptions.IgnoreCase|RegexOptions.CultureInvariant);
        DateTime local=J.Epoch.AddSeconds(basis).ToLocalTime();
        if(!m.Success){
            var rel=Regex.Match(s,@"(?:reset[s]?|try again|available again) in\s+((?:\d+\s*(?:days?|d|hours?|hrs?|h|minutes?|mins?|m|seconds?|secs?|s)\b[\s,]*){1,4})",RegexOptions.IgnoreCase);
            if(!rel.Success)return 0;
            long total=0;
            foreach(Match n in Regex.Matches(rel.Groups[1].Value,@"(\d+)\s*([dhms])",RegexOptions.IgnoreCase)){
                int val;if(!Int32.TryParse(n.Groups[1].Value,out val)||val>1000000)return 0;
                total+=val*new long[]{86400,3600,60,1}["dhms".IndexOf(n.Groups[2].Value.ToLowerInvariant())];
            }
            return total>0&&total<=86400*31?basis+total:0;
        }
        string raw=m.Groups["v"].Value.ToLowerInvariant().Replace("\u202f"," ").Replace("\u00a0"," ").Replace(".","");
        bool tomorrow=raw.StartsWith("tomorrow");
        raw=Regex.Replace(raw,@"(?<=\d)(st|nd|rd|th)\b|(?:today|tomorrow|at)\s+","").Trim();
        DateTime d; if(!DateTime.TryParse(raw,CultureInfo.GetCultureInfo("en-US"),DateTimeStyles.NoCurrentDateDefault,out d))return 0;
        if(d.Year==1){
            d=DateTime.SpecifyKind(local.Date,DateTimeKind.Unspecified).Add(d.TimeOfDay);
            if(tomorrow||d<local.AddMinutes(-2))d=d.AddDays(1);
        }else if(!Regex.IsMatch(raw,@"\d{4}")){
            d=d.AddYears(local.Year-d.Year);
            if(d<local.AddDays(-1))d=d.AddYears(1);
        }
        if(TimeZoneInfo.Local.IsInvalidTime(d)||TimeZoneInfo.Local.IsAmbiguousTime(d))return 0;
        long utc=(long)(d.ToUniversalTime()-J.Epoch).TotalSeconds;
        return utc>=basis-120 && utc<=basis+32*86400?utc:0;
    }
    internal static bool Ready(long now,long due,long seen,Quota q){
        return q!=null && q.Allowed && now>=q.ReadAt && now-q.ReadAt<=25 && now>=seen+20 &&
            (due==0?now>=seen+60:q.ReadAt>=due+15);
    }
    internal static bool EmptyQueue(Map result){return result.A("data")!=null && result.A("data").Length==0 && result.V("nextCursor")==null;}
    internal static bool Quiet(Map t){string st=t.M("status").S("type");return st=="idle"||st=="systemError"||st=="notLoaded";}
    // Only complete, literal, no-profile commands. No path arguments, generic prefixes or user-supplied rules.
    internal static string SafeCommand(string command){
        string ps=Path.Combine(Environment.SystemDirectory,@"WindowsPowerShell\v1.0\powershell.exe");
        string cmd=Path.Combine(Environment.SystemDirectory,"cmd.exe");
        if(command==null||command.Length>256||command.Any(c=>c<' '||c>126))return null;
        foreach(string shell in new[]{cmd,"\""+cmd+"\""}){
            if(String.Equals(command,shell+" /d /c ver",StringComparison.OrdinalIgnoreCase))return "Windows version";
        }
        string pwsh=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles),@"PowerShell\7\pwsh.exe");
        foreach(string shell in new[]{ps,"\""+ps+"\"",pwsh,"\""+pwsh+"\""}){
            if(shell.Trim('"')==pwsh&&(!Path.IsPathRooted(pwsh)||shell==pwsh))continue;
            foreach(string args in new[]{" -NoProfile -Command "," -NoLogo -NoProfile -NonInteractive -Command "," -NoProfile -NonInteractive -Command "," -NoLogo -NoProfile -Command "," -NoProfile -c "," -NoLogo -NoProfile -NonInteractive -c "}){
                foreach(string body in new[]{"Get-Date","Get-Location","Get-TimeZone","$PSVersionTable.PSVersion","Get-Culture","Get-UICulture","[Environment]::OSVersion.Version","[Environment]::ProcessorCount","[Environment]::Is64BitOperatingSystem"}){
                    foreach(string literal in new[]{body,"\""+body+"\"","'"+body+"'"}){
                        if(String.Equals(command,shell+args+literal,StringComparison.OrdinalIgnoreCase))return body=="$PSVersionTable.PSVersion"?"PowerShell version":body;
                    }
                }
            }
        }
        return null;
    }
    // A host may offer an optional policy change alongside the single-use choice.
    // Inspect the shape, but never return the suggested rule to the server.
    static bool Choices(Map p){
        object[] options=p.A("availableDecisions");
        if(options==null||!options.Contains("accept"))return false;
        if(p.V("proposedExecpolicyAmendment")!=null){
            object[] policy=p.A("proposedExecpolicyAmendment");
            if(policy==null||policy.Length==0||policy.Any(x=>!(x is string)))return false;
        }
        foreach(object d in options){
            if(d is string){
                if(!new[]{"accept","acceptForSession","decline","cancel"}.Contains((string)d))return false;
            }else{
                Map opt=d as Map;
                if(opt==null||opt.Count!=1||opt.M("acceptWithExecpolicyAmendment").A("execpolicy_amendment")==null)return false;
            }
        }
        return true;
    }
    internal static string ManualReason(Map request){
        Map p=request.M("params");
        switch(request.S("method")){
            case "item/tool/requestUserInput":case "tool/requestUserInput":return "ChatGPT needs your answer";
            case "item/fileChange/requestApproval":case "applyPatchApproval":return "File change needs your review";
            case "item/permissions/requestApproval":return "Access grant needs your review";
            case "mcpServer/elicitation/request":return "Connected app needs your review";
            case "item/commandExecution/requestApproval":
                if(p.V("networkApprovalContext")!=null||p.V("proposedNetworkPolicyAmendments")!=null)return "Network request needs your review";
                if(p.V("additionalPermissions")!=null)return "Extra permissions need your review";
                if(p.S("kind")=="humanCommand")return "Human approval required";
                if(p.V("approvalId")!=null)return "Separate callback needs your review";
                if(SafeCommand(p.S("command"))==null)return "Command outside read-only list";
                if(!Choices(p))return "No verified one-time choice";
                return "Cannot verify this request";
            default:return "Review in ChatGPT";
        }
    }
    internal static string CheckRequest(Map request,string thread,string turn,long idle,int delay=120){
        if(delay<30||idle<delay)return null;
        return Inspect(request,thread,turn);
    }
    internal static string Inspect(Map request,string thread,string turn){
        Map p=request.M("params");
        if(p==null || request.S("method")!="item/commandExecution/requestApproval" ||
            !J.Id(thread)||!J.Id(turn)||p.S("threadId")!=thread||p.S("turnId")!=turn||(p.ContainsKey("kind")&&p.S("kind")!="command")||p.S("itemId")==""||
            p.V("approvalId")!=null || p.V("networkApprovalContext")!=null || p.V("additionalPermissions")!=null ||
            p.V("proposedNetworkPolicyAmendments")!=null ||
            (p.V("environmentId")!=null&&p.S("environmentId")!="local") || !Choices(p) ||
            (p.V("commandActions")!=null&&p.A("commandActions")==null) ||
            (p.A("commandActions")!=null&&p.A("commandActions").Length>1))return null;
        string[] keys={"kind","threadId","turnId","itemId","startedAtMs","approvalId","environmentId","reason","command","cwd","commandActions","additionalPermissions","proposedExecpolicyAmendment","proposedNetworkPolicyAmendments","networkApprovalContext","availableDecisions"};
        if(p.Keys.Any(k=>!keys.Contains(k)))return null;
        return SafeCommand(p.S("command"));
    }
}
}
