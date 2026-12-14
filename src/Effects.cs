using System;
using System.Collections.Generic;
using System.Linq;
using HarmonyLib;
using System.Reflection.Emit;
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
        Install(typeof(PlayerData),"AddShards","LimitAddition",false);
        Install(typeof(CurrencyManager),"ChangeCurrency","Multiply",false);
        Install(typeof(Reelbug),"GetCatchDifficulty","Ease",true);
        Install(typeof(HeroController),"Move","MoveSpeed",false);
        Install(typeof(InventoryItemToolManager),"CanChangeEquips","Anywhere",true,Type.EmptyTypes);
        Install(typeof(GlobalSettings.Gameplay),"GetCurrencyCap","ShardCap",true);
        Install(typeof(DeliveryQuestItem),"TakeHit","PreserveCargo",false,new[]{typeof(int)});
        Install(typeof(HeroController),"TickDeliveryItems","PreserveCargo",false);
        try {
            hooks.Patch(AccessTools.Method(typeof(HeroController),"CanDoubleJump"),
                new HarmonyMethod(typeof(Keeper),"AllowJump"),new HarmonyMethod(typeof(Keeper),"RestoreJump"));
        } catch(Exception ex){failure+="CanDoubleJump ";Logger.LogError(ex);}
        try {
            var method=AccessTools.Method(typeof(HeroController),"Die");
            var iterator=method.GetCustomAttributes(typeof(System.Runtime.CompilerServices.IteratorStateMachineAttribute),false)
                .Cast<System.Runtime.CompilerServices.IteratorStateMachineAttribute>().Single();
            hooks.Patch(AccessTools.Method(iterator.StateMachineType,"MoveNext"),
                transpiler:new HarmonyMethod(typeof(Keeper),"DeathTransfer"));
        } catch(Exception ex){failure+="Die ";Logger.LogError(ex);}
        Install(typeof(WaitRandom),"OnEnter","Shorten",true);
    }
    bool Install(Type type,string name,string method,bool after,Type[] signature=null) {
        try {
            var hook=new HarmonyMethod(typeof(Keeper),method);
            hooks.Patch(AccessTools.Method(type,name,signature),after?null:hook,after?hook:null);
            return true;
        } catch(Exception ex) {failure+=name+" ";Logger.LogError(ex);return false;}
    }
    static void MoveSpeed(HeroController __instance,ref float __0) {
        var k=Active;
        if(k!=null && k.options.Speed!=1 && __instance.CanInput() && !GameManager.instance.IsInSceneTransition)
            __0*=k.options.Speed;
    }
    static void Anywhere(ref bool __result)=>__result|=Active?.options.Equip==true;
    static bool PreserveCargo()=>Active?.options.Cargo!=true;
    static void LimitAddition(PlayerData __instance,ref int __0) {
        if(__0>0 && Active?.options.Unlimited==true)
            __0=Math.Min(__0,int.MaxValue-Math.Max(0,__instance.ShellShards));
    }
    static void ShardCap(CurrencyType __0,ref int __result) {
        if((int)__0==1 && Active?.options.Unlimited==true)__result=int.MaxValue;
    }
    // Only relax the spent-jump check; keep the ability and movement gates intact.
    static void AllowJump(ref bool ___doubleJumped,out bool __state) {
        __state=___doubleJumped && Active?.jump==true;
        if(__state)___doubleJumped=false;
    }
    static void RestoreJump(ref bool ___doubleJumped,bool __state) {
        if(__state)___doubleJumped=true;
    }
    // Redirect only the death coroutine's deposit, after the purse calculation.
    static IEnumerable<CodeInstruction> DeathTransfer(IEnumerable<CodeInstruction> instructions) {
        var code=instructions.ToList();
        var field=AccessTools.Field(typeof(PlayerData),"HeroCorpseMoneyPool");
        var write=code.Single(i=>i.opcode==OpCodes.Stfld && Equals(i.operand,field));
        write.opcode=OpCodes.Call;
        write.operand=AccessTools.Method(typeof(Keeper),"Deposit");
        return code;
    }
    static void Deposit(PlayerData pd,int amount) {
        var k=Active;
        if(k!=null && k.owner==pd && k.options.Keep && amount>0) {
            pd.geo=(int)Math.Min(int.MaxValue,(long)pd.geo+amount);
            amount=0;
        }
        pd.HeroCorpseMoneyPool=amount;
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
        if(Active?.options.Easy!=true || ___time<=0)return;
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
