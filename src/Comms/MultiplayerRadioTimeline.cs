using System;using System.IO;using System.Linq;using System.Collections.Generic;using System.Collections.Concurrent;using Mirage;using UnityEngine;using RadioChatter.Audio;using RadioChatter.Speech;using RadioChatter.Game;
namespace RadioChatter.Comms {
 internal sealed class MpScheduledCall {
  internal uint Id,Subject;internal MpStationReply Reply;internal byte Flags,EndReason;internal bool Addressed,Fallback,Preparing,ReadySent,Played,Ended,Heard,OriginFinished,Destroyed,CompleteReception,Interrupted;
  internal double Offered,Start,End,NextAttempt,AudioReadyAt;internal ClipData Audio;internal GroundSpeechReceipt Original,Receipt;
  internal readonly HashSet<INetworkPlayer> Ready=new HashSet<INetworkPlayer>();internal MpBroadcastGate.Entry Gate;
  internal readonly HashSet<INetworkPlayer> OfferedPeers=new HashSet<INetworkPlayer>();
  internal byte[] Pcm,Hash;internal SharedRadioPcmAssembly Assembly;
  internal RadioNet Net=>RadioNetPolicy.For(Reply.Role,Reply.Type);
 }
 internal static class SharedRadioSchedulePolicy {
  internal static bool CommitWorld(MpScheduledCall call,byte reason)=>reason==2&&!call.Addressed;
  internal static bool CanAcknowledge(MpScheduledCall call,uint listener)=>!call.Addressed||call.Reply.Origin==listener;
  internal static MpScheduledCall Next(IEnumerable<MpScheduledCall> calls,RadioNet net,double now,Func<MpScheduledCall,bool> allReady,string station=null){
   var call=calls.Where(x=>!x.Ended&&x.Start==0&&x.Net==net&&(station==null||string.Equals(x.Reply.Station,station,StringComparison.OrdinalIgnoreCase))).OrderByDescending(x=>x.Reply.Priority).ThenBy(x=>x.Offered).FirstOrDefault();
   if(call==null||call.Audio==null||!(allReady(call)||now-call.AudioReadyAt>=2.5))return null;
   foreach(var speaking in calls)if(!speaking.Ended&&speaking.Start>0&&speaking.End>now&&((call.Reply.Role==RadioRole.Tower&&speaking.Reply.Role==RadioRole.Tower&&string.Equals(call.Reply.Station,speaking.Reply.Station,StringComparison.OrdinalIgnoreCase))||RadioSpeakerPolicy.Same(call.Reply.Role,call.Subject,speaking.Reply.Role,speaking.Subject)))return null;
   return call;
  }
 }
 internal static partial class MultiplayerRadio {
  sealed class PreparedRadio {internal ulong Epoch;internal uint Id;internal ClipData Audio;internal string Failure;}
  sealed class AudioChunkSend {internal INetworkPlayer Peer;internal uint Id;internal int Offset;}
  static readonly Dictionary<uint,MpScheduledCall> Timeline=new Dictionary<uint,MpScheduledCall>();
  static readonly Dictionary<uint,GroundSpeechReceipt> OwnTimelineRequests=new Dictionary<uint,GroundSpeechReceipt>();
  static readonly Dictionary<uint,MpScheduledCall> FinishedTimeline=new Dictionary<uint,MpScheduledCall>();
  static readonly HashSet<uint> RetiredTimeline=new HashSet<uint>();static readonly Queue<uint> RetiredOrder=new Queue<uint>();
  static readonly ConcurrentQueue<PreparedRadio> PreparedTimeline=new ConcurrentQueue<PreparedRadio>();
  static readonly Queue<AudioChunkSend> GeneratedAudioSend=new Queue<AudioChunkSend>();
  static readonly SharedRadioClock TimelineClock=new SharedRadioClock();static readonly SharedRadioFloor TimelineFloor=new SharedRadioFloor();
  static uint _timelineSerial,_timelineRequest;static double _timelinePing;
  internal static double SharedRadioNow=>_host?Time.unscaledTime:TimelineClock.At(Time.unscaledTime);
  static bool TimelineAddressed(RadioRole role,RadioEventType type)=>MpStationReply.Shared(role,type)&&type!=RadioEventType.PlayerAircraftDestroyed&&type!=RadioEventType.TowerNuclearPanic&&type!=RadioEventType.TowerThreatReport&&type!=RadioEventType.TowerImpact;
  internal static bool ScheduleOutbound(RadioRole role,RadioEventType type,string text,float seconds,uint subject,string voice,int priority){
   if(!Active||_replay||(!Public(role,type)&&!MpStationReply.Shared(role,type)))return false;
   if(!Host&&!MpStationReply.Shared(role,type))return true;
   var receipt=GroundSpeechPlayback.Capture(subject,text);if(!GroundSpeechPlayback.IsValid(receipt))return true;
   if(OwnedByOther(subject)&&(receipt?.RequestOffer==true||type==RadioEventType.GroundSupportHail||type==RadioEventType.GroundSupportLead||type==RadioEventType.SupportCoordination||type==RadioEventType.NavalRequest))return true;
   string station=receipt?.SpeakerStation??(role==RadioRole.Tower?ProductionCast.Current.TowerStation??RadioNetPanel.TowerStation:"Overwatch");
   if(receipt?.SpeakerStation==null&&voice!=null&&voice.StartsWith(VoicePoolPolicy.Prefix,StringComparison.Ordinal))station=RecordedRadioLibrary.Current.StationFor(voice.Substring(VoicePoolPolicy.Prefix.Length),text)??station;
   var reply=new MpStationReply{Origin=LocalId,Sequence=++_timelineRequest,Role=role,Type=type,Text=text,Voice=voice,Seconds=seconds,Priority=priority,Station=station,Components=CasComponentLibrary.Current.ExportPlan(text)};
   byte flags=(byte)((receipt?.FinishOnCancel==true?1:0)|(receipt?.SilentOnDestroyed==true?2:0)|(receipt?.RequestOffer==true?4:0));
   if(Host)HostOffer(reply,subject,flags,receipt);
   else {if(OwnTimelineRequests.Count>=64)return true;OwnTimelineRequests[reply.Sequence]=receipt;SendHost(MpKind.TimelineRequest,w=>{WriteFramedReply(w,reply,false);w.Write(subject);w.Write(flags);});}
   return true;
  }
  static void HostOffer(MpStationReply reply,uint subject,byte flags,GroundSpeechReceipt original){
   if(reply==null||Timeline.Count>=64||string.IsNullOrWhiteSpace(reply.Voice)||flags>7)return;
   MpBroadcastGate.Entry gate=null;
   if(!TimelineAddressed(reply.Role,reply.Type)){
    string key=MpBroadcastGate.Key(reply.Role,reply.Type,subject,reply.Text);
    if(!SentBroadcastGate.Begin(key,Time.unscaledTime,MpBroadcastGate.Window(reply.Type,reply.Text),out gate)){if(original!=null)gate.WhenCompleted(()=>GroundSpeechPlayback.Finished(original));return;}
   }
   CasComponentLibrary.Current.ImportPlan(reply.Text,reply.Components);
   var call=new MpScheduledCall{Id=++_timelineSerial,Subject=subject,Flags=flags,Reply=reply,Original=original,Offered=SharedRadioNow,Addressed=TimelineAddressed(reply.Role,reply.Type),Fallback=!_output.SharedAudioPrepared(reply.Voice,reply.Text),Gate=gate};
   Timeline.Add(call.Id,call);AttachReceipt(call);foreach(var peer in Peers.Keys.ToArray())SendTimelineOffer(peer,call);
   _log?.LogInfo("MP radio offered: id="+call.Id+" net="+call.Net+" origin="+reply.Origin+" subject="+subject+" generated="+call.Fallback);
  }
  static void AttachReceipt(MpScheduledCall call){
   var original=call.Original;var receipt=original?.Copy()??new GroundSpeechReceipt();
   receipt.SharedRadioId=call.Id;receipt.SubjectId=call.Subject;receipt.Observer=call.Reply.Origin!=LocalId;receipt.Memory=null;receipt.OnFinished=()=>{if(call.CompleteReception)TimelineHeardLocal(call);};
   receipt.SpeakerStation=call.Reply.Station;
   if(call.Reply.Role==RadioRole.Tower)receipt.SharedSpeaker=original?.SharedSpeaker??RadioCaptionIdentity.Tower(call.Reply.Type,call.Reply.Text,call.Reply.Station);
   if(call.Reply.Type==RadioEventType.EasterEggLossBurst||call.Reply.Type==RadioEventType.EasterEggFinalCall)receipt.SharedSpeaker=call.Reply.Station;
   receipt.FinishOnCancel=(call.Flags&1)!=0;receipt.SilentOnDestroyed=(call.Flags&2)!=0;receipt.RequestOffer=false;
   receipt.Valid=()=>!call.Ended&&(original?.Valid==null||original.Valid());receipt.CompletionValid=()=>!call.Ended;
   receipt.ConfirmedDestroyed=()=>call.Destroyed;call.Receipt=receipt;
  }
  static void SendTimelineOffer(INetworkPlayer peer,MpScheduledCall call){
   call.OfferedPeers.Add(peer);
   Send(peer,MpKind.TimelineOffer,w=>{w.Write(call.Id);WriteFramedReply(w,call.Reply,true);w.Write(call.Subject);w.Write(call.Flags);w.Write(call.Addressed);w.Write(call.Fallback);});
   if(call.Start>0)Send(peer,MpKind.TimelineStart,w=>{w.Write(call.Id);w.Write(call.Start);w.Write(call.End);});
  }
  static void SendTimelineState(INetworkPlayer peer){foreach(var call in Timeline.Values.Where(x=>!x.Ended&&!x.OfferedPeers.Contains(peer)).ToArray()){SendTimelineOffer(peer,call);if(call.Fallback&&call.Pcm!=null)GeneratedAudioSend.Enqueue(new AudioChunkSend{Peer=peer,Id=call.Id});}}
  static void ReadTimelinePacket(BinaryReader r){
   uint id=r.ReadUInt32();int bytes=r.ReadUInt16();if(bytes<1||bytes>MpPacket.MaxBytes-32||bytes>r.BaseStream.Length-r.BaseStream.Position)return;
   MpStationReply reply;using(var reader=new BinaryReader(new MemoryStream(r.ReadBytes(bytes))))reply=MpStationReply.Read(reader,true,true);
   uint subject=r.ReadUInt32();byte flags=r.ReadByte();bool addressed=r.ReadBoolean(),fallback=r.ReadBoolean();
   if(reply==null||id==0||flags>7||r.BaseStream.Position!=r.BaseStream.Length||RetiredTimeline.Contains(id)||Timeline.ContainsKey(id)||Timeline.Count>=64)return;
   if(!CasComponentLibrary.Current.ImportPlan(reply.Text,reply.Components))return;
   GroundSpeechReceipt original=null;if(reply.Origin==LocalId){OwnTimelineRequests.TryGetValue(reply.Sequence,out original);OwnTimelineRequests.Remove(reply.Sequence);}
   var call=new MpScheduledCall{Id=id,Reply=reply,Subject=subject,Flags=flags,Addressed=addressed,Fallback=fallback,Original=original,Offered=SharedRadioNow};AttachReceipt(call);Timeline.Add(id,call);
  }
  static void TimelineRequest(INetworkPlayer peer,uint owner,BinaryReader r){
   int bytes=r.ReadUInt16();if(bytes<1||bytes>MpPacket.MaxBytes-32||bytes>r.BaseStream.Length-r.BaseStream.Position)return;
   MpStationReply reply;using(var reader=new BinaryReader(new MemoryStream(r.ReadBytes(bytes))))reply=MpStationReply.Read(reader,false);
   uint subject=r.ReadUInt32();byte flags=r.ReadByte();if(reply==null||flags>7||r.BaseStream.Position!=r.BaseStream.Length||!StationReplyAdmission.Admit(owner,reply.Sequence,Time.unscaledTime))return;
   reply.Origin=owner;HostOffer(reply,subject,flags,null);
  }
  static void WriteFramedReply(BinaryWriter w,MpStationReply reply,bool owner){byte[] bytes=MpPacket.Data(inner=>reply.Write(inner,owner));w.Write((ushort)bytes.Length);w.Write(bytes);}
  internal static void TickRadioTimeline(){
   if(!Active||_output==null)return;double now=SharedRadioNow;
   foreach(uint id in FinishedTimeline.Where(x=>now-x.Value.End>5).Select(x=>x.Key).ToArray())FinishedTimeline.Remove(id);
   if(!_host&&Time.unscaledTime>=_timelinePing){_timelinePing=Time.unscaledTime+3;double sent=Time.unscaledTime;SendHost(MpKind.ClockPing,w=>w.Write(sent));}
   while(PreparedTimeline.TryDequeue(out var prepared)){
    if(prepared.Epoch!=_epoch||!Timeline.TryGetValue(prepared.Id,out var call)||call.Ended)continue;call.Preparing=false;
    if(prepared.Audio==null){_log?.LogWarning("MP radio preparation failed: id="+call.Id+"; "+prepared.Failure);if(Host)EndTimeline(call,0);else SendHost(MpKind.TimelineReady,w=>{w.Write(call.Id);w.Write(false);});continue;}
    call.Audio=prepared.Audio;call.AudioReadyAt=now;
    if(call.Fallback&&Host){
     try{call.Pcm=SharedRadioPcm.Encode(call.Audio.Samples,call.Audio.SampleRate);call.Hash=SharedRadioPcm.Hash(call.Pcm);foreach(var peer in Peers.Keys.ToArray())GeneratedAudioSend.Enqueue(new AudioChunkSend{Peer=peer,Id=call.Id});}
     catch(Exception e){_log?.LogWarning("Generated radio audio rejected: "+e.GetType().Name);EndTimeline(call,0);}
    }
   }
   foreach(var call in Timeline.Values.ToArray()){
    if(call.Ended)continue;
    if(!Host&&call.Reply.Origin==LocalId&&call.Original!=null&&!GroundSpeechPlayback.IsValid(call.Original)&&CanCancelScheduled(call,false)){SendHost(MpKind.TimelineEnd,w=>{w.Write(call.Id);w.Write((byte)0);});RetireTimeline(call);continue;}
    if(Host&&call.Original!=null&&!GroundSpeechPlayback.IsValid(call.Original)&&CanCancelScheduled(call,false)){call.Destroyed=call.Original.ConfirmedDestroyed?.Invoke()??false;EndTimeline(call,(byte)(call.Destroyed?1:0));continue;}
    if(call.Audio==null&&!call.Preparing&&now>=call.NextAttempt&&(!call.Fallback||Host)){
     if(!Host&&!call.Fallback&&!_output.SharedAudioPrepared(call.Reply.Voice,call.Reply.Text)){
      SendHost(MpKind.TimelineReady,w=>{w.Write(call.Id);w.Write(false);});
      _output.ShowSubtitle(RadioRole.System,"A shared radio recording is unavailable. Repair or update the Full build.",6);RetireTimeline(call);continue;
     }
     call.NextAttempt=now+.3;ulong epoch=_epoch;uint id=call.Id;
     call.Preparing=_output.PrepareSharedAudio(call.Reply.Role,call.Reply.Type,call.Reply.Voice,call.Reply.Text,
       audio=>PreparedTimeline.Enqueue(new PreparedRadio{Epoch=epoch,Id=id,Audio=audio}),
       error=>PreparedTimeline.Enqueue(new PreparedRadio{Epoch=epoch,Id=id,Failure=error}));
    }
    if(!Host&&call.Audio!=null&&!call.ReadySent){call.ReadySent=true;SendHost(MpKind.TimelineReady,w=>{w.Write(call.Id);w.Write(true);});}
    if(now-call.Offered>45&&call.Start<=0){if(Host)EndTimeline(call,0);else RetireTimeline(call);continue;}
   }
   if(Host){
    foreach(RadioNet net in new[]{RadioNet.Command,RadioNet.Tactical,RadioNet.Air,RadioNet.Tower}){
     foreach(string station in net==RadioNet.Tower?Timeline.Values.Where(x=>!x.Ended&&x.Net==net).Select(x=>x.Reply.Station??"").Distinct(StringComparer.OrdinalIgnoreCase).ToArray():new string[]{null}){
     if(!TimelineFloor.Free(net,now,station)){
      if(net==RadioNet.Command&&!Voice.Speaking(net))MakeRoomForCameoPriority(now);
      continue;
     }
     var call=SharedRadioSchedulePolicy.Next(Timeline.Values,net,now,c=>Peers.Keys.All(peer=>c.Ready.Contains(peer)),station);
     if(call==null||EasterConversation.PreemptsRoutine(call.Reply.Type)&&Voice.Speaking(net))continue;
     double duration=call.Audio.Samples.Length/(double)call.Audio.SampleRate;call.Start=TimelineFloor.Reserve(net,now,duration,station);if(call.Start<0){EndTimeline(call,0);continue;}call.End=call.Start+duration;
     foreach(var peer in Peers.Keys.ToArray())Send(peer,MpKind.TimelineStart,w=>{w.Write(call.Id);w.Write(call.Start);w.Write(call.End);});
     _log?.LogInfo("MP radio scheduled: id="+call.Id+" net="+net+" station="+station+" start="+call.Start.ToString("F3")+" duration="+duration.ToString("F3"));
     }
    }
   }
   foreach(var call in Timeline.Values.ToArray()){
    if(call.Ended||call.Start<=0)continue;
    if(call.Played&&!TimelineAudible(call)){_output.MuteSharedAudio(call.Id);call.Played=false;call.Interrupted=true;call.CompleteReception=false;}
    if(now>=call.End){if(Host)EndTimeline(call,2);else{_output.EndSharedAudio(call.Id,false);RetireTimeline(call);}continue;}
    if(!call.Played&&call.Audio!=null&&now>=call.Start&&(Host||TimelineClock.Known)&&TimelineAudible(call)){
     call.Played=true;call.Receipt.SharedSeekSeconds=(float)Math.Max(0,now-call.Start);call.CompleteReception=!call.Interrupted&&call.Receipt.SharedSeekSeconds<.25;
     _output.PlaySharedAudio(call.Reply,call.Audio,call.Receipt);
    }
   }
   PumpGeneratedAudio();
  }
  static void MakeRoomForCameoPriority(double now){
   var opening=Timeline.Values.Where(x=>!x.Ended&&x.Net==RadioNet.Command&&x.Start==0&&x.Reply.Priority>=4)
       .OrderBy(x=>x.Offered).FirstOrDefault();
   if(opening==null||!EasterConversation.PreemptsRoutine(opening.Reply.Type)||opening.Audio==null
       ||!(Peers.Keys.All(peer=>opening.Ready.Contains(peer))||now-opening.AudioReadyAt>=2.5))return;
   var speaking=Timeline.Values.FirstOrDefault(x=>!x.Ended&&x.Net==RadioNet.Command&&x.Start>0&&x.End>now);
   if(speaking!=null&&!speaking.Addressed&&EasterConversation.IntroCanInterrupt(speaking.Reply.Role,speaking.Reply.Type,speaking.Reply.Priority))
       EndTimeline(speaking,0);
  }

  static bool TimelineAudible(MpScheduledCall call){
   if(call.Addressed&&call.Reply.Origin==LocalId)return true;
   return RadioNetPanel.CanReceive(call.Reply.Role,call.Reply.Type,call.Reply.Priority)&&(call.Net!=RadioNet.Tower||TowerControlWorld.CanHear(call.Reply.Station,call.Reply.Type));
  }
  static void TimelineHeardLocal(MpScheduledCall call){if(call.Heard)return;call.Heard=true;if(call.Reply.Origin==LocalId)FinishTimelineOrigin(call);if(!Host)SendHost(MpKind.TimelineHeard,w=>w.Write(call.Id));else if(SharedRadioSchedulePolicy.CanAcknowledge(call,LocalId))FinishTimelineOrigin(call);}
  static bool CanCancelScheduled(MpScheduledCall call,bool force)=>force||call.Start<=0||!(call.Receipt.FinishOnCancel||call.Reply.Role==RadioRole.Awacs||RadioSpeechPriority.FinishOnCancel(call.Reply.Type)||call.Original?.RequestOffer==true&&Assigned(call.Subject)&&!(call.Original.ConfirmedDestroyed?.Invoke()??false));
  internal static void CancelScheduledType(RadioEventType type,bool force){if(!Active)return;foreach(var call in Timeline.Values.Where(x=>x.Reply.Type==type&&x.Reply.Origin==LocalId&&CanCancelScheduled(x,force)).ToArray()){if(Host)EndTimeline(call,0);else SendHost(MpKind.TimelineEnd,w=>{w.Write(call.Id);w.Write((byte)0);});}}
  static void FinishTimelineOrigin(MpScheduledCall call){if(call.OriginFinished)return;call.OriginFinished=true;if(call.Original!=null)GroundSpeechPlayback.Finished(call.Original);call.Gate?.Complete();}
  static void EndTimeline(MpScheduledCall call,byte reason){if(call.Ended)return;if(Host&&call.Start>0)TimelineFloor.Release(call.Net,call.End,SharedRadioNow,call.Reply.Station);call.EndReason=reason;if(Host)foreach(var peer in Peers.Keys.ToArray())Send(peer,MpKind.TimelineEnd,w=>{w.Write(call.Id);w.Write(reason);});call.Destroyed|=reason==1;if(reason==2){if(Host){TowerIncidentPlayback.Finished(call.Reply.Type);NuclearBroadcastPlayback.Finished(call.Reply.Type,call.Reply.Text);if(SharedRadioSchedulePolicy.CommitWorld(call,reason))FinishTimelineOrigin(call);}if(call.Played&&call.CompleteReception&&TimelineAudible(call))TimelineHeardLocal(call);}_output.EndSharedAudio(call.Id,reason==1,reason==2);call.Ended=true;RetireTimeline(call);}
  static void RetireTimeline(MpScheduledCall call){call.Ended=true;Timeline.Remove(call.Id);if(Host&&call.EndReason==2)FinishedTimeline[call.Id]=call;if(RetiredTimeline.Add(call.Id))RetiredOrder.Enqueue(call.Id);while(RetiredOrder.Count>2048)RetiredTimeline.Remove(RetiredOrder.Dequeue());}
  static void PumpGeneratedAudio(){
   for(int i=0;i<8&&GeneratedAudioSend.Count>0;i++){
    var item=GeneratedAudioSend.Peek();if(!Timeline.TryGetValue(item.Id,out var call)||call.Pcm==null||!item.Peer.IsConnected){GeneratedAudioSend.Dequeue();continue;}
    int offset=item.Offset,count=Math.Min(SharedRadioPcm.Chunk,call.Pcm.Length-offset),index=offset/SharedRadioPcm.Chunk;
    Send(item.Peer,MpKind.GeneratedAudio,w=>{w.Write(call.Id);w.Write(call.Audio.SampleRate);w.Write(call.Pcm.Length);w.Write(call.Hash);w.Write((ushort)index);w.Write((ushort)count);w.Write(call.Pcm,offset,count);});
    item.Offset+=count;if(item.Offset>=call.Pcm.Length)GeneratedAudioSend.Dequeue();
   }
  }
  static void ReadGeneratedAudio(BinaryReader r){
   uint id=r.ReadUInt32();int rate=r.ReadInt32(),bytes=r.ReadInt32();byte[] hash=r.ReadBytes(32);int index=r.ReadUInt16(),count=r.ReadUInt16();
   if(count<1||count>SharedRadioPcm.Chunk||count!=r.BaseStream.Length-r.BaseStream.Position||!Timeline.TryGetValue(id,out var call)||!call.Fallback||call.Audio!=null)return;
   if(call.Assembly==null)call.Assembly=new SharedRadioPcmAssembly(rate,bytes,hash);
   byte[] all=call.Assembly.Add(index,r.ReadBytes(count));if(all!=null){call.Audio=new ClipData{SampleRate=rate,Samples=SharedRadioPcm.Decode(all)};call.Assembly=null;}
  }
  static void ReadTimelineStart(BinaryReader r){uint id=r.ReadUInt32();double start=r.ReadDouble(),end=r.ReadDouble();if(r.BaseStream.Position!=r.BaseStream.Length||double.IsNaN(start)||double.IsInfinity(start)||double.IsNaN(end)||double.IsInfinity(end)||start<0||end<=start||end-start>90)return;if(Timeline.TryGetValue(id,out var call)&&call.Start==0){call.Start=start;call.End=end;}}
  static void ReadTimelineEnd(BinaryReader r){uint id=r.ReadUInt32();byte reason=r.ReadByte();if(reason>2||r.BaseStream.Position!=r.BaseStream.Length)return;if(Timeline.TryGetValue(id,out var call)){call.Destroyed=reason==1;if(reason==2&&call.Played&&call.CompleteReception&&TimelineAudible(call))TimelineHeardLocal(call);_output.EndSharedAudio(id,reason==1,reason==2);RetireTimeline(call);}}
  static void ResetRadioTimeline(){foreach(var call in Timeline.Values){call.Ended=true;_output?.EndSharedAudio(call.Id,false,false);}Timeline.Clear();FinishedTimeline.Clear();OwnTimelineRequests.Clear();RetiredTimeline.Clear();RetiredOrder.Clear();GeneratedAudioSend.Clear();while(PreparedTimeline.TryDequeue(out var _)){}TimelineClock.Reset();TimelineFloor.Reset();_timelineSerial=_timelineRequest=0;_timelinePing=0;}
 }
}
