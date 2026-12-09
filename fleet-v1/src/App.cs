using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Globalization;
using System.IO;
using System.Diagnostics;
using System.Linq;
using System.Reflection;
using System.Text;
using System.Threading;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;
using System.Windows.Markup;
using System.Windows.Media;
using System.Windows.Threading;
using Microsoft.Win32;

namespace FleetMonitor {
 public class StatusBrush:IValueConverter {
  public static bool Light;
  public object Convert(object value,Type type,object parameter,CultureInfo culture) {
   string s=value as string;
   return new SolidColorBrush((Color)ColorConverter.ConvertFromString(s=="Online"?(Light?"#08785D":"#25AA81"):s=="Degraded"?(Light?"#966400":"#D6A62F"):s=="Offline"?(Light?"#C03955":"#ED667A"):(Light?"#61728B":"#8C9EB8")));
  }
  public object ConvertBack(object v,Type t,object p,CultureInfo c) {throw new NotSupportedException();}
 }
 public class HistoryRow {
  public string Id{get;set;}public string Label{get;set;}public int Revision{get;set;}public string Date {get;set;} public int Total{get;set;} public int Online{get;set;} public int Degraded{get;set;} public int Offline{get;set;} public string Saved{get;set;}
 }
 public partial class Controller {
  private Window window; private Store store; private FleetConfig fleet; private List<Report> reports;
  private Report current; private Report original; private bool editing,isNew,dirty,loading; private ObservableCollection<VesselRow> rows;
  private DispatcherTimer autosave; private bool draftPending,closingForUpdate;
  private DataGridComboBoxColumn overrideColumn; private string dataPath; private string currentPage="Dashboard";
  private T Find<T>(string name) where T:class {return window.FindName(name) as T;}
  private void Click(string name,Action action) {Find<Button>(name).Click+=(s,e)=>Safe(action);}
  public Controller(string path) {
   dataPath=path;store=new Store(path);string template=Path.Combine(AppDomain.CurrentDomain.BaseDirectory,"InitialFleet.json");
   if(store.Get("fleet")==null && File.Exists(template))store.Seed(Codec.Read<SeedPackage>(File.ReadAllText(template)));else store.Seed();
   fleet=store.Fleet; reports=store.Reports();
   using(var stream=Assembly.GetExecutingAssembly().GetManifestResourceStream("FleetMonitor.MainWindow.xaml")) window=(Window)XamlReader.Load(stream);
   Click("NavDashboard",()=>Page("Dashboard")); Click("NavHistory",()=>Page("History")); Click("NavFleet",()=>Page("Fleet"));
   Click("NewButton",NewReport);Click("EditButton",EditReport);Click("SaveButton",()=>SaveReport());Click("CancelButton",Discard);
   Click("WhatsAppButton",GenerateWhatsApp);
   Click("CsvButton",ExportCsv);Click("ThemeButton",()=>{fleet.LightTheme=!fleet.LightTheme;store.Fleet=fleet;ApplyTheme();});
   Click("BackupButton",Backup);Click("RestoreButton",Restore);Click("UpdateButton",CheckUpdates);
   Click("CompareButton",Compare);Click("OpenHistoryButton",OpenHistory);
   Find<DataGrid>("HistoryGrid").MouseDoubleClick+=(s,e)=>Safe(OpenHistory);
   Click("AddVesselButton",AddVessel);Click("RenameVesselButton",RenameVessel);Click("ArchiveVesselButton",ArchiveVessel);
   Click("UpButton",()=>MoveVessel(-1));Click("DownButton",()=>MoveVessel(1));Click("EquipmentButton",Equipment);Click("AddServiceButton",AddService);
   Find<TextBox>("SearchBox").TextChanged+=(s,e)=>Filter();
   Find<ComboBox>("StatusFilter").ItemsSource=new[]{"All statuses","Online","Degraded","Offline","Unknown"};Find<ComboBox>("StatusFilter").SelectedIndex=0;
   Find<ComboBox>("StatusFilter").SelectionChanged+=(s,e)=>Filter();Find<ComboBox>("ServiceFilter").SelectionChanged+=(s,e)=>Filter();
   Find<CheckBox>("ProblemsOnly").Checked+=(s,e)=>Filter();Find<CheckBox>("ProblemsOnly").Unchecked+=(s,e)=>Filter();
   SingleClickEditing.Attach(Find<DataGrid>("VesselsGrid"));
   Find<DataGrid>("VesselsGrid").CellEditEnding+=OnEndingReportCellEdit;
   window.Closing+=OnClosing;
   autosave=new DispatcherTimer {Interval=TimeSpan.FromMilliseconds(700)};autosave.Tick+=(s,e)=>Safe(FlushDraft);
   SetupWorkspace();ApplyTheme();LoadReport(reports.First());RefreshHistory();RefreshFleet();Page("Dashboard");
   window.ContentRendered+=(s,e)=>Safe(RecoverDraft);
  }
  public void Run() {new Application().Run(window);store.Dispose();}
  private void Safe(Action action) {try {action();} catch(Exception e) {MessageBox.Show(window,e.Message,"Fleet Monitor",MessageBoxButton.OK,MessageBoxImage.Error);}}
  private void SetFooter(string text) {Find<TextBlock>("Footer").Text=text;}
  private void Page(string name) {
   currentPage=name;
   Find<Grid>("DashboardPage").Visibility=name=="Dashboard"?Visibility.Visible:Visibility.Collapsed;
   Find<Grid>("HistoryPage").Visibility=name=="History"?Visibility.Visible:Visibility.Collapsed;
   Find<Grid>("FleetPage").Visibility=name=="Fleet"?Visibility.Visible:Visibility.Collapsed;
   Find<TextBlock>("PageTitle").Text=name=="Dashboard"?"Fleet overview":name=="History"?"Report history":"Fleet management";
   Find<TextBlock>("PageSubtitle").Text=name=="Dashboard"?"Daily satellite connectivity · local workspace":name=="History"?"Browse snapshots and compare changes between dates":"Maintain vessels, equipment and service types";
   foreach(var n in new[]{"Dashboard","History","Fleet"}) {Find<Button>("Nav"+n).Background=new SolidColorBrush((Color)ColorConverter.ConvertFromString(n==name?"#2469DC":fleet.LightTheme?"#E7EEF8":"#1D2B42"));Find<Button>("Nav"+n).Foreground=n==name?Brushes.White:(Brush)window.Resources["Text"];}
   if(name=="History") RefreshHistory(); if(name=="Fleet") RefreshFleet();
  }
  private void ApplyTheme() {
   var colors=fleet.LightTheme?new Dictionary<string,string>{{"Bg","#F1F5FB"},{"Panel","#FFFFFF"},{"Input","#E7EEF8"},{"Text","#18263E"},{"Muted","#60728C"},{"Line","#DAE3EF"},{"ChangedBg","#DAEAFE"},{"CellHover","#E0ECFF"},{"CellSelected","#D4E5FF"}}:new Dictionary<string,string>{{"Bg","#0D1424"},{"Panel","#151F32"},{"Input","#1D2B42"},{"Text","#E8EFFA"},{"Muted","#98ABC7"},{"Line","#2B3A52"},{"ChangedBg","#203957"},{"CellHover","#243C5A"},{"CellSelected","#294569"}};
   foreach(var c in colors) window.Resources[c.Key]=new SolidColorBrush((Color)ColorConverter.ConvertFromString(c.Value));
   Find<Button>("ThemeButton").Content=fleet.LightTheme?"Switch to dark theme":"Switch to light theme";
   StatusBrush.Light=fleet.LightTheme;Page(currentPage);if(rows!=null)UpdateMetrics();
  }
  private void LoadReport(Report report){LoadReportCore(report,true,true);}
  private void BuildColumns() {
   var grid=Find<DataGrid>("VesselsGrid");grid.Columns.Clear();
   var details=new FrameworkElementFactory(typeof(Button));details.SetValue(ContentControl.ContentProperty,"↗");details.SetValue(FrameworkElement.ToolTipProperty,"Open vessel details");details.SetValue(Control.PaddingProperty,new Thickness(4));details.SetValue(FrameworkElement.MarginProperty,new Thickness(0));details.AddHandler(Button.ClickEvent,new RoutedEventHandler((sender,args)=>OpenVessel(((FrameworkElement)sender).DataContext as VesselRow)));grid.Columns.Add(new DataGridTemplateColumn{Header="",Width=40,IsReadOnly=true,CellTemplate=new DataTemplate{VisualTree=details}});
   grid.Columns.Add(TextColumn("Vessel","Name",140,true));
   var overall=TextColumn("Overall Status","OverallDisplay",170,true);overall.ElementStyle=ColoredText("Overall");overall.ElementStyle.Setters.Add(new Setter(FrameworkElement.ToolTipProperty,new Binding("OverallExplanation")));grid.Columns.Add(overall);
   overrideColumn=new DataGridComboBoxColumn {Header="Overall override",Width=130,ItemsSource=Logic.OverallChoices,SelectedItemBinding=Bind("Override"),Visibility=editing?Visibility.Visible:Visibility.Collapsed}; grid.Columns.Add(overrideColumn);
   foreach(var svc in current.Services) {
    var column=new DataGridComboBoxColumn{Header=svc,Width=135,ItemsSource=Logic.Statuses,SelectedItemBinding=Bind("["+svc+"]")};
    var style=new Style(typeof(ComboBox));style.Setters.Add(new Setter(UIElement.IsHitTestVisibleProperty,false));style.Setters.Add(new Setter(UIElement.FocusableProperty,false));style.Setters.Add(new Setter(Control.ForegroundProperty,new Binding("["+svc+"]"){Converter=new StatusBrush()}));style.Setters.Add(new Setter(Control.BackgroundProperty,Brushes.Transparent));style.Setters.Add(new Setter(Control.BorderThicknessProperty,new Thickness(0)));column.ElementStyle=style;
    grid.Columns.Add(column);
   }
   grid.Columns.Add(TextColumn("Location","Location",230,false));grid.Columns.Add(TextColumn("Remarks","Remarks",350,false));
   grid.Columns.Add(TextColumn("Service issues¹","IssueDays",220,true));grid.Columns.Add(TextColumn("Last status change¹","LastChange",165,true));grid.Columns.Add(TextColumn("Review","Reviewed",120,true));grid.Columns.Add(TextColumn("Data warning","Warning",320,true));
   grid.FrozenColumnCount=3;
  }
  private Style ColoredText(string path) {var style=new Style(typeof(TextBlock));style.Setters.Add(new Setter(TextBlock.ForegroundProperty,new Binding(path){Converter=new StatusBrush()}));style.Setters.Add(new Setter(TextBlock.FontWeightProperty,FontWeights.SemiBold));return style;}
  private Binding Bind(string path) {return new Binding(path){Mode=BindingMode.TwoWay,UpdateSourceTrigger=UpdateSourceTrigger.PropertyChanged};}
  private DataGridTextColumn TextColumn(string header,string path,double width,bool readOnly) {return new DataGridTextColumn{Header=header,Binding=readOnly?new Binding(path):Bind(path),Width=width,IsReadOnly=readOnly};}
  private void RowChanged(VesselRow row){OnRowEdited(row);}
  private void UpdateMetrics(){RefreshDashboard();}
  private void UpdateControls(){RefreshEditingControls();}
  private void Filter(){ApplyTableFilters();}
  private void Commit() {var grid=Find<DataGrid>("VesselsGrid");grid.CommitEdit(DataGridEditingUnit.Cell,true);grid.CommitEdit(DataGridEditingUnit.Row,true);}
  private void ScheduleDraft() {if(!editing)return;draftPending=true;autosave.Stop();autosave.Start();}
  private void FlushDraft(){SaveDraftNow();}
  private void RecoverDraft(){RecoverWorkspaceDraft();}
  private bool ResolveDraft(){return ResolveWorkspaceDraft();}
  private void NewReport(){CreateStatusReport();}
  private void EditReport(){BeginReportEdit();}
  private bool SaveReport(){return SaveWorkspaceReport();}
  private void Discard(){DiscardWorkspaceDraft();}
  private void OnClosing(object sender,CancelEventArgs e){CloseWorkspace(sender,e);}
  private void CheckUpdates() {
   string root=AppDomain.CurrentDomain.BaseDirectory;
   string sourceFile=Path.Combine(root,"UpdateSource.json");string repository="";
   if(File.Exists(sourceFile)){var source=Codec.Read<UpdateSource>(File.ReadAllText(sourceFile));repository=source==null?"":source.Repository;}
   if(!string.IsNullOrWhiteSpace(repository))repository=UpdateRules.Repository(repository);
   string installedRoot=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"Programs","Fleet Connectivity Monitor");
   bool canInstall=File.Exists(Path.Combine(root,"installed.mode")) && Path.GetFullPath(root).TrimEnd('\\').Equals(Path.GetFullPath(installedRoot).TrimEnd('\\'),StringComparison.OrdinalIgnoreCase);
   new UpdatesWindow(window,repository,Path.Combine(Path.GetDirectoryName(dataPath),"Updates"),canInstall,(update,installer)=>{
    Commit();if(editing){draftPending=true;FlushDraft();}
    string backupRoot=Path.Combine(Path.GetDirectoryName(dataPath),"Backups");Directory.CreateDirectory(backupRoot);
    store.Backup(Path.Combine(backupRoot,"Before-update-"+update.Label+"-"+DateTime.Now.ToString("yyyyMMdd-HHmmssfff")+".db"));
    Process.Start(new ProcessStartInfo(installer,"--update "+Process.GetCurrentProcess().Id){UseShellExecute=true,WorkingDirectory=Path.GetDirectoryName(installer)});
    closingForUpdate=true;autosave.Stop();window.Dispatcher.BeginInvoke(new Action(()=>window.Close()));
   }).Show();
  }
  private void RefreshHistory(){RefreshReportHistory();}
  private void OpenHistory(){OpenSelectedReport();}
  private void Compare(){CompareSelectedReports();}
  private void ExportCsv(){ExportScopeCsv();}
  private void Backup() {
   Commit();if(editing){draftPending=true;FlushDraft();}var dlg=new SaveFileDialog{Filter="Fleet Monitor backup (*.db)|*.db",FileName="Fleet-Backup-"+DateTime.Now.ToString("yyyyMMdd-HHmmss")+".db"};
   if(dlg.ShowDialog(window)==true) {store.Backup(dlg.FileName);SetFooter("Database backup saved · "+dlg.FileName);MessageBox.Show(window,"Backup completed. Includes saved reports, fleet settings and any autosaved draft.","Backup complete");}
  }
  private void Restore() {
   string daily=Path.Combine(Path.GetDirectoryName(dataPath),"Backups","Daily");var dlg=new OpenFileDialog{Filter="Fleet Monitor backup (*.db)|*.db",InitialDirectory=Directory.Exists(daily)?daily:Path.GetDirectoryName(dataPath)};if(dlg.ShowDialog(window)!=true)return;
   if(Path.GetFullPath(dlg.FileName).Equals(dataPath,StringComparison.OrdinalIgnoreCase)){MessageBox.Show(window,"Choose a backup file, not the active database.");return;}
   Store.ValidateBackup(dlg.FileName);
   if(MessageBox.Show(window,"Replace the current database with this backup?\nAn automatic safety backup will be kept in the Backups folder. The current draft will be included in that safety copy.","Restore database",MessageBoxButton.YesNo,MessageBoxImage.Warning)!=MessageBoxResult.Yes)return;
   Commit();if(editing){draftPending=true;FlushDraft();}autosave.Stop();draftPending=false;
   string folder=Path.Combine(Path.GetDirectoryName(dataPath),"Backups");Directory.CreateDirectory(folder);string safety=Path.Combine(folder,"Before-restore-"+DateTime.Now.ToString("yyyyMMdd-HHmmssfff")+".db");store.Backup(safety);store.Dispose();
   try {File.Copy(dlg.FileName,dataPath,true);store=new Store(dataPath);fleet=store.Fleet;reports=store.Reports();if(reports.Count==0)throw new IOException("Backup contains no reports.");}
   catch {if(store!=null)store.Dispose();File.Copy(safety,dataPath,true);store=new Store(dataPath);fleet=store.Fleet;reports=store.Reports();throw;}
   editing=false;dirty=false;isNew=false;ReloadLists();ApplyTheme();LoadReport(reports.First());RefreshHistory();RefreshFleet();Page("Dashboard");SetFooter("Database restored. Safety copy: "+safety);RecoverDraft();
  }
  private void RefreshFleet() {Find<DataGrid>("FleetGrid").ItemsSource=fleet.Vessels.OrderBy(v=>v.Order).ToList();}
  private Vessel SelectedVessel() {return Find<DataGrid>("FleetGrid").SelectedItem as Vessel;}
  private void SaveFleet() {store.Fleet=fleet;RefreshFleet();SetFooter("Fleet settings saved for new reports. Use My vessel lists to assign new vessels.");}
  private void AddVessel() {
   string name=InputDialog("Add vessel","Vessel name","");if(name==null)return;name=name.Trim();if(!ValidVesselName(name,null))return;
   fleet.Vessels.Add(new Vessel{Name=name,Order=fleet.Vessels.Count+1});SaveFleet();
  }
  private bool ValidVesselName(string name,string id) {if(name.Length==0 || name.Length>100 || fleet.Vessels.Any(v=>v.Id!=id && v.Name.Equals(name,StringComparison.OrdinalIgnoreCase))) {MessageBox.Show(window,"Enter a unique vessel name, 1–100 characters.");return false;}return true;}
  private void RenameVessel() {var vessel=SelectedVessel();if(vessel==null)return;string name=InputDialog("Rename vessel","New name",vessel.Name);if(name==null)return;name=name.Trim();if(!ValidVesselName(name,vessel.Id))return;vessel.Name=name;SaveFleet();}
  private void ArchiveVessel() {var vessel=SelectedVessel();if(vessel==null)return;if(MessageBox.Show(window,(vessel.Archived?"Reactivate ":"Archive ")+vessel.Name+"? Historical reports remain available.","Fleet management",MessageBoxButton.YesNo)!=MessageBoxResult.Yes)return;vessel.Archived=!vessel.Archived;SaveFleet();}
  private void MoveVessel(int delta) {var vessel=SelectedVessel();if(vessel==null)return;var list=fleet.Vessels.OrderBy(v=>v.Order).ToList();int index=list.IndexOf(vessel),target=index+delta;if(target<0 || target>=list.Count)return;list.RemoveAt(index);list.Insert(target,vessel);for(int i=0;i<list.Count;i++)list[i].Order=i+1;SaveFleet();Find<DataGrid>("FleetGrid").SelectedItem=vessel;}
  private void AddService() {
   string name=InputDialog("Add service type","Service name (letters, digits, spaces, '-' and '_')","");if(name==null)return;name=name.Trim();
   if(name.Length==0 || name.Length>35 || name.Any(c=>!char.IsLetterOrDigit(c)&&c!=' '&&c!='-'&&c!='_') || fleet.Services.Any(s=>s.Equals(name,StringComparison.OrdinalIgnoreCase))) {MessageBox.Show(window,"Use a unique service name, up to 35 characters, with letters, digits, spaces, '-' or '_'.");return;}
   fleet.Services.Add(name);SaveFleet();
  }
  private Window Dialog(string title,double width,double height) {return new Window{Title=title,Owner=window,Width=width,Height=height,MinWidth=width,MinHeight=height,WindowStartupLocation=WindowStartupLocation.CenterOwner,Background=(Brush)window.Resources["Bg"],Foreground=(Brush)window.Resources["Text"],FontFamily=new FontFamily("Segoe UI"),FontSize=13,Resources=window.Resources};}
  private void Equipment() {
   var vessel=SelectedVessel();if(vessel==null)return;var dialog=Dialog("Equipment · "+vessel.Name,520,460);var dock=new DockPanel{Margin=new Thickness(22)};dialog.Content=dock;
   var save=new Button{Content="Save equipment",HorizontalAlignment=HorizontalAlignment.Right,Margin=new Thickness(0,16,0,0)};DockPanel.SetDock(save,Dock.Bottom);dock.Children.Add(save);
   var stack=new StackPanel();var scroll=new ScrollViewer{Content=stack,VerticalScrollBarVisibility=ScrollBarVisibility.Auto};dock.Children.Add(scroll);
   stack.Children.Add(new TextBlock{Text="Installation information is separate from daily service status.",TextWrapping=TextWrapping.Wrap,Margin=new Thickness(0,0,0,15)});
   var inputs=new Dictionary<string,ComboBox>();
   foreach(var svc in fleet.Services) {stack.Children.Add(new TextBlock{Text=svc,Margin=new Thickness(0,6,0,6)});string value;vessel.Equipment.TryGetValue(svc,out value);var input=new ComboBox{ItemsSource=new[]{"Unknown","Installed","Not Installed","Not Delivered"},SelectedItem=value??"Unknown"};inputs[svc]=input;stack.Children.Add(input);}
   save.Click+=(s,e)=>Safe(()=>{foreach(var pair in inputs)vessel.Equipment[pair.Key]=(string)pair.Value.SelectedItem;SaveFleet();dialog.Close();});dialog.ShowDialog();
  }
  private string InputDialog(string title,string label,string value) {
   var dialog=Dialog(title,520,230);dialog.ResizeMode=ResizeMode.NoResize;var panel=new StackPanel{Margin=new Thickness(24)};dialog.Content=panel;panel.Children.Add(new TextBlock{Text=label,Margin=new Thickness(0,0,0,12),TextWrapping=TextWrapping.Wrap});
   var input=new TextBox{Text=value,MaxLength=100};panel.Children.Add(input);var save=new Button{Content="Save",IsDefault=true,HorizontalAlignment=HorizontalAlignment.Right,Margin=new Thickness(0,20,0,0)};panel.Children.Add(save);save.Click+=(s,e)=>{dialog.DialogResult=true;};dialog.Loaded+=(s,e)=>{input.Focus();input.SelectAll();};return dialog.ShowDialog()==true?input.Text:null;
  }
  private DateTime? DateDialog(){return ChooseReportMoment();}
  private void TextDialog(string title,string text,bool whatsApp) {
   var dialog=Dialog(title,850,700);var dock=new DockPanel{Margin=new Thickness(20)};dialog.Content=dock;
   var bar=new StackPanel{Orientation=Orientation.Horizontal,Margin=new Thickness(0,14,0,0)};DockPanel.SetDock(bar,Dock.Bottom);dock.Children.Add(bar);
   var copy=new Button{Content="Copy to Clipboard"};var export=new Button{Content="Save as TXT"};var close=new Button{Content="Close",IsCancel=true};bar.Children.Add(copy);bar.Children.Add(export);bar.Children.Add(close);
   var box=new TextBox{Text=text,IsReadOnly=true,AcceptsReturn=true,TextWrapping=TextWrapping.Wrap,VerticalScrollBarVisibility=ScrollBarVisibility.Auto,FontSize=14,Padding=new Thickness(14)};dock.Children.Add(box);
   copy.Click+=(s,e)=>Safe(()=>{Clipboard.SetText(box.Text);copy.Content="Copied ✓";});
   export.Click+=(s,e)=>Safe(()=>{var save=new SaveFileDialog{Filter="Text file (*.txt)|*.txt",FileName=(whatsApp?"WhatsApp-Report-":"Report-Comparison-")+current.Date+"-"+current.Time.Replace(':','-')+".txt"};if(save.ShowDialog(dialog)==true)File.WriteAllText(save.FileName,box.Text,new UTF8Encoding(true));});
   close.Click+=(s,e)=>dialog.Close();dialog.ShowDialog();
  }
 }
 public static class Program {
  [STAThread] public static int Main(string[] args) {
   if(args.Length>0 && args[0]=="--self-test")return SelfTests.Run(args.Length>1?args[1]:Path.Combine(Path.GetTempPath(),"FleetMonitorTest-"+Guid.NewGuid().ToString("N")),args.Length>2?args[2]:null);
   string root=AppDomain.CurrentDomain.BaseDirectory;
   string data=DatabasePath(root,Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData));
   int arg=Array.IndexOf(args,"--data");if(arg>=0 && arg+1<args.Length)data=Path.GetFullPath(args[arg+1]);
   bool created;using(var mutex=new Mutex(true,"Local\\FleetConnectivityMonitor-"+StableHash(data.ToLowerInvariant()),out created)) {
    if(!created){MessageBox.Show("Fleet Monitor is already running for this database.","Fleet Monitor");return 0;}
    try {new Controller(data).Run();return 0;}
    catch(Exception e){MessageBox.Show("Fleet Monitor could not start.\n\n"+e.Message+"\n\nDatabase: "+data,"Fleet Monitor",MessageBoxButton.OK,MessageBoxImage.Error);return 1;}
   }
  }
  public static string DatabasePath(string root,string local) {return File.Exists(Path.Combine(root,"installed.mode"))?Path.Combine(local,"Fleet Connectivity Monitor","Data","fleet.db"):Path.Combine(root,"Data","fleet.db");}
  private static string StableHash(string value) {using(var hash=System.Security.Cryptography.SHA256.Create())return BitConverter.ToString(hash.ComputeHash(Encoding.UTF8.GetBytes(value))).Replace("-","").Substring(0,24);}
 }
}
