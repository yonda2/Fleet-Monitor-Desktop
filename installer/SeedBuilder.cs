using System;
using System.IO;
using System.Linq;
using System.Collections.Generic;
using System.Text;
using System.Security.Cryptography;
using FleetMonitor;
public static class SeedBuilder {
 public static int Main(string[] args) {
  string[] names=File.ReadAllLines(args[0]).Select(x=>x.Trim()).Where(x=>x!="").ToArray();
  if(names.Length!=31 || names.Distinct(StringComparer.OrdinalIgnoreCase).Count()!=names.Length)throw new Exception("Expected 31 unique vessel names.");
  using(var baseline=new Store(args[2])) {
   baseline.Seed();var prior=baseline.Reports().Single();
   var fleet=new FleetConfig{Services=prior.Services.ToList(),Vessels=new List<Vessel>()};
   var report=new Report{Date="",Saved="",Services=prior.Services.ToList(),Vessels=new List<Snapshot>()};
   foreach(string name in names) {
    string id;using(var sha=SHA256.Create())id=BitConverter.ToString(sha.ComputeHash(Encoding.UTF8.GetBytes(name))).Replace("-","").Substring(0,32).ToLowerInvariant();
    var vessel=new Vessel{Id=id,Name=name,Order=fleet.Vessels.Count+1};fleet.Vessels.Add(vessel);
    var old=prior.Vessels.FirstOrDefault(v=>v.Name.Replace(" ","").Equals(name.Replace(" ",""),StringComparison.OrdinalIgnoreCase));
    var snapshot=old==null?new Snapshot():Codec.Clone(old);snapshot.VesselId=id;snapshot.Name=name;
    foreach(var svc in fleet.Services)if(!snapshot.Services.ContainsKey(svc))snapshot.Services[svc]="Unknown";
    report.Vessels.Add(snapshot);
   }
   var package=new SeedPackage{Fleet=fleet,InitialReport=report};
   File.WriteAllText(args[1],Codec.Json(package),new UTF8Encoding(true));
   Console.WriteLine("Seed template: "+names.Length+" vessels; "+report.Vessels.Count(v=>Logic.Overall(v)=="Online")+" Online; "+report.Vessels.Count(v=>Logic.Overall(v)=="Degraded")+" Degraded; "+report.Vessels.Count(v=>Logic.Overall(v)=="Unknown")+" Unknown.");
  }
  return 0;
 }
}
