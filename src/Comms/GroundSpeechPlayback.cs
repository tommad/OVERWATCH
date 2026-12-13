using System;
using System.Collections.Generic;
namespace RadioChatter.Comms
{
    // An audible, completed report establishes context; queued/failed/cancelled speech does not.
    internal sealed class GroundSpeechMemory
    {
        internal readonly object Identity=new object();
        internal int Epoch {get;private set;}
        internal bool HasHeardCall {get;private set;}
        internal int HeardLossBaseline {get;private set;}
        private bool _hasLocation;
        private double _x,_z;
        private float _lastAttack=float.NegativeInfinity;
        internal void Attack(float now)
        {
            if(now-_lastAttack>60f){Epoch++;HasHeardCall=false;_hasLocation=false;HeardLossBaseline=0;}
            _lastAttack=now;
        }
        internal bool NeedsLocation(double x,double z)
        {return !_hasLocation||(x-_x)*(x-_x)+(z-_z)*(z-_z)>=1500d*1500d;}
        internal void Heard(GroundSpeechReceipt receipt)
        {
            if(receipt.Epoch!=Epoch)return;
            if(receipt.Hail){HasHeardCall=true;HeardLossBaseline=Math.Max(HeardLossBaseline,receipt.Losses);}
            if(receipt.HasLocation){_hasLocation=true;_x=receipt.X;_z=receipt.Z;}
        }
    }
    internal sealed class GroundSpeechReceipt
    {
        internal uint SharedRadioId;internal float SharedSeekSeconds;internal string SpeakerStation,SharedSpeaker;
        internal GroundSpeechReceipt Copy()=>(GroundSpeechReceipt)MemberwiseClone();
        internal uint SubjectId;internal bool RequestOffer,Observer;
        internal Action OnFinished;
        internal Func<bool> Valid;
        internal Func<bool> CompletionValid;
        internal Func<bool> ConfirmedDestroyed;
        internal GroundSpeechMemory Memory;
        internal int Epoch,Losses;
        internal bool Hail,HasLocation,CounterBatteryHandoff,FinishOnCancel,SilentOnDestroyed;
        internal double X,Z;
    }
    internal static class GroundSpeechPlayback
    {
        private static readonly Dictionary<string,GroundSpeechReceipt> Plans=new Dictionary<string,GroundSpeechReceipt>();
        internal static void Plan(uint id,string text,GroundSpeechReceipt receipt)
        {if(Plans.Count>512)Plans.Clear();receipt.SubjectId=id;Plans[id+"\n"+text]=receipt;}
        internal static GroundSpeechReceipt Capture(uint id,string text)
        {Plans.TryGetValue(id+"\n"+text,out var receipt);return receipt;}
        internal static bool IsValid(GroundSpeechReceipt receipt)=>receipt==null||(!receipt.RequestOffer||!MultiplayerRadio.Assigned(receipt.SubjectId))&&(receipt.Valid==null||receipt.Valid());
        internal static bool ShouldUseDeathBurst(GroundSpeechReceipt receipt)=>receipt!=null&&!receipt.SilentOnDestroyed&&!receipt.FinishOnCancel;
        internal static void Finished(GroundSpeechReceipt receipt){if(receipt==null||!MultiplayerRadio.FinishSharedReceipt(receipt))return;receipt.Memory?.Heard(receipt);if(receipt.CompletionValid!=null?receipt.CompletionValid():IsValid(receipt)){receipt.OnFinished?.Invoke();MultiplayerRadio.ReceiptCompleted(receipt);}}
        internal static void Clear(){Plans.Clear();}
    }
}
