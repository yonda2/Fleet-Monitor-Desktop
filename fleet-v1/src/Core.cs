using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;
using System.Web.Script.Serialization;

namespace FleetMonitor {
 public static class Codec {
  public static string Json(object value) { return new JavaScriptSerializer { MaxJsonLength = 16000000 }.Serialize(value); }
  public static T Read<T>(string value) { return new JavaScriptSerializer { MaxJsonLength = 16000000 }.Deserialize<T>(value); }
  public static T Clone<T>(T value) { return Read<T>(Json(value)); }
 }
 public class Vessel {
  public string Id { get; set; }
  public string Name { get; set; }
  public bool Archived { get; set; }
  public int Order { get; set; }
  public Dictionary<string,string> Equipment { get; set; }
  public string EquipmentSummary { get { return string.Join(" · ", Equipment.Select(x=>x.Key+": "+x.Value)); } }
  public Vessel() { Id = Guid.NewGuid().ToString("N"); Equipment = new Dictionary<string,string>(); }
 }
 public class FleetConfig {
  public List<string> Services { get; set; }
  public List<Vessel> Vessels { get; set; }
  public bool LightTheme { get; set; }
 }
 public class Snapshot {
  public string VesselId { get; set; }
  public string Name { get; set; }
  public Dictionary<string,string> Services { get; set; }
  public Dictionary<string,string> Equipment { get; set; }
  public string Override { get; set; }
  public string Location { get; set; }
  public string Remarks { get; set; }
  public Snapshot() { Services=new Dictionary<string,string>(); Equipment=new Dictionary<string,string>(); Override="Auto"; Location=""; Remarks=""; }
 }
 public class Report {
  public string Date { get; set; }
  public string Saved { get; set; }
  public List<string> Services { get; set; }
  public List<Snapshot> Vessels { get; set; }
 }
 public class Draft {
  public Report Report { get; set; }
  public bool IsNew { get; set; }
 }
 public class SeedPackage {
  public FleetConfig Fleet {get;set;}
  public Report InitialReport {get;set;}
 }
 public static class Logic {
  public static readonly string[] Statuses={"Online","Degraded","Offline","Not Installed","Not Delivered","Unknown","Offline/Not Installed"};
  public static readonly string[] OverallChoices={"Auto","Online","Degraded","Offline","Unknown"};
  public static bool Bad(string s) { return s=="Offline" || s=="Degraded" || s=="Not Delivered" || s=="Offline/Not Installed"; }
  public static bool Problem(string s) { return s=="Degraded" || s=="Offline"; }
  public static string Overall(Snapshot v) {
   if(v.Override!="Auto" && !string.IsNullOrEmpty(v.Override)) return v.Override;
   var active=v.Services.Values.Where(s=>s!="Not Installed").ToList();
   if(active.Count==0 || active.All(s=>s=="Unknown")) return "Unknown";
   if(active.All(s=>s=="Offline" || s=="Not Delivered" || s=="Offline/Not Installed")) return "Offline";
   if(active.Any(Bad)) return "Degraded";
   if(active.Any(s=>s=="Unknown")) return "Unknown";
   return "Online";
  }
  public static string Warning(Snapshot v) {
   var warnings=new List<string>(); string remark=(v.Remarks??"").ToLowerInvariant();
   bool owNotDelivered=remark.Contains("ow not delivered") || remark.Contains("oneweb not delivered");
   if(owNotDelivered && v.Services.ContainsKey("OneWeb") && v.Services["OneWeb"]=="Online") warnings.Add("OneWeb is Online but remarks say equipment was not delivered.");
   foreach(var svc in v.Services) {
    string eq; if(v.Equipment.TryGetValue(svc.Key,out eq) && (eq=="Not Installed" || eq=="Not Delivered") && svc.Value=="Online") warnings.Add(svc.Key+" is Online but equipment is "+eq+".");
   }
   return string.Join(" ",warnings);
  }
  public static string WhatsApp(Report r) {
   var b=new StringBuilder(); b.AppendLine("Fleet Connectivity Report — "+r.Date); b.AppendLine();
   foreach(var v in r.Vessels) {
    string overall=Overall(v); string symbol=overall=="Online"?"🟢":overall=="Degraded"?"🟡":overall=="Offline"?"🔴":"⚪";
    b.Append(v.Name+" - "+symbol+" "+overall);
    if(overall!="Online") {
     b.Append(". "+string.Join(", ",r.Services.Select(s=>s+" - "+(v.Services.ContainsKey(s)?v.Services[s]:"Unknown"))));
     if(!string.IsNullOrWhiteSpace(v.Location) || !string.IsNullOrWhiteSpace(v.Remarks)) b.Append(" (Location: "+(string.IsNullOrWhiteSpace(v.Location)?"Unknown":v.Location)+(string.IsNullOrWhiteSpace(v.Remarks)?"":" / "+v.Remarks)+")");
    }
    b.AppendLine(); b.AppendLine();
   }
   b.AppendLine("Total Vessels: "+r.Vessels.Count+" | Online: "+r.Vessels.Count(v=>Overall(v)=="Online")+" | Degraded: "+r.Vessels.Count(v=>Overall(v)=="Degraded")+" | Offline: "+r.Vessels.Count(v=>Overall(v)=="Offline")+" | Unknown: "+r.Vessels.Count(v=>Overall(v)=="Unknown"));
   var warns=r.Vessels.Where(v=>Warning(v)!="").Select(v=>v.Name+": "+Warning(v)).ToList();
   if(warns.Count>0) { b.AppendLine(); b.AppendLine("Data warnings:"); foreach(var w in warns) b.AppendLine("⚠ "+w); }
   return b.ToString();
  }
  public static Report NewReport(FleetConfig fleet,Report last,string date) {
   var report=new Report { Date=date, Saved="", Services=fleet.Services.ToList(), Vessels=new List<Snapshot>() };
   foreach(var vessel in fleet.Vessels.Where(v=>!v.Archived).OrderBy(v=>v.Order)) {
    Snapshot old=last==null?null:last.Vessels.FirstOrDefault(v=>v.VesselId==vessel.Id);
    var row=old==null?new Snapshot():Codec.Clone(old);
    row.VesselId=vessel.Id; row.Name=vessel.Name; row.Equipment=new Dictionary<string,string>(vessel.Equipment);
    foreach(var svc in report.Services) if(!row.Services.ContainsKey(svc)) row.Services[svc]="Unknown";
    report.Vessels.Add(row);
   }
   return report;
  }
  public static string Csv(Report report) {
   var rows=new List<List<string>>();
   rows.Add(new List<string> { "Report Date","Vessel","Overall Status","Overall Override" }.Concat(report.Services).Concat(new[]{"Location","Remarks","Data Warning"}).ToList());
   foreach(var v in report.Vessels) rows.Add(new List<string>{report.Date,v.Name,Overall(v),v.Override}.Concat(report.Services.Select(s=>v.Services.ContainsKey(s)?v.Services[s]:"Unknown")).Concat(new[]{v.Location,v.Remarks,Warning(v)}).ToList());
   return string.Join("\r\n",rows.Select(row=>string.Join(",",row.Select(x=>"\""+SafeCsv(x).Replace("\"","\"\"")+"\""))))+"\r\n";
  }
  private static string SafeCsv(string s) { s=s??""; string trimmed=s.TrimStart(); return trimmed.Length>0 && "=+-@\t\r".IndexOf(trimmed[0])>=0?"'"+s:s; }
  public static string Compare(Report a, Report b) {
   var text=new StringBuilder("Report comparison: "+a.Date+" → "+b.Date+"\r\n\r\n"); int count=0;
   foreach(var now in b.Vessels) {
    var old=a.Vessels.FirstOrDefault(v=>v.VesselId==now.VesselId);
    if(old==null) { text.AppendLine(now.Name+": added to report"); count++; continue; }
    var changes=new List<string>();
    if(old.Name!=now.Name) changes.Add("Vessel name: "+old.Name+" → "+now.Name);
    if(Overall(old)!=Overall(now)) changes.Add("Overall: "+Overall(old)+" → "+Overall(now));
    if(old.Override!=now.Override) changes.Add("Override: "+old.Override+" → "+now.Override);
    foreach(var svc in a.Services.Union(b.Services)) {
     string before=old.Services.ContainsKey(svc)?old.Services[svc]:"[not in report]";
     string after=now.Services.ContainsKey(svc)?now.Services[svc]:"[not in report]";
     if(before!=after) changes.Add(svc+": "+before+" → "+after);
    }
    if(old.Location!=now.Location) changes.Add("Location: "+old.Location+" → "+now.Location);
    if(old.Remarks!=now.Remarks) changes.Add("Remarks: "+old.Remarks+" → "+now.Remarks);
    if(Codec.Json(old.Equipment)!=Codec.Json(now.Equipment)) changes.Add("Equipment configuration changed");
    if(changes.Count>0) { count++; text.AppendLine(now.Name); foreach(var c in changes) text.AppendLine("  "+c); text.AppendLine(); }
   }
   foreach(var old in a.Vessels.Where(v=>!b.Vessels.Any(n=>n.VesselId==v.VesselId))) { text.AppendLine(old.Name+": absent from later report (history retained)"); count++; }
   if(count==0) text.AppendLine("No changes."); return text.ToString();
  }
  public static string StatusKey(Snapshot row) { return Overall(row)+"|"+string.Join("|",row.Services.OrderBy(x=>x.Key).Select(x=>x.Key+"="+x.Value)); }
  public static List<Report> Earlier(IEnumerable<Report> reports,Report current) { return reports.Where(r=>string.CompareOrdinal(r.Date,current.Date)<0).OrderByDescending(r=>r.Date).ToList(); }
 }
 public class VesselRow:INotifyPropertyChanged {
  public Snapshot Data; public Action OnChanged; public bool Changed {get;set;}
  public string IssueDays {get;set;} public string LastChange {get;set;}
  public VesselRow(Snapshot data) { Data=data; }
  public string Name {get {return Data.Name;}}
  public string Overall {get {return Logic.Overall(Data);}}
  public string Override {get {return Data.Override;} set {if(Data.Override!=value) {Data.Override=value; Notify();}}}
  public string Location {get {return Data.Location;} set {if(Data.Location!=value) {Data.Location=value; Notify();}}}
  public string Remarks {get {return Data.Remarks;} set {if(Data.Remarks!=value) {Data.Remarks=value; Notify();}}}
  public string Warning {get {return Logic.Warning(Data);}}
  public string this[string key] {get {return Data.Services.ContainsKey(key)?Data.Services[key]:"Unknown";} set {if(this[key]!=value) {Data.Services[key]=value; Notify();}}}
  public event PropertyChangedEventHandler PropertyChanged;
  private void Notify() { if(OnChanged!=null) OnChanged(); Refresh(); }
  public void Refresh() { if(PropertyChanged!=null) PropertyChanged(this,new PropertyChangedEventArgs("")); }
 }
 public sealed class Sqlite:IDisposable {
  private IntPtr db;
  [DllImport("winsqlite3.dll",CharSet=CharSet.Unicode,CallingConvention=CallingConvention.Cdecl)] static extern int sqlite3_open16(string path,out IntPtr handle);
  [DllImport("winsqlite3.dll",CallingConvention=CallingConvention.Cdecl)] static extern int sqlite3_close(IntPtr handle);
  [DllImport("winsqlite3.dll",CharSet=CharSet.Unicode,CallingConvention=CallingConvention.Cdecl)] static extern int sqlite3_prepare16_v2(IntPtr handle,string sql,int bytes,out IntPtr stmt,IntPtr tail);
  [DllImport("winsqlite3.dll",CharSet=CharSet.Unicode,CallingConvention=CallingConvention.Cdecl)] static extern int sqlite3_bind_text16(IntPtr stmt,int index,string value,int bytes,IntPtr destroy);
  [DllImport("winsqlite3.dll",CallingConvention=CallingConvention.Cdecl)] static extern int sqlite3_step(IntPtr stmt);
  [DllImport("winsqlite3.dll",CallingConvention=CallingConvention.Cdecl)] static extern int sqlite3_finalize(IntPtr stmt);
  [DllImport("winsqlite3.dll",CallingConvention=CallingConvention.Cdecl)] static extern IntPtr sqlite3_column_text16(IntPtr stmt,int col);
  [DllImport("winsqlite3.dll",CallingConvention=CallingConvention.Cdecl)] static extern IntPtr sqlite3_errmsg16(IntPtr handle);
  [DllImport("winsqlite3.dll",CallingConvention=CallingConvention.Cdecl)] static extern int sqlite3_busy_timeout(IntPtr handle,int ms);
  public Sqlite(string path) { int rc=sqlite3_open16(path,out db); if(rc!=0) {string e=Error(); Dispose(); throw new IOException(e);} sqlite3_busy_timeout(db,5000); }
  private string Error() {return Marshal.PtrToStringUni(sqlite3_errmsg16(db));}
  public List<string[]> Query(string sql,int columns,params string[] args) {
   IntPtr stmt; if(sqlite3_prepare16_v2(db,sql,-1,out stmt,IntPtr.Zero)!=0) throw new IOException(Error());
   try { for(int i=0;i<args.Length;i++) if(sqlite3_bind_text16(stmt,i+1,args[i],-1,new IntPtr(-1))!=0) throw new IOException(Error());
    var result=new List<string[]>(); int rc;
    while((rc=sqlite3_step(stmt))==100) { var row=new string[columns]; for(int i=0;i<columns;i++) row[i]=Marshal.PtrToStringUni(sqlite3_column_text16(stmt,i)); result.Add(row); }
    if(rc!=101) throw new IOException(Error()); return result;
   } finally {sqlite3_finalize(stmt);}
  }
  public void Dispose() { if(db!=IntPtr.Zero) {sqlite3_close(db); db=IntPtr.Zero;} }
 }
 public sealed class Store:IDisposable {
  private Sqlite db; public string Path {get;private set;}
  public Store(string path) {
   Path=System.IO.Path.GetFullPath(path); Directory.CreateDirectory(System.IO.Path.GetDirectoryName(Path)); db=new Sqlite(Path);
   db.Query("CREATE TABLE IF NOT EXISTS meta (key TEXT PRIMARY KEY, value TEXT NOT NULL)",0);
   db.Query("CREATE TABLE IF NOT EXISTS reports (date TEXT PRIMARY KEY, payload TEXT NOT NULL)",0);
   string ver=Get("schema_version"); if(ver!=null && ver!="1") {Dispose(); throw new IOException("Unsupported database version: "+ver);} Set("schema_version","1");
  }
  public string Get(string key) {var rows=db.Query("SELECT value FROM meta WHERE key=?",1,key);return rows.Count==0?null:rows[0][0];}
  public void Set(string key,string value) {db.Query("INSERT OR REPLACE INTO meta(key,value) VALUES(?,?)",0,key,value);}
  public void DeleteDraft() {db.Query("DELETE FROM meta WHERE key='draft'",0);}
  public FleetConfig Fleet {get {return Codec.Read<FleetConfig>(Get("fleet"));} set {Set("fleet",Codec.Json(value));}}
  public List<Report> Reports() {return db.Query("SELECT payload FROM reports ORDER BY date DESC",1).Select(r=>Codec.Read<Report>(r[0])).ToList();}
  public void Save(Report report,bool isNew) {
   report.Saved=DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss"); db.Query("BEGIN IMMEDIATE",0);
   try {
    if(isNew) db.Query("INSERT INTO reports(date,payload) VALUES(?,?)",0,report.Date,Codec.Json(report));
    else { if(!db.Query("SELECT date FROM reports WHERE date=?",1,report.Date).Any()) throw new IOException("The original report no longer exists."); db.Query("UPDATE reports SET payload=? WHERE date=?",0,Codec.Json(report),report.Date); }
    DeleteDraft(); db.Query("COMMIT",0);
   } catch {db.Query("ROLLBACK",0); throw;}
  }
  public void Backup(string destination) { if(System.IO.Path.GetFullPath(destination).Equals(Path,StringComparison.OrdinalIgnoreCase)) throw new IOException("Choose a different backup path."); File.Copy(Path,destination,true); }
  public static void ValidateBackup(string path) {
   using(var check=new Sqlite(path)) {
    var integrity=check.Query("PRAGMA integrity_check",1); if(integrity.Count!=1 || integrity[0][0]!="ok") throw new IOException("Database integrity check failed.");
    var version=check.Query("SELECT value FROM meta WHERE key='schema_version'",1); if(version.Count!=1 || version[0][0]!="1") throw new IOException("This is not a supported Fleet Monitor backup.");
    var config=check.Query("SELECT value FROM meta WHERE key='fleet'",1); if(config.Count!=1) throw new IOException("Missing fleet configuration."); var fleet=Codec.Read<FleetConfig>(config[0][0]);
    if(fleet==null || fleet.Services==null || fleet.Vessels==null || fleet.Services.Count==0 || fleet.Services.Distinct().Count()!=fleet.Services.Count || fleet.Vessels.Select(v=>v.Id).Distinct().Count()!=fleet.Vessels.Count) throw new IOException("Invalid fleet data.");
    foreach(var row in check.Query("SELECT date,payload FROM reports",2)) { var r=Codec.Read<Report>(row[1]); DateTime day; if(r==null || r.Date!=row[0] || !DateTime.TryParseExact(r.Date,"yyyy-MM-dd",CultureInfo.InvariantCulture,DateTimeStyles.None,out day) || r.Services==null || r.Vessels==null || r.Vessels.Any(v=>v.Services==null || v.Equipment==null || !Logic.OverallChoices.Contains(v.Override) || v.Services.Values.Any(s=>!Logic.Statuses.Contains(s)))) throw new IOException("Invalid report data."); }
   }
  }
  public void Dispose() {if(db!=null) {db.Dispose();db=null;}}
  public void Seed() {
   if(Get("fleet")!=null) return;
   string[] names={"Aether","Apate","Briont","Ethera","Guanyin","Manaslu","Mishell","Myra","Tagor","Prospera","ToaPayoh"};
   var fleet=new FleetConfig { Services=new List<string>{"VSAT","OneWeb","Iridium Certus","DID"}, Vessels=names.Select((n,i)=>new Vessel{Name=n,Order=i+1}).ToList() };
   var r=Logic.NewReport(fleet,null,DateTime.Today.ToString("yyyy-MM-dd"));
   foreach(var v in r.Vessels) {
    if(new[]{"Apate","Briont","Guanyin","Prospera"}.Contains(v.Name)) {v.Override="Online"; continue;}
    v.Services["VSAT"]="Online";v.Services["OneWeb"]="Offline";v.Services["Iridium Certus"]="Online";v.Services["DID"]="Online";
    if(v.Name=="Aether") {v.Location="Aegean Sea";v.Remarks="OW not delivered";}
    if(v.Name=="Ethera") {v.Location="Moored alongside at Zeebrugge Port";v.Remarks="OW not delivered";}
    if(v.Name=="Manaslu") {v.Services["Iridium Certus"]="Offline";v.Location="OPL Giresun";v.Remarks="As per ISP, OneWeb issue related to GPS jamming";}
    if(v.Name=="Mishell") {v.Services["VSAT"]="Offline";v.Services["OneWeb"]="Online";v.Location="Proceeding to IST";v.Remarks="VSAT issue related to iDirect modem and should be replaced, new modem delivered to the vessel, installation in progress";}
    if(v.Name=="Myra") {v.Services["Iridium Certus"]="Offline/Not Installed";v.Location="At anchorage D, Black Sea";v.Remarks="OW not delivered";}
    if(v.Name=="Tagor") {v.Location="OPL Port Said";v.Remarks="OW not delivered";}
    if(v.Name=="ToaPayoh") {v.Services["VSAT"]="Offline";v.Services["OneWeb"]="Online";v.Location="OPL Sinop; stopped outside HRA due to drone attacks";v.Remarks="OW not delivered";}
   }
   db.Query("BEGIN IMMEDIATE",0); try {Fleet=fleet; r.Saved=DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss");db.Query("INSERT INTO reports(date,payload) VALUES(?,?)",0,r.Date,Codec.Json(r));db.Query("COMMIT",0);} catch {db.Query("ROLLBACK",0);throw;}
  }
  public void Seed(SeedPackage package) {
   if(Get("fleet")!=null)return;
   if(package==null || package.Fleet==null || package.InitialReport==null)throw new IOException("Invalid initial fleet template.");
   var fleet=Codec.Clone(package.Fleet);var report=Codec.Clone(package.InitialReport);
   if(fleet.Services==null || fleet.Services.Count==0 || fleet.Services.Any(s=>string.IsNullOrWhiteSpace(s) || s.Length>35 || s.Any(c=>!char.IsLetterOrDigit(c)&&c!=' '&&c!='-'&&c!='_')) || fleet.Services.Distinct(StringComparer.OrdinalIgnoreCase).Count()!=fleet.Services.Count)throw new IOException("Invalid initial service types.");
   if(fleet.Vessels==null || fleet.Vessels.Count==0 || fleet.Vessels.Any(v=>string.IsNullOrWhiteSpace(v.Id) || string.IsNullOrWhiteSpace(v.Name) || v.Equipment==null) || fleet.Vessels.Select(v=>v.Id).Distinct().Count()!=fleet.Vessels.Count || fleet.Vessels.Select(v=>v.Name).Distinct(StringComparer.OrdinalIgnoreCase).Count()!=fleet.Vessels.Count)throw new IOException("Invalid initial vessel list.");
   if(report.Services==null || !report.Services.SequenceEqual(fleet.Services) || report.Vessels==null || report.Vessels.Count!=fleet.Vessels.Count || report.Vessels.Select(v=>v.VesselId).Distinct().Count()!=fleet.Vessels.Count)throw new IOException("Initial report does not match the fleet.");
   foreach(var row in report.Vessels) {
    var vessel=fleet.Vessels.FirstOrDefault(v=>v.Id==row.VesselId);
    if(vessel==null || row.Name!=vessel.Name || row.Equipment==null || row.Services==null || !row.Services.Keys.OrderBy(s=>s).SequenceEqual(fleet.Services.OrderBy(s=>s)) || row.Services.Values.Any(s=>!Logic.Statuses.Contains(s)) || !Logic.OverallChoices.Contains(row.Override))throw new IOException("Invalid initial report statuses.");
   }
   report.Date=DateTime.Today.ToString("yyyy-MM-dd");report.Saved=DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss");
   db.Query("BEGIN IMMEDIATE",0);try {Fleet=fleet;db.Query("INSERT INTO reports(date,payload) VALUES(?,?)",0,report.Date,Codec.Json(report));db.Query("COMMIT",0);}catch{db.Query("ROLLBACK",0);throw;}
  }
 }
}
