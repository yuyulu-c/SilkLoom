using System;
using System.Globalization;

internal sealed class Extras {
    internal bool Easy,Fast,Quiet,One;
    internal int Geo=1,Shards=1;
    internal static bool Factor(string text,out int n)=>int.TryParse(text,NumberStyles.None,CultureInfo.InvariantCulture,out n) && n>=1 && n<=1000;
    internal static Extras Read(string root) {
        var p=Bridge.Read(root,"extras");
        var v=new Extras();
        int g,s;
        if(p.Length==6 && Factor(p[4],out g) && Factor(p[5],out s)) {
            v.Easy=p[0]=="1";v.Fast=p[1]=="1";v.Quiet=p[2]=="1";v.One=p[3]=="1";
            v.Geo=g;v.Shards=s;
        }
        return v;
    }
    internal void Store(string root)=>Bridge.Write(root,"extras",Easy?"1":"0",Fast?"1":"0",Quiet?"1":"0",One?"1":"0",Geo.ToString(),Shards.ToString());
    internal int Gain(int amount,int type,int balance) {
        int factor=type==0?Geo:type==1?Shards:1;
        if(amount<=0 || factor==1)return amount;
        return (int)Math.Min((long)amount*factor,int.MaxValue-Math.Max(balance,0));
    }
    internal int Damage(int n)=>One && n>1?1:n;
}
