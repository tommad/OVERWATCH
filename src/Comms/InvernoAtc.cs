using System;
using System.Collections.Generic;

namespace Overwatch.Comms {
    // The flight scene owns geometry and faction state. Scenario pads share the
    // closest built-in approach sector but keep an individually tuned controller.
    internal sealed class InvernoAtc {
        internal readonly string Name, Spoken, Voice, Parent, Location;
        internal readonly string[] Aliases;

        InvernoAtc(string name, string spoken, string voice, string parent, string aliases, string location) {
            Name = name;
            Spoken = spoken;
            Location = location;
            Voice = voice;
            Parent = parent ?? name;
            Aliases = aliases.Split(new[]{'|'}, StringSplitOptions.RemoveEmptyEntries);
        }

        internal static readonly InvernoAtc[] All = {
            // Inverno Highlands
            new InvernoAtc("Olis Airbase", "Olis Tower", "atc-04", null, "oh lis", "Olis Airbase"),
            new InvernoAtc("Larix Airbase", "Larix Tower", "atc-03", null, "laricks", "Larix Airbase"),
            new InvernoAtc("Bayer Airbase", "Bayer Tower", "atc-02", null, "buyer", "Bayer Airbase"),
            new InvernoAtc("Badlands Airbase", "Badlands Tower", "atc-05", null, "bad lands", "Badlands Airbase"),
            new InvernoAtc("Kuria Airbase", "Kuria Tower", "atc-03", null, "korea", "Kuria Airbase"),
            new InvernoAtc("Baftan Airbase", "Baftan Tower", "atc-06", null, "bafton", "Baftan Airbase"),
            new InvernoAtc("Borealis International Airport", "Borealis Tower", "atc-05", null, "borealis international", "Borealis International Airport"),
            new InvernoAtc("Pathara Airport", "Pathara Tower", "atc-01", null, "patara", "Pathara Airport"),
            new InvernoAtc("Red Belt Airstrip", "Red Belt Tower", "atc-01", null, "", "Red Belt Airstrip"),
            new InvernoAtc("Karst Airbase", "Karst Tower", "atc-02", null, "karst", "Karst Airbase"),
            new InvernoAtc("Murani Airbase", "Murani Tower", "atc-03", null, "", "Murani Airbase"),
            new InvernoAtc("Durgha Mountain Complex", "Durgha Tower", "atc-01", null, "durga", "Durgha Mountain Complex"),
            new InvernoAtc("Tyrzo Airbase", "Tyrzo Tower", "atc-04", null, "teer zo", "Tyrzo Airbase"),
            new InvernoAtc("Turowicz Spaceport", "Turowicz Tower", "atc-02", null, "turovich", "Turowicz Spaceport"),
            new InvernoAtc("Kramenka Airport", "Kramenka Tower", "atc-03", null, "kramenca", "Kramenka Airport"),
            new InvernoAtc("Lahar Airbase", "Lahar Tower", "atc-05", null, "", "Lahar Airbase"),
            // Cold Front
            new InvernoAtc("Wyvern airstrip, E4", "Wyvern Control", "atc-06", "Karst Airbase", "", "Wyvern airstrip"),
            new InvernoAtc("Helibase J3", "Juliet Three Control", "atc-01", "Murani Airbase", "j3|juliet 3|juliett three", "Helibase Juliet Three"),
            new InvernoAtc("Fissure station, I4", "Fissure Control", "atc-06", "Murani Airbase", "fisher", "Fissure station"),
            new InvernoAtc("Midnight station, F7", "Midnight Control", "atc-01", "Tyrzo Airbase", "", "Midnight station"),
            new InvernoAtc("Achernar fields, N5", "Achernar Control", "atc-04", "Red Belt Airstrip", "", "Achernar fields"),
            new InvernoAtc("Helibase J8", "Juliet Eight Control", "atc-04", "Badlands Airbase", "j8|juliet 8|juliett eight", "Helibase Juliet Eight"),
            new InvernoAtc("Helibase I6", "India Six Control", "atc-06", "Tyrzo Airbase", "i6|india 6", "Helibase India Six"),
            new InvernoAtc("N18 Highway strip, I7", "November One Eight Control", "atc-02", "Tyrzo Airbase", "n18|n 18|november eighteen", "November One Eight Highway Strip"),
            new InvernoAtc("Helibase J11", "Juliet One One Control", "atc-02", "Badlands Airbase", "j11|juliet 11|juliet eleven", "Helibase Juliet One One"),
            new InvernoAtc("Helibase J5", "Juliet Five Control", "atc-04", "Karst Airbase", "j5|juliet 5|juliett five", "Helibase Juliet Five"),
            new InvernoAtc("N14 Highway strip, F8", "November One Four Control", "atc-06", "Bayer Airbase", "n14|n 14|november fourteen", "November One Four Highway Strip"),
            new InvernoAtc("Helibase I9", "India Niner Control", "atc-01", "Badlands Airbase", "i9|india 9|india nine", "Helibase India Niner"),
            new InvernoAtc("Helibase G5", "Golf Five Control", "atc-05", "Karst Airbase", "g5|golf 5", "Helibase Golf Five"),
            new InvernoAtc("Helibase J4", "Juliet Four Control", "atc-02", "Red Belt Airstrip", "j4|juliet 4|juliett four", "Helibase Juliet Four"),
            new InvernoAtc("Helibase F11", "Foxtrot One One Control", "atc-03", "Bayer Airbase", "f11|foxtrot 11|foxtrot eleven", "Helibase Foxtrot One One"),
            new InvernoAtc("The Ice Shelf, I3", "Ice Shelf Control", "atc-05", "Murani Airbase", "", "The Ice Shelf"),
            new InvernoAtc("Red Belt Opencut, K4", "Opencut Control", "atc-05", "Red Belt Airstrip", "red belt opencut", "Red Belt Opencut"),
            // 16. Palace Arrest
            new InvernoAtc("Crown Vantage", "Crown Vantage Control", "atc-06", "Pathara Airport", "", "Crown Vantage"),
            new InvernoAtc("Royalist controlled airbase", "Royalist Tower", "atc-04", "Pathara Airport", "", "Royalist Airbase"),
        };
        static readonly Dictionary<string,InvernoAtc> Index = BuildIndex();
        static Dictionary<string,InvernoAtc> BuildIndex() {
            var result = new Dictionary<string,InvernoAtc>(StringComparer.OrdinalIgnoreCase);
            foreach (var station in All) result.Add(station.Name,station);
            return result;
        }

        // Grid references and mission labels are for the map. Share one spoken
        // label across briefs, alerts and recovery, keeping ATC station IDs intact.
        internal static string LocationName(string name) => Find(name)?.Location ?? name;

        internal static InvernoAtc Find(string name) =>
            name != null && Index.TryGetValue(name, out var station) ? station : null;
    }
}
