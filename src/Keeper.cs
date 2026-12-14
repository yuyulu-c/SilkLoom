using System;
using System.Linq;
using System.Collections.Generic;
using BepInEx;
using UnityEngine;

[BepInPlugin("local.silkloom.keeper","miaomiaoSilkSong Keeper",Bridge.Version)]
[BepInProcess("Hollow Knight Silksong.exe")]
public sealed partial class Keeper : BaseUnityPlugin {
    PlayerData session;
    int profile;
    float next;
    readonly List<Item> pins=new List<Item>();
    void Update() {
        if(Time.unscaledTime<next) return;
        next=Time.unscaledTime+1;
        try {
            var gm=GameManager.instance;
            if(!gm || gm.GameState==GlobalEnums.GameState.MAIN_MENU) {
                session=null;
                pins.Clear();
                return;
            }
            if(gm.GameState!=GlobalEnums.GameState.PLAYING) return;
            var pd=PlayerData.instance;
            if(pd==null || pd.ExtraToolEquips==null || pd.profileID<1 || pd.profileID>4 || gm.profileID!=pd.profileID) return;
            if(session!=pd || profile!=pd.profileID) {
                pins.Clear();
                profile=pd.profileID;
                session=pd;
                foreach(var item in Item.All.Where(i=>i.Passive)) {
                    if(pd.ExtraToolEquips.GetData(item.Key).EquippedTool==item.Id) pins.Add(item);
                }
                Logger.LogInfo("Slot "+profile+": "+pins.Count+" pinned tools");
            }
            if(pins.Count==0 || ToolItemManager.IsCursed || ToolItemManager.IsInCutscene) return;
            foreach(var i in pins) {
                var equipped=pd.ExtraToolEquips.GetData(i.Key).EquippedTool;
                if(!string.IsNullOrEmpty(equipped)) continue;
                var tool=ToolItemManager.GetToolByName(i.Id);
                if(tool && tool.IsUnlocked) ToolItemManager.SetExtraEquippedTool(i.Key,i.Id);
            }
        } catch(Exception e) {
            Logger.LogError(e);
            enabled=false;
        }
    }
}
