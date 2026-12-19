#if TEST
using System;
using System.Linq;
using System.Collections.Generic;
using System.IO;
using Map=System.Collections.Generic.Dictionary<string,object>;

namespace Relay {
internal static class Checks {
    static int count;
    const string Id="019abcd1-12a4-7890-9345-000000000002",Turn="019abcd1-12a4-7890-9345-000000000003";
    static void Check(bool ok,string name){if(!ok)throw new Exception(name);count++;}
    static Map Obj(object value){return J.Read(J.Write(value));}
    static string Event(object payload){return J.Write(new{type="event_msg",payload=payload})+"\n";}
    static string Snapshot(long i,long c,long o,long r){
        return Event(new{type="token_count",info=new{total_token_usage=new{input_tokens=i, cached_input_tokens=c,output_tokens=o,reasoning_output_tokens=r}}});
    }
    static void TestPlanner(){
        string dir=Path.Combine(Path.GetTempPath(),"RelayPlanner-"+Guid.NewGuid().ToString("N"));
        string file=Path.Combine(dir,"settings.json");
        var p=new Planner(file);p.Bind("a");p.Reserve=20;
        var quota=new Quota{First=new Meter{Used=10,Minutes=300,Reset=J.Now+4000},Second=new Meter{Used=81}};
        Check(p.Block(Id,quota)!=""&&Planner.Left(quota)==19,"protect both quota windows");
        quota.Second.Used=20;Check(p.Block(Id,quota)=="","capacity available");
        p.Rank(Id,3);p.Rank(Turn,0);Check(p.Rank(Id)==3&&!p.Permit(Turn),"hold and priority");
        Check(!p.Start("other",new[]{Id},J.Now+600),"cannot schedule across accounts");
        Check(!p.Start("a",new[]{Turn},J.Now+600),"no held tasks");
        Check(!p.Start("a",new[]{Id},J.Now-1),"reject elapsed time");
        Check(p.Start("a",new[]{Id},J.Now+600)&&p.Permit(Id)&&!p.Permit(Guid.NewGuid().ToString()),"selected tasks only");
        p.Record(Id,"Continuation running.");
        Check(p.Report(new[]{new TaskInfo{Id=Id,Name="Audio"}}).Contains("Audio"),"report joins hashed id");
        Check(!File.ReadAllText(file).Contains(Id)&&!File.ReadAllText(file).Contains("Audio"),"no persisted title or raw id");
        var restored=new Planner(file);restored.Bind("a");
        Check(restored.Ended&&!restored.Permit(Id)&&restored.Rank(Id)==3&&restored.Reserve==20,"restart holds night and restores preferences");
        restored.Day();Check(restored.Permit(Id),"explicit day mode");
        p.Bind("b");Check(!p.Permit(Id)&&!p.Report(new TaskInfo[0]).Contains("Continuation"),"account isolation");
        p.Day();Check(p.Forecast(quota).Contains("Learning"),"no invented forecast");
        for(int i=0;i<6;i++){quota.ReadAt=J.Now-450+i*90;quota.First.Used=15+i;p.Observe(quota,true);}
        Check(p.Forecast(quota).Contains("Est."),"active pace");
        p.Bind("a");Check(!p.Forecast(quota).Contains("Est."),"isolate estimates");
        Check(Coach.Optimize(" ","Code",null)=="","empty draft");
        string start=Event(new{type="task_started",started_at=J.Now});
        var searches=new Finding();searches.Scan(new StringReader(start+String.Concat(Enumerable.Repeat(J.Write(new{type="response_item",payload=new{type="web_search_call"}})+"\n",8))),false);searches.Explain();
        Check(searches.Heading=="Many searches","search pattern");
        var reads=new Finding();reads.Scan(new StringReader(start+String.Concat(Enumerable.Repeat(J.Write(new{type="response_item",payload=new{type="function_call",name="read_file",arguments="section"}})+"\n",3))),false);reads.Explain();
        Check(reads.Heading=="Repeated file reads","repeated reads");
        Check(Coach.Optimize("Fix the app","Auto",null).Contains("isolation"),"code draft");
        Check(Coach.Optimize("write","Writing",null).Contains("voice"),"writing draft");
        Check(Coach.Optimize("research","Auto",null).Contains("evidence"),"research draft");
        var failed=Obj(new{id=Turn,status="failed",itemsView="full",error=new{codexErrorInfo=new{httpConnectionFailed=new{httpStatusCode=503}}},items=new[]{new{type="userMessage",content=new[]{new{type="text",text="What time is it?"}}}}});
        Check(Watcher.NoWork(failed,Turn),"safe connection retry candidate");
        failed["items"]=new object[]{failed.A("items")[0],new{type="commandExecution"}};
        Check(!Watcher.NoWork(failed,Turn),"reject side effects");
        failed["status"]="interrupted";Check(!Watcher.Transient(failed),"never resume cancellation");
        Check(Watcher.Confirmation(false,"inProgress").Contains("No retry"),"new user work is not a confirmation");
        Check(Watcher.Confirmation(true,"inProgress").Contains("running"),"confirmed active");
        Check(Watcher.Confirmation(true,"completed").Contains("completed"),"confirmed completion");
        Check(Watcher.Confirmation(true,"failed").Contains("failed"),"confirmed failure");
        string session=Guid.NewGuid().ToString();
        Bridge.Put(Path.Combine(dir,"status.json"),J.Write(new{at=J.Now,session=session,count=1,summary=new{state="watching"},insights=new object[0]}));
        var call=Obj(new{name="relay_propose_plan",arguments=new{task=1,priority=3,reserve=20,untilHour=7}});
        Check(J.Write(Bridge.Call(call,dir)).Contains("Draft delivered"),"proposal draft");
        Check(Bridge.Load(Path.Combine(dir,"proposal.json")).N("reserve")==20,"proposal stored");
        call.M("arguments")["task"]=2;Check(J.Write(Bridge.Call(call,dir)).Contains("Choose"),"reject unknown task");
        Check(J.Write(Bridge.Call(Obj(new{name="relay_status"}),dir)).Contains("watching"),"read shared status");
        Check(J.Write(Bridge.Call(Obj(new{name="relay_approve"}),dir)).Contains("Unknown"),"no plugin approval path");
        Check(Bridge.Respond(J.Write(new{method="notifications/initialized"}),dir)==null,"no reply to MCP notification");
        Check(Bridge.Respond(J.Write(new{id=3,method="initialize"}),dir).Contains("protocolVersion"),"MCP initialize");
        Bridge.Put(Path.Combine(dir,"status.json"),J.Write(new{at=J.Now-50,session=session,count=1}));
        Check(J.Write(Bridge.Call(call,dir)).Contains("fresh"),"expire snapshot");
        Check(!Desktop.Push("bad/topic",true),"no arbitrary push host");
        foreach(string f in Directory.GetFiles(dir))File.Delete(f);Directory.Delete(dir);
    }
    static void TestApprovals(Receipts receipts){
        var rpc=new Rpc();
        int signals=0;rpc.Changed=()=>signals++;
        foreach(var method in new[]{"item/commandExecution/requestApproval","item/permissions/requestApproval","item/fileChange/requestApproval","item/tool/requestUserInput","mcpServer/elicitation/request"}){
            rpc.Observe(Obj(new{id=5,method=method,@params=new{threadId=Id,turnId=Turn,itemId="q"}}));
            Check(rpc.Requests().Length==1&&signals>0,"event received "+method);
            rpc.Observe(Obj(new{method="serverRequest/resolved",@params=new{threadId=Turn,requestId=5}}));
            Check(rpc.Requests().Length==1,"ignore resolution from wrong thread");
            rpc.Observe(Obj(new{method="serverRequest/resolved",@params=new{threadId=Id,requestId=5}}));
            Check(rpc.Requests().Length==0,"clear resolved "+method);
        }
        var err=Obj(new{method="error",@params=new{threadId=Id,turnId=Turn,willRetry=true,error=new{codexErrorInfo="usageLimitExceeded"}}});
        rpc.Observe(err);Check(rpc.Stopped(Id,Turn)==null,"do not interrupt built-in retry");
        err.M("params")["willRetry"]=false;rpc.Observe(err);
        Check(rpc.Stopped(Id,Turn)!=null&&rpc.Stopped(Turn,Turn)==null,"capture exact terminal error");
        rpc.Observe(Obj(new{method="turn/completed",@params=new{threadId=Id,turn=new{id=Turn,status="completed"}}}));
        Check(rpc.Stopped(Id,Turn)==null,"real completion supersedes alert");
        foreach(string mode in new[]{"older","policy choice","stale","files","network","access","held","manual","unavailable","question","reviewer","away","no decision","replayed","waiting","mixed","extra","no profile","unknown type","timeout"}){
            var mock=new Scenario("shared request");
            string id=mock.Thread.S("id");
            var req=mock.Request;var args=req.M("params");var engine=new Watcher();
            engine.SetupTest(mock,receipts,(exe,i)=>{throw new Exception("approval must never enqueue a continue");});
            if(mode=="older")args.Remove("kind");
            if(mode=="policy choice"){
                args["availableDecisions"]=new object[]{"accept","acceptForSession",Obj(new{acceptWithExecpolicyAmendment=new{execpolicy_amendment=new[]{"cmd.exe"}}}),"decline"};
                args["proposedExecpolicyAmendment"]=new object[]{"cmd.exe"};
            }
            if(mode=="stale")args["turnId"]=Id;
            if(mode=="files")req["method"]="item/fileChange/requestApproval";
            if(mode=="network")args["networkApprovalContext"]=new Map();
            if(mode=="access")req["method"]="item/permissions/requestApproval";
            if(mode=="manual")args["kind"]="humanCommand";
            if(mode=="unavailable")mock.Missing=true;
            if(mode=="question")req["method"]="item/tool/requestUserInput";
            if(mode=="reviewer")mock.Reviewer="auto_review";
            if(mode=="away"||mode=="held")engine.TestIdle(5);
            if(mode=="no decision")args["availableDecisions"]=new object[]{"acceptForSession","decline"};
            if(mode=="waiting")mock.Thread["status"]=Obj(new{type="active",activeFlags=new string[0]});
            if(mode=="mixed")mock.Thread["status"]=Obj(new{type="active",activeFlags=new[]{"waitingOnApproval","waitingOnUserInput"}});
            if(mode=="extra")args["additionalPermissions"]=new Map();
            if(mode=="no profile")args["command"]=Path.Combine(Environment.SystemDirectory,@"WindowsPowerShell\v1.0\powershell.exe")+" -NoProfile -c Get-Culture";
            if(mode=="unknown type")args["kind"]="stdin";
            if(mode=="timeout")engine.Plan.Delay=300;
            var first=engine.StepForTest();
            if(mode=="held"){engine.Plan.Rank(id,0);engine.TestIdle(500);}
            if(mode=="away"){Check(!first.Chats[0].Needs&&mock.Approved==0,"no action before idle");engine.Plan.Delay=30;engine.TestIdle(31);}
            if(mode=="replayed"){Check(mock.Approved==1,"initial request accepted once");mock.Approved=0;req["id"]=25;}
            var second=engine.StepForTest();
            bool accept=mode=="older"||mode=="policy choice"||mode=="away"||mode=="no profile";
            Check(mock.Approved==(accept?1:0),"approval rule "+mode);
            if(!accept&&mode!="timeout")Check(second.Needs==1&&second.Rows.Any(x=>x.Action=="Open"),"visible manual handoff "+mode);
            if(accept){
                mock.Thread["status"]=Obj(new{type="active",activeFlags=new string[0]});
                Check(engine.StepForTest().LastReview.Contains("wait cleared"),"confirm wait cleared "+mode);
            }
        }
    }
    static void TestInsights(){
        string begin=Event(new{type="task_started",started_at=1700000000}),end=Event(new{type="task_complete"});
        string request=Event(new{type="user_message",message="Build the audio editor."});
        string log=begin+request+Snapshot(200,50,30,10)+Snapshot(200,50,30,10)+end+
            begin+request+Snapshot(300,75,50,15)+Snapshot(50200,16000,4030,1810)+end;
        var f=new Finding{Id=Id};f.Scan(new StringReader(log),false);f.Explain();
        Check(f.Tokens.Total==54230,"session counts are cumulative");
        Check(f.Turns.Count==2&&f.Turns[0].Count.Total==230,"avoid duplicate counters");
        Check(f.Turns[1].Count.Total==54000&&f.Largest().Count.Fresh==34050,"request deltas");
        Check(f.Turns[1].Count.Reason==1800,"reasoning is a subset");
        Check(f.Heading=="Large uncached input"&&f.Prompt.Length>5,"large context suggestion");
        Check(Counts.Read(Obj(new{inputTokens=10,cachedInputTokens=30,outputTokens=5}))==null,"invalid cached input");
        Check(Counts.Read(Obj(new{inputTokens=10,outputTokens=5})).Fresh==-1,"missing cache");
        Check(Counts.Read(Obj(new{inputTokens=10,outputTokens=5,reasoningOutputTokens=6}))==null,"invalid reasoning");
        var clipped=new Finding();clipped.Scan(new StringReader(log),true);
        Check(clipped.Partial&&clipped.Turns[0].Count==null,"no attribution without baseline");
        Check(clipped.Largest()!=null&&clipped.Largest().Count.Total==54000,"recover after partial start");
        var reset=new Finding();reset.Scan(new StringReader(begin+Snapshot(400,50,50,18)+Snapshot(10,1,1,0)+end),false);
        Check(reset.Largest()==null&&reset.Partial,"counter reset");
        var mixed=Obj(new{threadUsage=new{threadId=Id,estimatedUsageCreditsMicros=3500000,groups=new[]{new{model="sample",estimatedUsageCreditsMicros=2500000,inputTokens=100,cachedInputTokens=25,outputTokens=200},new{model="other",estimatedUsageCreditsMicros=1000000,inputTokens=20,cachedInputTokens=5,outputTokens=80}}}});
        var cost=new Finding{Id=Id};cost.Estimate(mixed);
        Check(cost.Tokens.Total==400&&cost.Tokens.Cache==30&&cost.Model=="sample","group totals");
        Check(cost.Credits==3500000&&cost.Tokens.Reason==-1,"credits and unknown reasoning");
        Check(Counts.Groups(mixed,Turn)==null,"wrong chat estimate");
        var low=new Finding{Tokens=new Counts{Input=300,Cache=0,Output=60,Reason=5}};low.Explain();Check(low.Prompt==""&&low.Severity==0,"no nag");
        var high=new Finding{Tokens=new Counts{Input=200,Output=6000,Reason=5600}};high.Explain();Check(high.Heading=="A lot of reasoning","reasoning signal");
        var repeated=new Finding();
        string call=J.Write(new{type="response_item",payload=new{type="function_call",name="unit-test",arguments="same"}})+"\n";
        repeated.Scan(new StringReader(begin+request+call+call+call+call+end),false);repeated.Explain();
        Check(repeated.Severity==3&&repeated.Turns[0].Repeats==3,"repeated actions");
        var noData=new Finding();noData.Explain();Check(noData.Prompt==""&&noData.Heading=="Token counts unavailable","missing data");
        var secret=new Finding();secret.Scan(new StringReader(begin+Event(new{type="user_message",message="My password is a sample."})+end),false);
        Check(secret.Turns[0].Label=="Prompt hidden","sensitive text preview");
    }
    internal static int Run(){
        try{
            TestInsights();TestPlanner();
            var chime=new Chime();var screen=new View{Online=true};var item=new TaskInfo{Id=Id,Needs=true};screen.Chats.Add(item);
            Check(chime.Feedback(screen)&&!chime.Feedback(screen),"one alert per wait");
            item.Needs=false;chime.Feedback(screen);item.Needs=true;Check(chime.Feedback(screen),"alert again after progress");
            Check(!chime.Done(Id,Turn,50,100,120)&&chime.Done(Id,Turn,110,100,120)&&!chime.Done(Id,Turn,110,100,120),"fresh completion once");
            var detector=new Chime();
            Check(!detector.Detect(Id,"old",0,100,120,false,false),"silent startup");
            Check(detector.Detect(Id,"short",0,100,121,false,false),"between polls without time");
            Check(!detector.Detect(Id,"short",121,100,123,true,true),"event polling dedup");
            Check(detector.Detect(Id,"late",110,100,400,false,false),"slow refresh");
            Check(detector.Detect(Id,"active",0,100,400,true,false),"active to idle without time");
            Check(detector.Detect(Id,"ms",1800000000000L,1799999990,1800000002,false,false),"milliseconds");
            var feed=new Rpc();
            foreach(string outcome in new[]{"failed","interrupted","completed"}){
                feed.Observe(Obj(new{method="turn/completed",@params=new{threadId=Id,turn=new{id=Turn,status=outcome}}}));
                Check((feed.TakeFinish(Id)!=null)==(outcome=="completed")&&feed.TakeFinish(Id)==null,"live finish "+outcome);
            }
            foreach(bool ask in new[]{true,false}){
                byte[] wav=Chime.Wave(ask,100);Check(BitConverter.ToInt32(wav,40)==wav.Length-44&&wav.Skip(44).Any(x=>x!=0),"valid audio");
                Check(Chime.Wave(ask,0).Skip(44).All(x=>x==0),"mute");
            }
            string msg="You've hit your usage limit. Try again at 9:45 PM.";
            long now=(long)(new DateTime(2026,12,17,11,30,0,DateTimeKind.Local).ToUniversalTime()-J.Epoch).TotalSeconds;
            Check(Rule.Reset(msg,now)==now+36900,"time today");
            Check(Rule.Reset("Try again at Dec 18th, 2026 11:30 AM.",now)==now+86400,"dated notice");
            Check(Rule.Reset("Usage resets at 01:30",now)==now+14*3600,"midnight");
            Check(Rule.Reset("resets in 2 hours 13 minutes",now)==now+7980,"relative");
            Check(Rule.Reset("try again later",now)==0,"unknown time");
            Check(Rule.UsageNotice(msg)&&Rule.UsageNotice("You’ve hit your usage limit."),"notice");
            Check(!Rule.UsageNotice("Here is an example: "+msg),"not text");
            Check(J.Id(Id)&&!J.Id("xyz")&&!J.Id(Id+" --remote foo"),"uuid only");
            Map f=Obj(new{id=Turn,status="failed",error=new{codexErrorInfo="usageLimitExceeded",message=msg}});
            Check(Rule.Limit(f),"limit");
            foreach(string s in new[]{"interrupted","completed","inProgress","unknown"}){f["status"]=s;Check(!Rule.Limit(f),s);}
            f["status"]="failed";
            foreach(string s in new[]{"contextWindowExceeded","policyCapacityUnavailable","sessionBudgetExceeded","unknown","sandboxError","apiKeySpendLimitExceeded","other","unauthorized","tooManyDenials","serverOverloaded","requestApproval"}){f.M("error")["codexErrorInfo"]=s;Check(!Rule.Limit(f),s);}
            var t=Obj(new{id=Id,originator="Codex Desktop",source="vscode",modelProvider="openai",status=new{type="idle"}});
            Check(Rule.Desktop(t)&&Rule.Quiet(t),"desktop idle");t.M("status")["type"]="active";Check(!Rule.Quiet(t),"busy");
            t["parentThreadId"]=Turn;Check(!Rule.Desktop(t),"agent");t["parentThreadId"]=null;t["originator"]="codex_cli_rs";Check(!Rule.Desktop(t),"cli");
            var events=new List<Map>{Obj(new{type="error",codex_error_info="usage_limit_exceeded",message=msg}),Obj(new{type="task_complete",turn_id=Turn,completed_at=now})};
            Check(Rule.Limit(History.Terminal(events,Turn,now)),"legacy error");
            Check(History.Terminal(events,Id,now)==null,"wrong turn");
            events.Last()["last_agent_message"]="done";Check(History.Terminal(events,Turn,now)==null,"later completion");
            events.Add(Obj(new{type="turn_aborted"}));Check(History.Terminal(events,Turn,now)==null,"cancelled");
            Map r=Obj(new{ordinaryUsageAllowed=false,rateLimitsByLimitId=new{codex=new{primary=new{usedPercent=100,resetsAt=now+60},secondary=new{usedPercent=100,resetsAt=now+120}}}});
            var q=Quota.Parse(r,now);Check(q.Blocked&&!q.Allowed&&q.WaitUntil==now+120,"longest window");
            r["ordinaryUsageAllowed"]=true;Check(!Quota.Parse(r,now).Allowed,"full meter overrides");
            Map b=r.M("rateLimitsByLimitId").M("codex");b.M("primary")["usedPercent"]=0;b.M("secondary")["usedPercent"]=14;
            q=Quota.Parse(r,now);
            Check(Rule.Ready(now,now-20,now-60,q),"recovered");
            Check(!Rule.Ready(now,now-1,now-60,q),"reset grace");
            Check(!Rule.Ready(now+50,now-30,now-60,q),"stale usage");
            Check(!Rule.Ready(now,0,now-59,q)&&Rule.Ready(now,0,now-60,q),"unconfirmed time");
            Check(!Rule.Ready(now,0,now-90,null),"usage missing");
            b["spendControlReached"]=true;Check(!Quota.Parse(r,now).Allowed,"spend control");b.Remove("spendControlReached");
            r["ordinaryUsageAllowed"]=null;Check(!Quota.Parse(r,now).Allowed,"unknown ordinary usage");
            Check(!Rule.EmptyQueue(Obj(new{data=new[]{1}}))&&!Rule.EmptyQueue(null)&&Rule.EmptyQueue(Obj(new{data=new string[0]})),"queue guards");
            string shell=Path.Combine(Environment.SystemDirectory,@"WindowsPowerShell\v1.0\powershell.exe")+" -NoProfile -Command ";
            Map req=Obj(new{method="item/commandExecution/requestApproval",@params=new{kind="command",threadId=Id,turnId=Turn,itemId="i",availableDecisions=new[]{"accept","decline"},command=shell+"Get-Date"}});
            Check(Rule.CheckRequest(req,Id,Turn,120)=="Get-Date","idle approved");
            Check(Rule.CheckRequest(req,Id,Turn,119)==null,"present");
            Check(Rule.CheckRequest(req,Turn,Turn,121)==null,"wrong thread");
            foreach(string key in new[]{"approvalId","networkApprovalContext","additionalPermissions","proposedNetworkPolicyAmendments","proposedExecpolicyAmendment","unfamiliarField"}){
                req.M("params")[key]="something";Check(Rule.CheckRequest(req,Id,Turn,130)==null,key);req.M("params").Remove(key);
            }
            req.M("params")["kind"]="humanCommand";Check(Rule.CheckRequest(req,Id,Turn,130)==null,"human only");
            foreach(string body in new[]{"Get-Date; Remove-Item x","Get-Date | something","Get-Date\n","Get-Date > file","Get-Date -Format s","Get-Content x","Get-Date\u202e","Get-Date && wget","Get-Location -Stack","Get-Date $(evil)","Get-Date \u0060","Get-Date "})Check(Rule.SafeCommand(shell+body)==null,body);
            Check(Rule.SafeCommand("powershell -Command Get-Date")==null,"no ambiguous shell");
            Check(Rule.SafeCommand(shell+"Get-Location")!=null&&Rule.SafeCommand(shell+"Get-TimeZone")!=null&&Rule.SafeCommand(shell+"$PSVersionTable.PSVersion")!=null&&Rule.SafeCommand(Path.Combine(Environment.SystemDirectory,"cmd.exe")+" /d /c ver")!=null,"other allowed checks");
            string dir=Path.Combine(Path.GetTempPath(),"RelayTest-"+Guid.NewGuid().ToString("N"));
            var receipts=new Receipts(dir);TestApprovals(receipts);
            Check(receipts.Reserve(Id,Turn,false)&&!receipts.Reserve(Id,Turn,false)&&receipts.Done(Id,Turn)&&receipts.Limited(Id),"reserve once and throttle");
            Check(new Receipts(dir).Done(Id,Turn),"survives restart");
            foreach(var scenario in new[]{"normal","active","changed","queued","skipped","unknown","wrong account","archived","manual","shared request","human only","no approval"}){
                var mock=new Scenario(scenario);
                var instance=new Watcher();
                instance.SetupTest(mock,receipts,(exe,id)=>{if(id!=mock.Thread.S("id"))throw new Exception("Wrong destination");mock.Sent++;return "Queued";});
                if(scenario=="no approval")instance.Approvals=false;
                var first=instance.StepForTest();
                Check(mock.Sent==0,"no early dispatch "+scenario);
                if(scenario=="skipped"){var task=first.Rows.First();instance.Commands.Enqueue(task);}
                if(scenario=="manual"){
                    var task=first.Rows.First();Check(task.Action=="Watch","earlier pause requires action");
                    instance.Commands.Enqueue(task);instance.StepForTest();
                }
                mock.Recovered=true;
                if(scenario=="active")mock.Thread["status"]=Obj(new{type="active"});
                if(scenario=="changed")mock.TurnData["status"]="interrupted";
                for(int i=0;i<3;i++)instance.StepForTest();
                Check(mock.Sent==((scenario=="normal"||scenario=="manual")?1:0),"one or zero dispatch "+scenario);
                Check(mock.Approved==(scenario=="shared request"?1:0),"one or zero approval "+scenario);
            }
            foreach(string mode in new[]{"order","reserve","night","hold","occupied"}){
                var fixture=new Scenario(mode);fixture.TurnData["completedAt"]=J.Now+1;
                fixture.Extra=Obj(fixture.Thread);
                string firstId=fixture.Thread.S("id"),secondId=Guid.NewGuid().ToString("D");
                fixture.Extra["id"]=secondId;
                string queued="";
                var engine=new Watcher();
                engine.SetupTest(fixture,receipts,(exe,id)=>{queued+=id;return "Queued.";});
                engine.StepForTest();
                engine.Plan.Rank(secondId,3);
                if(mode=="reserve")engine.Plan.Reserve=90;
                if(mode=="night")engine.Plan.Start(engine.Plan.Owner,new[]{firstId},J.Now+3600);
                if(mode=="hold")engine.Plan.Rank(secondId,0);
                if(mode=="occupied")fixture.Thread["status"]=Obj(new{type="active"});
                fixture.Recovered=true;
                engine.StepForTest();engine.StepForTest();
                string expected=mode=="order"?secondId:mode=="hold"||mode=="night"?firstId:"";
                Check(queued==expected,"scheduler "+mode);
            }
            foreach(var file in Directory.GetFiles(dir,"*.stamp"))File.Delete(file);Directory.Delete(dir);
            Console.WriteLine("PASS: "+count+" checks");return 0;
        }catch(Exception e){Console.Error.WriteLine("FAILED: "+e);return 1;}
    }
    class Scenario:IService{
        internal Map Thread,TurnData,Request,Extra;
        internal string Mode;
        internal int Sent,Approved;
        internal bool Recovered,Missing;
        internal string Reviewer="user";
        internal Scenario(string mode){
            Mode=mode;
            bool prompt=mode=="shared request"||mode=="human only"||mode=="no approval";
            string session=Guid.NewGuid().ToString("D");long at=J.Now-(mode=="manual"?900:0);
            Thread=Obj(new{id=session,originator="Codex Desktop",source="vscode",modelProvider="openai",updatedAt=at,status=new{type=prompt?"active":"idle",activeFlags=new[]{"waitingOnApproval"}}});
            TurnData=Obj(new{id=Turn,status=prompt?"inProgress":"failed",completedAt=at,error=new{codexErrorInfo="usageLimitExceeded",message="You've hit your usage limit."}});
            if(prompt)Request=Obj(new{id=18,method="item/commandExecution/requestApproval",@params=new{kind=mode=="human only"?"humanCommand":"command",threadId=session,turnId=Turn,itemId="i",availableDecisions=new[]{"accept","decline"},command=Path.Combine(Environment.SystemDirectory,"cmd.exe")+" /d /c ver"}});
        }
        public bool Shared{get{return Request!=null;}}
        public bool Dead{get{return false;}}
        public void Dispose(){}
        public Map Stopped(string thread,string turn){return null;}
        public Map[] Requests(){return Request==null||Missing||Approved>0?new Map[0]:new[]{Request};}
        public bool Accept(Map request){if(request!=Request)throw new Exception();Approved++;return true;}
        public Map Call(string method,object parameters,int timeout=8500){
            switch(method){
                case "account/read":return Obj(new{account=new{type="chatgpt",email=Mode=="wrong account"&&Recovered?"b":"a"}});
                case "account/rateLimits/read":return Obj(new{ordinaryUsageAllowed=Mode=="unknown"?(bool?)null:Recovered,rateLimits=new{primary=new{usedPercent=Recovered?10:100}}});
                case "thread/list":return Obj(new{data=Mode=="archived"&&Recovered?new Map[0]:Extra!=null?new[]{Thread,Extra}:new[]{Thread}});
                case "thread/turns/list":return Obj(new{data=new[]{TurnData}});
                case "thread/queue/list":return Obj(new{data=Mode=="queued"?new[]{"item"}:new string[0]});
                case "thread/resume":return Obj(new{thread=Thread,approvalsReviewer=Reviewer});
                default:throw new Exception("Unexpected request "+method);
            }
        }
    }
    internal static int Probe(){
        try{
            string home=Environment.GetEnvironmentVariable("CODEX_HOME"),exe=Environment.GetEnvironmentVariable("RELAY_TEST_CLI");
            if(String.IsNullOrEmpty(home)||Path.GetFileName(home)!="blank"||!File.Exists(exe))return 2;
            bool shared=Environment.GetEnvironmentVariable("RELAY_TEST_SHARED")=="1";
            using(var c=Rpc.Open(exe,shared)){
                Check(c.Call("account/read",new{refreshToken=false}).M("account")==null,"isolated account");
                var threads=c.Call("thread/list",new{sortKey="updated_at",limit=32,currentAccountOnly=true,archived=false}).A("data").OfType<Map>();
                Map target=threads.First(x=>x.S("id")==Id);
                Console.WriteLine("API source="+target.S("source")+" origin="+target.S("originator")+" path="+(target.S("path")!=""));
                Check(Rule.Desktop(target),"synthetic thread recognized");
                Map last=c.Call("thread/turns/list",new{threadId=Id,limit=1,sortDirection="desc",itemsView="notLoaded"}).A("data")[0] as Map;
                Check(Rule.Limit(History.Read(target,last)),"stored quota failure");
                Check(Rule.EmptyQueue(c.Call("thread/queue/list",new{threadId=Id,limit=1})),"empty queue");
                Check(!Rule.EmptyQueue(c.Call("thread/queue/list",new{threadId="019abcd1-12a4-7890-9345-000000000022",limit=1})),"existing queue");
                Console.WriteLine("PASS: "+count+" live CLI checks, shared="+shared);
            }
            return 0;
        }catch(Exception e){Console.Error.WriteLine(e);return 1;}
    }
}
}
#endif
