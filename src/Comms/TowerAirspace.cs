using System;
using System.Collections.Generic;
using System.Linq;
using Overwatch.Game;

namespace Overwatch.Comms {
 internal struct AirspacePoint {
  internal double X,Z;
  internal AirspacePoint(double x,double z){X=x;Z=z;}
 }
 internal sealed class TowerAirspaceSite {
  internal int Id;
  internal string Name,Parent;
  internal GPos Position;
  internal float Radius;
  internal bool Friendly,Operational;
  internal float LocalRadius=>TowerDepartureContext.LandRangeM(Radius);
 }
 internal sealed class TowerAirspaceArea {
  internal TowerAirspaceSite Site;
  internal AirspacePoint[] Boundary;
  internal bool Approach;
 }
 internal sealed class TowerController {
  internal TowerAirspaceSite Site;
  internal bool Approach;
  internal string Key=>Approach?TowerAirspacePolicy.ApproachKey(Site.Name):Site.Name;
  internal string Display=>Approach?TowerAirspacePolicy.ApproachName(Site.Name):TowerRadioNames.Spoken(Site.Name);
  internal bool Operational=>Site.Friendly&&Site.Operational;
 }
 internal static class TowerAirspacePolicy {
  internal const string Prefix="APPROACH|";
  internal const float BorderBuffer=1500,LocalExitBuffer=1200,HandoffGrace=12;
  internal static string Parent(string name){switch(name){
   case "K92 Highway Strip":case "Maris Heliport":return "Maris Airport";
   case "The Farm":return "Agrapol Airbase";
   case "Dustbowl Highway Strip":return "Sandrift Airbase";
   case "Ashwood Auxiliary Airstrip":return "Ashwood Airbase";
   default:return InvernoAtc.Find(name)?.Parent??name;
  }}
  internal static string ApproachKey(string name)=>Prefix+name;
  internal static string BaseName(string key)=>key!=null&&key.StartsWith(Prefix,StringComparison.Ordinal)?key.Substring(Prefix.Length):key;
  internal static string ApproachName(string name){
   string spoken=TowerRadioNames.Spoken(name);
   foreach(string suffix in new[]{" Tower"," Control"})if(spoken.EndsWith(suffix,StringComparison.Ordinal))return spoken.Substring(0,spoken.Length-suffix.Length)+" Approach";
   return spoken+" Approach";
  }
  internal static bool Finite(float value)=>!float.IsNaN(value)&&!float.IsInfinity(value);
  internal static bool Valid(GPos value)=>Finite(value.x)&&Finite(value.z)&&Finite(value.y);
  internal static double DistanceSquared(GPos a,GPos b){double x=(double)a.x-b.x,z=(double)a.z-b.z;return x*x+z*z;}
  internal static AirspacePoint[] Clip(IEnumerable<AirspacePoint> source,double a,double b,double c){
   var p=source.ToArray();var result=new List<AirspacePoint>(p.Length+1);
   for(int i=0;i<p.Length;i++){
    var u=p[i];var v=p[(i+1)%p.Length];double du=a*u.X+b*u.Z-c,dv=a*v.X+b*v.Z-c;
    bool insideU=du<=.00001,insideV=dv<=.00001;if(insideU)result.Add(u);
    if(insideU!=insideV){double t=du/(du-dv);result.Add(new AirspacePoint(u.X+t*(v.X-u.X),u.Z+t*(v.Z-u.Z)));}
   }return result.ToArray();
  }
  internal static bool Contains(AirspacePoint[] polygon,GPos point){
   if(polygon==null||polygon.Length<3||!Valid(point))return false;bool positive=false,negative=false;
   for(int i=0;i<polygon.Length;i++){var a=polygon[i];var b=polygon[(i+1)%polygon.Length];double cross=(b.X-a.X)*(point.z-a.Z)-(b.Z-a.Z)*(point.x-a.X);positive|=cross>.001;negative|=cross<-.001;if(positive&&negative)return false;}return true;
  }
  internal static double Area(AirspacePoint[] points){double sum=0;for(int i=0;i<points.Length;i++){var a=points[i];var b=points[(i+1)%points.Length];sum+=a.X*b.Z-b.X*a.Z;}return Math.Abs(sum)*.5;}
 }
 internal sealed class TowerAirspaceLayout {
  internal readonly List<TowerAirspaceSite> Sites=new List<TowerAirspaceSite>();
  internal readonly List<TowerAirspaceArea> ApproachAreas=new List<TowerAirspaceArea>(),LocalAreas=new List<TowerAirspaceArea>();
  internal AirspacePoint[] Extent;
  internal TowerAirspaceSite Find(string name)=>Sites.FirstOrDefault(x=>string.Equals(x.Name,name,StringComparison.OrdinalIgnoreCase));
  static TowerAirspaceSite Nearest(IEnumerable<TowerAirspaceSite> sites,GPos p)=>sites.OrderBy(x=>TowerAirspacePolicy.DistanceSquared(x.Position,p)).ThenBy(x=>x.Name,StringComparer.Ordinal).FirstOrDefault();
  AirspacePoint[] Cell(TowerAirspaceSite site,IEnumerable<TowerAirspaceSite> sites,AirspacePoint[] start){
   var poly=start;foreach(var other in sites){if(other==site)continue;double a=2*((double)other.Position.x-site.Position.x),b=2*((double)other.Position.z-site.Position.z),c=(double)other.Position.x*other.Position.x+(double)other.Position.z*other.Position.z-(double)site.Position.x*site.Position.x-(double)site.Position.z*site.Position.z;poly=TowerAirspacePolicy.Clip(poly,a,b,c);}return poly;
  }
  internal static TowerAirspaceLayout Build(IEnumerable<TowerAirspaceSite> source){
   var layout=new TowerAirspaceLayout();
   foreach(var site in source.Where(x=>x!=null&&x.Id!=0&&!string.IsNullOrWhiteSpace(x.Name)&&TowerAirspacePolicy.Valid(x.Position)).OrderBy(x=>x.Name,StringComparer.Ordinal).ThenBy(x=>x.Id)){
    if(layout.Sites.Any(x=>string.Equals(x.Name,site.Name,StringComparison.OrdinalIgnoreCase)||TowerAirspacePolicy.DistanceSquared(x.Position,site.Position)<1))continue;
    layout.Sites.Add(new TowerAirspaceSite{Id=site.Id,Name=site.Name,Position=site.Position,Radius=TowerAirspacePolicy.Finite(site.Radius)?Math.Max(0,site.Radius):0,Friendly=site.Friendly,Operational=site.Operational});
   }
   if(layout.Sites.Count==0){layout.Extent=new AirspacePoint[0];return layout;}
   double minX=layout.Sites.Min(x=>x.Position.x)-40000,maxX=layout.Sites.Max(x=>x.Position.x)+40000,minZ=layout.Sites.Min(x=>x.Position.z)-40000,maxZ=layout.Sites.Max(x=>x.Position.z)+40000;
   layout.Extent=new[]{new AirspacePoint(minX,minZ),new AirspacePoint(maxX,minZ),new AirspacePoint(maxX,maxZ),new AirspacePoint(minX,maxZ)};
   foreach(var site in layout.Sites){string parent=TowerAirspacePolicy.Parent(site.Name);site.Parent=layout.Find(parent)?.Name??site.Name;}
   var main=layout.Sites.Where(x=>x.Name==x.Parent).ToArray();
   // Relocated/custom scenario fields keep their own sector if the named parent cannot encompass them.
   foreach(var site in layout.Sites.Where(x=>x.Name!=x.Parent))if(Nearest(main,site.Position)?.Name!=site.Parent)site.Parent=site.Name;
   main=layout.Sites.Where(x=>x.Name==x.Parent).ToArray();
   foreach(var site in main)layout.ApproachAreas.Add(new TowerAirspaceArea{Site=site,Approach=true,Boundary=layout.Cell(site,main,layout.Extent)});
   foreach(var site in layout.Sites){
    var parent=layout.ApproachAreas.First(x=>x.Site.Name==site.Parent);var local=parent.Boundary;
    // Octagonal local zones, clipped against neighbouring fields and the shared approach border.
    for(int i=0;i<8;i++){double angle=i*Math.PI/4,a=Math.Cos(angle),b=Math.Sin(angle);local=TowerAirspacePolicy.Clip(local,a,b,a*site.Position.x+b*site.Position.z+site.LocalRadius);}
    local=layout.Cell(site,layout.Sites,local);
    layout.LocalAreas.Add(new TowerAirspaceArea{Site=site,Approach=false,Boundary=local});
   }return layout;
  }
  internal TowerController At(GPos position){
   if(!TowerAirspacePolicy.Contains(Extent,position))return null;
   var local=LocalAreas.Where(x=>TowerAirspacePolicy.Contains(x.Boundary,position)).OrderBy(x=>TowerAirspacePolicy.DistanceSquared(x.Site.Position,position)).ThenBy(x=>x.Site.Name,StringComparer.Ordinal).FirstOrDefault();
   if(local!=null)return local.Site.Friendly?new TowerController{Site=local.Site}:null;
   var owner=Nearest(ApproachAreas.Select(x=>x.Site),position);
   return owner!=null&&owner.Friendly?new TowerController{Site=owner,Approach=true}:null;
  }
  internal TowerController ByKey(string key){bool approach=key!=null&&key.StartsWith(TowerAirspacePolicy.Prefix,StringComparison.Ordinal);var site=Find(TowerAirspacePolicy.BaseName(key));return site!=null&&site.Friendly?new TowerController{Site=site,Approach=approach}:null;}
 }
 internal sealed class TowerControlSession {
  internal TowerController Current;
  internal string PreviousKey;
  internal float ChangedAt;
  string _pending;float _pendingSince;int _mission,_faction,_aircraft;bool _begun;
  internal void Reset(){Current=null;PreviousKey=_pending=null;ChangedAt=_pendingSince=0;_begun=false;}
  internal void Observe(TowerAirspaceLayout layout,Snapshot world,bool transmitting){
   if(world==null||!world.InMission||!world.Player.Valid||world.Player.Destroyed||world.Player.Ejected||!TowerAirspacePolicy.Valid(world.Player.Position)){Reset();return;}
   if(!_begun||_mission!=world.MissionInstanceId||_faction!=world.LocalFactionInstanceId||_aircraft!=world.Player.AircraftInstanceId||world.Time<ChangedAt){Reset();_begun=true;_mission=world.MissionInstanceId;_faction=world.LocalFactionInstanceId;_aircraft=world.Player.AircraftInstanceId;}
   var next=layout.At(world.Player.Position);var current=Current==null?null:layout.ByKey(Current.Key);
   // Use the local field for a grounded aircraft at overlapping friendly sites.
   // Never turn a hostile or disabled tower into a working controller.
   if(next!=null&&world.Player.Grounded&&TowerDepartureContext.GroundStation(world,out var home)&&
      !home.IsCarrier&&next.Site.Id!=home.InstanceId){
    var local=layout.ByKey(home.Name);
    if(local!=null&&local.Site.Id==home.InstanceId)next=local;
   }
   if(current!=null&&next!=null&&current.Key!=next.Key&&!world.Player.Grounded){
    float currentDistance=GPos.Distance2D(current.Site.Position,world.Player.Position);
    if(!current.Approach&&next.Approach&&next.Site.Name==current.Site.Parent&&currentDistance<current.Site.LocalRadius+TowerAirspacePolicy.LocalExitBuffer)next=current;
    else if(current.Approach&&next.Approach&&currentDistance-GPos.Distance2D(next.Site.Position,world.Player.Position)<TowerAirspacePolicy.BorderBuffer)next=current;
   }
   if(current?.Key==next?.Key){Current=next;_pending=null;return;}
   if(transmitting&&current!=null){Current=current;return;}
   bool immediate=!_begun||current==null||next==null||world.Player.Grounded;
   string candidate=next?.Key??"";
   if(!immediate){if(_pending!=candidate){_pending=candidate;_pendingSince=world.Time;Current=current;return;}if(world.Time-_pendingSince<2){Current=current;return;}}
   PreviousKey=Current?.Key;Current=next;ChangedAt=world.Time;_pending=null;
  }
  internal bool CanHear(string key,RadioEventType type,float now)=>string.Equals(Current?.Key,key,StringComparison.OrdinalIgnoreCase)||
   type==RadioEventType.TowerSectorHandoff&&now>=ChangedAt&&now-ChangedAt<=TowerAirspacePolicy.HandoffGrace&&string.Equals(PreviousKey,key,StringComparison.OrdinalIgnoreCase);
 }
}
