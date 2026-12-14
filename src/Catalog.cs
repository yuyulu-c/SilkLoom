using System;
using System.Linq;
using System.Collections.Generic;

public sealed class Item {
    public string Id, Label, Category, Seen, Skill, Hint, Requires;
    public int Amount;
    public bool Dlc;
    public bool Crest => Category=="纹章";
    public bool Ability => Hint!=null;
    public bool Passive => Category=="蓝色" || Category=="黄色";
    public string Key => "Passive_"+Id.Replace(" ","");
    public string ToolId => Crest?null:Ability?Skill:Id;
    public static readonly Item[] All = Parse().Concat(Abilities()).ToArray();

    public static IEnumerable<Item> Expand(IEnumerable<Item> requested) {
        var set=new HashSet<string>(requested.Select(x=>x.Id));
        foreach(var i in Item.All.Where(i=>i.Requires!=null && set.Contains(i.Id))) set.Add(i.Requires);
        if(set.Contains("Hunter_v3")) set.Add("Hunter_v2");
        if(set.Contains("Hunter_v2")) set.Add("Hunter");
        if(set.Contains("Seafarer_v2")) set.Add("Seafarer");
        return Item.All.Where(i=>set.Contains(i.Id));
    }

    public static IEnumerable<Item> DependingOn(Item item) =>
        All.Where(i=>Expand(new[]{i}).Contains(item));

    // Validate before changing either the live player or the snapshot. Never
    // silently extend a confirmed removal after a new unlock in the game.
    public static string CheckRemoval(HashSet<Item> remove,IEnumerable<Item> acquire,Func<Item,bool> owns,string current) {
        if(remove.Count==0)return current;
        if(remove.Any(i=>i.Id=="Hunter") || Expand(acquire).Any(remove.Contains))
            throw new InvalidOperationException("不能收回基础猎手或本次获取所需的项目。");
        foreach(var i in All.Where(x=>!remove.Contains(x) && owns(x)))
            if(Expand(new[]{i}).Any(remove.Contains))
                throw new InvalidOperationException("请先取消关联项："+i.Label);
        if(!remove.Any(i=>i.Crest && i.Id==current))return current;
        foreach(string id in new[]{"Seafarer","Hunter_v3","Hunter_v2","Hunter"}) {
            if(id=="Seafarer" && current!="Seafarer_v2")continue;
            var crest=All.Single(i=>i.Id==id);
            if(!remove.Contains(crest) && owns(crest))return id;
        }
        throw new InvalidOperationException("请先换上可用的猎手纹章。");
    }

    public static bool ResetLure(string id,int lure) =>
        id=="Linecaster" || (id=="hasLavaLure" && lure==1) || (id=="HasLocketLure" && lure==2);

    static Item AbilityItem(string id,string label,string group,string hint,string seen=null,
        string skill=null,string requires=null) => new Item {
        Id=id,Label=label,Category=group,Hint=hint,Seen=seen,Skill=skill,Requires=requires,Dlc=group=="鱼饵"
    };
    static IEnumerable<Item> Abilities() {
        yield return AbilityItem("hasDash","疾风步","移动","冲刺 / 奔跑","HasSeenDash");
        yield return AbilityItem("hasWalljump","蛛攀术","移动","爬墙 / 蹬墙跳","HasSeenWalljump");
        yield return AbilityItem("hasBrolly","飘泊者披风","移动","滑翔 / 漂浮");
        yield return AbilityItem("hasDoubleJump","雪灵披风","移动","二段跳");
        yield return AbilityItem("hasHarpoonDash","飞针冲刺","移动","钩爪 / 飞针索","HasSeenHarpoon");
        yield return AbilityItem("hasSuperJump","灵丝升腾","移动","超级跳 / 向上飞升","HasSeenSuperJump");
        yield return AbilityItem("hasChargeSlash","蓄力斩","技艺","蓄力攻击");
        yield return AbilityItem("hasNeedolin","织忆弦针","技艺","演奏","HasSeenNeedolin");
        yield return AbilityItem("hasNeedolinMemoryPowerup","深邃挽歌","技艺","记忆曲 / 需织忆弦针",requires:"hasNeedolin");
        yield return AbilityItem("UnlockedFastTravelTeleport","唤兽曲","技艺","召唤 / 需织忆弦针",requires:"hasNeedolin");
        yield return AbilityItem("HasBoundCrestUpgrader","风灵谣","技艺","关联伊娃状态","HasSeenEvaHeal");
        yield return AbilityItem("hasNeedleThrow","丝之矛","丝技能","Silk Spear",skill:"Silk Spear");
        yield return AbilityItem("hasThreadSphere","灵丝风暴","丝技能","Thread Sphere",skill:"Thread Sphere");
        yield return AbilityItem("hasParry","十字绣","丝技能","格挡 / Parry",skill:"Parry");
        yield return AbilityItem("hasSilkCharge","丝刃冲刺","丝技能","Silk Charge",skill:"Silk Charge");
        yield return AbilityItem("hasSilkBomb","符文之怒","丝技能","Silk Bomb",skill:"Silk Bomb");
        yield return AbilityItem("hasSilkBossNeedle","苍白之爪","丝技能","Silk Boss Needle",skill:"Silk Boss Needle");
        yield return AbilityItem("hasLavaLure","熔岩饵","鱼饵","需投线器",requires:"Linecaster");
        yield return AbilityItem("HasLocketLure","蓝血饵","鱼饵","需投线器",requires:"Linecaster");
    }

    static IEnumerable<Item> Parse() {
        string group="";
        foreach(var line in @"#纹章
Hunter|猎手
Hunter_v2|猎手 · 第二阶段
Hunter_v3|猎手 · 第三阶段
Reaper|收割者
Wanderer|漫游者
Warrior|野兽
Witch|女巫
Toolmaster|建筑师
Spell|萨满
Seafarer|远航者（水手）|0|DLC
Seafarer_v2|远航者 · 进化|0|DLC
#黄色
Compass|罗盘（指南针）
Treasure Tracker|寻宝仪|0|DLC
Rosary Magnet|磁石胸针（吸念珠）
Bone Necklace|碎壳挂坠（额外碎片）
Weighted Anklet|负重环带
Barbed Wire|棘刺手环
Dead Mans Purse|亡虫囊
Shell Satchel|壳囊
Magnetite Dice|磁石骰
Scuttlebrace|迅捷脊锁
Wallcling|登极握爪
Musician Charm|蛛丝弦
Sprintmaster|丝速脚环
Thief Charm|窃贼印记
#蓝色
Deep Pearl|深海珍珠|0|DLC
Salt Satchel|盐袋|0|DLC
Mosscreep Tool 1|德鲁伊之眼
Mosscreep Tool 2|德鲁伊双瞳
Lava Charm|熔岩钟
Bell Bind|护佑钟
Poison Pouch|花芯囊
Fractured Mask|裂痕面具|1
Multibind|多重缚丝器
White Ring|织光仪
Brolly Spike|锯齿环
Quickbind|注丝套针
Spool Extender|丝轴延展器
Reserve Bind|储备缚丝|1
Dazzle Bind|爪镜
Dazzle Bind Upgraded|双生爪镜
Revenge Crystal|记忆晶石
Thief Claw|撬赃钩
Zap Imbuement|伏特丝
Quick Sling|速射索
Maggot Charm|纯净花环
Longneedle|长爪
Wisp Lantern|灵火提灯
Flea Charm|蚤母卵
Pinstress Tool|针徽
#红色
Linecaster|投线器|0|DLC
Dustpilo|盐爆弹|5|DLC
Straight Pin|直针|12
Tri Pin|三重镖|10
Sting Shard|蜇刺碎片|6
Tack|钉刺|5
Harpoon|长针|10
Curve Claws|弧爪|8
Curve Claws Upgraded|曲镰|8
Shakra Ring|投掷环|10
Pimpilo|爆燃囊|4
Conch Drill|螺切刃|8
WebShot Forge|丝弹 · 熔炉|15
WebShot Architect|丝弹 · 建筑师|12
WebShot Weaver|丝弹 · 编织者|8
Screw Attack|掘洞钻|9
Cogwork Saw|机轮刃|5
Cogwork Flier|齿轮蜂|4
Rosary Cannon|念珠炮
Lightning Rod|电枢球|5
Flintstone|燧石板|3
Flea Brew|跳蚤秘酿|3
Lifeblood Syringe|生质液瓶|3".Split('\n')) {
            var cols=line.Trim().Split('|');
            if(cols[0].StartsWith("#")) { group=cols[0].Substring(1); continue; }
            yield return new Item { Id=cols[0], Label=cols[1], Category=group, Amount=cols.Length>2?int.Parse(cols[2]):0, Dlc=cols.Length>3 };
        }
    }
}
