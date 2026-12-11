namespace RadioChatter.Game
{
    internal enum FormationKind { Generic, Armor, Mechanized, AirDefense, Support }
    internal static class FormationSymbolPolicy
    {
        internal static FormationKind ForRole(string role)
        {
            switch(role){case "armor":return FormationKind.Armor;case "mechanized":return FormationKind.Mechanized;case "air-defense":return FormationKind.AirDefense;
                case "engineering":case "fuel":case "ammunition":case "transport-convoy":case "ground-convoy":return FormationKind.Support;default:return FormationKind.Generic;}
        }
        internal static FormationKind Classify(string model)
        {
            string n=(model??"").ToLowerInvariant();
            if(n.Contains("sam")||n.Contains("spaag")||n.Contains("air defense")||n.Contains("air defence"))return FormationKind.AirDefense;
            if(n.Contains("apc")||n.Contains("ifv")||n.Contains("afv")||n.Contains("mechanized"))return FormationKind.Mechanized;
            if(n.Contains("tank")||n.Contains("mbt"))return FormationKind.Armor;
            if(n.Contains("truck")||n.Contains("supply")||n.Contains("repair")||n.Contains("jackknife")||n.Contains("cev"))return FormationKind.Support;
            return FormationKind.Generic;
        }
    }
}
