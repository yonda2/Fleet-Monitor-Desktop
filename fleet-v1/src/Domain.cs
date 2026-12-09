using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Globalization;
using System.Linq;

namespace FleetMonitor {
 public class VesselList {
  public string Id {get;set;} public string Name {get;set;} public List<string> VesselIds {get;set;}
  public VesselList(){Id=Guid.NewGuid().ToString("N");VesselIds=new List<string>();}
 }
 public class VesselLists {
  public List<VesselList> Lists {get;set;} public string ActiveListId {get;set;}
  public VesselLists(){Lists=new List<VesselList>{new VesselList{Name="My Vessels"}};ActiveListId="";}
  [System.Web.Script.Serialization.ScriptIgnore] public VesselList Active {get{return Lists==null?null:Lists.FirstOrDefault(l=>l.Id==ActiveListId);}}
 }
 public class FleetStats {
  public int Total,Online,Degraded,Offline,Unknown;
  public int Known {get{return Online+Degraded+Offline;}}
  public double? Availability {get{return Known==0?(double?)null:100.0*(Online+Degraded)/Known;}}
  public double? Coverage {get{return Total==0?(double?)null:100.0*Known/Total;}}
  public static FleetStats Calculate(Report report){return new FleetStats{Total=report.Vessels.Count,Online=report.Vessels.Count(v=>Logic.Overall(v)=="Online"),Degraded=report.Vessels.Count(v=>Logic.Overall(v)=="Degraded"),Offline=report.Vessels.Count(v=>Logic.Overall(v)=="Offline"),Unknown=report.Vessels.Count(v=>Logic.Overall(v)=="Unknown")};}
 }
 public class ServiceObservation {
  public string Service {get;set;} public string Status {get;set;} public string IssueDays {get;set;} public string Since {get;set;} public string LastChange {get;set;} public string Confirmed {get;set;}
 }
 public static partial class Logic {
  public static Report InScope(Report report,VesselList list){var scoped=Codec.Clone(report);if(list!=null){var ids=new HashSet<string>(list.VesselIds??new List<string>());scoped.Vessels=scoped.Vessels.Where(v=>ids.Contains(v.VesselId)).ToList();}return scoped;}
  public static string ContentKey(Report report){return Codec.Json(new{report.Date,report.Time,report.Title,report.Vessels});}
  public static Report LatestBefore(IEnumerable<Report> reports,DateTime instant){return reports.Where(r=>r.Timestamp<=instant).OrderByDescending(r=>r.Timestamp).ThenByDescending(r=>r.Created).FirstOrDefault();}
  public static string Explanation(Snapshot vessel){string automatic=AutomaticOverall(vessel);string reason;
   if(automatic=="Online")reason="All applicable services are Online.";
   else if(automatic=="Offline")reason="All applicable services are unavailable.";
   else if(automatic=="Degraded")reason="Service issues: "+string.Join(", ",vessel.Services.Where(p=>Bad(p.Value)).Select(p=>p.Key+" ("+p.Value+")"))+".";
   else reason="There is not enough confirmed service information.";
   return vessel.Override=="Auto"?"Automatic "+automatic+". "+reason:"Manual "+vessel.Override+". Calculated status: "+automatic+". "+reason;
  }
  public static List<ServiceObservation> ServiceHistory(Report current,Snapshot vessel,IEnumerable<Report> reports){
   var earlier=Earlier(reports,current);var result=new List<ServiceObservation>();
   foreach(string service in current.Services){string status=vessel.Services.ContainsKey(service)?vessel.Services[service]:"Unknown";DateTime since=current.Timestamp,last=current.Timestamp;bool findIssue=Bad(status),findChange=true;
    foreach(var report in earlier){var old=report.Vessels.FirstOrDefault(v=>v.VesselId==vessel.VesselId);if(old==null)break;string before=old.Services.ContainsKey(service)?old.Services[service]:"Unknown";
     if(findIssue){if(Bad(before))since=report.Timestamp;else findIssue=false;}
     if(findChange){if(before==status)last=report.Timestamp;else findChange=false;}
     if(!findIssue&&!findChange)break;
    }
    string confirmed="Not confirmed";bool known=vessel.VerifiedAt!=null&&vessel.VerifiedAt.TryGetValue(service,out confirmed);if(!known)confirmed="Not confirmed";
    result.Add(new ServiceObservation{Service=service,Status=status,IssueDays=Bad(status)?((current.Timestamp.Date-since.Date).Days+1).ToString():"—",Since=Bad(status)?since.ToString("yyyy-MM-dd HH:mm:ss"):"—",LastChange=last.ToString("yyyy-MM-dd HH:mm:ss"),Confirmed=confirmed});
   }return result;
  }
 }
 public sealed class EditHistory {
  private readonly List<Report> undo=new List<Report>(),redo=new List<Report>();
  public bool CanUndo {get{return undo.Count>0;}} public bool CanRedo {get{return redo.Count>0;}}
  public void Reset(){undo.Clear();redo.Clear();}
  public void Record(Report before,Report after){if(before==null||Logic.ContentKey(before)==Logic.ContentKey(after))return;undo.Add(Codec.Clone(before));if(undo.Count>100)undo.RemoveAt(0);redo.Clear();}
  public Report Undo(Report current){if(!CanUndo)return null;redo.Add(Codec.Clone(current));var result=undo[undo.Count-1];undo.RemoveAt(undo.Count-1);return Codec.Clone(result);}
  public Report Redo(Report current){if(!CanRedo)return null;undo.Add(Codec.Clone(current));var result=redo[redo.Count-1];redo.RemoveAt(redo.Count-1);return Codec.Clone(result);}
 }
 public class VesselRow:INotifyPropertyChanged,IEditableObject {
  public Snapshot Data;public Action OnChanged;public bool Changed{get;set;}public string ObservationTime{get;set;}public string IssueDays{get;set;}public string LastChange{get;set;}private Snapshot editSnapshot;
  public VesselRow(Snapshot data){Data=data;}
  public string Name{get{return Data.Name;}} public string Overall{get{return Logic.Overall(Data);}}
  public string OverallDisplay{get{return Overall+(Data.Override=="Auto"?"":" · Manual");}}public string OverallExplanation{get{return Logic.Explanation(Data);}}
  public string Reviewed{get{return Data.ReviewedAt==ObservationTime?"Confirmed":"Not confirmed";}}
  public string Override{get{return Data.Override;}set{if(Data.Override!=value){Data.Override=value;Notify();}}}
  public string Location{get{return Data.Location;}set{if(Data.Location!=value){Data.Location=value;Notify();}}}
  public string Remarks{get{return Data.Remarks;}set{if(Data.Remarks!=value){Data.Remarks=value;Notify();}}}
  public string Warning{get{return Logic.Warning(Data);}}
  public string this[string key]{get{return Data.Services.ContainsKey(key)?Data.Services[key]:"Unknown";}set{if(this[key]!=value){Data.Services[key]=value;if(Data.VerifiedAt==null)Data.VerifiedAt=new Dictionary<string,string>();if(!string.IsNullOrEmpty(ObservationTime))Data.VerifiedAt[key]=ObservationTime;Notify();}}}
  public void BeginEdit(){if(editSnapshot==null)editSnapshot=Codec.Clone(Data);}public void EndEdit(){editSnapshot=null;}
  public void CancelEdit(){if(editSnapshot==null)return;Data.CopyFrom(editSnapshot);editSnapshot=null;Notify();}
  public event PropertyChangedEventHandler PropertyChanged;private void Notify(){if(OnChanged!=null)OnChanged();Refresh();}
  public void Refresh(){if(PropertyChanged!=null)PropertyChanged(this,new PropertyChangedEventArgs(""));}
 }
}
