using System;
using System.Collections.Generic;
using System.Linq;
using HarmonyLib;
using HutongGames.PlayMaker.Actions;
using UnityEngine;

public sealed partial class Keeper {
    static Keeper current;
    static Keeper Active {
        get {
            var k=current;
            return k && k.isActiveAndEnabled && k.owner!=null && k.owner==PlayerData.instance &&
                k.owner.profileID==k.slot && GameManager.instance && GameManager.instance.profileID==k.slot?k:null;
        }
    }
    Extras options=new Extras();
    readonly Dictionary<AudioSource,AudioClip> silenced=new Dictionary<AudioSource,AudioClip>();
    float scanAudio;
    Harmony hooks;
    bool damageReady;
    string failure="";
    void Awake() {
        current=this;
        hooks=new Harmony("local.silkloom.keeper.effects");
        Install(typeof(PlayerData),"TakeHealth","Health",false);
        damageReady=Install(typeof(HeroController),"TakeDamage","Protect",false);
        Install(typeof(CurrencyManager),"ChangeCurrency","Multiply",false);
        Install(typeof(Reelbug),"GetCatchDifficulty","Ease",true);
        Install(typeof(WaitRandom),"OnEnter","Shorten",true);
    }
    bool Install(Type type,string name,string method,bool after) {
        try {
            var hook=new HarmonyMethod(typeof(Keeper),method);
            hooks.Patch(AccessTools.Method(type,name),after?null:hook,after?hook:null);
            return true;
        } catch(Exception ex) {failure+=name+" ";Logger.LogError(ex);return false;}
    }
    void OnDestroy() {
        OnDisable();
        current=null;
        hooks?.UnpatchSelf();
    }
    static bool Protect() {
        var k=Active;
        return k==null || !k.ghost;
    }
    static bool Health(PlayerData __instance,ref int __0) {
        var k=Active;
        if(k==null || k.owner!=__instance || __0<=0)return true;
        if(k.ghost)return false;
        __0=k.options.Damage(__0);
        return true;
    }
    static void Multiply(ref int __0,CurrencyType __1) {
        var k=Active;
        if(k!=null && __0>0) __0=k.options.Gain(__0,(int)__1,__1==CurrencyType.Money?k.owner.geo:k.owner.ShellShards);
    }
    static void Ease(ref string __result) {
        if(Active?.options.Easy==true && (__result=="Hard" || __result=="Normal"))__result="Easy";
    }
    static void Shorten(WaitRandom __instance,ref float ___time) {
        if(Active?.options.Fast!=true || ___time<=0)return;
        var name=__instance.State?.Name;
        if(name=="Wait For Reelbug" || name=="Nibble Pause" || name=="False Nibble Pause")
            ___time=Math.Min(.35f,___time*.2f);
    }
    void AudioTick(bool quiet) {
        foreach(var pair in silenced.ToArray()) {
            if(pair.Key && quiet && pair.Key.clip==pair.Value && pair.Key.isPlaying)continue;
            if(pair.Key)pair.Key.mute=false;
            silenced.Remove(pair.Key);
        }
        if(!quiet || Time.unscaledTime<scanAudio)return;
        scanAudio=Time.unscaledTime+.18f;
        foreach(var source in UnityEngine.Object.FindObjectsByType<AudioSource>(FindObjectsSortMode.None)) {
            if(!source || source.mute || !source.clip || !source.isPlaying)continue;
            string name=source.clip.name;
            if(name!="silk_scream_loop" && name!="silk_scream_mid")continue;
            silenced[source]=source.clip;
            source.mute=true;
        }
    }
}
