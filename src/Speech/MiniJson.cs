using System;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;

namespace Overwatch.Speech
{
    internal static class MiniJson
    {
        public static string Escape(string value)
        {
            string quoted = JsonConvert.ToString(value ?? "");
            return quoted.Substring(1, quoted.Length - 2);
        }
        public static string ExtractString(string json, string field)
        {
            return ExtractString(ParseObject(json), field);
        }

        internal static JObject ParseObject(string json)
        {
            if (string.IsNullOrWhiteSpace(json)) return null;
            try { return JObject.Parse(json); }
            catch (JsonException) { return null; }
        }

        internal static string ExtractString(JObject row, string field)
        {
            if (field == null) return null;
            JToken item = row?.GetValue(field, StringComparison.Ordinal);
            return item?.Type == JTokenType.String ? (string)item : null;
        }
    }
}
