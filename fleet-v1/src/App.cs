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
  public string Date {get;set;} public int Total{get;set;} public int Online{get;set;} public int Degraded{get;set;} public int Offline{get;set;} public string Saved{get;set;}
 }
 public class Controller {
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
   Click("WhatsAppButton",()=>{Commit();TextDialog("WhatsApp report"+(editing?" · unsaved draft":""),Logic.WhatsApp(current),true);});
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
   Find<DataGrid>("VesselsGrid").CellEditEnding+=(s,e)=>{if(editing)ScheduleDraft();};
   window.Closing+=OnClosing;
   autosave=new DispatcherTimer {Interval=TimeSpan.FromMilliseconds(700)};autosave.Tick+=(s,e)=>Safe(FlushDraft);
   ApplyTheme();LoadReport(reports.First());RefreshHistory();RefreshFleet();Page("Dashboard");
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
  private void LoadReport(Report report) {
   loading=true;current=Codec.Clone(report);original=Codec.Clone(report);rows=new ObservableCollection<VesselRow>(current.Vessels.Select(v=>new VesselRow(v)));
   foreach(var row in rows) row.OnChanged=()=>RowChanged(row);
   BuildColumns();Find<DataGrid>("VesselsGrid").ItemsSource=rows;
   Find<ComboBox>("ServiceFilter").ItemsSource=new[]{"All services"}.Concat(current.Services.Select(s=>"Unavailable: "+s)).ToList();Find<ComboBox>("ServiceFilter").SelectedIndex=0;
   loading=false;UpdateMetrics();UpdateControls();Filter();
  }
  private void BuildColumns() {
   var grid=Find<DataGrid>("VesselsGrid");grid.Columns.Clear();
   grid.Columns.Add(TextColumn("Vessel","Name",140,true));
   var overall=TextColumn("Overall Status","Overall",125,true);overall.ElementStyle=ColoredText("Overall");grid.Columns.Add(overall);
   overrideColumn=new DataGridComboBoxColumn {Header="Overall override",Width=130,ItemsSource=Logic.OverallChoices,SelectedItemBinding=Bind("Override"),Visibility=editing?Visibility.Visible:Visibility.Collapsed}; grid.Columns.Add(overrideColumn);
   foreach(var svc in current.Services) {
    var column=new DataGridComboBoxColumn{Header=svc,Width=135,ItemsSource=Logic.Statuses,SelectedItemBinding=Bind("["+svc+"]")};
    var style=new Style(typeof(ComboBox));style.Setters.Add(new Setter(UIElement.IsHitTestVisibleProperty,false));style.Setters.Add(new Setter(UIElement.FocusableProperty,false));style.Setters.Add(new Setter(Control.ForegroundProperty,new Binding("["+svc+"]"){Converter=new StatusBrush()}));style.Setters.Add(new Setter(Control.BackgroundProperty,Brushes.Transparent));style.Setters.Add(new Setter(Control.BorderThicknessProperty,new Thickness(0)));column.ElementStyle=style;
    grid.Columns.Add(column);
   }
   grid.Columns.Add(TextColumn("Location","Location",230,false));grid.Columns.Add(TextColumn("Remarks","Remarks",350,false));
   grid.Columns.Add(TextColumn("Issue days¹","IssueDays",100,true));grid.Columns.Add(TextColumn("Last status change¹","LastChange",145,true));grid.Columns.Add(TextColumn("Data warning","Warning",320,true));
   grid.FrozenColumnCount=2;
  }
  private Style ColoredText(string path) {var style=new Style(typeof(TextBlock));style.Setters.Add(new Setter(TextBlock.ForegroundProperty,new Binding(path){Converter=new StatusBrush()}));style.Setters.Add(new Setter(TextBlock.FontWeightProperty,FontWeights.SemiBold));return style;}
  private Binding Bind(string path) {return new Binding(path){Mode=BindingMode.TwoWay,UpdateSourceTrigger=UpdateSourceTrigger.PropertyChanged};}
  private DataGridTextColumn TextColumn(string header,string path,double width,bool readOnly) {return new DataGridTextColumn{Header=header,Binding=readOnly?new Binding(path):Bind(path),Width=width,IsReadOnly=readOnly};}
  private void RowChanged(VesselRow row) {if(loading)return;dirty=true;UpdateMetrics();ScheduleDraft();}
  private void UpdateMetrics() {
   if(current==null)return;
   int total=current.Vessels.Count, online=current.Vessels.Count(v=>Logic.Overall(v)=="Online"), degraded=current.Vessels.Count(v=>Logic.Overall(v)=="Degraded"), offline=current.Vessels.Count(v=>Logic.Overall(v)=="Offline"),unknown=total-online-degraded-offline;
   Find<TextBlock>("TotalValue").Text=total.ToString();Find<TextBlock>("OnlineValue").Text=online.ToString();Find<TextBlock>("DegradedValue").Text=degraded.ToString();Find<TextBlock>("OfflineValue").Text=offline.ToString();
   Find<TextBlock>("AvailabilityValue").Text=total==0?"—":((online+degraded)*100.0/total).ToString("0.0",CultureInfo.InvariantCulture)+"%";
   var distribution=Find<Grid>("Distribution"); distribution.Children.Clear();distribution.ColumnDefinitions.Clear();int col=0;
   foreach(var pair in new[]{Tuple.Create(online,"#25B88B"),Tuple.Create(degraded,"#E6B343"),Tuple.Create(offline,"#ED667A"),Tuple.Create(unknown,"#8597AE")}) {
    distribution.ColumnDefinitions.Add(new ColumnDefinition{Width=new GridLength(pair.Item1,GridUnitType.Star)});
    var rect=new System.Windows.Shapes.Rectangle{Fill=new SolidColorBrush((Color)ColorConverter.ConvertFromString(pair.Item2)),RadiusX=3,RadiusY=3};Grid.SetColumn(rect,col++);distribution.Children.Add(rect);
   }
   Find<TextBlock>("DistributionLabel").Text=online+" online   ·   "+degraded+" degraded   ·   "+offline+" offline   ·   "+unknown+" unknown";
   var services=Find<WrapPanel>("ServiceSummary");services.Children.Clear();
   foreach(var svc in current.Services) services.Children.Add(new TextBlock{Text=svc+"  "+current.Vessels.Count(v=>v.Services.ContainsKey(svc)&&Logic.Bad(v.Services[svc])),Margin=new Thickness(0,3,18,3),FontWeight=FontWeights.SemiBold});
   var warnings=current.Vessels.Select(v=>new{v.Name,Text=Logic.Warning(v)}).Where(w=>w.Text!="").ToList();
   Find<Border>("WarningBox").Visibility=warnings.Count==0?Visibility.Collapsed:Visibility.Visible;
   Find<TextBlock>("WarningText").Text="⚠  "+string.Join("   •   ",warnings.Select(w=>w.Name+": "+w.Text));
   Report previous=Logic.Earlier(reports,current).FirstOrDefault();
   foreach(var row in rows) {
    var prev=previous==null?null:previous.Vessels.FirstOrDefault(v=>v.VesselId==row.Data.VesselId);
    row.Changed=prev!=null && Codec.Json(prev)!=Codec.Json(row.Data);
    DateTime since=DateTime.ParseExact(current.Date,"yyyy-MM-dd",CultureInfo.InvariantCulture); DateTime last=since;
    bool problem=Logic.Problem(row.Overall)||row.Data.Services.Values.Any(Logic.Bad);bool findingIssue=problem,findingChange=true;
    string key=Logic.StatusKey(row.Data);
    foreach(var r in Logic.Earlier(reports,current)) {
     var v=r.Vessels.FirstOrDefault(x=>x.VesselId==row.Data.VesselId);if(v==null)break;
     DateTime day=DateTime.ParseExact(r.Date,"yyyy-MM-dd",CultureInfo.InvariantCulture);
     if(findingChange) {if(Logic.StatusKey(v)==key)last=day;else findingChange=false;}
     if(findingIssue) {if(Logic.Problem(Logic.Overall(v))||v.Services.Values.Any(Logic.Bad))since=day;else findingIssue=false;}
     if(!findingIssue && !findingChange)break;
    }
    row.IssueDays=problem?((DateTime.ParseExact(current.Date,"yyyy-MM-dd",CultureInfo.InvariantCulture)-since).Days+1).ToString():"—";
    row.LastChange=last.ToString("yyyy-MM-dd");row.Refresh();
   }
   Find<TextBlock>("ReportDateLabel").Text=current.Date;Find<TextBlock>("DraftLabel").Text=editing?(dirty?"● Unsaved draft":"Editing report"):"";
   if(!editing)SetFooter("Saved locally · "+dataPath+"  |  Blue rows: changed since previous report.  ¹ Based on recorded observations; gaps are not verified.");
  }
  private void UpdateControls() {
   Find<DataGrid>("VesselsGrid").IsReadOnly=!editing;
   Find<Button>("EditButton").Visibility=editing?Visibility.Collapsed:Visibility.Visible;
   Find<Button>("SaveButton").Visibility=editing?Visibility.Visible:Visibility.Collapsed;
   Find<Button>("CancelButton").Visibility=editing?Visibility.Visible:Visibility.Collapsed;
   if(overrideColumn!=null)overrideColumn.Visibility=editing?Visibility.Visible:Visibility.Collapsed;
  }
  private void Filter() {
   if(loading || rows==null)return;var view=CollectionViewSource.GetDefaultView(rows);if(view==null)return;
   var grid=Find<DataGrid>("VesselsGrid"); if(grid.Items is IEditableCollectionView && ((IEditableCollectionView)grid.Items).IsEditingItem){Commit();if(((IEditableCollectionView)grid.Items).IsEditingItem)return;}
   string query=Find<TextBox>("SearchBox").Text.Trim(),status=Find<ComboBox>("StatusFilter").SelectedItem as string,svc=Find<ComboBox>("ServiceFilter").SelectedItem as string;
   bool only=Find<CheckBox>("ProblemsOnly").IsChecked==true;
   view.Filter=obj=>{var row=(VesselRow)obj;return row.Name.IndexOf(query,StringComparison.OrdinalIgnoreCase)>=0 && (status==null || status=="All statuses" || status==row.Overall) && (!only || Logic.Problem(row.Overall) || row.Data.Services.Values.Any(Logic.Bad)) && (svc==null || svc=="All services" || Logic.Bad(row[svc.Substring("Unavailable: ".Length)]));};
  }
  private void Commit() {var grid=Find<DataGrid>("VesselsGrid");grid.CommitEdit(DataGridEditingUnit.Cell,true);grid.CommitEdit(DataGridEditingUnit.Row,true);}
  private void ScheduleDraft() {if(!editing)return;draftPending=true;autosave.Stop();autosave.Start();}
  private void FlushDraft() {autosave.Stop();if(!editing || !draftPending)return;store.Set("draft",Codec.Json(new Draft{Report=current,IsNew=isNew}));draftPending=false;SetFooter("Draft autosaved locally at "+DateTime.Now.ToString("HH:mm:ss")+" · Use Save Report to add it to history.");}
  private void RecoverDraft() {
   string json=store.Get("draft");if(json==null)return;Draft draft=Codec.Read<Draft>(json);
   if(MessageBox.Show(window,"An autosaved draft for "+draft.Report.Date+" was found. Restore it?","Recover draft",MessageBoxButton.YesNo,MessageBoxImage.Question)==MessageBoxResult.Yes) {
    editing=true;isNew=draft.IsNew;dirty=true;LoadReport(draft.Report);UpdateControls();SetFooter("Recovered autosaved draft. Review changes and select Save Report.");
   } else store.DeleteDraft();
  }
  private bool ResolveDraft() {
   Commit();if(!editing)return true;
   var answer=MessageBox.Show(window,"Save this report before switching?\nYes: save report. No: discard this draft. Cancel: keep editing.","Unsaved report",MessageBoxButton.YesNoCancel,MessageBoxImage.Question);
   if(answer==MessageBoxResult.Cancel)return false;if(answer==MessageBoxResult.Yes)return SaveReport();
   autosave.Stop();draftPending=false;store.DeleteDraft();editing=false;dirty=false;LoadReport(isNew?reports.First():original);return true;
  }
  private void NewReport() {
   if(!ResolveDraft())return;
   DateTime? chosen=DateDialog();if(!chosen.HasValue){UpdateControls();return;}
   string date=chosen.Value.ToString("yyyy-MM-dd");
   if(reports.Any(r=>r.Date==date)) {MessageBox.Show(window,"A report already exists for this date. Open it in Report History and choose Edit report.","Date already used");UpdateControls();return;}
   var report=Logic.NewReport(fleet,reports.FirstOrDefault(),date);editing=true;isNew=true;dirty=true;LoadReport(report);Page("Dashboard");ScheduleDraft();
   SetFooter("New report copied from "+(reports.Count==0?"fleet configuration":reports[0].Date)+". Click a cell to edit; use Overall override for manual status.");
  }
  private void EditReport() {editing=true;isNew=false;dirty=false;original=Codec.Clone(current);UpdateControls();SetFooter("Editing "+current.Date+". Click cells to edit. Auto calculates overall status; a manual override takes precedence.");}
  private bool SaveReport() {
   if(!editing)return true;Commit();
   if(!isNew && MessageBox.Show(window,"Save changes to the existing report for "+current.Date+"? Other dates will remain unchanged.","Update historical report",MessageBoxButton.YesNo,MessageBoxImage.Question)!=MessageBoxResult.Yes)return false;
   store.Save(current,isNew);autosave.Stop();draftPending=false;editing=false;dirty=false;reports=store.Reports();LoadReport(reports.First(r=>r.Date==current.Date));RefreshHistory();SetFooter("Report saved · "+current.Date+" · "+current.Saved);return true;
  }
  private void Discard() {
   if(MessageBox.Show(window,"Discard the current draft? Saved reports will remain unchanged.","Discard draft",MessageBoxButton.YesNo,MessageBoxImage.Question)!=MessageBoxResult.Yes)return;
   autosave.Stop();draftPending=false;store.DeleteDraft();editing=false;dirty=false;LoadReport(isNew?reports.First():original);
  }
  private void OnClosing(object sender,CancelEventArgs e) {
   if(closingForUpdate)return;
   try {
    Commit();if(!editing)return;
    var answer=MessageBox.Show(window,"This report is being edited.\nYes: save report and close. No: keep an autosaved draft and close. Cancel: continue editing.","Unsaved report",MessageBoxButton.YesNoCancel,MessageBoxImage.Question);
    if(answer==MessageBoxResult.Cancel){e.Cancel=true;return;}
    if(answer==MessageBoxResult.Yes){if(!SaveReport())e.Cancel=true;}
    else {draftPending=true;FlushDraft();}
   } catch(Exception ex) {e.Cancel=true;MessageBox.Show(window,"Could not save: "+ex.Message);}
  }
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
  private void RefreshHistory() {
   Find<DataGrid>("HistoryGrid").ItemsSource=reports.Select(r=>new HistoryRow{Date=r.Date,Total=r.Vessels.Count,Online=r.Vessels.Count(v=>Logic.Overall(v)=="Online"),Degraded=r.Vessels.Count(v=>Logic.Overall(v)=="Degraded"),Offline=r.Vessels.Count(v=>Logic.Overall(v)=="Offline"),Saved=r.Saved}).ToList();
   var dates=reports.Select(r=>r.Date).ToList();Find<ComboBox>("CompareA").ItemsSource=dates;Find<ComboBox>("CompareB").ItemsSource=dates;Find<ComboBox>("CompareA").SelectedIndex=dates.Count>1?1:0;Find<ComboBox>("CompareB").SelectedIndex=0;
  }
  private void OpenHistory() {var item=Find<DataGrid>("HistoryGrid").SelectedItem as HistoryRow;if(item==null)return;if(!ResolveDraft())return;LoadReport(reports.First(r=>r.Date==item.Date));Page("Dashboard");}
  private void Compare() {string a=Find<ComboBox>("CompareA").SelectedItem as string,b=Find<ComboBox>("CompareB").SelectedItem as string;if(a==null || b==null)return;TextDialog("Report comparison",Logic.Compare(reports.First(r=>r.Date==a),reports.First(r=>r.Date==b)),false);}
  private void ExportCsv() {
   Commit();var dlg=new SaveFileDialog{Filter="CSV for Excel (*.csv)|*.csv",FileName="Fleet-Report-"+current.Date+(editing?"-DRAFT":"")+".csv"};
   if(dlg.ShowDialog(window)==true) {File.WriteAllText(dlg.FileName,Logic.Csv(current),new UTF8Encoding(true));SetFooter("CSV exported · "+dlg.FileName);}
  }
  private void Backup() {
   Commit();if(editing){draftPending=true;FlushDraft();}var dlg=new SaveFileDialog{Filter="Fleet Monitor backup (*.db)|*.db",FileName="Fleet-Backup-"+DateTime.Now.ToString("yyyyMMdd-HHmmss")+".db"};
   if(dlg.ShowDialog(window)==true) {store.Backup(dlg.FileName);SetFooter("Database backup saved · "+dlg.FileName);MessageBox.Show(window,"Backup completed. Includes saved reports, fleet settings and any autosaved draft.","Backup complete");}
  }
  private void Restore() {
   var dlg=new OpenFileDialog{Filter="Fleet Monitor backup (*.db)|*.db"};if(dlg.ShowDialog(window)!=true)return;
   if(Path.GetFullPath(dlg.FileName).Equals(dataPath,StringComparison.OrdinalIgnoreCase)){MessageBox.Show(window,"Choose a backup file, not the active database.");return;}
   Store.ValidateBackup(dlg.FileName);
   if(MessageBox.Show(window,"Replace the current database with this backup?\nAn automatic safety backup will be kept in the Backups folder. The current draft will be included in that safety copy.","Restore database",MessageBoxButton.YesNo,MessageBoxImage.Warning)!=MessageBoxResult.Yes)return;
   Commit();if(editing){draftPending=true;FlushDraft();}autosave.Stop();draftPending=false;
   string folder=Path.Combine(Path.GetDirectoryName(dataPath),"Backups");Directory.CreateDirectory(folder);string safety=Path.Combine(folder,"Before-restore-"+DateTime.Now.ToString("yyyyMMdd-HHmmssfff")+".db");store.Backup(safety);store.Dispose();
   try {File.Copy(dlg.FileName,dataPath,true);store=new Store(dataPath);fleet=store.Fleet;reports=store.Reports();if(reports.Count==0)throw new IOException("Backup contains no reports.");}
   catch {if(store!=null)store.Dispose();File.Copy(safety,dataPath,true);store=new Store(dataPath);fleet=store.Fleet;reports=store.Reports();throw;}
   editing=false;dirty=false;ApplyTheme();LoadReport(reports.First());RefreshHistory();RefreshFleet();Page("Dashboard");SetFooter("Database restored. Safety copy: "+safety);RecoverDraft();
  }
  private void RefreshFleet() {Find<DataGrid>("FleetGrid").ItemsSource=fleet.Vessels.OrderBy(v=>v.Order).ToList();}
  private Vessel SelectedVessel() {return Find<DataGrid>("FleetGrid").SelectedItem as Vessel;}
  private void SaveFleet() {store.Fleet=fleet;RefreshFleet();SetFooter("Fleet settings saved. Changes apply when creating a new report.");}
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
  private DateTime? DateDialog() {
   var dialog=Dialog("New Status Report",480,290);dialog.ResizeMode=ResizeMode.NoResize;var panel=new StackPanel{Margin=new Thickness(24)};dialog.Content=panel;
   panel.Children.Add(new TextBlock{Text="Select report date",FontSize=19,Margin=new Thickness(0,0,0,14)});
   var picker=new DatePicker{SelectedDate=DateTime.Today,SelectedDateFormat=DatePickerFormat.Long,Foreground=Brushes.Black};panel.Children.Add(picker);
   panel.Children.Add(new TextBlock{Text="Statuses are copied from the latest saved report. Existing dates cannot be overwritten by a new report.",TextWrapping=TextWrapping.Wrap,Margin=new Thickness(0,14,0,18)});
   var create=new Button{Content="Create draft",IsDefault=true,HorizontalAlignment=HorizontalAlignment.Right};panel.Children.Add(create);create.Click+=(s,e)=>{if(picker.SelectedDate.HasValue)dialog.DialogResult=true;};return dialog.ShowDialog()==true?picker.SelectedDate:null;
  }
  private void TextDialog(string title,string text,bool whatsApp) {
   var dialog=Dialog(title,850,700);var dock=new DockPanel{Margin=new Thickness(20)};dialog.Content=dock;
   var bar=new StackPanel{Orientation=Orientation.Horizontal,Margin=new Thickness(0,14,0,0)};DockPanel.SetDock(bar,Dock.Bottom);dock.Children.Add(bar);
   var copy=new Button{Content="Copy to Clipboard"};var export=new Button{Content="Save as TXT"};var close=new Button{Content="Close",IsCancel=true};bar.Children.Add(copy);bar.Children.Add(export);bar.Children.Add(close);
   var box=new TextBox{Text=text,IsReadOnly=true,AcceptsReturn=true,TextWrapping=TextWrapping.Wrap,VerticalScrollBarVisibility=ScrollBarVisibility.Auto,FontSize=14,Padding=new Thickness(14)};dock.Children.Add(box);
   copy.Click+=(s,e)=>Safe(()=>{Clipboard.SetText(box.Text);copy.Content="Copied ✓";});
   export.Click+=(s,e)=>Safe(()=>{var save=new SaveFileDialog{Filter="Text file (*.txt)|*.txt",FileName=(whatsApp?"WhatsApp-Report-":"Report-Comparison-")+current.Date+".txt"};if(save.ShowDialog(dialog)==true)File.WriteAllText(save.FileName,box.Text,new UTF8Encoding(true));});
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
