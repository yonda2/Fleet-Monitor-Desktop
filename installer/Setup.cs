using System;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Threading;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Markup;
using System.Windows.Threading;
[assembly: AssemblyTitle("Fleet Connectivity Monitor Setup")]
[assembly: AssemblyProduct("Fleet Connectivity Monitor")]
[assembly: AssemblyVersion("1.3.0.0")]
[assembly: AssemblyFileVersion("1.3.0.0")]
namespace FleetSetup {
 public static class Setup {
  [STAThread] public static int Main(string[] args) {
   if(args.Length==2 && args[0]=="--self-test")return SetupTests.Run(args[1]);
   bool worker=args.Length==2 && args[0]=="--uninstall-worker";
   if(worker)try{WaitForParent(int.Parse(args[1]));}catch(Exception e){MessageBox.Show(e.Message,"Uninstall failed");return 1;}
   bool update=args.Length==2 && args[0]=="--update";
   if(update)try{WaitForUpdateParent(int.Parse(args[1]));}catch(Exception e){MessageBox.Show(e.Message,"Update failed");return 1;}
   bool created;using(var mutex=new Mutex(true,"Local\\FleetConnectivityMonitorSetup",out created)) {
    if(!created){MessageBox.Show("Another Fleet Monitor setup is running.","Fleet Monitor Setup");return 1;}
    try {
     if(!Environment.Is64BitOperatingSystem || !File.Exists(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.System),"winsqlite3.dll")))throw new IOException("Fleet Monitor requires 64-bit Windows with the system SQLite component. Windows 11 x64 is supported.");
     if(worker)return UninstallWorker();
     if(update)return InstallUpdate();
     var wizard=new Wizard(args.Contains("--uninstall"));new Application().Run(wizard.Window);return 0;
    }catch(Exception e){MessageBox.Show(e.Message,"Fleet Monitor Setup",MessageBoxButton.OK,MessageBoxImage.Error);return 1;}
   }
  }
  private static void WaitForParent(int parentId) {
   try{using(var parent=Process.GetProcessById(parentId))if(!parent.WaitForExit(10000))throw new IOException("Please close the uninstaller and try again.");}catch(ArgumentException){}
  }
  private static void WaitForUpdateParent(int parentId) {
   try {
    using(var parent=Process.GetProcessById(parentId)) {
     string expected=Path.Combine(InstallPaths.Default().App,"FleetMonitor.exe");
     try {
      if(parent.HasExited)return;
      if(!Path.GetFullPath(parent.MainModule.FileName).Equals(Path.GetFullPath(expected),StringComparison.OrdinalIgnoreCase))throw new IOException("The update was not started by the installed Fleet Monitor application.");
     }catch(InvalidOperationException){if(parent.HasExited)return;throw;}
     catch(System.ComponentModel.Win32Exception){if(parent.HasExited)return;throw;}
     if(!parent.WaitForExit(30000))throw new IOException("Fleet Monitor did not close. Close it and retry the update.");
    }
   }catch(ArgumentException){}
  }
  private static int InstallUpdate() {
   var paths=InstallPaths.Default();Engine.ApplyUpdate(paths,Assembly.GetExecutingAssembly().Location);
   Process.Start(new ProcessStartInfo(Path.Combine(paths.App,"FleetMonitor.exe")){WorkingDirectory=paths.App,UseShellExecute=true});return 0;
  }
  private static int UninstallWorker() {
   var paths=InstallPaths.Default();Engine.Uninstall(paths);MessageBox.Show("Fleet Connectivity Monitor has been removed.\n\nYour report database has been kept in:\n"+paths.Data,"Uninstall complete",MessageBoxButton.OK,MessageBoxImage.Information);return 0;
  }
 }
 public sealed class Wizard {
  public Window Window;private InstallPaths paths;private bool uninstall,complete,busy;
  private T Get<T>(string name) where T:class {return Window.FindName(name) as T;}
  public Wizard(bool remove) {
   uninstall=remove;paths=InstallPaths.Default();using(var stream=Assembly.GetExecutingAssembly().GetManifestResourceStream("FleetSetup.SetupWindow.xaml"))Window=(Window)XamlReader.Load(stream);
   Get<TextBlock>("InstallFolder").Text=paths.App;Get<TextBlock>("DataFolder").Text=Path.Combine(paths.Data,"fleet.db");
   if(uninstall){Window.Title="Remove Fleet Connectivity Monitor";Get<TextBlock>("Heading").Text="Remove application?";Get<TextBlock>("Description").Text="The application and its shortcuts will be removed from this Windows account.";Get<TextBlock>("FleetLabel").Text="Your reports will be kept";Get<TextBlock>("FleetDetail").Text="Uninstalling preserves the database and backups. Reinstalling will reopen the same reports.";Get<CheckBox>("DesktopShortcut").Visibility=Visibility.Collapsed;Get<TextBlock>("Status").Text="Close Fleet Monitor before continuing.";Get<Button>("ActionButton").Content="Uninstall";}
   Get<Button>("CancelButton").Click+=(s,e)=>Window.Close();Get<Button>("ActionButton").Click+=(s,e)=>Action();
   Window.Closing+=(s,e)=>{if(busy)e.Cancel=true;};
  }
  private void Action() {
   if(complete) {
    if(Get<CheckBox>("LaunchApp").IsChecked==true)try{Process.Start(new ProcessStartInfo(Path.Combine(paths.App,"FleetMonitor.exe")){WorkingDirectory=paths.App,UseShellExecute=true});}catch(Exception e){MessageBox.Show(Window,"Installation completed, but the application could not launch: "+e.Message);}
    Window.Close();return;
   }
   try {
    Engine.CheckRunning(paths);
    if(uninstall) {
     Engine.CheckOwnership(paths);if(!File.Exists(Path.Combine(paths.App,"installed.mode")))throw new IOException("No installed application was found.");
     string folder=Path.Combine(Path.GetTempPath(),"FleetMonitor-Uninstall-"+Guid.NewGuid().ToString("N"));Directory.CreateDirectory(folder);string helper=Path.Combine(folder,"FleetMonitor-Uninstall.exe");File.Copy(Assembly.GetExecutingAssembly().Location,helper);
     Process.Start(new ProcessStartInfo(helper,"--uninstall-worker "+Process.GetCurrentProcess().Id){UseShellExecute=false,CreateNoWindow=true});Window.Close();return;
    }
    busy=true;Get<Button>("ActionButton").IsEnabled=false;Get<Button>("CancelButton").IsEnabled=false;Get<TextBlock>("Status").Text="Installing application and shortcuts…";
    Window.Dispatcher.BeginInvoke(new Action(()=>{
     try {
      Engine.Install(paths,Get<CheckBox>("DesktopShortcut").IsChecked==true,Assembly.GetExecutingAssembly().Location,0);
      complete=true;Get<TextBlock>("Heading").Text="Installation complete";Get<TextBlock>("Description").Text="Fleet Connectivity Monitor is ready. Open it from the Start menu or the desktop shortcut.";
      Get<CheckBox>("DesktopShortcut").Visibility=Visibility.Collapsed;Get<CheckBox>("LaunchApp").Visibility=Visibility.Visible;Get<Button>("ActionButton").Content="Finish";Get<Button>("CancelButton").Visibility=Visibility.Collapsed;
      Get<TextBlock>("Status").Text="Your database is kept separately from the application, including when updating or uninstalling.";
     }catch(Exception e){Get<TextBlock>("Status").Text="Installation did not complete. Existing report data was not changed.";MessageBox.Show(Window,e.Message,"Setup failed",MessageBoxButton.OK,MessageBoxImage.Error);}
     finally{busy=false;Get<Button>("ActionButton").IsEnabled=true;Get<Button>("CancelButton").IsEnabled=true;}
    }),DispatcherPriority.Background);
   }catch(Exception e){MessageBox.Show(Window,e.Message,"Fleet Monitor Setup",MessageBoxButton.OK,MessageBoxImage.Error);}
  }
 }
}
