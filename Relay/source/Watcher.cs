using System;
using System.Collections.Generic;
using System.Collections.Concurrent;
using System.IO;
using System.Linq;
using System.Threading;
using System.Text.RegularExpressions;
using Map=System.Collections.Generic.Dictionary<string,object>;
namespace Relay {
internal class Row {
    internal string Id="",Turn="",Name="",Detail="",Action="";
    internal long Due;
    internal Row Copy(){return (Row)MemberwiseClone();}
}
internal class View {
    internal List<Finding> Insights=new List<Finding>();
    internal string State="",Sub="",Mode="",Permission="";
    internal List<Row> Rows=new List<Row>();
    internal Quota Usage;
    internal bool Online,Shared;
    internal List<TaskInfo> Chats=new List<TaskInfo>();
    internal int Active,Needs,Waiting;
    internal string Forecast="",Account="",LastReview="";
    internal int Feed,Subscriptions,Excluded;
    internal long Checked;
}
internal class Ticket {
    internal string Id,Turn,Name,Account;
    internal long Since,Due,At;
    internal string Sent;
    internal bool Connection;
    internal long SentAt;
}
internal class Watcher {
    internal readonly Planner Plan;
    internal Watcher(Planner plan=null){Plan=plan??new Planner();Approvals=Plan.Away;}
    readonly Dictionary<string,long> pulse=new Dictionary<string,long>();
    readonly Dictionary<string,string> priorStatus=new Dictionary<string,string>();
    readonly HashSet<string> sentActive=new HashSet<string>();
    readonly Dictionary<string,string> observed=new Dictionary<string,string>();
    internal volatile bool InsightsOpen;
    internal volatile string Selected="";
    readonly Analyst analyst=new Analyst();
    internal volatile bool Pause,Approvals=true,Stopping;
    internal volatile bool Retry=true;
    internal volatile View Screen=new View{State="Connecting",Sub="Looking for ChatGPT on this PC."};
    internal readonly ConcurrentQueue<string> Events=new ConcurrentQueue<string>();
    internal readonly ConcurrentQueue<Row> Commands=new ConcurrentQueue<Row>();
    readonly Dictionary<string,Ticket> tickets=new Dictionary<string,Ticket>();
    readonly Dictionary<string,string> subscribed=new Dictionary<string,string>();
    readonly HashSet<string> armed=new HashSet<string>(),ignored=new HashSet<string>();
    readonly Dictionary<string,long> checkedClean=new Dictionary<string,long>();
    readonly Queue<long> accepted=new Queue<long>();
    readonly Dictionary<string,long> checkedAtTime=new Dictionary<string,long>(),reping=new Dictionary<string,long>();
    readonly Dictionary<string,string> answered=new Dictionary<string,string>();
    readonly Dictionary<string,long> answerAt=new Dictionary<string,long>();
    readonly HashSet<string> once=new HashSet<string>();
    int excluded;
    string lastReview="";
    internal volatile bool Reconnect;
    readonly AutoResetEvent wake=new AutoResetEvent(false);
    Receipts log;
    IService rpc;
    Func<string> find=Host.Find;
    Func<string,string,string> queue=Host.Queue;
    Func<long> idle=()=>Host.Idle;
#if TEST
    internal void SetupTest(IService service, Receipts saved,Func<string,string,string> send){
        exe="simulated";find=()=>exe;rpc=service;log=saved;queue=send;idle=()=>121;reconnectAt=J.Now+3600;
    }
    internal void TestIdle(long seconds){idle=()=>seconds;}
    internal View StepForTest(){
        foreach(Ticket t in tickets.Values)t.Since-=95;
        Retry=true;return Tick();
    }
#endif
    Quota usage;
    readonly Chime sound=new Chime();
    internal int Finished;
    internal volatile string LastFinish="None since launch";
    void Complete(string id,Map last,bool active=false,bool live=false){
        if(last.S("status")!="completed"||last.V("error")!=null)return;
        if(!sound.Detect(id,last.S("id"),last.N("completedAt"),started,J.Now,active,live))return;
        LastFinish=DateTime.Now.ToString("HH:mm:ss")+(live?" · live event":" · task history");
        Interlocked.Exchange(ref Finished,1);
        Plan.Record(id,"Turn completed.");
        Events.Enqueue("Turn completed. "+(Plan.Volume(false)==0?"Sound muted.":""));
    }
    long started=J.Now,refreshed,loginAt,reconnectAt;
    string exe,user,previous;
    bool switched;
    internal void Kick(){wake.Set();}
    internal void Launch(){new Thread(Run){IsBackground=true,Name="Relay monitor"}.Start();}
    internal void Stop(){Stopping=true;Kick();}
    void Note(string s){if(s!=previous){Events.Enqueue(s);previous=s;}}
    void Reset(){
        if(rpc!=null)rpc.Dispose();
        rpc=null;usage=null;loginAt=refreshed=0;subscribed.Clear();reping.Clear();checkedClean.Clear();checkedAtTime.Clear();analyst.Clear();
    }
    void Run(){
        try{
            while(!Stopping){
                int ms=7000;
                try{
                    if(log==null)log=new Receipts(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"RelayForChatGPT","receipts"));
                    if(Pause){
                        Reset();Screen=new View{State="Monitoring paused",Sub="Resume to check usage and tasks.",Mode="Paused",Permission="All automatic actions are paused."};
                    }else{
                        var updated=Tick();if(!Pause)Screen=updated;
                    }
                }catch(Exception e){
                    Reset();
                    string issue=e is UnauthorizedAccessException?"Could not save local retry records.":e is TimeoutException?"ChatGPT took too long to respond.":e is RpcError?"ChatGPT did not return "+e.Message+".":"Could not connect to the local Codex service.";
                    Screen=new View{State="Waiting to reconnect",Sub=issue,Mode="Retrying in 20s",Permission="Approvals on hold."};
                    Note(issue);ms=20000;
                }
                if(!Stopping)wake.WaitOne(ms);
            }
        }finally{Reset();}
    }
    View Tick(){
        long now=J.Now;
        while(true){
            Row action;if(!Commands.TryDequeue(out action))break;
            string key=action.Id+"/"+action.Turn;
            if(action.Action=="Skip"){
                ignored.Add(key);log.Reserve(action.Id,action.Turn,true);
                Ticket old;if(tickets.TryGetValue(action.Id,out old)&&old.Turn==action.Turn)tickets.Remove(action.Id);
                Plan.Record(action.Id,"Skipped this interruption.");Note("Skipped this interruption.");
            }else if(action.Action=="Watch"){armed.Add(key);Note("Added an earlier interruption.");}
        }
        string found=find();
        if(found==null){
            Reset();return new View{State="Waiting for ChatGPT",Sub="Open the Windows app and leave your task open.",Mode="Checking every 7s",Permission="Waiting for a supported desktop session."};
        }
        if(Reconnect){Reconnect=false;Reset();}
        if(exe!=found || rpc==null || rpc.Dead || (!rpc.Shared && now>=reconnectAt)){
            Reset();exe=found;
            try{rpc=Rpc.Open(exe,true);}catch{rpc=Rpc.Open(exe,false);}
            ((Rpc)rpc).Changed=Kick;
            reconnectAt=now+120;
            Note(rpc.Shared?"Connected to the shared Codex service.":"Connected through the local Codex tools.");
        }
        if(Retry){loginAt=refreshed=0;Retry=false;checkedClean.Clear();}
        if(now>=loginAt){
            Map a=rpc.Call("account/read",new{refreshToken=false});
            if(a.M("account").S("type")!="chatgpt"){
                Reset();
                return new View{State="Sign-in unavailable",Sub="Open a local Codex chat with your ChatGPT account.",Mode="No account",Permission="No verified session. Approvals on hold."};
            }
            string who=Identity(a);
            if(who==null)return new View{State="Account unavailable",Sub="Waiting for a verified account.",Mode="Waiting"};
            if(user!=null&&user!=who){tickets.Clear();armed.Clear();checkedClean.Clear();usage=null;subscribed.Clear();analyst.Clear();started=now+1;switched=true;refreshed=0;Note("Switched account. Cleared pending tasks.");}
            if(user!=who){lastReview="";answered.Clear();answerAt.Clear();reping.Clear();priorStatus.Clear();pulse.Clear();sentActive.Clear();observed.Clear();Plan.Bind(who);}
            user=who;loginAt=now+45;
        }
        if(now>=refreshed)Usage();
        var model=new View{Online=true,Shared=rpc.Shared,Mode=rpc.Shared?"Shared session":"Local session",Usage=usage,Checked=now};
        var list=List(null);model.Excluded=excluded;
        foreach(string id in tickets.Keys.Concat(sentActive).Concat(subscribed.Keys).Except(list.Keys).ToList()){
            Map old;var exact=List(id);
            if(exact.TryGetValue(id,out old))list[id]=old;else{tickets.Remove(id);sentActive.Remove(id);Note("Removed a chat that is no longer available.");}
        }
        var active=new HashSet<string>();int needs=0;
        model.Account=user;
        bool busy=list.Values.Any(x=>x.M("status").S("type")=="active");
        bool occupied=busy||tickets.Values.Any(x=>x.Sent!=null)||sentActive.Count>0;
        foreach(Map t in list.Values.OrderByDescending(x=>Plan.Rank(x.S("id")))){
            if(Stopping||Pause)break;
            string id=t.S("id"),name=Title(t);
            string state=t.M("status").S("type");
            Ticket ticket;tickets.TryGetValue(id,out ticket);
            var info=new TaskInfo{Id=id,Name=name,Status=state=="notLoaded"?"Closed":state=="systemError"?"Check chat":"Idle",Running=state=="active"};
            model.Chats.Add(info);
            string was;priorStatus.TryGetValue(id,out was);
            priorStatus[id]=state;
            var liveService=rpc as Rpc;
            var finish=liveService==null?null:liveService.TakeFinish(id);
            if(finish!=null&&finish.N("received")>=started&&Failure(t,finish)==null)Complete(id,finish,false,true);
            if(state!="active"&&(was=="active"||sentActive.Contains(id))){
                try{
                    var final=Last(id);
                    string outcome=final.S("status");
                    if(outcome=="completed"&&Failure(t,final)==null){Complete(id,final,true);}
                    else if(outcome=="failed"||outcome=="interrupted")Plan.Record(id,outcome=="failed"?"Turn failed. Check chat.":"Turn interrupted.");
                    else Plan.Record(id,"Activity stopped. Check the chat.");
                    sentActive.Remove(id);
                }catch(RpcError){Note("Could not verify the last result.");}
            }
            if(state!="active"&&answered.Remove(id)){
                answerAt.Remove(id);
                StoreReview(id,"Approval wait ended. Check the task result.");
            }
            if(state=="active"){
                active.Add(id);info.Status="Working";model.Active++;
                if(ticket!=null && ticket.Sent==null)tickets.Remove(id);
                var flags=t.M("status").A("activeFlags")??new object[0];
                bool waiting=flags.Contains("waitingOnApproval"),input=flags.Contains("waitingOnUserInput");
                if(rpc.Shared&&!subscribed.ContainsKey(id)&&subscribed.Count<32){
                    try{Attach(id);}catch(RpcError){Note("A chat could not share approval requests.");}
                }
                Map[] pendingHere=Requests(id);
                // Some desktop builds forward the pending request only on subscription.
                if(waiting&&rpc.Shared&&pendingHere.Length==0&&subscribed.ContainsKey(id)){
                    long first;
                    if(!reping.TryGetValue(id,out first))reping[id]=now;
                    else if(now-first>=8){
                        reping[id]=now+120;
                        try{Attach(id);pendingHere=Requests(id);}catch(RpcError){}
                    }
                }else reping.Remove(id);
                if(!waiting&&!input&&answered.Remove(id)){
                    answerAt.Remove(id);StoreReview(id,"Approval wait cleared. Task active.");
                }
                if(waiting||input||pendingHere.Length>0){
                    bool manual=true;
                    string reason;
                    try{reason=ReviewOne(id,waiting,input,pendingHere,out manual);}
                    catch(RpcError){reason="Could not verify the request. Open chat.";manual=true;}
                    info.Needs=manual;info.Status=reason;
                    if(manual)needs++;
                    model.Rows.Add(new Row{Id=id,Name=name,Detail=reason,Action="Open"});
                }
                var server=rpc as Rpc;
                long lastPulse=server==null?0:server.LastActivity(id);
                string mark=t.N("updatedAt")+"/"+lastPulse+"/"+info.Status;
                if(!observed.ContainsKey(id)||observed[id]!=mark||was!="active"){observed[id]=mark;pulse[id]=now;}
                if(!info.Needs&&!input&&!waiting&&pendingHere.Length==0&&now-pulse[id]>=900){
                    info.Needs=true;info.Status="Quiet for 15 min. Verify progress.";needs++;
                    model.Rows.Add(new Row{Id=id,Name=name,Detail=info.Status});
                }
                if(ticket==null || ticket.Sent==null)continue;
            }
            if(!Rule.Quiet(t)&&ticket==null)continue;
            long checkedAt,cleanAt;
            if(ticket==null && (t.N("updatedAt")<now-8*86400 || (checkedClean.TryGetValue(id,out checkedAt)&&checkedAt==t.N("updatedAt")&&t.N("updatedAt")<now-60&&checkedAtTime.TryGetValue(id,out cleanAt)&&now-cleanAt<30&&rpc.Stopped(id,null)==null)))continue;
            try{
                Map last=Last(id);
                if(ticket!=null&&ticket.Sent!=null){
                    if(last.S("id")!=ticket.Turn && last.S("id").Length>0){
                        bool received=Ours(id,last.S("id"));
                        string msg=Confirmation(received,last.S("status"));
                        if(received&&last.S("status")=="inProgress")sentActive.Add(id);
                        Note(msg);Plan.Record(id,msg);
                        tickets.Remove(id);ticket=null;
                    }else{
                        model.Rows.Add(new Row{Id=id,Name=name,Detail=now>ticket.SentAt+90?"Not confirmed. Check the chat queue.":ticket.Sent});
                        if(now>ticket.SentAt+90&&!info.Needs){needs++;info.Needs=true;info.Status="Delivery unconfirmed. Check chat.";}
                        if(now>ticket.SentAt+600){tickets.Remove(id);Plan.Record(id,"Unconfirmed delivery. Check queue before continuing.");}
                        continue;
                    }
                }
                Map failure=Failure(t,last);
                bool connection=failure==null&&Plan.Network&&Transient(last);
                if(connection)failure=last;
                if(failure==null || !Rule.Quiet(t)){
                    if(ticket!=null){tickets.Remove(id);Note("Task changed. Canceled its retry.");}
                    if(failure==null&&Rule.Quiet(t))Complete(id,last);
                    if(last.S("status")=="completed"){checkedClean[id]=t.N("updatedAt");checkedAtTime[id]=now;}
                    continue;
                }
                string turn=failure.S("id"),key=id+"/"+turn;
                if(ticket!=null && ticket.Turn!=turn){tickets.Remove(id);ticket=null;}
                if(ignored.Contains(key)||log.Done(id,turn))continue;
                long at=failure.N("completedAt");if(at<=0)at=failure.N("startedAt");
                bool current=(at>=started&&at<=now+30) || (!switched && rpc.Shared && state!="notLoaded" && at>=now-24*3600 && at<=now+30);
                if(connection&&at<started)continue;
                if(ticket==null&&!current&&!armed.Contains(key)){
                    model.Rows.Add(new Row{Id=id,Turn=turn,Name=name,Detail="Earlier usage pause  ·  "+J.When(at),Action="Watch"});continue;
                }
                if(ticket==null){
                    long due=connection?now+90:Rule.Reset(failure.M("error").S("message"),at);
                    ticket=new Ticket{Id=id,Turn=turn,Name=name,At=at,Since=now,Due=due,Connection=connection,Account=user};tickets[id]=ticket;
                    string cause=connection?"Connection failed. Checking again in 90s.":"Usage pause found. Waiting for capacity.";
                    Note(cause);Plan.Record(id,cause);refreshed=0;
                }
                if(usage!=null && usage.Blocked && usage.WaitUntil>ticket.Due)ticket.Due=usage.WaitUntil;
                if(ticket.Due>0 && now>=ticket.Due+15 && (usage==null||usage.ReadAt<ticket.Due+15) && now>=refreshed-10)refreshed=0;
                var row=new Row{Id=id,Name=name,Turn=turn,Due=ticket.Due,Action="Skip"};
                string block=Plan.Block(id,usage);
                if(block!="")row.Detail=block;
                else if(ticket.Due>now)row.Detail=(connection?"Retry after ":"Reset at ")+J.When(ticket.Due);
                else if(rpc.Shared && state=="notLoaded")row.Detail="Open this task in ChatGPT to resume";
                else if(log.Limited(id)||log.Loop(id))row.Detail="Retry limit reached. Check ChatGPT.";
                else if(occupied)row.Detail="Waiting for the current task";
                else if(ticket.Since+20>now)row.Detail="Checking pause before continuing";
                else if(usage!=null&&usage.Blocked)row.Detail="Waiting for available usage";
                else if(usage==null||!usage.Allowed)row.Detail="Waiting for usage confirmation";
                else if(ticket.Due==0&&now<ticket.Since+60)row.Detail="Confirming capacity for one minute";
                else{
                    row.Detail=Dispatch(ticket);
                    if(ticket.Sent!=null){row.Action="";occupied=true;}
                }
                if(row.Detail.StartsWith("Check the connection")||row.Detail.StartsWith("Retry limit")||row.Detail.StartsWith("Open this task")||row.Detail.Contains("Check ChatGPT")){needs++;info.Needs=true;}
                info.Status=row.Detail;model.Rows.Add(row);
            }catch(RpcError){if(ticket!=null)model.Rows.Add(new Row{Id=id,Name=name,Detail="Waiting for the latest task status"});}
        }
        foreach(var id in subscribed.Keys.Where(id=>!active.Contains(id)).ToArray()){
            try{rpc.Call("thread/unsubscribe",new{threadId=id});}catch(RpcError){}
            subscribed.Remove(id);
        }
        model.Feed=rpc.Requests().Length;model.Subscriptions=subscribed.Count;
        if(!Pause&&!Stopping){
            try{model.Insights=analyst.Read(rpc,list.Values,Title,InsightsOpen,Selected);}
            catch{Note("Usage breakdown unavailable for this check.");}
        }
        model.Checked=J.Now;model.Usage=usage;
        int pending=tickets.Values.Count(x=>x.Sent==null);
        model.Needs=needs;model.Waiting=pending;
        Plan.Observe(usage,model.Active>0&&model.Active>needs);
        model.Forecast=Plan.Forecast(usage);
        foreach(var item in model.Chats){
            string mark="review:"+item.Id;
            if(item.Needs&&(!observed.ContainsKey(mark)||observed[mark]!=item.Status)){StoreReview(item.Id,item.Status);observed[mark]=item.Status;}
            if(!item.Needs)observed.Remove(mark);
        }
        model.LastReview=lastReview;
        model.Online=true;
        model.State=pending>0?(pending==1?"1 task waiting":pending+" tasks waiting"):
            needs>0?"Review needed":tickets.Count>0?"Checking delivery":usage==null?"Usage unavailable":usage.Blocked?"Usage limit reached":"Watching for pauses";
        model.Sub=pending>0?"Relay checks usage again before resuming.":needs>0?"Open ChatGPT to review the pending request.":
            tickets.Count>0?"Looking for the continuation in ChatGPT.":usage==null?"No retries until ChatGPT confirms availability.":
            list.Count==0?"Open a local Work or Codex conversation.":"Watching new usage stops in local chats.";
        model.Permission=!Approvals?"Automatic checks are off.":!rpc.Shared?"No live approvals. Open Help to reconnect.":idle()<Plan.Delay?"Ready after "+Plan.Delay+" seconds away.":"Away. Checking limited read-only requests.";
        if(needs>0){model.State="Review needed";model.Sub=model.Chats.First(x=>x.Needs).Status;}
        if(Plan.Ended||Plan.SaveError){model.State=Plan.SaveError?"Settings unavailable":"Overnight plan stopped";model.Sub="Automatic actions paused. Open Planner to review.";model.Permission="On hold.";}
        else if(Plan.Locked){model.Sub="Overnight until "+J.When(Plan.Until)+" · selected chats only";}
        return model;
    }
    Map Failure(Map t,Map last){
        if((last.S("status")=="completed"&&last.V("error")==null)||(last.S("status")=="failed"&&last.M("error").S("codexErrorInfo")=="")){
            Map notified=rpc.Stopped(t.S("id"),last.S("id"));
            if(notified!=null&&notified.S("id")==last.S("id")&&Rule.Limit(notified))return notified;
        }
        return History.Read(t,last);
    }
    static string Identity(Map account){
        Map a=account.M("account");if(a.S("type")!="chatgpt")return null;
        string id=account.S("userId");if(id=="")id=a.S("email");
        return id==""?null:J.Hash(id+"\n"+a.S("workspaceName"));
    }
    static string Title(Map t){
        string s=Regex.Replace(t.S("name"),@"[\p{Cc}\p{Cf}]"," ").Trim();
        return s.Length==0?"Chat "+t.S("id").Substring(0,8):s.Substring(0,Math.Min(s.Length,65));
    }
    void Usage(){
        try{
            var fresh=Quota.Parse(rpc.Call("account/rateLimits/read",new{excludeResetCreditDetails=true},14000),J.Now);
            if(usage!=null&&usage.Account!=""&&usage.Account!=fresh.Account){Plan.Bind("");user=null;tickets.Clear();armed.Clear();started=J.Now+1;switched=true;throw new IOException();}
            usage=fresh;
        }catch(RpcError){usage=null;}
        refreshed=J.Now+(tickets.Count==0?90:30);
        foreach(var t in tickets.Values)if(t.Due+15>J.Now)refreshed=Math.Min(refreshed,t.Due+15);
    }
    Dictionary<string,Map> List(string id){
        var data=rpc.Call("thread/list",new{archived=false,currentAccountOnly=true,sortKey="updated_at",limit=64,includedThreadIds=id==null?null:new[]{id}}).A("data");
        if(data==null)throw new IOException();
        if(id==null)excluded=data.OfType<Map>().Count(t=>!Rule.Desktop(t));
        return data.OfType<Map>().Where(t=>Rule.Desktop(t)&&(id==null||t.S("id")==id)).ToDictionary(t=>t.S("id"));
    }
    Map Last(string id){
        return (rpc.Call("thread/turns/list",new{threadId=id,limit=1,sortDirection="desc",itemsView="notLoaded"}).A("data")??new object[0]).FirstOrDefault() as Map;
    }
    internal static string Confirmation(bool ours,string state){
        if(!ours)return "A newer turn appeared. No retry sent.";
        return state=="completed"?"Continuation completed.":state=="inProgress"?"Continuation running.":state=="failed"?"Continuation failed. Check ChatGPT.":state=="interrupted"?"Continuation interrupted.":"Delivery seen. Activity unconfirmed.";
    }
    internal static bool Transient(Map turn){
        if(!J.Id(turn.S("id"))||turn.S("status")!="failed")return false;
        Map code=turn.M("error").M("codexErrorInfo");
        if(code==null||code.Count!=1)return false;
        Map reason=code.M("httpConnectionFailed")??code.M("responseStreamConnectionFailed");
        if(reason==null)return false;
        if(reason.V("httpStatusCode")==null)return true;
        long n=reason.N("httpStatusCode");
        return n==502||n==503||n==504;
    }
    internal static bool NoWork(Map full,string turn){
        var items=full.A("items");
        if(full.S("id")!=turn||!Transient(full)||full.S("itemsView")!="full"||items==null||items.Length!=1)return false;
        Map m=items[0] as Map;var content=m.A("content");
        if(m.S("type")!="userMessage"||content==null||content.Length!=1)return false;
        Map v=content[0] as Map;
        return v.S("type")=="text"&&v.S("text").Trim()!=""&&v.S("text")!=Rule.Message;
    }
    bool Ours(string id,string turnId){
        Map turn=(rpc.Call("thread/turns/list",new{threadId=id,limit=1,sortDirection="desc",itemsView="summary"}).A("data")??new object[0]).FirstOrDefault() as Map;
        return turn.S("id")==turnId && (turn.A("items")??new object[0]).OfType<Map>().Where(i=>i.S("type")=="userMessage").Any(i=>(i.A("content")??new object[0]).OfType<Map>().Any(x=>x.S("text")==Rule.Message));
    }
    string Dispatch(Ticket t){
        if(usage==null||J.Now-usage.ReadAt>20)Usage();
        if(!Rule.Ready(J.Now,t.Due,t.Since,usage))return "Rechecking usage availability";
        if(Identity(rpc.Call("account/read",new{refreshToken=false}))!=t.Account)throw new IOException();
        Map current;if(!List(t.Id).TryGetValue(t.Id,out current)||!Rule.Quiet(current))return "Task changed. Rechecking.";
        if(!Rule.EmptyQueue(rpc.Call("thread/queue/list",new{threadId=t.Id,limit=1})))return "Another message is queued. Waiting.";
        Map f;
        if(t.Connection){
            f=(rpc.Call("thread/turns/list",new{threadId=t.Id,limit=1,sortDirection="desc",itemsView="full"}).A("data")??new object[0]).FirstOrDefault() as Map;
            if(!Plan.Network||!NoWork(f,t.Turn)||log.Recent(t.Id,86400)>0)return "Check the connection failure manually";
        }else f=Failure(current,Last(t.Id));
        if(f.S("id")!=t.Turn || (!t.Connection&&!Rule.Limit(f)) || Pause || Stopping || !Commands.IsEmpty ||
           find()!=exe || (rpc.Shared&&current.M("status").S("type")=="notLoaded") || !Rule.Ready(J.Now,t.Due,t.Since,usage))return "Rechecking conversation";
        if(Plan.Block(t.Id,usage)!=""||log.Loop(t.Id)||log.Limited(t.Id))return "Automatic actions on hold";
        if(!log.Reserve(t.Id,t.Turn,false))return "Already handled or cannot save retry record";
        t.SentAt=J.Now;t.Sent="Delivery uncertain. Check ChatGPT.";
        if(!Pause && !Stopping && Commands.IsEmpty&&Plan.Block(t.Id,usage)==""&&(!t.Connection||Plan.Network))t.Sent=queue(exe,t.Id);
        Plan.Record(t.Id,t.Sent);Note(t.Sent);return t.Sent;
    }
    void Attach(string id){
        Map obj=rpc.Call("thread/resume",new{threadId=id,excludeTurns=true});
        Map t=obj.M("thread");
        if(t.S("id")==id && t.M("status").S("type")=="active"){
            subscribed[id]=obj.S("approvalsReviewer");
        }else{subscribed.Remove(id);rpc.Call("thread/unsubscribe",new{threadId=id});}
    }
    Map[] Requests(string id){
        return rpc.Requests().Where(m=>m.M("params").S("threadId")==id).ToArray();
    }
    void StoreReview(string id,string msg){
        lastReview=DateTime.Now.ToString("HH:mm:ss")+"   "+msg;Plan.Record(id,msg);Note(msg);
    }
    string ReviewOne(string id,bool waiting,bool input,Map[] prompts,out bool manual){
        manual=true;
        if(input)return "ChatGPT needs your answer";
        if(!rpc.Shared)return "No shared feed. Review in ChatGPT.";
        if(!waiting)return "Live request. Waiting for task status.";
        if(answered.ContainsKey(id)&&prompts.Length==0){
            if(J.Now-answerAt[id]>=30)return "Still waiting after approval. Check chat.";
            manual=false;return "Sent once. Checking task status.";
        }
        if(prompts.Length==0)return "Approval visible, details unavailable";
        if(prompts.Length>1)return "Multiple requests. Review in ChatGPT.";
        Map req=prompts[0],p=req.M("params");
        if(req.S("method")!="item/commandExecution/requestApproval")return Rule.ManualReason(req);
        string reviewer;
        if(!subscribed.TryGetValue(id,out reviewer))return "No verified approval subscription";
        if(reviewer!="user")return "ChatGPT controls this review";
        if(!Approvals)return "Away approvals disabled";
        if(!Plan.Permit(id))return Plan.Block(id,usage);
        string turn=p.S("turnId");
        string kind=Rule.Inspect(req,id,turn);
        if(kind==null)return Rule.ManualReason(req);
        string key=J.Hash(id+"/"+turn+"/"+p.S("itemId"));
        if(once.Contains(key))return "Already answered. Check chat.";
        long remaining=Plan.Delay-idle();
        if(remaining>0){manual=false;return "Read-only check after "+remaining+"s idle";}
        while(accepted.Count>0&&accepted.Peek()<=J.Now-3600)accepted.Dequeue();
        if(accepted.Count>=6)return "Hourly approval cap reached";
        if(Plan.Reserve>0&&(usage==null||J.Now-usage.ReadAt>20))Usage();
        string block=Plan.Block(id,usage);if(block!="")return block;
        if(Identity(rpc.Call("account/read",new{refreshToken=false}))!=user)throw new IOException();
        Map current;
        if(!List(id).TryGetValue(id,out current)||current.M("status").S("type")!="active")return "Task changed. Checking again.";
        object[] flags=current.M("status").A("activeFlags")??new object[0];
        if(!flags.Contains("waitingOnApproval")||flags.Contains("waitingOnUserInput"))return "Request changed. Checking again.";
        Map last=Last(id);
        if(last.S("status")!="inProgress"||last.S("id")!=turn)return "Cannot verify the active turn";
        if(Pause||Stopping||!Approvals||find()!=exe||Plan.Block(id,usage)!=""||Requests(id).Length!=1||
           Rule.CheckRequest(req,id,turn,idle(),Plan.Delay)==null)return "Request on hold. Checking again.";
        if(!rpc.Accept(req))return "Request no longer available";
        accepted.Enqueue(J.Now);once.Add(key);answered[id]=key;answerAt[id]=J.Now;
        StoreReview(id,"Sent one-time approval · "+kind);manual=false;Kick();
        return "Sent once. Checking task status.";
    }
}
}