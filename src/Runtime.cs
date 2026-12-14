using System;
using System.IO;
using System.Collections.Generic;
using System.Reflection;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.InputSystem;

public sealed partial class Keeper {
    string root,token,ack="",message="",scene,pending;
    PlayerData owner;
    int slot;
    float nextPoll,nextScan,deadline;
    Vector2 goal,ghostPos;
    Rigidbody2D ghost;
    readonly List<Collider2D> suppressed=new List<Collider2D>();
    float oldGravity;
    ShellShard[] drops=new ShellShard[0];
    bool magnet,jump;
    string lastEffects;
    static readonly HashSet<string> wishes=new HashSet<string>(Array.ConvertAll(
        Array.FindAll(Journal.Entries,j=>j.Kind=="Wish"),j=>j.Id));
    void PublishEffects() {
        var records=new List<string>();
        var data=owner.QuestCompletionData;
        if(data!=null)foreach(var id in wishes) {
            var entry=data.GetData(id);
            if(entry.IsAccepted)records.Add((entry.IsCompleted?"+":"-")+id);
        }
        string report=string.Join("|",token,failure,Bridge.Version,options.Signature(jump),string.Join(";",records));
        if(report==lastEffects)return;
        Bridge.Write(root,"effects",report);
        lastEffects=report;
    }
    string CompleteWish(string id) {
        if(!wishes.Contains(id) || owner.QuestCompletionData==null)return "无法识别该祈愿";
        var data=owner.QuestCompletionData;
        var entry=data.GetData(id);
        if(!entry.IsAccepted)return "该祈愿尚未接取";
        if(entry.IsCompleted)return "该祈愿已完成";
        // Complete only this stage. SilentlyComplete also completes earlier stages.
        entry.SetCompleted();
        data.SetData(id,entry);
        QuestManager.IncrementVersion();
        return "祈愿已完成，请在游戏内正常保存。";
    }
    static readonly FieldInfo SaveDir=typeof(DesktopPlatform).GetField("saveDirPath",BindingFlags.Instance|BindingFlags.NonPublic|BindingFlags.Public);
    void StopGhost() {
        if(ghost) {ghost.gravityScale=oldGravity;ghost.linearVelocity=Vector2.zero;}
        foreach(var c in suppressed) if(c) c.enabled=true;
        suppressed.Clear(); ghost=null;
    }
    void OnDisable() {
        AudioTick(false); options=new Extras(); StopGhost(); owner=null;token=null;pending=null;root=null; drops=new ShellShard[0];
    }
    void LateUpdate() {
        try { Frame(); }
        catch(Exception ex) {
            OnDisable();
            Logger.LogError(ex);
            enabled=false;
        }
    }
    void Frame() {
        var gm=GameManager.instance;
        if(!gm || gm.GameState==GlobalEnums.GameState.MAIN_MENU) {
            if(owner!=null) OnDisable();
            return;
        }
        var pd=PlayerData.instance;
        var h=HeroController.instance;
        if(pd==null || pd.profileID<1 || pd.profileID>4 || gm.profileID!=pd.profileID || (int)pd.permadeathMode==2) {
            if(owner!=null) OnDisable();
            return;
        }
        bool play=h && h.Body && !gm.IsInSceneTransition && gm.GameState==GlobalEnums.GameState.PLAYING && h.CanInput();
        if(owner!=pd || pd.profileID!=slot) {
            if(owner!=null) OnDisable();
            if(!play || !(Platform.Current is DesktopPlatform desktop)) return;
            var folder=SaveDir?.GetValue(desktop) as string;
            if(string.IsNullOrEmpty(folder)) return;
            root=Bridge.DirectoryFor(folder,pd.profileID);
            owner=pd;slot=pd.profileID;token=Guid.NewGuid().ToString("N");
            ack=message="";magnet=jump=false;lastProgress=null;nextProgress=nextPoll=0;
        }
        string room=SceneManager.GetActiveScene().name;
        if(scene!=room || !h || ghost && ghost!=h.Body || gm.IsInSceneTransition) StopGhost();
        scene=room;
        if(pending!=null) {
            if(Time.unscaledTime>deadline) {pending=null;message="等待场景超时，未调整坐标";}
            else if(play && scene==pending) {Move(h.Body,goal);pending=null;message="传送完成";}
        }
        if(play && Keyboard.current!=null && Keyboard.current.f7Key.wasPressedThisFrame) {
            try {
                Extras.SetJump(root,!Extras.Jump(root));
                nextPoll=0;
            } catch(IOException ex){Logger.LogWarning(ex.Message);}
        }
        if(Time.unscaledTime>=nextPoll) {
            nextPoll=Time.unscaledTime+.25f;
            try {
                options=Extras.Read(root);
                jump=Extras.Jump(root);
                AudioTick(options.Quiet);
                var setting=Bridge.Read(root,"magnet");
                magnet=setting.Length>0 && setting[0]=="1";
                var cmd=Bridge.Read(root,"request");
                if(cmd.Length>=4 && cmd[0]==token && cmd[1]!=ack && pending==null) {
                    if(!Bridge.Fresh(cmd[2],Bridge.IsEdit(cmd[3])?15:40)) {ack=cmd[1];message="指令已过期";}
                    else if(play) {
                        ack=cmd[1];
                        nextProgress=0;
                        try {message=Execute(gm,h,cmd);}
                        catch(Exception ex) {
                            Logger.LogError(ex);
                            message="指令未完成，请核对局内进度。";
                        }
                    }
                }
                PublishEffects();
                try {PublishProgress();}
                catch(Exception ex){lastProgress=null;Logger.LogWarning(ex.Message);nextProgress=Time.unscaledTime+5;}
                var pos=h && h.Body?h.Body.position:Vector2.zero;
                Bridge.Write(root,"state",token,DateTime.UtcNow.Ticks.ToString(),scene,pos.x.ToString("R",Bridge.Inv),pos.y.ToString("R",Bridge.Inv),
                    gm.GetEntryGateName()??"",ghost?"1":"0",play?"1":"0",ack,message,magnet?"1":"0",lastProgress??"");
            } catch(IOException) { /* Retry after a short file lock. */ }
        }
        if(!play || pending!=null) {
            if(ghost && gm.GameState!=GlobalEnums.GameState.PAUSED) StopGhost();
            return;
        }
        if(ghost) {
            var k=Keyboard.current;
            if(k!=null) {
                if(k.f8Key.wasPressedThisFrame) {StopGhost();message="已恢复碰撞";return;}
                var v=new Vector2((k.rightArrowKey.isPressed||k.dKey.isPressed?1:0)-(k.leftArrowKey.isPressed||k.aKey.isPressed?1:0),
                  (k.upArrowKey.isPressed||k.wKey.isPressed?1:0)-(k.downArrowKey.isPressed||k.sKey.isPressed?1:0));
                ghostPos+=v.normalized*(12*Time.deltaTime);
            }
            ghost.gravityScale=0;
            Move(ghost,ghostPos);
        }
        if(magnet) {
            if(Time.unscaledTime>=nextScan) {
                drops=UnityEngine.Object.FindObjectsByType<ShellShard>(FindObjectsSortMode.None);
                nextScan=Time.unscaledTime+.3f;
            }
            foreach(var shard in drops) {
                if(!shard || !shard.isActiveAndEnabled) continue;
                var rb=shard.GetComponent<Rigidbody2D>();
                if(!rb || !rb.simulated) continue;
                var diff=h.Body.position-rb.position;
                if(diff.sqrMagnitude<100f) rb.linearVelocity=Vector2.ClampMagnitude(diff*12f,23f);
            }
        }
    }
    void Move(Rigidbody2D body,Vector2 pos) {
        body.linearVelocity=Vector2.zero;
        body.position=pos;
        if(body==ghost) ghostPos=pos;
    }
    string Execute(GameManager gm,HeroController h,string[] cmd) {
        if(cmd[3]=="items" && (cmd.Length==7 || cmd.Length==8))return ApplyEquipment(cmd);
        if(cmd[3]=="journal" && cmd.Length==6)return ApplyJournal(cmd[4],cmd[5]);
        if(cmd[3]=="wish" && cmd.Length==5)return CompleteWish(cmd[4]);
        if(cmd[3]=="solid") {StopGhost();return "已恢复碰撞";}
        if(cmd[3]=="ghost") {
            if(!damageReady)return "伤害保护未加载，已阻止无实体";
            if(ghost) return "无敌无实体已开启";
            ghost=h.Body;ghostPos=ghost.position;oldGravity=ghost.gravityScale;
            foreach(var c in ghost.GetComponentsInChildren<Collider2D>())
                if(c.enabled && !c.isTrigger && c.attachedRigidbody==ghost) {suppressed.Add(c);c.enabled=false;}
            if(suppressed.Count==0) {StopGhost();return "未找到可关闭的角色碰撞体";}
            return "无敌无实体已开启";
        }
        float x,y;
        if(cmd[3]!="warp" || cmd.Length!=8 || !Bridge.Coord(cmd[5],out x) || !Bridge.Coord(cmd[6],out y)) return "无效的传送点";
        StopGhost();
        goal=new Vector2(x,y);
        if(cmd[4]==scene) {Move(h.Body,goal);return "传送完成";}
        if(string.IsNullOrWhiteSpace(cmd[7]) || cmd[7].Contains("respawn") || cmd[4].Length==0) return "该点仅支持同场景传送";
        pending=cmd[4];deadline=Time.unscaledTime+25;
        gm.BeginSceneTransition(new GameManager.SceneLoadInfo{SceneName=pending,EntryGateName=cmd[7],EntryDelay=0});
        return "正在切换场景";
    }
}
