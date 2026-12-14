using System;
using System.Globalization;

internal sealed class Extras {
    internal bool Easy,Quiet,One,Equip,Keep,Unlimited,Cargo;
    internal float Speed=1;
    internal static bool ParseSpeed(string value,out float speed)=>float.TryParse(value,NumberStyles.AllowDecimalPoint,Bridge.Inv,out speed) && speed>=0.1f && speed<=10;
    internal int Geo=1,Shards=1;
    internal static bool Factor(string text,out int n)=>int.TryParse(text,NumberStyles.None,CultureInfo.InvariantCulture,out n) && n>=1 && n<=1000;
    internal static Extras Read(string root) {
        var p=Bridge.Read(root,"extras");
        var v=new Extras();
        int g,s;
        if((p.Length==6 || p.Length==11) && Factor(p[4],out g) && Factor(p[5],out s)) {
            v.Easy=p[0]=="1" || p[1]=="1";v.Quiet=p[2]=="1";v.One=p[3]=="1";
            v.Geo=g;v.Shards=s;
            if(p.Length==11) {
                if(!ParseSpeed(p[6],out v.Speed))v.Speed=1;
                v.Equip=p[7]=="1";v.Keep=p[8]=="1";v.Unlimited=p[9]=="1";v.Cargo=p[10]=="1";
            }
        }
        return v;
    }
    string[] Fields()=>new[]{Easy?"1":"0",Easy?"1":"0",Quiet?"1":"0",One?"1":"0",Geo.ToString(),Shards.ToString(),
        Speed.ToString(Bridge.Inv),Equip?"1":"0",Keep?"1":"0",Unlimited?"1":"0",Cargo?"1":"0"};
    internal void Store(string root)=>Bridge.Write(root,"extras",Fields());
    internal string Signature(bool jump)=>string.Join(",",Fields())+(jump?",1":",0");
    internal static bool Jump(string root)=>Array.IndexOf(Bridge.Read(root,"jump"),"1")==0;
    internal static void SetJump(string root,bool enabled)=>Bridge.Write(root,"jump",enabled?"1":"0");
    internal int Gain(int amount,int type,int balance) {
        int factor=type==0?Geo:type==1?Shards:1;
        if(amount<=0 || factor==1)return amount;
        return (int)Math.Min((long)amount*factor,int.MaxValue-Math.Max(balance,0));
    }
    internal int Damage(int n)=>One && n>1?1:n;
    internal static bool AssistCatch(string action)=>action=="Flip" || action=="Plop" || action=="Flop" || action=="Roll" || action=="Coral";
    internal static float BiteDelay(float original)=>Math.Min(.35f,original);
    internal static float HookWindow(float original)=>Math.Max(3f,original);
}

internal sealed class LocketRetry {
    object source;
    float last;
    int misses;
    internal void Reset() { source=null;misses=0; }
    internal bool Allow(object action,float now,bool ordinary) {
        if(action!=source || now-last>4f)misses=0;
        source=action;
        last=now;
        misses=Math.Min(3,misses+1);
        if(misses<3 || !ordinary)return false;
        Reset();
        return true;
    }
}
