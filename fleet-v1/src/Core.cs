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
  public string VesselId{get;set;}public string Name{get;set;}public Dictionary<string,string> Services{get;set;}public Dictionary<string,string> Equipment{get;set;}public string Override{get;set;}public string Location{get;set;}public string Remarks{get;set;}public Dictionary<string,string> VerifiedAt{get;set;}public string ReviewedAt{get;set;}
  public Snapshot(){Services=new Dictionary<string,string>();Equipment=new Dictionary<string,string>();VerifiedAt=new Dictionary<string,string>();Override="Auto";Location="";Remarks="";ReviewedAt="";}
  public void CopyFrom(Snapshot other){var copy=Codec.Clone(other);VesselId=copy.VesselId;Name=copy.Name;Services=copy.Services;Equipment=copy.Equipment;Override=copy.Override;Location=copy.Location;Remarks=copy.Remarks;VerifiedAt=copy.VerifiedAt??new Dictionary<string,string>();ReviewedAt=copy.ReviewedAt??"";}
 }
 public class Report {
  public string Id{get;set;}public string Date{get;set;}public string Time{get;set;}public string Title{get;set;}public string Created{get;set;}public int Revision{get;set;}public string Saved{get;set;}public List<string> Services{get;set;}public List<Snapshot> Vessels{get;set;}
  [ScriptIgnore] public DateTime Timestamp{get{DateTime value;return DateTime.TryParseExact(Date+" "+(string.IsNullOrEmpty(Time)?"00:00:00":Time),"yyyy-MM-dd HH:mm:ss",CultureInfo.InvariantCulture,DateTimeStyles.None,out value)?value:DateTime.MinValue;}}
  [ScriptIgnore] public string Label{get{return Date+" "+(Time??"00:00:00")+(string.IsNullOrWhiteSpace(Title)?"":" · "+Title);}}
 }
 public class Draft {
  public Report Report { get; set; }
  public bool IsNew { get; set; }
 }
 public class SeedPackage {
  public FleetConfig Fleet {get;set;}
  public Report InitialReport {get;set;}
 }
 public static partial class Logic {
  public static readonly string[] Statuses={"Online","Degraded","Offline","Not Installed","Not Delivered","Unknown","Offline/Not Installed"};
  public static readonly string[] OverallChoices={"Auto","Online","Degraded","Offline","Unknown"};
  public static bool Bad(string s) { return s=="Offline" || s=="Degraded" || s=="Not Delivered" || s=="Offline/Not Installed"; }
  public static bool Problem(string s) { return s=="Degraded" || s=="Offline"; }
  public static string Overall(Snapshot v){return v.Override!="Auto"&&!string.IsNullOrEmpty(v.Override)?v.Override:AutomaticOverall(v);}
  public static string AutomaticOverall(Snapshot v) {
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
   if(v.Override!="Auto" && AutomaticOverall(v)!="Unknown" && v.Override!=AutomaticOverall(v))warnings.Add("Manual "+v.Override+" differs from calculated "+AutomaticOverall(v)+".");
   return string.Join(" ",warnings);
  }
  public static string WhatsApp(Report r) {
   var b=new StringBuilder(); b.AppendLine("Fleet Connectivity Report — "+r.Label); b.AppendLine();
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
   DateTime instant=date.Length==10?DateTime.ParseExact(date,"yyyy-MM-dd",CultureInfo.InvariantCulture).Add(DateTime.Now.TimeOfDay):DateTime.ParseExact(date,"yyyy-MM-dd HH:mm:ss",CultureInfo.InvariantCulture);
   var report=new Report { Id=Guid.NewGuid().ToString("N"),Date=instant.ToString("yyyy-MM-dd"),Time=instant.ToString("HH:mm:ss"),Title="",Created=DateTime.UtcNow.ToString("o"),Revision=0,Saved="", Services=fleet.Services.ToList(), Vessels=new List<Snapshot>() };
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
   rows.Add(new List<string> { "Report Date","Report Time","Report Name","Vessel","Overall Status","Overall Override" }.Concat(report.Services).Concat(new[]{"Location","Remarks","Data Warning"}).ToList());
   foreach(var v in report.Vessels) rows.Add(new List<string>{report.Date,report.Time,report.Title,v.Name,Overall(v),v.Override}.Concat(report.Services.Select(s=>v.Services.ContainsKey(s)?v.Services[s]:"Unknown")).Concat(new[]{v.Location,v.Remarks,Warning(v)}).ToList());
   return string.Join("\r\n",rows.Select(row=>string.Join(",",row.Select(x=>"\""+SafeCsv(x).Replace("\"","\"\"")+"\""))))+"\r\n";
  }
  private static string SafeCsv(string s) { s=s??""; string trimmed=s.TrimStart(); return trimmed.Length>0 && "=+-@\t\r".IndexOf(trimmed[0])>=0?"'"+s:s; }
  public static string Compare(Report a, Report b) {
   var text=new StringBuilder("Report comparison: "+a.Label+" → "+b.Label+"\r\n\r\n"); int count=0;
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
  public static List<Report> Earlier(IEnumerable<Report> reports,Report current){return reports.Where(r=>r.Id!=current.Id && (r.Timestamp<current.Timestamp || (r.Timestamp==current.Timestamp && string.CompareOrdinal(r.Created??"",current.Created??"")<0))).OrderByDescending(r=>r.Timestamp).ThenByDescending(r=>r.Created).ToList();}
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
  [DllImport("winsqlite3.dll",CallingConvention=CallingConvention.Cdecl)] static extern IntPtr sqlite3_backup_init(IntPtr destination,[MarshalAs(UnmanagedType.LPStr)]string destinationName,IntPtr source,[MarshalAs(UnmanagedType.LPStr)]string sourceName);
  [DllImport("winsqlite3.dll",CallingConvention=CallingConvention.Cdecl)] static extern int sqlite3_backup_step(IntPtr backup,int pages);
  [DllImport("winsqlite3.dll",CallingConvention=CallingConvention.Cdecl)] static extern int sqlite3_backup_finish(IntPtr backup);
  public void BackupTo(string destination){using(var target=new Sqlite(destination)){IntPtr backup=sqlite3_backup_init(target.db,"main",db,"main");if(backup==IntPtr.Zero)throw new IOException(target.Error());int rc;try{var timer=System.Diagnostics.Stopwatch.StartNew();do{rc=sqlite3_backup_step(backup,-1);if(rc==5||rc==6)System.Threading.Thread.Sleep(50);else break;}while(timer.ElapsedMilliseconds<5000);}finally{sqlite3_backup_finish(backup);}if(rc!=101)throw new IOException("Could not create a consistent database backup.");}}
  public void Dispose() { if(db!=IntPtr.Zero) {sqlite3_close(db); db=IntPtr.Zero;} }
 }

}
