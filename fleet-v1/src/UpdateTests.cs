using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Security.Cryptography;
using System.Threading;
using System.Threading.Tasks;

namespace FleetMonitor {
 public static class UpdateTests {
  private static int count;
  private static void Check(bool result,string label){if(!result)throw new Exception("FAILED update check: "+label);count++;}
  private static bool Fails(Action action){try{action();return false;}catch(IOException){return true;}}
  private static GitHubRelease Release() {return new GitHubRelease{tag_name="v1.3.0",body="Release notes",assets=new List<GitHubAsset>{new GitHubAsset{name="FleetMonitor-Setup-1.3.0.exe",state="uploaded",size=100,digest="sha256:"+new string('a',64),browser_download_url="https://github.com/fleet-owner/fleet-monitor/releases/download/v1.3.0/FleetMonitor-Setup-1.3.0.exe"}}};}
  private sealed class FakeHandler:HttpMessageHandler {
   public Func<HttpRequestMessage,HttpResponseMessage> Reply;
   protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request,CancellationToken cancel){cancel.ThrowIfCancellationRequested();return Task.FromResult(Reply(request));}
  }
  public static int Run(string directory,string setupPath) {
   count=0;string repo="fleet-owner/fleet-monitor";
   Check(UpdateRules.Repository("https://github.com/fleet-owner/fleet-monitor/")==repo,"normalize GitHub repository URL");
   Check(UpdateRules.Repository(repo+".git")==repo,"normalize git clone URL");
   foreach(var invalid in new[]{"","http://github.com/a/b","https://github.com.evil.test/a/b","owner/repo/extra","../repo","owner/..","owner/repo?token=x"})Check(Fails(()=>UpdateRules.Repository(invalid)),"reject invalid update source");
   Check(UpdateRules.ParseVersion("v1.3.0")==new Version(1,3,0,0),"normalize numeric versions");
   Check(UpdateRules.ParseVersion("V2.0.0.4")==new Version(2,0,0,4),"four-part versions");
   Check(Fails(()=>UpdateRules.ParseVersion("v1.3.0-beta")),"reject prerelease version syntax");
   var current=new Version(1,2,0,0);var release=Release();
   Check(UpdateRules.Select(repo,release,current).Label=="1.3.0","select newer installer");
   Check(UpdateRules.Select(repo,release,new Version(1,3,0,0))==null,"equal version does not update");
   Check(UpdateRules.Select(repo,release,new Version(2,0,0,0))==null,"older release cannot downgrade");
   release.draft=true;Check(Fails(()=>UpdateRules.Select(repo,release,current)),"draft release rejected");release.draft=false;release.prerelease=true;Check(Fails(()=>UpdateRules.Select(repo,release,current)),"prerelease rejected");release.prerelease=false;
   release.assets[0].digest=null;Check(Fails(()=>UpdateRules.Select(repo,release,current)),"require GitHub digest");release=Release();
   release.assets.Add(Codec.Clone(release.assets[0]));Check(Fails(()=>UpdateRules.Select(repo,release,current)),"reject ambiguous installer assets");release=Release();
   release.assets[0].size=UpdateRules.MaxInstallerBytes+1;Check(Fails(()=>UpdateRules.Select(repo,release,current)),"bound installer size");release=Release();
   release.assets[0].name="OtherApplication.exe";Check(Fails(()=>UpdateRules.Select(repo,release,current)),"reject unrelated asset name");
   foreach(var url in new[]{"http://github.com/fleet-owner/fleet-monitor/releases/download/v1.3.0/a.exe","https://github.com/other/repo/releases/download/v1.3.0/a.exe","https://github.com.evil.test/fleet-owner/fleet-monitor/releases/download/x/a.exe","https://github.com:444/fleet-owner/fleet-monitor/releases/download/x/a.exe"})Check(Fails(()=>UpdateRules.AssetUri(repo,url)),"restrict download URL to configured repository");
   Check(UpdateRules.AllowedDownloadHost(new Uri("https://release-assets.githubusercontent.com/file"),false),"allow GitHub release CDN");
   Check(!UpdateRules.AllowedDownloadHost(new Uri("https://attacker.example/file"),false),"reject redirect to unrelated host");
   Check(!UpdateRules.AllowedDownloadHost(new Uri("https://github.com/file"),true),"metadata stays on API host");
   using(var client=new UpdateClient(new FakeHandler{Reply=r=>new HttpResponseMessage(HttpStatusCode.NotFound)}))Check(Fails(()=>client.Latest(repo,current,CancellationToken.None).GetAwaiter().GetResult()),"handle missing public release");
   using(var client=new UpdateClient(new FakeHandler{Reply=r=>new HttpResponseMessage(HttpStatusCode.Forbidden)}))Check(Fails(()=>client.Latest(repo,current,CancellationToken.None).GetAwaiter().GetResult()),"handle GitHub rate limit");
   using(var client=new UpdateClient(new FakeHandler{Reply=r=>new HttpResponseMessage(HttpStatusCode.OK){Content=new StringContent(Codec.Json(Release()))}}))Check(client.Latest(repo,current,CancellationToken.None).GetAwaiter().GetResult().Version==new Version(1,3,0,0),"parse release through HTTP client");
   using(var client=new UpdateClient(new FakeHandler{Reply=r=>{var response=new HttpResponseMessage(HttpStatusCode.Redirect);response.Headers.Location=new Uri("https://attacker.example/release");return response;}}))Check(Fails(()=>client.Latest(repo,current,CancellationToken.None).GetAwaiter().GetResult()),"reject external metadata redirect");
   using(var cancelled=new CancellationTokenSource())using(var client=new UpdateClient(new FakeHandler{Reply=r=>new HttpResponseMessage(HttpStatusCode.OK)})) {cancelled.Cancel();bool stopped=false;try{client.Latest(repo,current,cancelled.Token).GetAwaiter().GetResult();}catch(OperationCanceledException){stopped=true;}Check(stopped,"cancel update check");}
   if(!string.IsNullOrWhiteSpace(setupPath)) {
    byte[] setup=File.ReadAllBytes(setupPath);var metadata=System.Diagnostics.FileVersionInfo.GetVersionInfo(setupPath);string version=metadata.FileMajorPart+"."+metadata.FileMinorPart+"."+metadata.FileBuildPart;
    string digest;using(var sha=SHA256.Create())digest=BitConverter.ToString(sha.ComputeHash(setup)).Replace("-","").ToLowerInvariant();
    var verified=Release();verified.tag_name="v"+version;verified.assets[0].name="FleetMonitor-Setup-"+version+".exe";verified.assets[0].size=setup.Length;verified.assets[0].digest="sha256:"+digest;verified.assets[0].browser_download_url="https://github.com/"+repo+"/releases/download/v"+version+"/"+verified.assets[0].name;
    var available=UpdateRules.Select(repo,verified,new Version(1,0,0,0));UpdateRules.VerifyInstaller(setupPath,available);Check(true,"verify real built installer digest and version");
    string downloads=Path.Combine(directory,"update-downloads");
    using(var client=new UpdateClient(new FakeHandler{Reply=r=>{if(r.RequestUri.Host=="github.com"){var redirect=new HttpResponseMessage(HttpStatusCode.Redirect);redirect.Headers.Location=new Uri("https://release-assets.githubusercontent.com/example");return redirect;}return new HttpResponseMessage(HttpStatusCode.OK){Content=new ByteArrayContent(setup)};}})) {
     string file=client.Download(available,downloads,null,CancellationToken.None).GetAwaiter().GetResult();Check(File.ReadAllBytes(file).SequenceEqual(setup),"download verified installer through GitHub CDN redirect");
    }
    byte[] corrupt=(byte[])setup.Clone();corrupt[corrupt.Length-1]^=1;
    string rejected=Path.Combine(directory,"bad-downloads");
    using(var client=new UpdateClient(new FakeHandler{Reply=r=>new HttpResponseMessage(HttpStatusCode.OK){Content=new ByteArrayContent(corrupt)}}))Check(Fails(()=>client.Download(available,rejected,null,CancellationToken.None).GetAwaiter().GetResult()),"reject corrupted download");
    Check(!Directory.EnumerateFileSystemEntries(rejected).Any(),"remove incomplete or invalid download");
    var mismatch=Codec.Clone(verified);mismatch.assets[0].size++;Check(Fails(()=>UpdateRules.VerifyInstaller(setupPath,UpdateRules.Select(repo,mismatch,new Version(1,0,0,0)))),"verify actual file size");
    string app=System.Reflection.Assembly.GetExecutingAssembly().Location;byte[] wrong=File.ReadAllBytes(app);using(var sha=SHA256.Create())verified.assets[0].digest="sha256:"+BitConverter.ToString(sha.ComputeHash(wrong)).Replace("-","").ToLowerInvariant();verified.assets[0].size=wrong.Length;
    Check(Fails(()=>UpdateRules.VerifyInstaller(app,UpdateRules.Select(repo,verified,new Version(1,0,0,0)))),"reject executable with wrong setup identity even if checksum matches");
   }
   return count;
  }
 }
}
