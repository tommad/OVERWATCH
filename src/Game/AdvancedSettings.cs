using BepInEx.Configuration;

namespace Overwatch.Game
{
    internal sealed partial class RadioSettingsModel
    {
        internal static readonly string[] Sections = {
            "Flight", "Combat", "Ground support", "Audio", "Reception", "HUD", "Voice & co-op", "System"
        };

        internal void ResetSection(string section)
        {
            foreach (var item in Items)
                if (item.Group == "Advanced/" + section) item.Draft = item.Entry.DefaultValue;
        }

        // Only expose settings with a useful in-game editor. Asset identifiers,
        // file paths, identity and onboarding state stay out of the draft.
        void AddAdvanced(Config c)
        {
            string section = Sections[0];
            void Setting(string label, ConfigEntryBase entry, string help = "", float min = 0, float max = 1)
            {
                if (entry.Description.AcceptableValues is AcceptableValueRange<float> range)
                {
                    min = range.MinValue; max = range.MaxValue;
                }
                Add("Advanced/" + section, label, entry, help, min, max);
            }

            Setting("Takeoff calls", c.TakeoffCalls, "Keep on for automatic line-up, departure and handoff calls.");
            Setting("Approach calls", c.ApproachCalls);
            Setting("Landing calls", c.LandingCalls, "Keep on for automatic approach and landing updates.");
            Setting("Procedural Tower", c.ProceduralTower, "Enables runway, deck and pad procedures at supported stations.");
            Setting("Return-to-base calls", c.RtbCalls);
            Setting("New contacts", c.NewContactCalls);
            Setting("Only critical contacts", c.CriticalContactsOnly);
            Setting("Contact cooldown (s)", c.ContactInfoCooldownSeconds);
            Setting("Picture updates", c.PictureUpdateCalls);
            Setting("Picture interval (s)", c.PictureIntervalSeconds);
            Setting("Vectors to target", c.VectorToTargetCalls);
            Setting("Vector interval (s)", c.VectorIntervalSeconds);

            section = Sections[1];
            Setting("Splash confirmations", c.SplashCalls, "Group confirmed kills by track number on Command.");
            Setting("Missile warnings", c.MissileWarnings);
            Setting("Radio missile alerts", c.RadioMissileAlerts, "May overlap the aircraft's own warning system.");
            Setting("Weapon calls", c.PlayerWeaponCalls);
            Setting("Defensive calls", c.PlayerDefensiveCalls);
            Setting("Ejection calls", c.PlayerEjectionCalls);
            Setting("Pilot acknowledgements", c.PlayerAcknowledgements);
            Setting("In-game communications", c.InGameComms);
            Setting("Strike opportunities", c.StrikeOpportunities);
            Setting("Recorded CAS briefings", c.RecordedCasBriefings);
            Setting("CAS track markers", c.CasTrackMarkers);

            section = Sections[2];
            Setting("Urgent support only", c.UrgentGroundSupportOnly);
            Setting("Check on lost groups", c.LostGroupContactChecks);
            Setting("Status check interval (s)", c.StatusCheckCooldownSeconds, "", 30, 900);
            Setting("Regroup distance (m)", c.StatusRegroupRangeM, "", 0, 20000);
            Setting("Highlight support on map", c.GroundSupportMapHighlight);
            Setting("Marker radius (m)", c.GroundSupportMarkerRadiusM);
            Setting("Grouping radius (m)", c.GroundSupportGroupRadiusM);
            Setting("Repeat interval (s)", c.GroundSupportRepeatSeconds);

            section = Sections[3];
            Setting("Cinematic radio", c.CinematicRadioEnabled);
            Setting("Radio character", c.RadioCharacter);
            Setting("Distortion", c.RadioDistortion);
            Setting("Breakup", c.RadioBreakup);
            Setting("Squelch", c.RadioSquelchEnabled);
            Setting("Noise level", c.NoiseLevel);
            Setting("Recorded radio effect", c.RecordedRadioStrength);
            Setting("Ground combat ambience", c.GroundCombatAmbience);
            Setting("Combat ambience boost", c.GroundCombatAmbienceBoost);
            Setting("Receive volume during PTT", c.PushToTalkReceiveVolume);
            Setting("Start cue", c.RadioCueAtStart);
            Setting("End cue", c.RadioCueAtEnd);
            Setting("AWACS cue", c.AwacsCue);
            Setting("Ground cue", c.GroundCue);
            Setting("Tower cue", c.TowerCue);
            Setting("Speech hesitations", c.OccasionalHesitations);
            Setting("Single radio channel", c.SingleRadioChannel, "Used when separate radio nets are off.");
            Setting("Maximum overlapping calls", c.MaxConcurrentTransmissions, "Single channel mode overrides this limit.");
            Setting("Gap between calls (s)", c.RadioCallGap);

            section = Sections[4];
            Setting("Selectable radio nets", c.RadioNetsEnabled);
            Setting("Radar relay range (km)", c.RadioRelayRangeKm, "", 1, 500);
            Setting("Airborne relay range (km)", c.RadioAirRelayRangeKm, "", 1, 500);
            Setting("Naval relay range (km)", c.RadioNavalRelayRangeKm, "", 1, 500);
            Setting("Tower relay range (km)", c.RadioAirfieldRelayRangeKm, "", 1, 500);
            Setting("Command post range (km)", c.RadioCommandPostRelayRangeKm, "", 1, 500);

            section = Sections[5];
            Setting("Mission map zone", c.MissionMapZone);
            Setting("Vertical HUD offset", c.RadioHudOffsetY);
            Setting("Panel horizontal position", c.RadioPanelX);
            Setting("Panel vertical position", c.RadioPanelY);
            Setting("Hide HUD objectives", c.HideObjectiveHudMarkers);
            Setting("Hide HUD airbases", c.HideAirbaseHudMarkers);
            Setting("Hide map objectives", c.HideMapObjectiveMarkers);

            section = Sections[6];
            Setting("Require formal radio calls", c.VoiceRequireProperCalls, "Require the station, callsign and request.");
            Setting("Request-driven radio", c.VoiceRequestDriven, "Wait for the pilot to request routine radio services.");
            Setting("Maximum command length (s)", c.VoiceMaxCommandSeconds);
            Setting("Multiplayer synchronization", c.MultiplayerSync, "Keep enabled for host-managed radio and shared missions.");
            Setting("Multiplayer player voice", c.MultiplayerVoice, "Allow microphone transmissions to teammates.");
            Setting("Experimental client radio", c.MultiplayerClientRadio, "Local radio only. This cannot synchronize a mission with the host.");
            Setting("Speech worker auto-start", c.AutoStartSidecar, "Turning this off can disable voice commands.");
            Setting("Speech service status", c.SidecarStatusDisplay);

            section = Sections[7];
            Setting("Enable OVERWATCH", c.Enabled, "Master switch for radio features.");
            Setting("Poll interval (s)", c.PollIntervalSeconds);
            Setting("Recorded radio", c.RecordedRadioEnabled, "Turning this off can silence controller replies.");
            Setting("Assigned voice pool", c.VoicePoolEnabled, "Turning this off can disable the assigned cast.");
            Setting("Command voice fallback", c.CommandRadioVoiceEnabled, "Uses installed recordings when the assigned voice pool is off.");
            Setting("Radio input diagnostics", c.RadioInputDiagnostics);
            Setting("Log voice transcripts", c.LogVoiceTranscripts, "Records recognized words in local logs. Leave off for normal play.");
        }
    }
}
