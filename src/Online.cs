using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using UnityEngine;

public sealed partial class Keeper {
    static readonly Dictionary<string,FieldInfo> flags=Item.All.Where(i=>i.Ability)
        .SelectMany(i=>new[]{i.Id,i.Seen}).Where(key=>key!=null).Distinct()
        .ToDictionary(key=>key,key=>typeof(PlayerData).GetField(key));
    float nextProgress;
    string lastProgress;

    bool Owns(Item i) {
        if(i.Crest)return owner.ToolEquips.GetData(i.Id).IsUnlocked;
        if(i.Ability) {
            if(!(bool)flags[i.Id].GetValue(owner))return false;
            if(i.Skill==null)return true;
            if(!owner.hasSilkSpecial)return false;
        }
        var tool=owner.Tools.GetData(i.Skill??i.Id);
        return tool.IsUnlocked && !tool.IsHidden;
    }
    int Count(Journal j) {
        if(j.Kind=="Hunter")return Math.Max(0,owner.EnemyJournalKillData.GetKillData(j.Id).Kills);
        if(!owner.BelltownFurnishingDesk)return 0;
        bool visible;
        switch(j.Kind) {
            case "Fish": visible=owner.DeskPlacedReelbugList && owner.ReelbugsDeposited.GetData(j.Id).IsDeposited;break;
            case "Memory": visible=owner.DeskPlacedMementoList && owner.MementosDeposited.GetData(j.Id).IsDeposited;break;
            default: visible=(j.Kind=="Music"?owner.DeskPlacedLibrarianList:owner.DeskPlacedRelicList) &&
                owner.Relics.GetData(j.Id).IsDeposited;break;
        }
        return visible?1:0;
    }
    void PublishProgress() {
        if(Time.unscaledTime<nextProgress)return;
        nextProgress=Time.unscaledTime+1;
        var report=new ProgressReport{HasBook=owner.hasJournal};
        foreach(var i in Item.All) {
            if(Owns(i))report.Owned.Add(i);
            if(i.Passive && owner.ExtraToolEquips.GetData(i.Key).EquippedTool==i.Id)report.Pinned.Add(i);
        }
        foreach(var j in ProgressReport.Books)report.Counts.Add(j,Count(j));
        lastProgress=report.Encode(token);
    }

    void Grant(Item i) {
        if(Owns(i))return;
        if(i.Crest) {
            // Unlock the crest, never its slots.
            var crest=owner.ToolEquips.GetData(i.Id);
            crest.IsUnlocked=true;
            owner.ToolEquips.SetData(i.Id,crest);
            if(i.Id=="Seafarer_v2")owner.upgradedSeafarerCrest=true;
            var current=owner.CurrentCrestID;
            if((i.Id=="Hunter_v2" && current=="Hunter") ||
               (i.Id=="Hunter_v3" && (current=="Hunter" || current=="Hunter_v2")) ||
               (i.Id=="Seafarer_v2" && current=="Seafarer"))
                ToolItemManager.SetEquippedCrest(i.Id);
            return;
        }
        if(i.Ability) {
            flags[i.Id].SetValue(owner,true);
            if(i.Seen!=null)flags[i.Seen].SetValue(owner,true);
            if(i.Skill==null)return;
            owner.hasSilkSpecial=true;
        }
        string id=i.Skill??i.Id;
        var tool=owner.Tools.GetData(id);
        if(!tool.IsUnlocked) {
            tool.HasBeenSeen=true;
            tool.AmountLeft=Math.Max(tool.AmountLeft,i.Amount);
        }
        tool.IsUnlocked=true;
        tool.IsHidden=false;
        owner.Tools.SetData(id,tool);
        if((id=="Flea Brew" || id=="Lifeblood Syringe") && !owner.ToolLiquids.Enumerate().Any(pair=>pair.Key==id))
            owner.ToolLiquids.SetData(id,new ToolItemLiquidsData.Data{RefillsLeft=20});
    }
    void Revoke(Item i,ToolItem tool) {
        if(i.Crest) {
            var crest=owner.ToolEquips.GetData(i.Id);
            crest.IsUnlocked=false;
            owner.ToolEquips.SetData(i.Id,crest);
            if(i.Id=="Seafarer_v2")owner.upgradedSeafarerCrest=false;
            return;
        }
        if(i.Ability)flags[i.Id].SetValue(owner,false);
        if(Item.ResetLure(i.Id,owner.LinecasterToolState))owner.LinecasterToolState=0;
        if(i.ToolId==null)return;
        ToolItemManager.RemoveToolFromAllCrests(tool);
        foreach(string key in new[]{"Defend1","Explore1"})
            if(owner.ExtraToolEquips.GetData(key).EquippedTool==i.ToolId)
                ToolItemManager.SetExtraEquippedTool(key,string.Empty);
        var data=owner.Tools.GetData(i.ToolId);
        data.IsUnlocked=false;
        owner.Tools.SetData(i.ToolId,data);
    }
    string ApplyEquipment(string[] cmd) {
        if(ToolItemManager.IsCursed || ToolItemManager.IsInCutscene || owner.IsCurrentCrestTemp)
            return "当前为临时配装、诅咒或过场，请稍后再试。";
        var grants=ProgressReport.Items(cmd[4]);
        var add=ProgressReport.Items(cmd[5]);
        var remove=ProgressReport.Items(cmd[6]);
        var revoke=new HashSet<Item>(ProgressReport.Items(cmd.Length==8?cmd[7]:""));
        var acquire=Item.Expand(grants.Concat(add)).ToArray();
        string fallback;
        try {fallback=Item.CheckRemoval(revoke,acquire,Owns,owner.CurrentCrestID);}
        catch(InvalidOperationException ex){return ex.Message;}
        if(revoke.Any(i=>!Owns(i) || (i.Passive && owner.ExtraToolEquips.GetData(i.Key).EquippedTool==i.Id && !remove.Contains(i))))
            return "装备状态已变化，请刷新后重新确认。";
        if(add.Intersect(remove).Any() || add.Concat(remove).Any(i=>!i.Passive))return "无效的常驻选择";
        foreach(var i in add.Concat(remove)) {
            string equipped=owner.ExtraToolEquips.GetData(i.Key).EquippedTool;
            if(!string.IsNullOrEmpty(equipped) && equipped!=i.Id)return "常驻项冲突："+i.Label;
        }
        var tools=add.Concat(revoke.Where(i=>i.ToolId!=null)).ToDictionary(i=>i,i=>ToolItemManager.GetToolByName(i.ToolId));
        if(tools.Values.Any(t=>!t))return "未找到对应护符，未应用。";
        if(fallback!=owner.CurrentCrestID) {
            ToolItemManager.SetEquippedCrest(fallback);
            if(owner.CurrentCrestID!=fallback)return "切换纹章失败，请手动切换后重试。";
        }
        if(revoke.Any(i=>i.Crest && i.Id==owner.PreviousCrestID))owner.PreviousCrestID=fallback;
        // Force the periodic keeper to rebuild its pin list, including removals.
        session=null;
        pins.Clear();
        foreach(var i in remove)ToolItemManager.SetExtraEquippedTool(i.Key,string.Empty);
        foreach(var i in revoke)Revoke(i,i.ToolId==null?null:tools[i]);
        foreach(var i in acquire)Grant(i);
        if(revoke.Any(i=>i.Skill!=null) && !Item.All.Any(i=>i.Skill!=null && (bool)flags[i.Id].GetValue(owner)))
            owner.hasSilkSpecial=false;
        foreach(var i in add) {
            ToolItemManager.RemoveToolFromAllCrests(tools[i]);
            foreach(string key in new[]{"Defend1","Explore1"})
                if(owner.ExtraToolEquips.GetData(key).EquippedTool==i.Id)
                    ToolItemManager.SetExtraEquippedTool(key,string.Empty);
            ToolItemManager.SetExtraEquippedTool(i.Key,i.Id);
        }
        ToolItemManager.IncrementVersion();
        ToolItemManager.RefreshEquippedState();
        return "已在游戏内应用，请正常保存。";
    }
    string ApplyJournal(string group,string ids) {
        var entries=ProgressReport.Entries(group,ids);
        foreach(var j in entries) {
            if(j.Kind=="Hunter") {
                owner.hasJournal=true;
                var record=owner.EnemyJournalKillData.GetKillData(j.Id);
                record.Kills=Math.Max(record.Kills,j.Target);
                owner.EnemyJournalKillData.RecordKillData(j.Id,record);
                continue;
            }
            owner.BelltownFurnishingDesk=true;
            if(j.Kind=="Fish" || j.Kind=="Memory") {
                var table=j.Kind=="Fish"?owner.ReelbugsDeposited:owner.MementosDeposited;
                var entry=table.GetData(j.Id);
                entry.IsDeposited=true;
                table.SetData(j.Id,entry);
                if(j.Kind=="Fish")owner.DeskPlacedReelbugList=true;
                else owner.DeskPlacedMementoList=true;
            } else {
                var entry=owner.Relics.GetData(j.Id);
                entry.IsCollected=entry.IsDeposited=true;
                owner.Relics.SetData(j.Id,entry);
                if(j.Kind=="Music")owner.DeskPlacedLibrarianList=true;
                else owner.DeskPlacedRelicList=true;
            }
        }
        return group+"已更新 "+entries.Length+" 项，请在游戏内正常保存。";
    }
}
