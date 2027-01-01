using System;
using System.Collections.Generic;
using BepInEx.Configuration;

namespace Overwatch.Game
{
    // Keep game controller IDs distinct from Windows and Unity button numbers.
    // Keep the previous Unity value untouched for rollback to older builds.
    internal sealed class DirectBinding
    {
        internal const int Buttons = 128;
        internal const int Controls = Buttons + 4 * 8;
        internal readonly Guid Device;
        internal readonly int Code;
        internal readonly string GameName;
        internal readonly int GameCount;
        internal bool IsGame => GameName != null;
        internal DirectBinding(string name,int count,int index) { GameName=name; GameCount=count; Code=index; }
        internal DirectBinding(Guid device, int code) { Device = device; Code = code; }
        internal string Save() => IsGame
            ? "rw1/"+GameCount+"/"+Code+"/"+Convert.ToBase64String(System.Text.Encoding.UTF8.GetBytes(GameName))
            : Device.ToString("N") + "/" + Code;
        internal static DirectBinding Parse(string text)
        {
            if (text!=null && text.Length<=2048 && text.StartsWith("rw1/",StringComparison.Ordinal))
            {
                var parts=text.Split(new[]{'/'},4);
                if(parts.Length!=4 || !int.TryParse(parts[1],out var size) || !int.TryParse(parts[2],out var index)
                    || index<0 || index>=size) return null;
                try {
                    string name=System.Text.Encoding.UTF8.GetString(Convert.FromBase64String(parts[3]));
                    if(string.IsNullOrWhiteSpace(name) || name.IndexOfAny(new[]{'\n','\r','\0'})>=0)return null;
                    return new DirectBinding(name,size,index);
                } catch (FormatException) {return null;}
            }
            if (string.IsNullOrEmpty(text) || text.Length < 34 || text.Length > 36 || text[32] != '/') return null;
            if (!Guid.TryParseExact(text.Substring(0,32), "N", out var id) || id == Guid.Empty ||
                !int.TryParse(text.Substring(33), out int code) || code < 0 || code >= Controls) return null;
            return new DirectBinding(id, code);
        }
        static readonly string[] Directions = {"N","NE","E","SE","S","SW","W","NW"};
        internal string Label => IsGame || Code < Buttons ? "Button " + (Code + 1) :
            "Hat " + (1 + (Code - Buttons) / 8) + " " + Directions[Code % 8];
        public override string ToString() => IsGame ? "Game / "+Label : "DI " + Device.ToString("N").Substring(0,6) + " / " + Label;
        public override int GetHashCode() => Device.GetHashCode() ^ Code ^ (GameName?.GetHashCode() ?? 0) ^ GameCount;
        public override bool Equals(object other) => other is DirectBinding b && b.Device == Device && b.Code == Code && GameName==b.GameName && GameCount==b.GameCount;
    }

    internal sealed class ExtendedBindings
    {
        readonly Dictionary<ConfigEntryBase,ConfigEntry<string>> storage = new Dictionary<ConfigEntryBase,ConfigEntry<string>>();
        readonly Dictionary<ConfigEntryBase,DirectBinding> active = new Dictionary<ConfigEntryBase,DirectBinding>();
        internal ExtendedBindings(ConfigFile file, Config c)
        {
            void Add(string name, ConfigEntryBase entry)
            {
                var setting = file.Bind("DirectInput",name,"",new ConfigDescription(
                    "Optional game or Windows controller override. Change in OVERWATCH > Voice & controls.",
                    null,new ConfigurationManagerAttributes(),System.ComponentModel.BrowsableAttribute.No));
                storage.Add(entry,setting);
                void Refresh()
                {
                    var value = DirectBinding.Parse(setting.Value);
                    if (value == null) active.Remove(entry);
                    else active[entry] = value;
                }
                setting.SettingChanged += (sender,args) => Refresh();
                Refresh();
            }
            Add("Open",c.QuickRadioOpen); Add("Previous",c.QuickRadioPrevious); Add("Next",c.QuickRadioNext);
            Add("Up",c.QuickRadioUp); Add("Down",c.QuickRadioDown); Add("Confirm",c.QuickRadioConfirm);
            Add("Cancel",c.QuickRadioCancel); Add("Ptt",c.VoicePushToTalkKey); Add("AirPtt",c.VoiceAirPushToTalkKey);
            Add("ChannelNext",c.RadioChannelNext); Add("ChannelPrevious",c.RadioChannelPrevious);
            Add("MonitorSelected",c.RadioMonitorSelectedToggle); Add("MonitorCommand",c.RadioMonitorCommandToggle);
        }
        internal Dictionary<ConfigEntryBase,DirectBinding>.ValueCollection Active => active.Values;
        internal bool Any => active.Count != 0;
        internal bool Get(ConfigEntryBase entry,out DirectBinding value) => active.TryGetValue(entry,out value);
        internal object Read(ConfigEntryBase entry) => Get(entry,out var value) ? (object)value : entry.BoxedValue;
        internal string Text(ConfigEntryBase entry) => Read(entry).ToString();
        internal void Write(ConfigEntryBase entry,object value)
        {
            if (value is DirectBinding direct) storage[entry].Value = direct.Save();
            else
            {
                entry.BoxedValue = value;
                if (storage.TryGetValue(entry,out var setting) && setting.Value != "") setting.Value = "";
            }
        }
    }
}
