using System;
using System.Collections.Generic;
using Overwatch.Comms;
using Overwatch.Audio;
using Overwatch.Game;

// Isolated dependencies for policy/state-machine tests. Actual grammar and
// game hooks have their own compiled-plugin suite; this matcher deliberately
// supplies deterministic match/attempt decisions to the real session class.
namespace BepInEx.Logging { internal sealed class ManualLogSource { public void LogInfo(object x) {} public void LogDebug(object x) {} } }
namespace Overwatch
{
    internal sealed class Setting<T> { public T Value; public Setting(T value) { Value=value; } }
    internal sealed class Config
    {
        public Setting<bool> TakeoffCalls = new Setting<bool>(true), PlayerAcknowledgements = new Setting<bool>(true);
        public Setting<string> AwacsCallsign = new Setting<string>("Overwatch");
    }
}
namespace Overwatch.Game
{
    internal struct PlayerState { public bool Grounded; }
    internal sealed class Snapshot { public float Time; public PlayerState Player; public List<int> FriendlyAirbases = new List<int>(); }
}
namespace Overwatch.Comms
{
    internal enum RadioRole { Tower, Awacs, Game, PlayerTower }
    internal enum RadioEventType { TowerTakeoff, TowerAirborne, MissileThreat, RequestedPicture, VectorToTarget, PictureUpdate, NewContact, VoiceCommandResponse }
    internal enum TowerReadbackKind { Takeoff, Landing, Handoff, LineUp }
    internal enum VoiceIntentKind { Unknown, RequestRepeatLast }
    internal enum VoiceStation { Unknown, Tower, Awacs }
    internal struct VoiceIntent { public VoiceIntentKind Kind; public VoiceStation Station; }
    internal struct PlayerResponse { public RadioRole Role; public string Text; }
    internal struct TowerReadbackExpectation { public TowerReadbackKind Kind; public string Callsign,Runway,HandoffStation; }
    internal static class TowerReadbackMatcher
    {
        public static bool IsMatch(string text,TowerReadbackExpectation expectation) => text=="valid "+expectation.Callsign;
        public static bool LooksLikeAttempt(string text,TowerReadbackExpectation expectation) => text.StartsWith("attempt");
    }
    internal interface IRadioOutput { bool HasAudioWork(RadioRole role); void ClearReadbackPrompt(TowerReadbackKind kind); }
    internal struct PendingTransmission { public RadioRole Role; public RadioEventType Type; public bool BypassStartupHold; public float ExpiresAt,CreatedAt,AvailableAt,DisplaySeconds; public string Text; }
    internal sealed class TransmissionQueue : List<PendingTransmission> {}
}
namespace Overwatch.Tests
{
    public static class ReplacementPolicies
    {
        static int checks;
        static void Assert(bool condition,string message) { if(!condition)throw new Exception(message);checks++; }
        sealed class Output : IRadioOutput
        {
            internal readonly HashSet<RadioRole> Busy=new HashSet<RadioRole>();
            internal int Cleared;
            public bool HasAudioWork(RadioRole role)=>Busy.Contains(role);
            public void ClearReadbackPrompt(TowerReadbackKind kind)=>Cleared++;
        }
        sealed class Context : IStartupGateContext
        {
            public bool TakeoffClearanceAnnounced {get;set;}
            public bool AirborneAnnounced {get;set;}
            public bool AwaitingAwacsCheckIn {get;set;}
            internal bool Candidate,Spoken;
            internal int Released;
            internal readonly List<string> Mission=new List<string>();
            internal readonly HashSet<RadioEventType> Types=new HashSet<RadioEventType>();
            internal readonly HashSet<RadioRole> Roles=new HashSet<RadioRole>();
            internal readonly HashSet<TowerReadbackKind> Readbacks=new HashSet<TowerReadbackKind>();
            public bool IsStartupTakeoffCandidate(Snapshot s)=>Candidate;
            public bool SpokenTowerReadbacksEnabled()=>Spoken;
            public bool HasPendingReadback(TowerReadbackKind kind)=>Readbacks.Contains(kind);
            public bool HasQueuedTransmission(RadioRole role)=>Roles.Contains(role);
            public bool HasQueuedTransmission(RadioEventType type)=>Types.Contains(type);
            public void ReleasePendingGroundSupportHails(float now)=>Released++;
            public void QueueHeldWingmanLine(string text,float now,float availableAt)=>Mission.Add(text);
        }
        public static void Run()
        {
            var replies=new AcknowledgementQueue();
            for(int i=0;i<10;i++)replies.Enqueue(new PlayerResponse{Text="reply"+i,Role=RadioRole.PlayerTower},0);
            Assert(replies.Count==8&&!replies.ContainsText("reply0")&&replies.ContainsText("REPLY9"),"Reply overflow retains newest eight and case-insensitive dedup queries");
            Assert(!replies.TryDequeue(.34f,out var next)&&replies.TryDequeue(.35f,out next)&&next.Text=="reply2","Reply waits for quiet gap and retains FIFO order after wrap");
            replies.Defer(1);
            Assert(!replies.TryDequeue(1.34f,out next)&&replies.TryDequeue(1.35f,out next)&&next.Text=="reply3","Busy receive traffic extends reply quiet window");
            replies.Clear();Assert(replies.Count==0&&!replies.HasForRole(RadioRole.PlayerTower),"Clear drops every wrapped slot");

            var inbound=new InboundTracker();
            Assert(inbound.UpdateClosing(1000,20)&&!inbound.UpdateClosing(990,20)&&inbound.UpdateClosing(900,20),"Approach requires measured closure after initial sample");
            inbound.Track(true,0,6);inbound.Track(false,5,6);
            Assert(inbound.InboundFor(22,22),"Short inbound dropout retains the episode");
            inbound.Track(false,7,6);Assert(!inbound.InboundFor(30,22),"Long inbound dropout removes prior elapsed time");
            inbound.Track(true,100,6);inbound.Track(true,1,6);
            Assert(!inbound.InboundFor(2,22)&&!inbound.UpdateClosing(float.NaN,20),"Clock rollback and missing position cannot create an approach");

            Assert(WeaponBrevityClassifier.Classify(new WeaponBrevityProfile{IsMissile=true,WeaponName="Scythe AAM",AntiAirEffectiveness=1,MinimumInfraredSignal=10})=="fox three","Scythe identity overrides generic infrared telemetry");
            Assert(WeaponBrevityClassifier.Classify(new WeaponBrevityProfile{IsMissile=true,WeaponName="ARAD",AntiAirEffectiveness=2})=="magnum","ARAD identity overrides generic effectiveness");
            Assert(WeaponBrevityClassifier.Classify(new WeaponBrevityProfile{IsMissile=true,Description="semi-active air-to-air",AntiAirEffectiveness=1})=="fox one","Semi-active missile release remains Fox One");
            Assert(WeaponBrevityClassifier.Classify(new WeaponBrevityProfile{IsBomb=true,IsMissile=true,Description="radar guidance"})=="pickle","Concrete bomb kind outranks missile hints");
            Assert(CarrierCommsPolicy.FinalPhraseKey(true)=="carrier_recovery"&&CarrierCommsPolicy.TakeoffPhraseKey(false)=="tower_takeoff","Deck/field recording keys stay compatible");
            Assert(!AircraftSessionPolicy.ShouldResetFromHudEvent(7,7,7)&&AircraftSessionPolicy.ShouldResetFromHudEvent(7,8,8)&&!AircraftSessionPolicy.ShouldResetFromHudEvent(7,8,9),"Only snapshot-confirmed aircraft change resets the session");
            Assert(FlightExitPolicy.IsNormalAirportExit(true,true,false,false),"Successful sortie suppresses a spurious exit mayday");

            var attack=new AttackObservationGate(2,2);
            Assert(attack.Admit(1,10,0)&&attack.Admit(2,10,0)&&!attack.Admit(1,10,1),"Throttle at capacity still rejects a duplicate pair");
            Assert(attack.Admit(3,10,1)&&attack.Admit(2,10,3)&&attack.Admit(2,10,0)&&!attack.Admit(0,10,0),"Throttle evicts at capacity, expires and resets across clock rollback");

            var config=new Config();var output=new Output();var context=new Context();var queue=new TransmissionQueue();
            var gate=new StartupRadioGate(config,null,queue,output,context);
            var world=new Snapshot {Player=new PlayerState{Grounded=false}};world.FriendlyAirbases.Add(1);
            gate.Reset();gate.Begin(world);gate.TryRelease(world);world.Time=14;gate.TryRelease(world);
            Assert(gate.IsActive,"Startup keeps the mission dialogue grace window");world.Time=15;gate.TryRelease(world);
            Assert(!gate.IsActive&&context.Released==1,"Startup opens once after complete grace");
            gate.Reset();world.Time=0;world.Player=new PlayerState{Grounded=true};context.Candidate=true;gate.Begin(world);
            for(int i=0;i<10;i++)gate.TryHoldMissionComms(world,"mission"+i,0);
            world.Time=10;gate.ReleaseWingmanFallback(world);
            Assert(context.Mission.Count==8&&context.Mission[0]=="mission2","Mission hold fallback retains bounded newest FIFO lines");
            gate.Reset();world.Time=0;gate.Begin(world);
            gate.HoldAwacs(new PendingTransmission{Role=RadioRole.Awacs,Type=RadioEventType.NewContact,Text="stale",ExpiresAt=5});
            gate.HoldAwacs(new PendingTransmission{Role=RadioRole.Awacs,Type=RadioEventType.VoiceCommandResponse,Text="durable",ExpiresAt=5});
            world.Time=91;gate.TryRelease(world);
            Assert(queue.Count==1&&queue[0].Text=="durable","Failsafe release drops expired positional information");
            Assert(!gate.ShouldHoldAwacs(91,true),"Urgent calls bypass startup hold");

            var messages=new List<string>();var effects=new List<FailedReadbackEffect>();
            var session=new TowerReadbackSession(config,null,output,(role,key,slots,now)=>messages.Add(key),effects.Add);
            var instruction=new TowerReadbackExpectation{Kind=TowerReadbackKind.Takeoff,Callsign="Falcon 1-1",Runway="27"};
            session.Add(instruction,0);session.PromptForMissing(20,true);session.PromptForMissing(29,false);
            Assert(messages.Count==0,"Tower audio/recognition refreshes the response deadline");
            session.PromptForMissing(30,false);session.PromptForMissing(40,false);
            Assert(messages.Count==2&&messages[0]=="tower_readback_missing"&&messages[1]=="tower_readback_failed"&&effects[0]==FailedReadbackEffect.CancelDeparture&&session.Count==0,"Two missed windows revoke a departure and clear the session");
            session.Add(instruction,50);session.Add(instruction,51);
            Assert(session.Count==1&&!session.TryHandle("wrong",new VoiceIntent{Kind=VoiceIntentKind.RequestRepeatLast,Station=VoiceStation.Tower},52),"Replacing an instruction and asking repeat cannot consume an attempt");
            Assert(!session.TryHandle("wrong",new VoiceIntent{Station=VoiceStation.Awacs},52)&&session.Count==1,"An AWACS command does not fail the pending Tower readback");
            Assert(!session.TryHandle("Tower request departure",new VoiceIntent{Station=VoiceStation.Tower},52)&&session.Count==1,"An ordinary Tower request is not an incorrect readback");
            Assert(session.TryHandle("attempt wrong runway",new VoiceIntent{Station=VoiceStation.Tower},52)&&session.Count==1,"A genuine incorrect readback still consumes an attempt");
            Assert(session.TryHandle("valid Falcon 1-1",new VoiceIntent{Station=VoiceStation.Tower},52)&&session.Count==0,"Matched readback resolves its instruction");
            Console.WriteLine("Replacement policy/state scenarios passed: "+checks);
        }
    }
}
