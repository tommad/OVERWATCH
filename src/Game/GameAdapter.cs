using System;
using RadioChatter.Comms;
using UnityEngine;

namespace RadioChatter.Game
{
    internal sealed partial class GameAdapter : IGameAdapter
    {
        private static global::Aircraft _gearOwner;
        private static global::LandingGear[] _playerGear;
        private static readonly System.Reflection.FieldInfo GearContactField=typeof(global::LandingGear).GetField("contactCollider",System.Reflection.BindingFlags.Instance|System.Reflection.BindingFlags.Public|System.Reflection.BindingFlags.NonPublic);
        private static readonly System.Reflection.FieldInfo GearCompressionField=typeof(global::LandingGear).GetField("compressionForce",System.Reflection.BindingFlags.Instance|System.Reflection.BindingFlags.Public|System.Reflection.BindingFlags.NonPublic);
        internal static bool WheelSupportEvidence(bool gearDown,bool active,bool contact,float force)=>gearDown&&active&&contact&&force>0&&!float.IsNaN(force)&&!float.IsInfinity(force);
        internal static bool HasWeightOnWheels(global::Aircraft aircraft){
            if(aircraft==null||!aircraft.gearDeployed||GearContactField==null||GearCompressionField==null)return false;
            try{
                if(_gearOwner!=aircraft||_playerGear==null){_gearOwner=aircraft;_playerGear=aircraft.GetComponentsInChildren<global::LandingGear>(true);}
                foreach(var gear in _playerGear)if(gear!=null&&gear.GetComponentInParent<global::Aircraft>()==aircraft&&WheelSupportEvidence(aircraft.gearDeployed,gear.isActiveAndEnabled,(GearContactField.GetValue(gear) as UnityEngine.Collider)!=null,(float)GearCompressionField.GetValue(gear)))return true;
            }catch(System.Exception){return false;}
            return false;
        }
        private static readonly System.Reflection.FieldInfo RunwayDirectionField=typeof(global::Airbase.Runway).GetField("CurrentlyOperatingReversed",System.Reflection.BindingFlags.Instance|System.Reflection.BindingFlags.Public|System.Reflection.BindingFlags.NonPublic);
        private static readonly System.Collections.Generic.Dictionary<global::UnitDefinition,int> AircraftKinds=new System.Collections.Generic.Dictionary<global::UnitDefinition,int>();
        internal static bool HasRadarPayload(global::Aircraft aircraft)
        {
            // Inspect the actual fitted loadout, not the definition's available options,
            // the nose radar, or whether the pilot currently has radar switched on.
            var mounts=aircraft==null?null:aircraft.loadout?.weapons;
            if(mounts==null)return false;
            foreach(var mount in mounts)if(mount!=null&&mount.radar)return true;
            return false;
        }
        private static int AircraftKind(global::Aircraft a)
        {
            if(a==null||a.definition==null)return 0;
            if(AircraftKinds.TryGetValue(a.definition,out int kind))return kind;
            kind=((a.GetComponentInChildren<global::SwashRotor>(true)!=null||a.GetComponentInChildren<global::SoftBodyRotor>(true)!=null)?1:0)|(a.GetComponentInChildren<global::CargoDeploymentSystem>(true)!=null?2:0);
            AircraftKinds[a.definition]=kind;return kind;
        }
        public bool TryBuildSnapshot(Snapshot snapshot)
        {
            snapshot.Clear();

            snapshot.Mode = ReadMode();
            snapshot.InMission = global::MissionManager.IsRunning &&
                                 MultiplayerRadioPolicy.MissionMode(snapshot.Mode);
            snapshot.Time = ReadMissionTime();
            snapshot.MissionInstanceId=global::MissionManager.i==null?0:global::MissionManager.i.GetInstanceID();
            NativeTowerIncidents.Begin(snapshot.InMission,snapshot.Time);
            NativeAirfieldRadioRelays.Begin(snapshot.InMission,snapshot.Time);
            snapshot.Units = global::PlayerSettings.unitSystem == global::PlayerSettings.UnitSystem.Imperial
                ? UnitsSystem.Imperial
                : UnitsSystem.Metric;

            if (!snapshot.InMission)
                return true;

            NativeTowerIncidents.Collect(snapshot.Time);
            global::FactionHQ localHq;
            global::GameManager.GetLocalHQ(out localHq);
            snapshot.LocalFactionInstanceId=localHq==null?0:localHq.GetInstanceID();
            StrategicDefenseTelemetry.Fill(snapshot,localHq);
            global::Aircraft aircraft;
            if (!global::GameManager.GetLocalAircraft(out aircraft) || aircraft == null)
            {FillUnits(snapshot,localHq);return true;}

            FillPlayer(snapshot, aircraft);
            FillFriendlyAirbases(snapshot, localHq,aircraft);
            FillRadioLocations(snapshot);
            LocationInventoryExport.Tick(snapshot);
            FillUnits(snapshot, localHq);
            NativeAirfieldRadioRelays.Collect(snapshot,localHq);
            foreach(var u in snapshot.UnitLifecycles)if(u.IsAircraft)snapshot.RadioRelays.Add(new RadioRelayInfo{Id=u.Id,Name=u.NativeName??u.ModelName,Position=u.Position,HeightM=Math.Max(50,u.Position.y),Friendly=u.IsFriendly,Operational=u.HasRadarPayload&&!u.Disabled&&!u.Grounded,Airborne=true});
            foreach(var u in snapshot.UnitLifecycles)if(RadioRelayPolicy.Naval(u))snapshot.RadioRelays.Add(new RadioRelayInfo{Id=u.Id,Name=u.NativeName??u.ModelName,Position=u.Position,HeightM=25,Friendly=u.IsFriendly,Operational=!u.Disabled,Naval=true});
            FillContacts(snapshot, localHq);
            FillRadarEmitters(snapshot, localHq);
            FillSelectedTarget(snapshot, aircraft);
            FillMissileThreats(snapshot, aircraft);
            FillObjectives(snapshot, localHq, aircraft);

            return true;
        }

        private static void FillObjectives(Snapshot snapshot, global::FactionHQ hq, global::Aircraft aircraft)
        {
            try
            {
                System.Collections.Generic.List<global::NuclearOption.SavedMission.Objective> objectives;
                if (!global::MissionPosition.TryGetActiveObjectives(hq, out objectives) || objectives == null)
                    return;

                global::GlobalPosition playerPos = global::GlobalPositionExtensions.GlobalPosition(aircraft);
                for (int i = 0; i < objectives.Count; i++)
                {
                    global::NuclearOption.SavedMission.Objective objective = objectives[i];
                    if (objective == null || objective.SavedObjective.Hidden)
                        continue;

                    string name = objective.SavedObjective.DisplayName;
                    if (string.IsNullOrEmpty(name))
                        continue;

                    ObjectiveInfo info = new ObjectiveInfo { Name = name, DistanceM = float.MaxValue };
                    global::MissionPosition.PositionResult result;
                    if (global::MissionPosition.DistanceTo(objective, playerPos, out result))
                    {
                        info.HasPosition = true;
                        info.Position = ToGPos(result.Position);
                        info.DistanceM = result.Distance;
                    }

                    snapshot.Objectives.Add(info);
                }
            }
            catch
            {
                snapshot.Objectives.Clear();
            }
        }

        internal static uint PersistentId(global::Unit unit)
        {
            if (unit == null)
                return 0;

            uint id = unit.persistentID.Id;
            return MultiplayerRadioPolicy.UnitId(global::GameManager.gameState==global::GameState.Multiplayer,id,unit.GetInstanceID());
        }

        internal static string DisplayName(global::Unit unit)
        {
            if (unit == null)
                return "unknown";

            if (unit.definition != null && !string.IsNullOrEmpty(unit.definition.unitName))
                return unit.definition.unitName;

            if (!string.IsNullOrEmpty(unit.unitName))
                return unit.unitName;

            return unit.name;
        }

        internal static string RadioName(global::Unit unit)
        {
            if (unit != null) { string assigned = FriendlyTacticalRegistry.Current.AirCallsign(PersistentId(unit)); if (assigned != null) return assigned; }
            if (unit != null && !string.IsNullOrWhiteSpace(unit.unitName))
                return unit.unitName;

            return DisplayName(unit);
        }

        internal static string BogeyName(global::Unit unit)
        {
            if (unit != null && unit.definition != null && !string.IsNullOrEmpty(unit.definition.bogeyName))
                return unit.definition.bogeyName;

            return DisplayName(unit);
        }

        internal static GPos PositionOf(global::Unit unit)
        {
            return ToGPos(global::GlobalPositionExtensions.GlobalPosition(unit));
        }

        internal static float HeadingOf(Transform transform)
        {
            return transform != null ? NormalizeHeading(transform.eulerAngles.y) : 0f;
        }

        internal static MissileThreat ThreatFromMissile(global::Aircraft aircraft, global::Missile missile)
        {
            GPos playerPos = PositionOf(aircraft);
            GPos missilePos = PositionOf(missile);

            return new MissileThreat
            {
                Id = PersistentId(missile),
                Position = missilePos,
                BearingFromPlayerDeg = GPos.Bearing(playerPos, missilePos),
                DistanceM = GPos.Distance(playerPos, missilePos)
            };
        }

        private static void FillPlayer(Snapshot snapshot, global::Aircraft aircraft)
        {
            GPos pos = PositionOf(aircraft);
            Rigidbody rb = null;
            try { rb = aircraft.rb; } catch { }

            bool landed = false;
            try { landed = aircraft.IsLanded(); } catch { }

            bool destroyed = false;
            try { destroyed = aircraft.disabled || aircraft.unitState == global::Unit.UnitState.Destroyed; } catch { }

            snapshot.Player = new PlayerState
            {
                Valid = true,
                AircraftInstanceId = aircraft.GetInstanceID(),
                AircraftName = aircraft.definition != null && !string.IsNullOrEmpty(aircraft.definition.unitName)
                    ? aircraft.definition.unitName
                    : DisplayName(aircraft),
                Position = pos,
                Velocity = rb != null ? rb.velocity : Vector3.zero,
                HeadingDeg = HeadingOf(aircraft.transform),
                SpeedMs = aircraft.speed,
                AltitudeMslM = pos.y,
                AltitudeAglM = aircraft.radarAlt,
                GearDown = aircraft.gearDeployed,
                Grounded = landed || HasWeightOnWheels(aircraft) || (aircraft.gearDeployed && aircraft.radarAlt < 2f && aircraft.speed < 45f),
                FuelFraction = SafeFuelLevel(aircraft),
                Ejected = aircraft.HasEjected(),
                Destroyed = destroyed,
                VerticalOperationsSupported=aircraft.GetAircraftParameters()!=null&&aircraft.GetAircraftParameters().verticalLanding,
                RunwayProceduresSupported=aircraft.GetAircraftParameters()!=null&&!aircraft.GetAircraftParameters().verticalLanding
            };
        }

        private static void FillFriendlyAirbases(Snapshot snapshot, global::FactionHQ localHq,global::Aircraft playerAircraft)
        {
            if (localHq == null)
                return;

            var trafficAircraft=new System.Collections.Generic.List<global::Aircraft>();
            if(global::UnitRegistry.allUnits!=null)foreach(var unit in global::UnitRegistry.allUnits)if(unit is global::Aircraft traffic&&traffic!=playerAircraft&&!traffic.disabled)trafficAircraft.Add(traffic);

            foreach (global::Airbase airbase in localHq.GetAirbases())
            {
                if (airbase == null || airbase.disabled || airbase.CurrentHQ != localHq)
                    continue;

                float runwayHeading = float.NaN;
                string runwayName = null;
                bool hasSkiJump = false;
                bool hasArrestor = false;
                var runwayInfos=new System.Collections.Generic.List<RunwayInfo>();
                bool assigned=NativeTowerTelemetry.TryAssigned(airbase,playerAircraft,out var usage,out bool nativeLanding,out bool nativeReady);

                if (airbase.runways != null)
                {
                    for (int i = 0; i < airbase.runways.Length; i++)
                    {
                        global::Airbase.Runway runway = airbase.runways[i];
                        if (runway == null)
                            continue;

                        hasSkiJump |= runway.SkiJump;
                        hasArrestor |= runway.Arrestor;

                        if(runway.Start!=null&&runway.End!=null&&RunwayDirectionField!=null)
                        {
                            bool nativeAssigned=assigned&&usage.Runway==runway;
                            bool reversed=nativeAssigned?usage.Reverse:(bool)RunwayDirectionField.GetValue(runway);
                            Vector3 dir = runway.GetDirection(reversed);
                            bool known=false,conflict=false,onRunway=false,onFinal=false;
                            try{
                                conflict=runway.OtherAircraftUsingRunway(playerAircraft)||runway.CrossingRunwaysInUse();
                                onRunway=runway.AircraftOnRunway(playerAircraft);
                                onFinal=runway.AircraftOnApproach(playerAircraft,5556,true)&&Vector3.Dot(playerAircraft.transform.forward,dir)>.866f;
                                // Include aircraft physically occupying the strip even if they are not queued.
                                if(!conflict)foreach(var traffic in trafficAircraft){
                                    if(runway.AircraftOnRunway(traffic)){conflict=true;break;}
                                }
                                known=global::UnitRegistry.allUnits!=null;
                            }catch{known=false;}
                            runwayInfos.Add(new RunwayInfo{
                                Index=i,
                                Name=runway.GetName(reversed),HeadingDeg=NormalizeHeading(Mathf.Atan2(dir.x,dir.z)*Mathf.Rad2Deg),
                                Start=ToGPos(global::GlobalPositionExtensions.GlobalPosition(reversed?runway.End:runway.Start)),
                                End=ToGPos(global::GlobalPositionExtensions.GlobalPosition(reversed?runway.Start:runway.End)),
                                Takeoff=runway.Takeoff&&NativeRunwaySuitable(playerAircraft,runway,false),Landing=runway.Landing&&NativeRunwaySuitable(playerAircraft,runway,true),OperatingReversed=reversed,
                                TrafficKnown=known,TrafficConflict=conflict,PlayerOnRunway=onRunway,PlayerOnFinal=onFinal,
                                NativeAssigned=nativeAssigned,NativeLandingClearance=nativeAssigned&&nativeLanding,NativeDepartureReady=nativeAssigned&&nativeReady});
                        }
                    }
                }

                var pads=new System.Collections.Generic.List<LandingPadInfo>();
                if(airbase.verticalLandingPoints!=null)for(int i=0;i<airbase.verticalLandingPoints.Length;i++){
                    var pad=airbase.verticalLandingPoints[i];if(pad==null||pad.point==null)continue;
                    var info=new LandingPadInfo{Index=i,Position=ToGPos(global::GlobalPositionExtensions.GlobalPosition(pad.point)),RadiusM=Mathf.Max(3,pad.size*.5f)};
                    try{var queue=pad.GetLandingQueue();info.Occupied=pad.IsOccupied(playerAircraft);info.Available=pad.IsAvailable();info.Assigned=queue!=null&&queue.Contains(playerAircraft);info.FirstInQueue=queue!=null&&queue.Count>0&&queue.Peek()==playerAircraft;info.TrafficKnown=global::UnitRegistry.allUnits!=null;}catch{info.TrafficKnown=false;}
                    pads.Add(info);
                }
                var runways=runwayInfos.ToArray();int chosen=TowerRunwaySelection.Select(runways,snapshot.Player);
                if(chosen>=0){runwayHeading=runways[chosen].HeadingDeg;runwayName=runways[chosen].Name;}
                Transform center = airbase.center != null ? airbase.center : airbase.transform;
                snapshot.FriendlyAirbases.Add(new AirbaseInfo
                {
                    InstanceId = airbase.GetInstanceID(),
                    Name = RadioLocation.Name(airbase.SavedAirbase==null?null:airbase.SavedAirbase.DisplayName,airbase.name)??"unnamed airfield",
                    Position = ToGPos(global::GlobalPositionExtensions.GlobalPosition(center)),
                    RadiusM = airbase.GetRadius(),
                    IsCarrier = CarrierCommsPolicy.IsCarrierAirbase(airbase.AttachedAirbase, hasSkiJump, hasArrestor),
                    RunwayHeadingDeg = runwayHeading,
                    RunwayName = runwayName,
                    LandingPads = pads.ToArray(),
                    Runways = runways
                });
            }
        }

        private static void FillRadioLocations(Snapshot snapshot)
        {
            var all=global::MissionManager.GetAllAirbase();if(all==null)return;
            foreach(var pair in all)
            {
                var airbase=pair.Value;if(airbase==null||airbase.AttachedAirbase)continue;
                string name=RadioLocation.Name(airbase.SavedAirbase==null?null:airbase.SavedAirbase.DisplayName,airbase.name);
                if(string.IsNullOrWhiteSpace(name))continue;
                Transform center=airbase.center!=null?airbase.center:airbase.transform;
                snapshot.RadioLocations.Add(new AirbaseInfo{InstanceId=airbase.GetInstanceID(),Name=name,InternalName=pair.Key,
                    Position=ToGPos(global::GlobalPositionExtensions.GlobalPosition(center)),RadiusM=airbase.GetRadius()});
            }
        }
        private static string RelayLocationName(Snapshot snapshot, global::Unit unit)
        {
            string name = unit.unitName ?? DisplayName(unit); float nearest = 5000;
            foreach (var field in snapshot.FriendlyAirbases) {
                float distance = GPos.Distance2D(PositionOf(unit), field.Position);
                if (distance < nearest) { nearest = distance; name = field.Name + " Relay"; }
            }
            return name;
        }
        private static void FillUnits(Snapshot snapshot, global::FactionHQ localHq)
        {
            if (global::UnitRegistry.allUnits == null)
                return;

            foreach (global::Unit unit in global::UnitRegistry.allUnits)
            {
                if (unit == null)
                    continue;

                bool friendly = localHq != null && unit.NetworkHQ == localHq;
                if(unit is global::Building&&unit.definition is global::BuildingDefinition radioDef&&radioDef.buildingType==global::BuildingType.RDR)snapshot.RadioRelays.Add(new RadioRelayInfo{Id=PersistentId(unit),Name=RelayLocationName(snapshot,unit),Position=PositionOf(unit),HeightM=Math.Max(5,radioDef.height),Friendly=friendly,Operational=!unit.disabled&&unit.unitState!=global::Unit.UnitState.Destroyed});
                NavalNativeTelemetry.Observe(unit,snapshot.Time);
                NativeTowerIncidents.ObserveMissile(unit,snapshot.Time);
                global::Aircraft aircraft = unit as global::Aircraft;
                uint id = PersistentId(unit);
                bool cameo = friendly && aircraft != null &&
                    EasterConversation.IsSpecial(FriendlyTacticalRegistry.Current.AirCallsign(id));
                bool cameoAirborne = cameo && aircraft.radarAlt > 8 && !aircraft.IsLanded();
                bool cameoFallingOnFire = cameoAirborne && unit.rb != null && unit.rb.velocity.y < -18 &&
                    HasAircraftFire(aircraft);

                bool hasGoal=NativeMovementGoal.Try(unit,out var movementGoal);
                snapshot.UnitLifecycles.Add(new UnitLifecycleInfo
                {
                    HasMovementGoal=hasGoal,MovementGoal=movementGoal,
                    HasHeading = unit.transform != null,
                    HeadingDeg = unit.transform == null ? 0 : unit.transform.eulerAngles.y,
                    NativeName = unit.unitName, ModelName = DisplayName(unit),
                    TypeCode=unit.definition==null?null:unit.definition.code,
                    DefinitionKey=unit.definition==null?null:unit.definition.jsonKey,
                    LengthM=unit.definition==null?0:unit.definition.length,
                    AntiAir=unit.definition==null?0:unit.definition.roleIdentity.antiAir,
                    AntiSurface=unit.definition==null?0:unit.definition.roleIdentity.antiSurface,
                    IsHelicopter=(AircraftKind(aircraft)&1)!=0,
                    IsCargoAircraft=(AircraftKind(aircraft)&2)!=0,
                    HasRadarPayload=HasRadarPayload(aircraft),
                    Velocity = unit.rb == null ? UnityEngine.Vector3.zero : unit.rb.velocity,
                    IsShip = unit is global::Ship, IsBuilding = unit is global::Building,
                    Id = id,
                    DisplayName = RadioName(unit),
                    Position = PositionOf(unit),
                    Disabled = unit.disabled || unit.unitState == global::Unit.UnitState.Destroyed,
                    IsAircraft = aircraft != null,
                    IsGroundVehicle = unit is global::GroundVehicle,
                    IsMissile = unit is global::Missile,
                    IsFriendly = friendly,
                    IsPlayer = MultiplayerRadioPolicy.HumanAircraft(global::GameManager.IsLocalAircraft(unit),WeaponPatchHelpers.HasHumanPilot(aircraft)),
                    Grounded = friendly && aircraft != null && BattlefieldGrounded(aircraft),
                    PilotEjected = cameo && aircraft.HasEjected(),
                    CameoAirborne = cameoAirborne,
                    CameoFallingOnFire = cameoFallingOnFire
                });
            }
            snapshot.HasUnitSnapshot=true;
        }

        private static readonly System.Reflection.FieldInfo FuelTankOnFire =
            HarmonyLib.AccessTools.Field(typeof(global::FuelTank), "onFire");

        private static bool HasAircraftFire(global::Aircraft aircraft)
        {
            var tanks = aircraft.GetFuelTanks();
            if (tanks != null && FuelTankOnFire != null)
                foreach (var tank in tanks)
                    if (tank != null && FuelTankOnFire.GetValue(tank) is bool burning && burning) return true;
            foreach (var part in aircraft.GetComponentsInChildren<global::UnitPart>())
                if (part != null && !part.IsDetached() && NavalNativeTelemetry.HasLiveFire(part)) return true;
            return false;
        }

        private static bool BattlefieldGrounded(global::Aircraft aircraft)
        {
            if (Plugin.Cfg == null || !Plugin.Cfg.BattlefieldChatter.Value)
                return false;

            try
            {
                return aircraft.IsLanded() ||
                       (aircraft.gearDeployed && aircraft.radarAlt < 2f && aircraft.speed < 45f);
            }
            catch
            {
                return false;
            }
        }

        private static void FillContacts(Snapshot snapshot, global::FactionHQ localHq)
        {
            if (localHq == null || localHq.trackingDatabase == null)
                return;

            foreach (var pair in localHq.trackingDatabase)
            {
                global::TrackingInfo tracking = pair.Value;
                if (tracking == null)
                    continue;

                global::Unit unit;
                if (!tracking.TryGetUnit(out unit) || unit == null || unit.disabled)
                    continue;

                if (unit.NetworkHQ == null || unit.NetworkHQ == localHq || global::GameManager.IsLocalAircraft(unit))
                    continue;

                if (unit is global::Missile || !tracking.Observed())
                    continue;

                snapshot.Contacts.Add(ContactFromUnit(unit, PersistentId(unit), ToGPos(tracking.GetPosition()), true, tracking.lastSpottedTime));
            }
        }

        private static void FillRadarEmitters(Snapshot snapshot, global::FactionHQ localHq)
        {
            if (localHq == null || global::UnitRegistry.allUnits == null)
                return;

            foreach (global::Unit unit in global::UnitRegistry.allUnits)
            {
                if (unit == null || unit.disabled || unit.NetworkHQ == null || unit.NetworkHQ == localHq ||
                    unit is global::Aircraft || unit is global::Missile)
                {
                    continue;
                }

                try
                {
                    if (!unit.HasRadarEmission())
                        continue;

                    snapshot.RadarEmitters.Add(new RadarEmitterInfo
                    {
                        Id = PersistentId(unit),
                        DisplayName = RadioName(unit),
                        Position = PositionOf(unit)
                    });
                }
                catch
                {
                    // Individual units may disappear while the registry is being enumerated.
                }
            }
        }

        private static void FillSelectedTarget(Snapshot snapshot, global::Aircraft aircraft)
        {
            if (aircraft.weaponManager == null)
                return;

            var targets = aircraft.weaponManager.GetTargetList();
            if (targets == null || targets.Count == 0)
                return;

            for (int i = targets.Count - 1; i >= 0; i--)
            {
                global::Unit target = targets[i];
                if (target == null || target.disabled)
                    continue;

                snapshot.HasSelectedTarget = true;
                snapshot.SelectedTarget = ContactFromUnit(target, PersistentId(target), PositionOf(target), true, snapshot.Time);
                bool present=false;foreach(var c in snapshot.Contacts)if(c.Id==snapshot.SelectedTarget.Id){present=true;break;}
                if(!present&&target.NetworkHQ!=null&&target.NetworkHQ!=aircraft.NetworkHQ&&!(target is global::Missile))snapshot.Contacts.Add(snapshot.SelectedTarget);
                return;
            }
        }

        private static void FillMissileThreats(Snapshot snapshot, global::Aircraft aircraft)
        {
            global::MissileWarning warning = aircraft.GetMissileWarningSystem();
            if (warning == null || warning.knownMissiles == null)
                return;

            foreach (global::Missile missile in warning.knownMissiles)
            {
                if (missile == null || missile.disabled)
                    continue;

                snapshot.MissileThreats.Add(ThreatFromMissile(aircraft, missile));
            }
        }

        private static ContactInfo ContactFromUnit(
            global::Unit unit,
            uint id,
            GPos position,
            bool observed,
            float lastSpottedTime)
        {
            Rigidbody rb = null;
            try { rb = unit.rb; } catch { }

            return new ContactInfo
            {
                Id = id != 0 ? id : PersistentId(unit),
                DisplayName = DisplayName(unit),
                BogeyName = BogeyName(unit),
                Position = position,
                Velocity = rb != null ? rb.velocity : Vector3.zero,
                HeadingDeg = HeadingOf(unit.transform),
                AltitudeMslM = position.y,
                IsAircraft = unit is global::Aircraft,
                IsMissile = unit is global::Missile,
                IsAirDefense = unit.definition != null && unit.definition.roleIdentity.antiAir > .1f,
                Observed = observed,
                LastSpottedTime = lastSpottedTime
            };
        }

        internal static GPos ToGPos(global::GlobalPosition pos)
        {
            return new GPos(pos.x, pos.y, pos.z);
        }

        private static GameMode ReadMode()
        {
            switch (global::GameManager.gameState)
            {
                case global::GameState.SinglePlayer:
                    return GameMode.SinglePlayerOrHost;

                case global::GameState.Multiplayer:
                    global::NuclearOption.Networking.Player player;
                    bool known=global::GameManager.GetLocalPlayer<global::NuclearOption.Networking.Player>(out player)&&player!=null;
                    return MultiplayerRadioPolicy.MultiplayerMode(known,known&&player.IsHostPlayer);

                case global::GameState.Editor:
                    return GameMode.Editor;

                default:
                    return GameMode.Menu;
            }
        }

        internal static float NativeRadioTime()=>ReadMissionTime();

        internal static float ReadMissionTime()
        {
            try
            {
                return global::MissionManager.i != null ? global::MissionManager.i.MissionTime : Time.timeSinceLevelLoad;
            }
            catch
            {
                return Time.timeSinceLevelLoad;
            }
        }

        private static float SafeFuelLevel(global::Aircraft aircraft)
        {
            try { return Mathf.Clamp01(aircraft.GetFuelLevel()); }
            catch { return 1f; }
        }

        private static float NormalizeHeading(float heading)
        {
            heading %= 360f;
            return heading < 0f ? heading + 360f : heading;
        }
    }
}
