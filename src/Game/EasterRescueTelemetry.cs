using HarmonyLib;
using RadioChatter.Comms;
using NativePlayer=NuclearOption.Networking.Player;
namespace RadioChatter.Game {
    internal static class EasterRescueTelemetry {
        static bool Enabled=>Plugin.Cfg!=null&&Plugin.Cfg.Enabled.Value&&Plugin.Cfg.EasterEggsEnabled.Value&&Plugin.Cfg.BattlefieldChatter.Value&&!MultiplayerRadio.ClientSynchronized;
        internal static void Attack(Unit victim,Unit source,bool launch=false){
            if(!Enabled||victim==null||source==null||victim==source||EasterRescueFacts.Current==null)return;
            try{
                var ledger=EasterRescueFacts.Current;
                if(ledger.Subject!=GameAdapter.PersistentId(victim)||!WeaponPatchHelpers.IsFriendlyAiAircraft(victim)||source.NetworkHQ==null||source.NetworkHQ==victim.NetworkHQ)return;
                ledger.Observe(GameAdapter.PersistentId(source),0,launch?EasterThreatKind.Launch:EasterThreatKind.Unit,GameAdapter.NativeRadioTime());
            }catch(System.Exception e){Plugin.Log?.LogDebug("Character attack evidence unavailable: "+e.GetType().Name);}
        }
        internal static void Missile(Aircraft victim,global::Missile missile){
            if(!Enabled||victim==null||missile==null||EasterRescueFacts.Current==null)return;
            try{
                var ledger=EasterRescueFacts.Current;
                if(ledger.Subject!=GameAdapter.PersistentId(victim)||!WeaponPatchHelpers.IsFriendlyAiAircraft(victim)||missile.NetworkHQ==null||missile.NetworkHQ==victim.NetworkHQ)return;
                ledger.Observe(GameAdapter.PersistentId(missile),missile.owner==null?0:GameAdapter.PersistentId(missile.owner),EasterThreatKind.Missile,GameAdapter.NativeRadioTime());
            }catch(System.Exception e){Plugin.Log?.LogDebug("Character missile evidence unavailable: "+e.GetType().Name);}
        }
        internal static void Destroyed(Unit target,System.Collections.Generic.IDictionary<PersistentID,float> damageCredit=null){
            if(!Enabled||target==null)return;
            try{
                // Missiles may have no persistent reward entry. Preserve their native
                // positive damage credit when the game confirms actual destruction.
                if(target is global::Missile&&damageCredit!=null)foreach(var entry in damageCredit){
                    if(entry.Value<=0||!entry.Key.TryGetUnit(out var source))continue;
                    if(source is global::Missile weapon&&weapon.owner!=null)source=weapon.owner;
                    if(source is Aircraft plane&&plane.Player!=null)Credit(plane.Player,target,entry.Value);
                }
                EasterRescueFacts.Current?.Destroyed(GameAdapter.PersistentId(target),null,0,GameAdapter.NativeRadioTime());
            }catch(System.Exception e){Plugin.Log?.LogDebug("Character destruction evidence unavailable: "+e.GetType().Name);}
        }
        internal static void Credit(NativePlayer player,Unit target,float factor){
            if(!Enabled||player==null||target==null||factor<=0||EasterRescueFacts.Current==null)return;
            try{
                FactionHQ local;if(!GameManager.GetLocalHQ(out local)||local==null||player.HQ!=local||target.NetworkHQ==null||target.NetworkHQ==local)return;
                string rescuer=MultiplayerRadio.CallsignForPlayer(player);if(!PlayerCallsignRoster.IsFalcon(rescuer))return;
                EasterRescueFacts.Current.Destroyed(GameAdapter.PersistentId(target),rescuer,factor,GameAdapter.NativeRadioTime());
            }catch(System.Exception e){Plugin.Log?.LogDebug("Character rescue attribution unavailable: "+e.GetType().Name);}
        }
    }
    [HarmonyPatch(typeof(FactionHQ),"ReportKillAction")]
    internal static class EasterRescueCreditPatch {
        static void Postfix(NativePlayer __0,Unit __1,float __2){EasterRescueTelemetry.Credit(__0,__1,__2);}
    }
}
