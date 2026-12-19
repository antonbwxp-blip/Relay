using System;
using System.IO;
using System.Linq;
using System.Media;
using System.Threading;
using System.Collections.Generic;
namespace Relay {
internal sealed class Chime {
    readonly HashSet<string> played=new HashSet<string>();
    HashSet<string> attention=new HashSet<string>();
    internal bool Feedback(View v){
        if(!v.Online)return false;
        var next=new HashSet<string>(v.Chats.Where(x=>x.Needs).Select(x=>x.Id));
        bool notify=next.Except(attention).Any();attention=next;return notify;
    }
    internal bool Done(string id,string turn,long at,long start,long now){
        return Detect(id,turn,at,start,now,false,false);
    }
    readonly Dictionary<string,string> baseline=new Dictionary<string,string>();
    internal bool Detect(string id,string turn,long at,long start,long now,bool active,bool live){
        if(String.IsNullOrWhiteSpace(turn)||turn.Length>256)return false;
        string old;bool changed=baseline.TryGetValue(id,out old)&&old!=turn;
        baseline[id]=turn;
        if(at>1000000000000L)at/=1000;
        if(at>0&&at<start)return false;
        if(!live&&!active&&!changed&&(at<=start||at>now+5))return false;
        return played.Add(id+"/"+turn);
    }
    internal static byte[] Wave(bool ask,int volume){
        const int rate=44100;
        int count=ask?35280:57330;
        double[] notes=ask?new[]{587.33,440.0}:new[]{523.25,659.255,783.99};
        using(var stream=new MemoryStream())using(var w=new BinaryWriter(stream)){
            w.Write(0x46464952);w.Write(36+2*count);w.Write(0x45564157);w.Write(0x20746D66);w.Write(16);
            w.Write((short)1);w.Write((short)1);w.Write(rate);w.Write(rate*2);w.Write((short)2);w.Write((short)16);
            w.Write(0x61746164);w.Write(count*2);
            for(int i=0;i<count;i++){
                double mix=0;
                for(int k=0;k<notes.Length;k++){
                    double t=(double)i/rate-k*(ask?.19:.135);if(t<0)continue;
                    double a=2*Math.PI*notes[k]*t;
                    double env=(1-Math.Exp(-175*t))*Math.Exp(-(ask?7.8:4.7)*t);
                    mix+=env*(Math.Sin(a)+.20*Math.Sin(2.003*a)*Math.Exp(-5*t)+.065*Math.Sin(3.01*a));
                }
                w.Write((short)(12800*mix*Math.Min(1,(count-i)/2205.0)*Math.Max(0,Math.Min(100,volume))/100.0));
            }
            return stream.ToArray();
        }
    }
    static readonly object gate=new object();
    internal static void Play(bool ask,int volume){
        if(volume<=0)return;
        ThreadPool.QueueUserWorkItem(delegate{
            lock(gate)try{
                using(var data=new MemoryStream(Wave(ask,volume)))
                using(var player=new SoundPlayer(data)){player.Load();player.PlaySync();}
            }catch{}
        });
    }
}
}