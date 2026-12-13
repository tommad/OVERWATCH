using System;
using System.Collections.Generic;

namespace RadioChatter.Game {
    // Text and navigation only. Reading a lesson cannot tune the radio, transmit,
    // allocate a callsign, save settings or advance a live mission.
    internal sealed class RadioTutorialContext {
        internal string Callsign="Falcon 1-1", Tower="Maris Tower";
        internal readonly Dictionary<string,string> Bindings=new Dictionary<string,string>();
        internal string Binding(string key) {
            return Bindings.TryGetValue(key,out var value)&&!string.IsNullOrWhiteSpace(value)&&value!="None"?value:"Not bound";
        }
    }
    internal sealed class RadioTutorialBlock {
        internal readonly string Heading,Text;internal readonly bool Example;
        internal RadioTutorialBlock(string heading,string text,bool example=false){Heading=heading;Text=text;Example=example;}
    }
    internal sealed class RadioTutorialLesson {
        internal readonly string Id,ShortTitle,Title,Summary;
        internal readonly RadioTutorialBlock[] Blocks;
        internal RadioTutorialLesson(string id,string shortTitle,string title,string summary,params RadioTutorialBlock[] blocks){Id=id;ShortTitle=shortTitle;Title=title;Summary=summary;Blocks=blocks;}
    }
    internal sealed class RadioTutorialNavigation {
        internal int Index {get;private set;}
        internal void Select(int index,int count){Index=count<=0?0:Math.Max(0,Math.Min(count-1,index));}
        internal void Move(int direction,int count){Select(Index+direction,count);}
        internal bool HasPrevious=>Index>0;
        internal bool HasNext(int count)=>Index+1<count;
    }
    internal static class RadioTutorial {
        internal const string MapTasksId = "map-tasks";
        internal static RadioTutorialLesson[] Lessons(RadioTutorialContext context) {
            var c=context??new RadioTutorialContext();
            string pilot=string.IsNullOrWhiteSpace(c.Callsign)?"Falcon 1-1":c.Callsign;
            string tower=string.IsNullOrWhiteSpace(c.Tower)?"Maris Tower":c.Tower;
            return new[]{
                new RadioTutorialLesson("setup","Setup","Before your first flight",
                    "Follow this guide at your own pace. Read a lesson, return to the cockpit and try it. Next only turns the page; examples do not transmit.",
                    new RadioTutorialBlock("1. Check readiness","The services display separates recorded audio, speech recognition and microphone status. Wait for recognition to show READY before using voice commands. LOADING and WARMING UP mean it is preparing; FAILED or NOT RESPONDING need attention."),
                    new RadioTutorialBlock("2. Select your microphone","Open Voice & controls, select the input you actually use, then select Apply. Hold your selected-channel push-to-talk button while speaking, and release it when finished. The microphone becomes verified after a successful transcription, not just because a device exists."),
                    new RadioTutorialBlock("3. Find your radio","The radio panel appears inside an aircraft cockpit. HUD controls adjust its display and captions. Headset radio surface is available for NOVR; verify its position and readability in your own headset."),
                    new RadioTutorialBlock("Your saved transmit controls","Selected-channel PTT: "+c.Binding("ptt")+"\nAir-to-Air PTT: "+c.Binding("airPtt")+"\nBindings in this guide are your applied settings. Apply any edits before using them.")),
                new RadioTutorialLesson("radios","Radios","Tune one channel; monitor the others",
                    "Selected means the channel you normally transmit on. Monitoring lets you keep listening after retuning.",
                    new RadioTutorialBlock("Channel controls","Channel up: "+c.Binding("channelUp")+"\nChannel down: "+c.Binding("channelDown")+"\nMonitor selected channel: "+c.Binding("monitor")+"\nCommand priority: "+c.Binding("priority")+"\nTo keep listening to a net, select it, enable its monitor, then switch away. Toggle its monitor again to stop listening."),
                    new RadioTutorialBlock("Who uses which net?","COMMAND: Overwatch, help requests and Command announcements.\nTACTICAL: routine ground/naval contacts and fighting.\nAIR-TO-AIR: aircraft chatter and player coordination.\nTOWER: your local Tower, Approach or Carrier Control."),
                    new RadioTutorialBlock("Priority is an extra monitor","Command priority carries priority broadcasts while you are tuned elsewhere. It does not replace tuning or monitoring the full Command net when you want ordinary help requests. Your selected traffic lowers monitored audio while it speaks; monitored audio returns when it finishes."),
                    new RadioTutorialBlock("Transmit deliberately","Selected-channel PTT uses the selected net. Air-to-Air PTT goes directly to Air-to-Air. Address the intended station and give your own callsign when requesting a controller response.")),
                new RadioTutorialLesson("departure","Departure","Get your callsign and depart",
                    "Use Tower near your departure field. A callsign is assigned to the player and retained across respawns in the same session.",
                    new RadioTutorialBlock("First assignment only",tower+", unassigned aircraft on the apron. Requesting departure clearance and callsign.",true),
                    new RadioTutorialBlock("Listen before moving","Tower gives your callsign and the available departure instructions. Use that assigned callsign on later calls. In co-op the host keeps each player's callsign unique; request it once, not on every respawn. If you already have a delivered callsign, skip the assignment request."),
                    new RadioTutorialBlock("When ready for departure",tower+", "+pilot+", ready for departure.",true),
                    new RadioTutorialBlock("Read back the actual clearance","Repeat the runway and clearance Tower gave you, followed by your callsign. For example only: \"Cleared for takeoff, runway two-four, "+pilot+".\" Use your actual runway. Hold-short instructions are not takeoff clearance; wait if traffic has priority.")),
                new RadioTutorialLesson("checkin","Check-in","Check in with Overwatch",
                    "After takeoff, follow the yellow handoff prompt. Tower and Approach share the Tower channel; Overwatch uses Command.",
                    new RadioTutorialBlock("Retune to Command","After Tower hands you over, select Command. Yellow instructions and readback prompts are separate from spoken-radio captions. Read the prompt intended for your aircraft, rather than another pilot's transmission."),
                    new RadioTutorialBlock("A basic check-in","Overwatch, "+pilot+", checking in. On station and available for tasking.",true),
                    new RadioTutorialBlock("Ask for work","Overwatch, "+pilot+", request close air support tasking.",true),
                    new RadioTutorialBlock("Listen to the response","Overwatch can brief a suitable task or say none is available. Use the TASK page beside the tactical map to review help calls and observed targets. A check-in does not automatically accept a specific crew's help request.")),
                new RadioTutorialLesson("assists","Assists","Accept a named help call",
                    "Use the crew actually requesting help. Hunter three below is an example, not a guaranteed mission target.",
                    new RadioTutorialBlock("Accept the named crew","Overwatch, "+pilot+", inbound to assist Hunter three.",true),
                    new RadioTutorialBlock("Wait for the handoff","Listen for Overwatch's support handoff and the crew's threat/location report. Review the task on the map and HUD before attacking. If a crew has been lost or the threat is no longer actionable, the request may be unavailable."),
                    new RadioTutorialBlock("Find help calls on the map","See the Map Tasks lesson to find and accept a live call from the tactical map."),
                    new RadioTutorialBlock("Counter-battery and resupply","Counter-battery uses a suspected launcher area, marked with a red search circle after acceptance. Search for the launchers; a precise target may not yet be known. Naval resupply requires delivering supplies, not just reaching the ship. Follow the active task instructions."),
                    new RadioTutorialBlock("Cancel if you cannot continue","Overwatch, "+pilot+", cancel my current task.",true)),
                new RadioTutorialLesson(MapTasksId,"Map Tasks","Find and manage tasks on the map",
                    "Open the tactical map during a mission and select TASK on the right. This is Overwatch’s list of help calls and available tasking.",
                    new RadioTutorialBlock("Choose a call","Assists appear first and are highlighted. HELP shows requests from friendly crews, TASKS shows other opportunities, and ASSIGNED shows assignments. Select a row to see its details."),
                    new RadioTutorialBlock("Locate the requester","LOCATE centers the map on the task. For a friendly help call, it briefly highlights the requesting unit with a blue circle. Use the briefing to identify the threat before engaging."),
                    new RadioTutorialBlock("Accept or cancel","ACCEPT requests the assignment. In co-op, wait for the board to show YOUR TASK. Use BRIEF to request the briefing again or CANCEL TASK to release it. Task requests and briefings use Command.")),
                new RadioTutorialLesson("recovery","Recovery","Return, approach and emergencies",
                    "Tell Overwatch why you are returning, then work with the local controller for the arrival.",
                    new RadioTutorialBlock("Returning to rearm","Overwatch, "+pilot+", returning to base for rearm.",true),
                    new RadioTutorialBlock("Follow the local controller","Overwatch can identify a suitable friendly airfield. Select Tower and use the controller named on the radio panel; Approach handles the outer arrival and hands you to Tower. Request landing, follow sequencing instructions and read back the clearance you receive. A go-around means discontinue the landing and make another approach."),
                    new RadioTutorialBlock("When cleared and ready to call",tower+", "+pilot+", inbound for landing.",true),
                    new RadioTutorialBlock("Declare an emergency","Overwatch, "+pilot+", Mayday, Mayday, Mayday. Aircraft damaged. Request nearest friendly airfield.",true),
                    new RadioTutorialBlock("Emergency handling","Overwatch's Mayday routing uses usable friendly airfields. Follow its vectors, then contact the local controller. State the emergency to Tower so it can handle your arrival accordingly. After landing and leaving the runway, report runway vacated.")),
                new RadioTutorialLesson("digital","No mic","Use the digital radio menu",
                    "The small radial menu uses digital buttons. It does not need a microphone, mouse pointer or analog wheel.",
                    new RadioTutorialBlock("Your saved menu controls","Tap open/close: "+c.Binding("menuOpen")+"\nPrevious / next: "+c.Binding("menuPrevious")+" / "+c.Binding("menuNext")+"\nUp / down: "+c.Binding("menuUp")+" / "+c.Binding("menuDown")+"\nConfirm: "+c.Binding("menuConfirm")+"\nBack / cancel: "+c.Binding("menuCancel")),
                    new RadioTutorialBlock("Choose, then confirm","Select the appropriate radio channel first. Tap the menu key, move the highlight with the digital controls, then confirm. Opening the menu or releasing a button does not send a request. Cancel goes back or closes it."),
                    new RadioTutorialBlock("Start with the essentials","The menu offers check-in, repeat last, assist acceptance/decline and basic requests to the current tower when available. Disabled choices explain what is missing. These actions use the same command validation as voice; the menu cannot bypass a closed task or runway restriction."),
                    new RadioTutorialBlock("Keyboard or HOTAS","Rebind the menu controls in Voice & controls and select Apply. Use distinct buttons so opening, selecting and confirming cannot happen together. If a control above says Not bound, assign it first.")),
                new RadioTutorialLesson("coop","Co-op & help","Multiplayer and quick troubleshooting",
                    "Match the mod and recordings first, then check radio tuning and local service readiness.",
                    new RadioTutorialBlock("Before a co-op flight","Use matching OVERWATCH builds and the complete recording bank. The host coordinates identities and shared tasks. Each player keeps their own assigned callsign across respawns in the session; do not use another player's callsign. Local recognition model settings can differ, but response speed and recognition accuracy may differ too."),
                    new RadioTutorialBlock("Hear each other","For a first voice test, both select Air-to-Air and hold the Air-to-Air PTT button while speaking. Tower voice is local to the tuned station, so both players must be on the same station to hear it. Keep the button held through the end of your sentence, then release normally."),
                    new RadioTutorialBlock("No controller reply?","Check the microphone input, recognition readiness, recognized words, selected channel, station and your callsign. Finish one request and let processing complete before retrying. Repeat last asks the controller for its previous message. The digital menu is useful for checking whether the same action is available without speech."),
                    new RadioTutorialBlock("Missing HUD or very busy radio?","Enter an aircraft cockpit and check Show radio panel under HUD. For NOVR, check Headset radio surface. Reduced radio congestion under Gameplay reduces routine chatter. If stuttering appears during VOICE processing, note it in the playtest report; service readiness alone does not verify frame rate."),
                    new RadioTutorialBlock("A short first test","Get a callsign, obtain departure clearance, check in on Command, accept one named assist, then return and land. In co-op add two-way Air-to-Air voice and a reconnect. Report the callsign, what you said and what happened when something fails."))
            };
        }
    }
}
