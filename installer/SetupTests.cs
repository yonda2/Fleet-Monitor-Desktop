using System;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Reflection.Emit;
using System.Text;
namespace FleetSetup {
 public static class SetupTests {
  private static int checks;
  private static void Check(bool success,string label){if(!success)throw new Exception("FAILED: "+label);checks++;}
  private static void WriteOldAppFixture(string folder) {
   string file=Path.Combine(folder,"FleetMonitor.exe");File.Delete(file);
   var assembly=AppDomain.CurrentDomain.DefineDynamicAssembly(new AssemblyName("FleetMonitorFixture"){Version=new Version(0,1,0,0)},AssemblyBuilderAccess.Save,folder);
   var module=assembly.DefineDynamicModule("Main","FleetMonitor.exe");var type=module.DefineType("Fixture.Program",TypeAttributes.Public);
   var main=type.DefineMethod("Main",MethodAttributes.Public|MethodAttributes.Static,typeof(void),Type.EmptyTypes);main.GetILGenerator().Emit(OpCodes.Ret);type.CreateType();
   assembly.SetEntryPoint(main,PEFileKinds.WindowApplication);assembly.DefineVersionInfoResource("Fleet Connectivity Monitor","0.1.0.0","Fleet Monitor","","");assembly.Save("FleetMonitor.exe");
  }
  public static int Run(string directory) {
   Directory.CreateDirectory(directory);string log=Path.Combine(directory,"setup-test-results.txt");
   try {
    if(Directory.EnumerateFileSystemEntries(directory).Any())throw new Exception("Choose an empty test directory.");
    var paths=InstallPaths.Test(Path.GetFullPath(directory));string self=Assembly.GetExecutingAssembly().Location;
    var payload=Engine.Payload();Check(payload.Keys.OrderBy(s=>s).SequenceEqual(Engine.PayloadNames.OrderBy(s=>s)),"payload contains only allowed application files");Check(!payload.Keys.Any(s=>s.EndsWith(".db")),"no user database included in setup");
    var unowned=InstallPaths.Test(Path.Combine(directory,"unowned"));Directory.CreateDirectory(unowned.App);File.WriteAllText(Path.Combine(unowned.App,"notes.txt"),"unrelated");
    bool rejected=false;try{Engine.Install(unowned,false,self,0);}catch(IOException){rejected=true;}
    Check(rejected && File.ReadAllText(Path.Combine(unowned.App,"notes.txt"))=="unrelated","do not overwrite unrelated installation folders");
    Directory.CreateDirectory(paths.Data);string database=Path.Combine(paths.Data,"fleet.db");File.WriteAllBytes(database,new byte[]{1,5,9,40,255});
    Engine.Install(paths,true,self,0);
    Check(Engine.OwnedNames.All(n=>File.Exists(Path.Combine(paths.App,n))),"install all managed files and uninstaller");
    Check(Engine.PayloadNames.All(n=>File.ReadAllBytes(Path.Combine(paths.App,n)).SequenceEqual(payload[n])),"installed payload byte integrity");
    Check(File.Exists(paths.DesktopLink)&&File.Exists(paths.MenuLink),"create desktop and start menu shortcuts");
    Check(File.ReadAllBytes(database).SequenceEqual(new byte[]{1,5,9,40,255}),"install retains existing database");
    string config=Path.Combine(paths.App,"FleetMonitor.exe.config");File.WriteAllText(config,"existing configuration");
    bool failed=false;try{Engine.Install(paths,true,self,2);}catch(IOException){failed=true;}
    Check(failed && File.ReadAllText(config)=="existing configuration","replacement failure restores previous files");
    Check(!Directory.EnumerateDirectories(paths.App,".setup-*").Any(),"remove temporary staging after failure");
    Check(File.ReadAllBytes(database).SequenceEqual(new byte[]{1,5,9,40,255}),"failure retains database");
    Engine.Install(paths,false,self,0);Check(File.ReadAllBytes(config).SequenceEqual(payload["FleetMonitor.exe.config"]),"successful reinstall updates files");
    Check(File.Exists(paths.DesktopLink),"reinstall keeps existing desktop shortcut");
    bool noDowngrade=false;try{Engine.ApplyUpdate(paths,self);}catch(IOException){noDowngrade=true;}Check(noDowngrade,"unattended update rejects same or older version");
    WriteOldAppFixture(paths.App);File.WriteAllText(Path.Combine(paths.App,"installed.mode"),"FleetConnectivityMonitor:1");Engine.ApplyUpdate(paths,self);
    Check(File.ReadAllText(Path.Combine(paths.App,"installed.mode"))==Engine.Marker,"upgrade accepts legacy installation and blocks incompatible old installers afterwards");
    Check(File.ReadAllBytes(Path.Combine(paths.App,"FleetMonitor.exe")).SequenceEqual(payload["FleetMonitor.exe"]),"unattended update replaces an older application");
    Check(File.ReadAllBytes(database).SequenceEqual(new byte[]{1,5,9,40,255}),"unattended update preserves database bytes");
    Check(File.Exists(paths.DesktopLink)&&File.Exists(paths.MenuLink),"unattended update retains installed shortcuts");
    string unrelated=Path.Combine(paths.App,"user-notes.txt");File.WriteAllText(unrelated,"keep me");
    Engine.Uninstall(paths);
    Check(!Engine.OwnedNames.Any(n=>File.Exists(Path.Combine(paths.App,n))),"uninstall removes only managed files");
    Check(!File.Exists(paths.DesktopLink)&&!File.Exists(paths.MenuLink),"uninstall removes owned shortcuts");
    Check(File.ReadAllText(unrelated)=="keep me","uninstall retains additional user files");
    Check(File.ReadAllBytes(database).SequenceEqual(new byte[]{1,5,9,40,255}),"uninstall retains report database");
    var fresh=InstallPaths.Test(Path.Combine(directory,"fresh"));Engine.Install(fresh,false,self,0);
    Check(!File.Exists(fresh.DesktopLink)&&File.Exists(fresh.MenuLink),"desktop shortcut optional");
    Check(!Directory.Exists(fresh.Data),"database initialization deferred to first application launch");
    Engine.Uninstall(fresh);Check(!Directory.Exists(fresh.App),"empty app folder removed cleanly");
    bool missing=false;try{Engine.ApplyUpdate(fresh,self);}catch(IOException){missing=true;}Check(missing&&!Directory.Exists(fresh.App),"unattended update cannot silently create a fresh installation");
    File.WriteAllText(log,"PASS: "+checks+" setup checks\r\nRegistry registration was not modified during isolated tests.\r\n"+DateTime.Now.ToString("s"),new UTF8Encoding(true));return 0;
   }catch(Exception e){File.WriteAllText(log,e.ToString(),new UTF8Encoding(true));return 1;}
  }
 }
}
