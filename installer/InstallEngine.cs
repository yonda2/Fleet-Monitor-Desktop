using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Reflection;
using System.Runtime.InteropServices;
using Microsoft.Win32;

namespace FleetSetup {
 public sealed class InstallPaths {
  public string App,Data,DesktopLink,MenuLink; public bool Register;
  public static InstallPaths Default() {
   string local=Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
   return new InstallPaths{App=Path.Combine(local,"Programs","Fleet Connectivity Monitor"),Data=Path.Combine(local,"Fleet Connectivity Monitor","Data"),DesktopLink=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory),"Fleet Connectivity Monitor.lnk"),MenuLink=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Programs),"Fleet Connectivity Monitor.lnk"),Register=true};
  }
  public static InstallPaths Test(string root) {return new InstallPaths{App=Path.Combine(root,"Programs","Fleet Connectivity Monitor"),Data=Path.Combine(root,"UserData","Data"),DesktopLink=Path.Combine(root,"Desktop","Fleet Connectivity Monitor.lnk"),MenuLink=Path.Combine(root,"StartMenu","Fleet Connectivity Monitor.lnk"),Register=false};}
 }
 public static class Engine {
  public const string Marker="FleetConnectivityMonitor:2";
  private static bool ManagedMarker(string marker){return marker==Marker||marker=="FleetConnectivityMonitor:1";}
  private const string RegistryPath="Software\\Microsoft\\Windows\\CurrentVersion\\Uninstall\\FleetConnectivityMonitor";
  public static readonly string[] PayloadNames={"FleetMonitor.exe","FleetMonitor.exe.config","InitialFleet.json","installed.mode","README.txt","UpdateSource.json"};
  public static readonly string[] OwnedNames=PayloadNames.Concat(new[]{"Uninstall.exe"}).ToArray();
  private sealed class RegValue {public object Value;public RegistryValueKind Kind;}
  public static Dictionary<string,byte[]> Payload() {
   var files=new Dictionary<string,byte[]>(StringComparer.OrdinalIgnoreCase);
   using(var stream=Assembly.GetExecutingAssembly().GetManifestResourceStream("FleetSetup.Payload.zip"))
   using(var archive=new ZipArchive(stream,ZipArchiveMode.Read)) {
    foreach(var entry in archive.Entries) {
     if(!PayloadNames.Contains(entry.FullName,StringComparer.Ordinal) || files.ContainsKey(entry.FullName))throw new IOException("Unexpected setup payload entry.");
     using(var input=entry.Open())using(var buffer=new MemoryStream()){input.CopyTo(buffer);files.Add(entry.FullName,buffer.ToArray());}
    }
   }
   if(files.Count!=PayloadNames.Length || System.Text.Encoding.UTF8.GetString(files["installed.mode"]).Trim('\uFEFF','\r','\n',' ')!=Marker)throw new IOException("Incomplete setup payload.");
   return files;
  }
  public static void CheckOwnership(InstallPaths paths) {
   string full=Path.GetFullPath(paths.App);if(full==Path.GetPathRoot(full) || full.TrimEnd('\\').Length<12)throw new IOException("Invalid installation folder.");
   if(!Directory.Exists(full))return;
   if((File.GetAttributes(full)&FileAttributes.ReparsePoint)!=0)throw new IOException("The installation folder cannot be a symbolic link.");
   if(Directory.EnumerateFileSystemEntries(full).Any() && (!File.Exists(Path.Combine(full,"installed.mode")) || !ManagedMarker(File.ReadAllText(Path.Combine(full,"installed.mode")).Trim())))throw new IOException("The installation folder contains files from another application. Please choose a different installation or contact support.");
  }
  public static void CheckRunning(InstallPaths paths) {
   string expected=Path.GetFullPath(Path.Combine(paths.App,"FleetMonitor.exe"));
   foreach(var process in Process.GetProcessesByName("FleetMonitor"))using(process) {
    try {if(Path.GetFullPath(process.MainModule.FileName).Equals(expected,StringComparison.OrdinalIgnoreCase))throw new IOException("Close Fleet Connectivity Monitor before installing or uninstalling.");}
    catch(System.ComponentModel.Win32Exception){throw new IOException("Close all Fleet Monitor windows before continuing.");}
   }
  }
  private static Dictionary<string,RegValue> ReadRegistration() {
   using(var key=Registry.CurrentUser.OpenSubKey(RegistryPath)) {
    if(key==null)return null;return key.GetValueNames().ToDictionary(n=>n,n=>new RegValue{Value=key.GetValue(n),Kind=key.GetValueKind(n)});
   }
  }
  private static void RestoreRegistration(Dictionary<string,RegValue> values) {
   if(values==null){Registry.CurrentUser.DeleteSubKey(RegistryPath,false);return;}
   using(var key=Registry.CurrentUser.CreateSubKey(RegistryPath)){foreach(var n in key.GetValueNames())key.DeleteValue(n,false);foreach(var pair in values)key.SetValue(pair.Key,pair.Value.Value,pair.Value.Kind);}
  }
  private static void Register(InstallPaths paths) {
   using(var key=Registry.CurrentUser.CreateSubKey(RegistryPath)) {
    key.SetValue("DisplayName","Fleet Connectivity Monitor");key.SetValue("DisplayVersion",Assembly.GetExecutingAssembly().GetName().Version.ToString(3));key.SetValue("Publisher","Fleet Monitor");key.SetValue("InstallLocation",paths.App);
    key.SetValue("DisplayIcon",Path.Combine(paths.App,"FleetMonitor.exe"));key.SetValue("UninstallString","\""+Path.Combine(paths.App,"Uninstall.exe")+"\" --uninstall");
    key.SetValue("InstallDate",DateTime.Today.ToString("yyyyMMdd"));key.SetValue("NoModify",1,RegistryValueKind.DWord);key.SetValue("NoRepair",1,RegistryValueKind.DWord);
    key.SetValue("EstimatedSize",(int)(OwnedNames.Sum(n=>new FileInfo(Path.Combine(paths.App,n)).Length)/1024+1),RegistryValueKind.DWord);
   }
  }
  public static void Shortcut(string path,string target) {
   Directory.CreateDirectory(Path.GetDirectoryName(path));object shell=null,link=null;
   try {
    Type shellType=Type.GetTypeFromProgID("WScript.Shell",true);shell=Activator.CreateInstance(shellType);
    link=shellType.InvokeMember("CreateShortcut",BindingFlags.InvokeMethod,null,shell,new object[]{path});Type type=link.GetType();
    if(File.Exists(path)) {string previous=(string)type.InvokeMember("TargetPath",BindingFlags.GetProperty,null,link,null);if(!string.Equals(previous,target,StringComparison.OrdinalIgnoreCase))throw new IOException("A shortcut with this name already points to another application: "+path);}
    type.InvokeMember("TargetPath",BindingFlags.SetProperty,null,link,new object[]{target});type.InvokeMember("WorkingDirectory",BindingFlags.SetProperty,null,link,new object[]{Path.GetDirectoryName(target)});
    type.InvokeMember("Description",BindingFlags.SetProperty,null,link,new object[]{"Fleet Connectivity Monitor"});type.InvokeMember("IconLocation",BindingFlags.SetProperty,null,link,new object[]{target+",0"});type.InvokeMember("Save",BindingFlags.InvokeMethod,null,link,null);
   } finally {if(link!=null)Marshal.FinalReleaseComObject(link);if(shell!=null)Marshal.FinalReleaseComObject(shell);}
  }
  private static void CleanOwnedFolder(string folder,IEnumerable<string> names) {
   if(!Directory.Exists(folder))return;foreach(var name in names){string path=Path.Combine(folder,name);if(File.Exists(path))File.Delete(path);}if(!Directory.EnumerateFileSystemEntries(folder).Any())Directory.Delete(folder,false);
  }
  public static void Install(InstallPaths paths,bool desktop,string self,int failAfter) {
   CheckOwnership(paths);CheckRunning(paths);var payload=Payload();payload.Add("Uninstall.exe",File.ReadAllBytes(self));
   Directory.CreateDirectory(paths.App);
   var old=new Dictionary<string,byte[]>();foreach(string name in OwnedNames){string path=Path.Combine(paths.App,name);if(File.Exists(path)){using(var test=new FileStream(path,FileMode.Open,FileAccess.ReadWrite,FileShare.None)){}old[path]=File.ReadAllBytes(path);}else old[path]=null;}
   var shortcuts=new List<string>{paths.MenuLink};if(desktop || File.Exists(paths.DesktopLink))shortcuts.Add(paths.DesktopLink);
   foreach(var shortcut in shortcuts)old[shortcut]=File.Exists(shortcut)?File.ReadAllBytes(shortcut):null;
   var registration=paths.Register?ReadRegistration():null;bool touchedRegistry=false;
   string stage=Path.Combine(paths.App,".setup-"+Guid.NewGuid().ToString("N"));Directory.CreateDirectory(stage);
   try {
    foreach(var pair in payload)File.WriteAllBytes(Path.Combine(stage,pair.Key),pair.Value);
    int copied=0;foreach(var pair in payload){File.Copy(Path.Combine(stage,pair.Key),Path.Combine(paths.App,pair.Key),true);if(failAfter>0 && ++copied==failAfter)throw new IOException("Simulated replacement failure.");}
    string executable=Path.Combine(paths.App,"FleetMonitor.exe");foreach(var shortcut in shortcuts)Shortcut(shortcut,executable);
    if(paths.Register){touchedRegistry=true;Register(paths);}
   } catch(Exception problem) {
    var failures=new List<string>();foreach(var pair in old)try {if(pair.Value==null){if(File.Exists(pair.Key))File.Delete(pair.Key);}else File.WriteAllBytes(pair.Key,pair.Value);}catch(Exception e){failures.Add(e.Message);}
    if(touchedRegistry)try{RestoreRegistration(registration);}catch(Exception e){failures.Add(e.Message);}
    if(failures.Count>0)throw new IOException(problem.Message+"\nRollback needs attention: "+string.Join("; ",failures));throw;
   } finally {CleanOwnedFolder(stage,OwnedNames);}
  }
  public static void ApplyUpdate(InstallPaths paths,string self) {
   CheckOwnership(paths);string app=Path.Combine(paths.App,"FleetMonitor.exe");
   if(!File.Exists(Path.Combine(paths.App,"installed.mode")) || !File.Exists(app))throw new IOException("Automatic updates require an existing installed edition of Fleet Monitor.");
   var current=FileVersionInfo.GetVersionInfo(app);var candidate=FileVersionInfo.GetVersionInfo(self);
   var before=new Version(current.FileMajorPart,current.FileMinorPart,current.FileBuildPart,current.FilePrivatePart);
   var after=new Version(candidate.FileMajorPart,candidate.FileMinorPart,candidate.FileBuildPart,candidate.FilePrivatePart);
   if(after<=before)throw new IOException("The installed application is already at this version or newer. No files were changed.");
   Install(paths,File.Exists(paths.DesktopLink),self,0);
  }
  public static void Uninstall(InstallPaths paths) {
   CheckOwnership(paths);CheckRunning(paths);if(!File.Exists(Path.Combine(paths.App,"installed.mode")))throw new IOException("No managed installation was found.");
   foreach(string name in OwnedNames){string file=Path.Combine(paths.App,name);if(File.Exists(file))using(var test=new FileStream(file,FileMode.Open,FileAccess.ReadWrite,FileShare.None)){} }
   foreach(var link in new[]{paths.MenuLink,paths.DesktopLink})if(File.Exists(link)) {
    object shell=null,shortcut=null;
    try{Type type=Type.GetTypeFromProgID("WScript.Shell",true);shell=Activator.CreateInstance(type);shortcut=type.InvokeMember("CreateShortcut",BindingFlags.InvokeMethod,null,shell,new object[]{link});string target=(string)shortcut.GetType().InvokeMember("TargetPath",BindingFlags.GetProperty,null,shortcut,null);if(string.Equals(target,Path.Combine(paths.App,"FleetMonitor.exe"),StringComparison.OrdinalIgnoreCase))File.Delete(link);}
    finally{if(shortcut!=null)Marshal.FinalReleaseComObject(shortcut);if(shell!=null)Marshal.FinalReleaseComObject(shell);}
   }
   if(paths.Register)Registry.CurrentUser.DeleteSubKey(RegistryPath,false);
   CleanOwnedFolder(paths.App,OwnedNames);
  }
 }
}
