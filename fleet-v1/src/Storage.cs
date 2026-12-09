using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;

namespace FleetMonitor {
 public sealed class Store:IDisposable {
  private Sqlite db;public string Path{get;private set;}public string LastBackupWarning{get;private set;}
  public Store(string path){Path=System.IO.Path.GetFullPath(path);Directory.CreateDirectory(System.IO.Path.GetDirectoryName(Path));db=new Sqlite(Path);
   try {
    db.Query("CREATE TABLE IF NOT EXISTS meta(key TEXT PRIMARY KEY,value TEXT NOT NULL)",0);string version=Get("schema_version");if(version!=null&&version!="1"&&version!="2")throw new IOException("Unsupported database version: "+version);
    bool legacy=db.Query("SELECT name FROM sqlite_master WHERE type='table' AND name='reports'",1).Any();
    if(version=="1"&&legacy){string folder=System.IO.Path.Combine(System.IO.Path.GetDirectoryName(Path),"Backups");Directory.CreateDirectory(folder);Backup(System.IO.Path.Combine(folder,"Before-schema-2-"+DateTime.Now.ToString("yyyyMMdd-HHmmssfff")+".db"));}
    db.Query("BEGIN IMMEDIATE",0);try{
     db.Query("CREATE TABLE IF NOT EXISTS reports_v2(id TEXT PRIMARY KEY,date TEXT NOT NULL,time TEXT NOT NULL,revision INTEGER NOT NULL,payload TEXT NOT NULL)",0);
     db.Query("CREATE TABLE IF NOT EXISTS report_revisions(report_id TEXT NOT NULL,revision INTEGER NOT NULL,saved TEXT NOT NULL,payload TEXT NOT NULL,PRIMARY KEY(report_id,revision))",0);
     if(legacy){foreach(var row in db.Query("SELECT date,payload FROM reports ORDER BY date",2)){var report=Codec.Read<Report>(row[1]);Normalize(report,"legacy-"+row[0]);ValidateReport(report);Insert(report);}
      db.Query("DROP TABLE reports",0);
     }
     Set("schema_version","2");db.Query("COMMIT",0);
    }catch{db.Query("ROLLBACK",0);throw;}
   }catch{Dispose();throw;}
  }
  public string Get(string key){var rows=db.Query("SELECT value FROM meta WHERE key=?",1,key);return rows.Count==0?null:rows[0][0];}
  public void Set(string key,string value){db.Query("INSERT OR REPLACE INTO meta(key,value) VALUES(?,?)",0,key,value);}
  public void DeleteDraft(){db.Query("DELETE FROM meta WHERE key='draft'",0);}
  public FleetConfig Fleet{get{return Codec.Read<FleetConfig>(Get("fleet"));}set{Set("fleet",Codec.Json(value));}}
  public VesselLists Lists{get{string json=Get("vessel_lists");if(json!=null)return Codec.Read<VesselLists>(json);var value=new VesselLists();Set("vessel_lists",Codec.Json(value));return value;}set{Set("vessel_lists",Codec.Json(value));}}
  public static void Normalize(Report report,string fallbackId=null){
   if(report==null)throw new IOException("Missing report data.");
   if(string.IsNullOrWhiteSpace(report.Id))report.Id=fallbackId??Guid.NewGuid().ToString("N");
   if(string.IsNullOrWhiteSpace(report.Time)){DateTime saved;report.Time=DateTime.TryParseExact(report.Saved,"yyyy-MM-dd HH:mm:ss",CultureInfo.InvariantCulture,DateTimeStyles.None,out saved)?saved.ToString("HH:mm:ss"):"00:00:00";}
   report.Title=report.Title??"";report.Created=report.Created??(report.Date+"T"+report.Time);report.Saved=report.Saved??"";if(report.Revision<=0)report.Revision=1;
   if(report.Vessels!=null)foreach(var vessel in report.Vessels){vessel.VerifiedAt=vessel.VerifiedAt??new Dictionary<string,string>();vessel.ReviewedAt=vessel.ReviewedAt??"";}
  }
  public static void ValidateReport(Report report){DateTime instant;
   if(report==null||string.IsNullOrWhiteSpace(report.Id)||!DateTime.TryParseExact(report.Date+" "+report.Time,"yyyy-MM-dd HH:mm:ss",CultureInfo.InvariantCulture,DateTimeStyles.None,out instant)||report.Services==null||report.Vessels==null||report.Services.Count==0||report.Services.Distinct().Count()!=report.Services.Count||report.Vessels.Select(v=>v.VesselId).Distinct().Count()!=report.Vessels.Count)throw new IOException("Invalid report data.");
   if(report.Vessels.Any(v=>string.IsNullOrWhiteSpace(v.VesselId)||string.IsNullOrWhiteSpace(v.Name)||v.Services==null||v.Equipment==null||!Logic.OverallChoices.Contains(v.Override)||v.Services.Values.Any(s=>!Logic.Statuses.Contains(s))))throw new IOException("Invalid vessel or service data in report.");
  }
  private void Insert(Report report){db.Query("INSERT INTO reports_v2(id,date,time,revision,payload) VALUES(?,?,?,?,?)",0,report.Id,report.Date,report.Time,report.Revision.ToString(),Codec.Json(report));WriteRevision(report);}
  private void WriteRevision(Report report){db.Query("INSERT INTO report_revisions(report_id,revision,saved,payload) VALUES(?,?,?,?)",0,report.Id,report.Revision.ToString(),report.Saved,Codec.Json(report));}
  public List<Report> Reports(){return db.Query("SELECT payload FROM reports_v2 ORDER BY date DESC,time DESC,id DESC",1).Select(r=>Codec.Read<Report>(r[0])).OrderByDescending(r=>r.Timestamp).ThenByDescending(r=>r.Created).ToList();}
  public List<Report> Revisions(string id){return db.Query("SELECT payload FROM report_revisions WHERE report_id=? ORDER BY revision DESC",1,id).Select(r=>Codec.Read<Report>(r[0])).ToList();}
  public void Save(Report report,bool isNew){
   var candidate=Codec.Clone(report);Normalize(candidate);ValidateReport(candidate);candidate.Saved=DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss");
   db.Query("BEGIN IMMEDIATE",0);try{
    var existing=db.Query("SELECT revision FROM reports_v2 WHERE id=?",1,candidate.Id);
    if(isNew){if(existing.Any())throw new IOException("This report already exists. Open its saved version instead.");candidate.Revision=1;Insert(candidate);}
    else{if(!existing.Any())throw new IOException("The original report no longer exists.");int revision=int.Parse(existing[0][0]);if(report.Revision!=revision)throw new IOException("This report changed after it was opened. Reopen it before saving.");candidate.Revision=revision+1;
     db.Query("UPDATE reports_v2 SET date=?,time=?,revision=?,payload=? WHERE id=?",0,candidate.Date,candidate.Time,candidate.Revision.ToString(),Codec.Json(candidate),candidate.Id);WriteRevision(candidate);
    }
    DeleteDraft();db.Query("COMMIT",0);
   }catch{db.Query("ROLLBACK",0);throw;}
   report.Id=candidate.Id;report.Time=candidate.Time;report.Title=candidate.Title;report.Created=candidate.Created;report.Revision=candidate.Revision;report.Saved=candidate.Saved;
   LastBackupWarning=null;try{EnsureDailyBackup(DateTime.Today);}catch(Exception e){LastBackupWarning=e.Message;}
  }
  public Report RestoreRevision(string id,int revision){var current=Reports().FirstOrDefault(r=>r.Id==id);var previous=Revisions(id).FirstOrDefault(r=>r.Revision==revision);if(current==null||previous==null)throw new IOException("The selected revision was not found.");var restored=Codec.Clone(previous);restored.Revision=current.Revision;Save(restored,false);return restored;}
  private void WriteInitial(FleetConfig fleet,Report report){report.Date=DateTime.Today.ToString("yyyy-MM-dd");if(string.IsNullOrEmpty(report.Time))report.Time=DateTime.Now.ToString("HH:mm:ss");Normalize(report);report.Saved=DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss");ValidateReport(report);db.Query("BEGIN IMMEDIATE",0);try{Fleet=fleet;Insert(report);db.Query("COMMIT",0);}catch{db.Query("ROLLBACK",0);throw;}}
  public void Backup(string destination){string target=System.IO.Path.GetFullPath(destination);if(target.Equals(Path,StringComparison.OrdinalIgnoreCase))throw new IOException("Choose a different backup path.");string temporary=target+".tmp-"+Guid.NewGuid().ToString("N");try{db.BackupTo(temporary);if(File.Exists(target))File.Replace(temporary,target,null);else File.Move(temporary,target);}finally{if(File.Exists(temporary))File.Delete(temporary);}}
  public void EnsureDailyBackup(DateTime day){string folder=System.IO.Path.Combine(System.IO.Path.GetDirectoryName(Path),"Backups","Daily");Directory.CreateDirectory(folder);string destination=System.IO.Path.Combine(folder,"Daily-"+day.ToString("yyyy-MM-dd")+".db");if(!File.Exists(destination))Backup(destination);
   var copies=new DirectoryInfo(folder).GetFiles("Daily-*.db").Where(f=>Regex.IsMatch(f.Name,@"\ADaily-\d{4}-\d{2}-\d{2}\.db\z")).OrderByDescending(f=>f.Name).Skip(30).ToList();foreach(var copy in copies){if(System.IO.Path.GetFullPath(copy.DirectoryName).Equals(System.IO.Path.GetFullPath(folder),StringComparison.OrdinalIgnoreCase))copy.Delete();}
  }
  public static void ValidateBackup(string path){using(var check=new Sqlite(path)){
   var integrity=check.Query("PRAGMA integrity_check",1);if(integrity.Count!=1||integrity[0][0]!="ok")throw new IOException("Database integrity check failed.");
   var versions=check.Query("SELECT value FROM meta WHERE key='schema_version'",1);if(versions.Count!=1||(versions[0][0]!="1"&&versions[0][0]!="2"))throw new IOException("Unsupported Fleet Monitor backup.");bool old=versions[0][0]=="1";
   var configs=check.Query("SELECT value FROM meta WHERE key='fleet'",1);if(configs.Count!=1)throw new IOException("Missing fleet configuration.");var fleet=Codec.Read<FleetConfig>(configs[0][0]);if(fleet==null||fleet.Services==null||fleet.Services.Count==0||fleet.Vessels==null||fleet.Services.Distinct().Count()!=fleet.Services.Count||fleet.Vessels.Any(v=>v.Equipment==null)||fleet.Vessels.Select(v=>v.Id).Distinct().Count()!=fleet.Vessels.Count)throw new IOException("Invalid fleet configuration.");
   var rows=check.Query(old?"SELECT date,payload FROM reports":"SELECT id,payload FROM reports_v2",2);if(rows.Count==0)throw new IOException("The backup contains no reports.");
   foreach(var row in rows){var report=Codec.Read<Report>(row[1]);Normalize(report,old?"legacy-"+row[0]:null);ValidateReport(report);if(old?report.Date!=row[0]:report.Id!=row[0])throw new IOException("Report index does not match its content.");}
   if(!old){foreach(var row in check.Query("SELECT report_id,payload FROM report_revisions",2)){var report=Codec.Read<Report>(row[1]);ValidateReport(report);if(report.Id!=row[0])throw new IOException("Invalid report revision.");}
    var lists=check.Query("SELECT value FROM meta WHERE key='vessel_lists'",1);if(lists.Any()){var settings=Codec.Read<VesselLists>(lists[0][0]);if(settings==null||settings.Lists==null||settings.Lists.Any(l=>l.VesselIds==null||string.IsNullOrWhiteSpace(l.Id)||string.IsNullOrWhiteSpace(l.Name))||settings.Lists.Select(l=>l.Id).Distinct().Count()!=settings.Lists.Count)throw new IOException("Invalid vessel lists.");}
   }
  }}
  public void Dispose(){if(db!=null){db.Dispose();db=null;}}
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
   WriteInitial(fleet,r);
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
   report.Date=DateTime.Today.ToString("yyyy-MM-dd"); WriteInitial(fleet,report);
  }
 }
}
