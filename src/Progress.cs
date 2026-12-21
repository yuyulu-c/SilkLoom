using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;

public sealed class Journal {
    public string Id,Label;
    public int Target;
    public bool Match(string q)=> (Label+" "+Id).IndexOf(q,StringComparison.OrdinalIgnoreCase)>=0;
    public static readonly Journal[] All=Read().ToArray();
    public string Kind="Hunter";
    public string Group=>Kind=="Hunter"?"猎人图鉴":Kind=="Fish"?"钓鱼图鉴":Kind=="Wish"?"祈愿":"安全屋图鉴";
    public string Table=>Kind=="Fish"?"ReelbugsDeposited":Kind=="Memory"?"MementosDeposited":Kind=="Wish"?"QuestCompletionData":"Relics";
    public string Board=>Kind=="Fish"?"DeskPlacedReelbugList":Kind=="Memory"?"DeskPlacedMementoList":Kind=="Music"?"DeskPlacedLibrarianList":"DeskPlacedRelicList";
    public static readonly Journal[] Entries=All.Concat(Collections()).ToArray();
    static IEnumerable<Journal> Collections() {
        using(var r=new StreamReader(typeof(Journal).Assembly.GetManifestResourceStream("Collections.txt"))) {
            string line;
            while((line=r.ReadLine())!=null) {
                var parts=line.Split('|');
                yield return new Journal{Kind=parts[0],Id=parts[1],Label=parts[2],Target=1};
            }
        }
    }
    static IEnumerable<Journal> Read() {
        using(var r=new StreamReader(typeof(Journal).Assembly.GetManifestResourceStream("Journal.txt"))) {
            string line;
            while((line=r.ReadLine())!=null) {
                var parts=line.Split('|');
                yield return new Journal{Id=parts[0],Label=parts[1],Target=int.Parse(parts[2])};
            }
        }
    }
}

internal sealed class ProgressReport {
    internal static readonly Journal[] Books=Journal.Entries.Where(j=>j.Kind!="Wish").ToArray();
    internal static readonly Journal[] Wishes=Journal.Entries.Where(j=>j.Kind=="Wish").ToArray();
    // One state per catalog stage. A missing report is never evidence of an unaccepted wish.
    internal static char WishState(bool accepted,bool completed)=>completed?'+':accepted?'-':'?';
    internal static bool ValidWishes(string report)=>report?.Length==Wishes.Length && report.All(c=>c=='+' || c=='-' || c=='?');
    internal static bool CanCompleteWish(string id,string expected,bool accepted,bool completed)=>
        !completed && expected==WishState(accepted,completed).ToString() && Wishes.Any(j=>j.Id==id);
    internal readonly HashSet<Item> Owned=new HashSet<Item>(),Pinned=new HashSet<Item>();
    internal readonly Dictionary<Journal,int> Counts=new Dictionary<Journal,int>();
    internal bool HasBook;

    // Both ends embed the same versioned catalogs. Only the report uses catalog order.
    internal string Encode(string token) {
        var flags=new string(Item.All.Select(i=>Pinned.Contains(i)?'2':Owned.Contains(i)?'1':'0').ToArray());
        return string.Join("|",token,Bridge.Version,flags,HasBook?"1":"0",
            string.Join(",",Books.Select(j=>Counts[j].ToString(Bridge.Inv))));
    }
    internal static ProgressReport Decode(string[] p,string token) {
        if(p.Length!=5 || p[0]!=token || p[1]!=Bridge.Version || p[2].Length!=Item.All.Length ||
           (p[3]!="0" && p[3]!="1"))return null;
        var result=new ProgressReport{HasBook=p[3]=="1"};
        for(int n=0;n<Item.All.Length;n++) {
            var i=Item.All[n];
            char flag=p[2][n];
            if(flag=='0')continue;
            if(flag=='2' && i.Passive)result.Pinned.Add(i);
            else if(flag!='1')return null;
            result.Owned.Add(i);
        }
        var counts=p[4].Split(',');
        if(counts.Length!=Books.Length)return null;
        for(int n=0;n<counts.Length;n++) {
            int value;
            if(!int.TryParse(counts[n],out value) || value<0)return null;
            result.Counts.Add(Books[n],value);
        }
        return result;
    }

    internal static Item[] Items(string ids) {
        if(ids=="")return new Item[0];
        var names=ids.Split(',');
        var items=Item.All.Where(i=>names.Contains(i.Id)).ToArray();
        if(items.Length!=names.Length)throw new InvalidDataException("未知或重复的装备");
        return items;
    }
    internal static Journal[] Entries(string group,string ids) {
        var names=ids.Split(',');
        var entries=Books.Where(j=>j.Group==group && names.Contains(j.Id)).ToArray();
        if(entries.Length!=names.Length)throw new InvalidDataException("未知或重复的图鉴记录");
        return entries;
    }
}
