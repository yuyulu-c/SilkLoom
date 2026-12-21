# Run with PowerShell 7 after building Keeper. Only creates in-memory quest data.
param([string]$Game=(Resolve-Path (Join-Path $PSScriptRoot '../..')).Path)
$ErrorActionPreference='Stop'
$managed=Join-Path $Game 'Hollow Knight Silksong_Data/Managed'
foreach($name in @("UnityEngine.CoreModule","UnityEngine","UnityEngine.Physics2DModule","Unity.InputSystem","Assembly-CSharp")) {
    $null=[Reflection.Assembly]::LoadFrom("$managed/$name.dll")
}
$null=[Reflection.Assembly]::LoadFrom((Join-Path $Game 'BepInEx/core/BepInEx.dll'))
$mod=[Reflection.Assembly]::LoadFrom((Join-Path $PSScriptRoot '../miaomiaoSilkSong/Optional/BepInEx/plugins/SilkLoom.Keeper.dll'))
$action=$mod.GetType('Keeper').GetMethod('CompleteWish',[Reflection.BindingFlags]'NonPublic,Static')
$ids=Get-Content (Join-Path $PSScriptRoot 'Collections.txt') -Encoding utf8 | Where-Object { $_.StartsWith("Wish|") } | ForEach-Object {$_.Split('|')[1]}
if($ids.Count -ne 78){throw 'missing entries'}
foreach($id in $ids){
    $quests=[QuestCompletionData]::new()
    $before=[QuestManager]::Version
    $null=$action.Invoke($null,@($quests,$id,'-'))
    if($quests.GetData($id).IsCompleted){throw "stale $id"}
    $null=$action.Invoke($null,@($quests,$id,'?'))
    $item=$quests.GetData($id)
    if(!$item.IsAccepted -or !$item.IsCompleted -or !$item.WasEverCompleted){throw "failed: $id"}
    foreach($other in $ids){
        if($other -ne $id -and ($quests.GetData($other).IsAccepted -or $quests.GetData($other).IsCompleted)){throw "changed $other"}
    }
    $null=$action.Invoke($null,@($quests,$id,'?'))
    if([QuestManager]::Version -ne ($before+1)){throw "duplicate update: $id"}
    $quests=[QuestCompletionData]::new()
    $entry=$quests.GetData($id)
    $entry.IsAccepted=$true
    $entry.HasBeenSeen=$true
    $quests.SetData($id,$entry)
    $null=$action.Invoke($null,@($quests,$id,'?'))
    if($quests.GetData($id).IsCompleted){throw 'unexpected state change'}
    $null=$action.Invoke($null,@($quests,$id,'-'))
    if(!$quests.GetData($id).IsCompleted -or !$quests.GetData($id).HasBeenSeen){throw "accepted: $id"}
}
$null=$action.Invoke($null,@($quests,'Unknown','?'))
if($quests.GetData("Unknown").IsCompleted){throw "Unknown ID accepted"}
"PASS: 78 accepted + 78 unaccepted, 6006 isolation checks, stale and duplicate requests"
