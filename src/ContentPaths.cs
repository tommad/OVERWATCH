using System;
using System.IO;
namespace RadioChatter {
 internal static class ContentPaths {
  internal static readonly string PluginRoot=Path.GetDirectoryName(typeof(Plugin).Assembly.Location);
  internal static string Root=PluginRoot;
  internal static string RuntimeOverride;
  internal static string At(string name)=>Path.Combine(Root,name);
 }
}
