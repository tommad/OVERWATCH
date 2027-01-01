using System.ComponentModel;
using BepInEx.Configuration;

namespace Overwatch
{
    // Optional Configuration Manager reads these public fields by reflection.
    internal sealed class ConfigurationManagerAttributes
    {
        public bool? Browsable = false;
        public bool? ReadOnly = true;
        public bool? HideDefaultButton = true;
        public int? Order = 0;

        internal static void AddWarning(ConfigFile file)
        {
            file.Bind("00 WARNING - USE THE GAME SETTINGS", "Changing these values can break OVERWATCH",
                "Open Settings > OVERWATCH",
                new ConfigDescription("Raw changes can disable voice recognition, radio replies or multiplayer features. Use Settings > OVERWATCH > Advanced for validated controls.",
                    null, new ConfigurationManagerAttributes { Browsable = true, Order = int.MaxValue }, ReadOnlyAttribute.Yes));
        }
    }
}
