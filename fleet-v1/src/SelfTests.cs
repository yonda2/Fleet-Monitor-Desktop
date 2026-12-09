using System;
using System.IO;
using System.Linq;
using System.Text;
using System.Collections.Generic;

namespace FleetMonitor {
 public static class SelfTests {
  private static int checks;
  private static void Check(bool value,string name) {if(!value)throw new Exception("FAILED: "+name);checks++;}
  public static int Run(string directory,string setupPath=null) {
   Directory.CreateDirectory(directory);string log=Path.Combine(directory,"test-results.txt");
   try {
    string path=Path.Combine(directory,"test.db");if(File.Exists(path))throw new Exception("Use a new, empty test directory.");
    using(var store=new Store(path)) {
     store.Seed();var fleet=store.Fleet;var seed=store.Reports().Single();
     Check(seed.Vessels.Count==11,"seed vessel count");Check(seed.Vessels.Count(v=>Logic.Overall(v)=="Online")==4,"seed online count");
     Check(seed.Vessels.Count(v=>Logic.Overall(v)=="Degraded")==7,"seed degraded count");Check(seed.Vessels.All(v=>Logic.Overall(v)!="Offline"),"seed offline count");
     Check(seed.Vessels.Where(v=>v.Override=="Online").All(v=>v.Services.Values.All(s=>s=="Unknown")),"do not invent service statuses");
     Check(seed.Vessels.Single(v=>v.Name=="Myra").Services["Iridium Certus"]=="Offline/Not Installed","retain ambiguous source");
     Check(Logic.Warning(seed.Vessels.Single(v=>v.Name=="ToaPayoh")).Contains("not delivered"),"ToaPayoh discrepancy warning");
     string text=Logic.WhatsApp(seed);Check(text.Contains("Apate - 🟢 Online\r\n\r\n"),"concise online WhatsApp line");Check(text.Contains("Data warnings:") && text.Contains("ToaPayoh: OneWeb"),"WhatsApp warnings");
     var day=DateTime.ParseExact(seed.Date,"yyyy-MM-dd",System.Globalization.CultureInfo.InvariantCulture).AddDays(1).ToString("yyyy-MM-dd");
     var next=Logic.NewReport(fleet,seed,day);Check(Codec.Json(next.Vessels)==Codec.Json(seed.Vessels),"new report copies last snapshot");
     next.Vessels[0].Services["OneWeb"]="Online";next.Vessels[0].Remarks="Тест — Aegean, Sea\nline 2 \"quoted\"";
     Check(Logic.Overall(next.Vessels[0])=="Online","auto online");Check(seed.Vessels[0].Services["OneWeb"]=="Offline","copy isolation");
     next.Vessels[0].Override="Offline";Check(Logic.Overall(next.Vessels[0])=="Offline","manual override");next.Vessels[0].Override="Auto";
     store.Set("draft",Codec.Json(new Draft{Report=next,IsNew=true}));Check(Codec.Read<Draft>(store.Get("draft")).Report.Vessels[0].Remarks==next.Vessels[0].Remarks,"draft unicode round trip");
     store.Save(next,true);Check(store.Get("draft")==null,"save clears draft atomically");Check(store.Reports().Count==2,"separate report snapshots");
     Check(store.Reports().Single(r=>r.Date==seed.Date).Vessels[0].Services["OneWeb"]=="Offline","previous date retained");
     bool duplicate=false;try{store.Save(next,true);}catch{duplicate=true;}Check(duplicate && store.Reports().Count==2,"prevent duplicate report IDs");
     seed.Vessels[0].Location="Edited historical location";store.Save(seed,false);Check(store.Reports().Single(r=>r.Date==next.Date).Vessels[0].Location!="Edited historical location","historical edit isolation");
     string compare=Logic.Compare(seed,next);Check(compare.Contains("OneWeb: Offline → Online") && compare.Contains("Remarks:"),"comparison details");
     string csv=Logic.Csv(next);Check(csv.Contains("\"\"quoted\"\"") && csv.Contains("Report Date"),"CSV escaping");next.Vessels[0].Remarks="=SUM(1,1)";Check(Logic.Csv(next).Contains("'=SUM"),"CSV formula protection");
     fleet.Vessels[0].Archived=true;fleet.Vessels[1].Name="Apate renamed";fleet.Services.Add("Starlink");fleet.Vessels.Add(new Vessel{Name="New ship",Order=12});store.Fleet=fleet;
     var future=Logic.NewReport(fleet,next,"2099-01-01");Check(!future.Vessels.Any(v=>v.Name=="Aether") && future.Vessels.Any(v=>v.Name=="Apate renamed"),"archive and rename apply to future reports");
     Check(future.Vessels.All(v=>v.Services["Starlink"]=="Unknown"),"custom service unknown default");Check(store.Reports().Any(r=>r.Vessels.Any(v=>v.Name=="Aether")),"archiving retains history");
     string backup=Path.Combine(directory,"backup.db");store.Backup(backup);Store.ValidateBackup(backup);
     using(var restored=new Store(backup)) {Check(restored.Reports().Count==2,"backup report recovery");Check(restored.Fleet.Services.Contains("Starlink"),"backup fleet settings");}
     var row=new Snapshot();row.Services["VSAT"]="Offline";row.Services["OneWeb"]="Not Installed";Check(Logic.Overall(row)=="Offline","auto offline excluding uninstalled");row.Services["VSAT"]="Unknown";Check(Logic.Overall(row)=="Unknown","unknown overall");
     row.Services["VSAT"]="Online";Check(Logic.Overall(row)=="Online","uninstalled not counted as outage");row.Equipment["VSAT"]="Not Delivered";Check(Logic.Warning(row)!="","equipment contradiction");
     Check(Logic.Compare(next,next).Contains("No changes."),"identical comparison");
    }
    using(var reopen=new Store(path)) Check(reopen.Reports().Count==2,"database persistence after reopen");
    string templatePath=Path.Combine(AppDomain.CurrentDomain.BaseDirectory,"InitialFleet.json");
    if(File.Exists(templatePath)) {
     var template=Codec.Read<SeedPackage>(File.ReadAllText(templatePath));
     using(var seeded=new Store(Path.Combine(directory,"custom-fleet.db"))) {
      seeded.Seed(template);var initial=seeded.Reports().Single();
      Check(initial.Vessels.Count==31,"installer seed includes 31 vessels");
      Check(initial.Vessels.First().Name=="VIRENT" && initial.Vessels.Last().Name=="VALTOR","installer seed exact ordering");
      Check(initial.Vessels.Any(v=>v.Name=="TOA PAYOH") && initial.Vessels.Any(v=>v.Name=="ORINOCCO"),"installer preserves supplied spellings");
      Check(initial.Vessels.Count(v=>Logic.Overall(v)=="Unknown")==20,"new vessels have unknown status");
      Check(initial.Vessels.Count(v=>Logic.Overall(v)=="Online")==4 && initial.Vessels.Count(v=>Logic.Overall(v)=="Degraded")==7,"existing source statuses retained");
      Check(initial.Date==DateTime.Today.ToString("yyyy-MM-dd"),"first launch establishes report date");
      string before=Codec.Json(seeded.Reports());seeded.Seed(new SeedPackage());Check(before==Codec.Json(seeded.Reports()),"updates never reseed existing database");
     }
     var invalid=Codec.Clone(template);invalid.Fleet.Vessels[1].Name=invalid.Fleet.Vessels[0].Name;
     using(var empty=new Store(Path.Combine(directory,"invalid-template.db"))) {
      bool rejected=false;try{empty.Seed(invalid);}catch{rejected=true;}Check(rejected && empty.Get("fleet")==null && !empty.Reports().Any(),"invalid seed leaves no partial initial fleet");
     }
    }
    string appRoot=Path.Combine(directory,"path-check");Directory.CreateDirectory(appRoot);
    Check(Program.DatabasePath(appRoot,directory)==Path.Combine(appRoot,"Data","fleet.db"),"portable data path retained");
    File.WriteAllText(Path.Combine(appRoot,"installed.mode"),"1");Check(Program.DatabasePath(appRoot,directory)==Path.Combine(directory,"Fleet Connectivity Monitor","Data","fleet.db"),"installed data separate from binaries");
    checks+=UpdateTests.Run(directory,setupPath);
    checks+=WorkspaceChecks.Run(Path.Combine(directory,"workspace"));
    checks+=Controller.RunWorkspaceChecks(Path.Combine(directory,"workspace-ui"));
    checks+=SingleClickEditingTests.Run();
    File.WriteAllText(log,"PASS: "+checks+" checks\r\n"+DateTime.Now.ToString("s"),new UTF8Encoding(true));return 0;
   } catch(Exception ex) {File.WriteAllText(log,ex.ToString(),new UTF8Encoding(true));return 1;}
  }
 }
}
