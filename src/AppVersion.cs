using System.Reflection;
[assembly: AssemblyVersion(NexRestore.AppVersion.AssemblyNumber)]
[assembly: AssemblyFileVersion(NexRestore.AppVersion.AssemblyNumber)]
[assembly: AssemblyInformationalVersion(NexRestore.AppVersion.Name)]

namespace NexRestore {
 public static class AppVersion {
  public const string Name = "0.1";
  public const string AssemblyNumber = "0.1.0.0";
  public const string Author = "Nexservermc";
  public const string RepoUrl = "https://github.com/Nexservermc/NexRestore";
 }
}
