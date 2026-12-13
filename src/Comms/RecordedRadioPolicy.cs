using System.Collections.Generic;
namespace RadioChatter.Comms
{
    internal static class RecordedRadioPolicy
    {
        internal static bool IsCourtesy(string text)
        {
            string normalized=SpeechText.Normalize(text);
            if(SpeechText.IndexOfWord(normalized,"thanks")<0 && !normalized.Contains("thank you"))return false;
            foreach(string word in new[]{"help","missile","fire","hit","negative","unable","not","no","but","however","attack","support","request","bearing","target","convoy","enemy","contact","tank","helicopter"})
                if(SpeechText.IndexOfWord(normalized,word)>=0)return false;
            return normalized.Split(' ').Length<=14;
        }
        internal static string ThreatLead(string description)
        {
            string text=SpeechText.Normalize(description);
            if(text.StartsWith("enemy helicopter ") || text=="enemy helicopter")return "helicopter";
            if(text.StartsWith("enemy aircraft ") || text=="enemy aircraft")return "aircraft";
            return GroundThreatCategory.FromDescription(description);
        }
        internal static string Key(string phrase,IDictionary<string,string> slots)
        {
            switch(phrase)
            {
                case "tower_player_help":case "tower_radio_check_poor":return phrase;
                case "tower_departure_report":case "tower_touchdown_report":case "tower_ground_emergency":case "tower_report_unconfirmed":return phrase;
                case "tower_player_delivery":case "tower_remote_departure":return phrase;
                case "tower_queue_lineup":case "tower_proc_inbound":case "tower_proc_continue":case "tower_proc_land":case "tower_proc_vacate":case "tower_proc_vacated":case "tower_proc_takeoff":case "tower_proc_hold":case "tower_proc_hold_position":case "tower_proc_handoff":case "tower_proc_goaround":return phrase;
                case "tac_moving":case "tac_stationary":case "tac_report_ground":case "tac_report_helicopter":case "tac_report_aircraft":return phrase;
                case "tac_engaging_ground":case "tac_engaging_helicopter":case "tac_engaging_jet":case "tac_contact_front":case "tac_contact_left":case "tac_contact_right":case "tac_contact_rear":case "tac_combat_ground":case "tac_combat_helicopter":case "tac_sighting_ground":case "tac_sighting_helicopter":case "tac_sighting_jet":return phrase;
                case "task_cancelled":return "task_cancelled";
                case "cas_report":
                    return slots!=null&&slots.TryGetValue("counterbattery_key",out string cbKey)&&
                        (cbKey=="counterbattery_cancel"||cbKey=="counterbattery_offer"||cbKey=="counterbattery_search"||cbKey=="counterbattery_fix"||cbKey=="counterbattery_crew_lost")?cbKey=="counterbattery_cancel"?"task_cancelled":cbKey:null;
                case "support_coordination_initial": case "support_coordination_repeat": return phrase;
                case "recorded_support_pack":
                    return slots!=null&&slots.TryGetValue("recorded_pack_key",out string packKey)&&
                        (packKey=="support_pack_indirect"||packKey=="support_pack_armor"||packKey=="support_pack_vehicle"||packKey=="support_pack_helicopter"||packKey=="support_pack_aircraft"||packKey=="support_pack_generic"||packKey=="support_pack_ack")?packKey:null;
                case "radio_check_awacs": case "radio_check_tower": return "radio_check";
                case "say_again_awacs": case "say_again_tower": return "say_again";
                case "tower_readback_incorrect": return "tower_readback_wrong";
                case "awacs_check_in": return "awacs_check_in";
                case "awacs_mission_general": return "awacs_mission_general";
                case "awacs_picture_clean": return "awacs_picture_clean";
                case "awacs_radio_quiet": return "awacs_radio_quiet";
                case "awacs_radio_resumed": return "awacs_radio_resumed";
                case "awacs_winchester": return "awacs_winchester";
                case "awacs_rtb_fuel": return "awacs_rtb_fuel";
                case "awacs_no_objective": return "awacs_no_objective";
                case "tower_airborne": return "tower_airborne";
                case "tower_approach": return "tower_approach";
                case "tower_landed": return "tower_landed";
                case "tower_nothing_to_repeat": return "tower_nothing_to_repeat";
                case "tower_unable": return "tower_unable";
                case "tower_takeoff": return "tower_takeoff";
                case "tower_final": return "tower_final";
                case "post_status_request": return "post_status_request";
                case "post_status_report": return "post_status_report";
                case "post_status_ack": return "post_status_ack";
                case "ground_support_completed": return "support_completed";
                case "ground_support_completed_relief": return "support_completed_relief";
                case "ground_support_kill_reaction": return "support_kill_reaction";
                case "ground_support_declined": return "support_declined";
                case "ground_support_followup_ack": return "support_pack_ack";
                case "ground_support_acknowledged":
                    return slots!=null&&slots.ContainsKey("recorded_ack_ready")?"support_acknowledged":null;
                case "recorded_gordon_hail":
                    if(slots!=null&&slots.TryGetValue("recorded_threat",out string category)&&(category=="ground_armor"||category=="ground_vehicles"))return category+"_gordon_location";
                    return null;
                case "awacs_support_handoff": return "support_handoff";
                case "recorded_helicopter_lead": return "helicopter_help";
                case "recorded_armor_lead": return "armor_help";
                case "recorded_location_hail":
                    if(slots!=null&&slots.TryGetValue("recorded_threat",out string stagedThreat)&&stagedThreat=="armor"&&slots.ContainsKey("recorded_delivery"))return "armor_help_staged_location";
                    if(slots!=null && slots.TryGetValue("recorded_threat",out string threat) && (threat=="armor"||threat=="helicopter"))return threat+"_help_location";
                    return null;
                case "awacs_ground_support_contact_lost":case "awacs_ground_support_inactive":case "awacs_ground_support_standdown":case "awacs_ground_support_lost":
                case "awacs_no_ground_support":case "awacs_ground_support_ambiguous":case "awacs_no_target":case "awacs_nothing_to_repeat":
                case "awacs_unable":case "awacs_mission_sead_clean":case "cas_no_active_brief":return phrase;
                case "battlefield_defensive": return slots!=null&&slots.TryGetValue("missile_confirmed",out string confirmed)&&confirmed=="true"?"air_defensive_missile":"air_defensive";
                case "battlefield_airborne": return "air_airborne";
                case "battlefield_landed": return "air_landed";
                case "lost_contact_status":case "lost_contact_0": case "lost_contact_1": case "lost_contact_2": case "lost_contact_3": return phrase;
                case "battlefield_weapon":
                    if(slots==null||!slots.TryGetValue("call",out string call))return null;
                    switch(SpeechText.Normalize(call))
                    {
                        case "guns":case "guns guns guns":return "air_guns";
                        case "pickle":return "air_pickle";
                        case "rifle":return "air_rifle";
                        case "magnum":return "air_magnum";
                        case "fox one":case "fox 1":return "air_fox_one";
                        case "fox two":case "fox 2":return "air_fox_two";
                        case "fox three":case "fox 3":return "air_fox_three";
                        default:return null;
                    }
                default:return null;
            }
        }
    }
}
