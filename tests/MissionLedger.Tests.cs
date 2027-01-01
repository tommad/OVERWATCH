using System;
using System.Linq;
namespace Overwatch.Comms
{
    internal enum FlightMissionRole { None,Cap,Cas,Sead,Strike,MaritimeStrike,SearchAndDestroy }
    public static class MissionLedgerTests
    {
        static int checks;
        static void Check(bool value,string name){if(!value)throw new Exception(name);checks++;Console.WriteLine("PASS "+name);}
        public static string Run()
        {
            var ledger=new SharedMissionLedger();
            Check(ledger.Reserve(1,1,FlightMissionRole.Cas,new uint[]{10,11},false,0,out var contract),"Pilot reserves a multi-target mission");
            Check(!ledger.Reserve(2,1,FlightMissionRole.Cas,new uint[]{11,12},false,0,out _),"Overlapping ordinary acceptance is denied");
            Check(!ledger.Reserve(2,2,FlightMissionRole.Cas,new uint[]{11},true,0,out _),"Another pilot cannot join an uncommitted reservation");
            Check(ledger.Commit(1,1,true,1),"Successful local assignment commits ownership");
            Check(ledger.Reserve(2,3,FlightMissionRole.Cas,new uint[]{11},true,1,out var joined)&&object.ReferenceEquals(contract,joined)&&joined.Targets.SequenceEqual(new uint[]{10,11}),"Explicit join uses the same canonical contract and complete target set");
            Check(ledger.Commit(2,3,true,2)&&contract.Members.Count==2,"Both pilots own participation in the one mission");
            ledger.Release(1);Check(contract.Members.ContainsKey(2)&&ledger.Contracts.Count==1,"Leader departure retains the other pilot's assignment");
            Check(ledger.Reserve(2,4,FlightMissionRole.Cap,new uint[]{20},false,3,out _),"A pilot can prepare a replacement mission");
            ledger.Commit(2,4,false,4);Check(ledger.Find(10)?.Members.ContainsKey(2)==true&&ledger.Find(20)==null,"Failed replacement preserves the previous shared mission");
            Check(ledger.Reserve(3,5,FlightMissionRole.Cas,new uint[]{10},true,4,out _),"A new participant may request to join");
            ledger.Expire(13);Check(!ledger.Commit(3,5,true,13)&&ledger.Find(10)!=null,"Late grants expire without removing committed participants");
            ledger.Lease(2,10,14);ledger.Expire(40);Check(ledger.Find(10)!=null,"Participant leases keep the mission alive");
            ledger.Expire(45);Check(ledger.Contracts.Count==0,"All departed participants eventually release the target set");
            Check(ledger.Reserve(1,10,FlightMissionRole.Cas,new uint[]{30,31},false,50,out contract)&&ledger.Commit(1,10,true,50),"A fresh group mission is committed");
            ledger.Reconcile(new System.Collections.Generic.HashSet<uint>{30});
            Check(contract.Key==30&&contract.Targets.SequenceEqual(new uint[]{31}),"Partial completion retains a stable mission identity");
            Check(ledger.Reserve(2,11,FlightMissionRole.Cas,new uint[]{31},true,51,out joined)&&joined.Key==30&&joined.Targets.SequenceEqual(new uint[]{31}),"A pilot can join the surviving targets after the original lead target is destroyed");
            ledger.Commit(2,11,true,51);ledger.Lease(2,30,70);ledger.Expire(90);
            Check(contract.Members.ContainsKey(2),"A joiner leases the stable mission identity after partial completion");
            ledger.Reconcile(new System.Collections.Generic.HashSet<uint>{31});Check(ledger.Contracts.Count==0,"Confirmed destruction of the final target releases the shared contract");
            for(uint pilot=1;pilot<=8;pilot++){
                Check(ledger.Reserve(pilot,pilot,FlightMissionRole.Cas,new uint[]{42},pilot!=1,100,out _)&&ledger.Commit(pilot,pilot,true,100),"Member "+pilot+" joins within capacity");
            }
            Check(!ledger.Reserve(9,99,FlightMissionRole.Cas,new uint[]{42},true,101,out _),"Ninth pilot cannot overbook a mission");
            Check(ledger.Reserve(1,100,FlightMissionRole.Cas,new uint[]{42},false,101,out _)&&ledger.Commit(1,100,true,101),"Existing member can refresh a full mission");
            ledger.Reset();
            ledger.Reserve(1,1,FlightMissionRole.Cap,new uint[]{77},false,200,out _);
            ledger.Commit(1,1,true,200);
            ledger.Lease(1,77,231);
            Check(ledger.Find(77)==null,"A late heartbeat cannot restore an expired mission between host ticks");
            return checks+" shared mission checks passed";
        }
    }
}
