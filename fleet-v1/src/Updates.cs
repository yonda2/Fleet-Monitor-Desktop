using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Reflection;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;

namespace FleetMonitor {
 public class UpdateSource {public string Repository {get;set;}}
 public class GitHubAsset {
  public string name {get;set;} public string state {get;set;} public string browser_download_url {get;set;} public string digest {get;set;} public long size {get;set;}
 }
 public class GitHubRelease {
  public string tag_name {get;set;} public bool draft {get;set;} public bool prerelease {get;set;} public string body {get;set;} public List<GitHubAsset> assets {get;set;}
 }
 public class AvailableUpdate {
  public Version Version;public string Label,Repository,Notes;public GitHubAsset Asset;
 }
 public static class UpdateRules {
  public const long MaxInstallerBytes=256L*1024*1024;
  public static string Repository(string input) {
   string value=(input??"").Trim().TrimEnd('/');
   if(value.StartsWith("https://github.com/",StringComparison.OrdinalIgnoreCase))value=value.Substring("https://github.com/".Length);
   if(value.EndsWith(".git",StringComparison.OrdinalIgnoreCase))value=value.Substring(0,value.Length-4);
   if(!Regex.IsMatch(value,@"\A[A-Za-z0-9](?:[A-Za-z0-9-]{0,38})/[A-Za-z0-9_.-]{1,100}\z") || value.Split('/')[1]=="." || value.Split('/')[1]=="..")throw new IOException("The update source must be a public GitHub repository in owner/repository format.");
   return value;
  }
  public static Version ParseVersion(string tag) {
   var match=Regex.Match(tag??"",@"\Av?(\d+)\.(\d+)\.(\d+)(?:\.(\d+))?\z",RegexOptions.IgnoreCase);Version version;
   if(!match.Success || !Version.TryParse(match.Groups[1].Value+"."+match.Groups[2].Value+"."+match.Groups[3].Value+"."+(match.Groups[4].Success?match.Groups[4].Value:"0"),out version))throw new IOException("The release must use a stable numeric version, for example v1.3.0.");
   return version;
  }
  public static Uri AssetUri(string repository,string value) {
   Uri uri;string prefix="/"+Repository(repository)+"/releases/download/";
   if(!Uri.TryCreate(value,UriKind.Absolute,out uri) || uri.Scheme!="https" || !uri.IsDefaultPort || !string.IsNullOrEmpty(uri.UserInfo) || !uri.Host.Equals("github.com",StringComparison.OrdinalIgnoreCase) || !uri.AbsolutePath.StartsWith(prefix,StringComparison.OrdinalIgnoreCase))throw new IOException("The installer URL is outside the configured GitHub repository.");
   return uri;
  }
  public static string HashFromDigest(string digest) {
   if(!Regex.IsMatch(digest??"",@"\Asha256:[0-9a-fA-F]{64}\z"))throw new IOException("GitHub did not provide a SHA-256 digest for this installer. Publish a new release asset before updating.");
   return digest.Substring(7).ToLowerInvariant();
  }
  public static AvailableUpdate Select(string repository,GitHubRelease release,Version current) {
   repository=Repository(repository);if(release==null || release.draft || release.prerelease)throw new IOException("No stable published release is available.");
   Version version=ParseVersion(release.tag_name);if(version<=current)return null;
   string label=release.tag_name.TrimStart('v','V');string expected="FleetMonitor-Setup-"+label+".exe";
   var matches=(release.assets??new List<GitHubAsset>()).Where(a=>a!=null && a.name==expected && a.state=="uploaded").ToList();
   if(matches.Count!=1)throw new IOException("This release needs one Windows installer named "+expected+".");
   var asset=matches[0];if(asset.size<=0 || asset.size>MaxInstallerBytes)throw new IOException("The release installer size is invalid.");
   AssetUri(repository,asset.browser_download_url);HashFromDigest(asset.digest);
   return new AvailableUpdate{Version=version,Label=label,Repository=repository,Notes=(release.body??""),Asset=asset};
  }
  public static bool AllowedDownloadHost(Uri uri,bool metadata) {
   if(uri.Scheme!="https" || !uri.IsDefaultPort || !string.IsNullOrEmpty(uri.UserInfo))return false;
   if(metadata)return uri.Host.Equals("api.github.com",StringComparison.OrdinalIgnoreCase);
   return new[]{"github.com","release-assets.githubusercontent.com","objects.githubusercontent.com","github-releases.githubusercontent.com"}.Contains(uri.Host,StringComparer.OrdinalIgnoreCase);
  }
  public static void VerifyInstaller(string path,AvailableUpdate update) {
   var info=new FileInfo(path);if(info.Length!=update.Asset.size)throw new IOException("The downloaded installer size does not match GitHub.");
   string digest;using(var sha=SHA256.Create())using(var file=File.OpenRead(path))digest=BitConverter.ToString(sha.ComputeHash(file)).Replace("-","").ToLowerInvariant();
   if(digest!=HashFromDigest(update.Asset.digest))throw new IOException("The installer checksum does not match GitHub. The file will not run.");
   var version=FileVersionInfo.GetVersionInfo(path);
   if(version.ProductName!="Fleet Connectivity Monitor" || new Version(version.FileMajorPart,version.FileMinorPart,version.FileBuildPart,version.FilePrivatePart)!=update.Version || version.FileDescription!="Fleet Connectivity Monitor Setup")throw new IOException("The file is not the expected Fleet Monitor setup version.");
  }
 }
 public sealed class UpdateClient:IDisposable {
  private HttpClient client;
  public UpdateClient():this(new HttpClientHandler{AllowAutoRedirect=false,UseCookies=false}){}
  internal UpdateClient(HttpMessageHandler handler) {
   ServicePointManager.SecurityProtocol|=SecurityProtocolType.Tls12;
   client=new HttpClient(handler){Timeout=TimeSpan.FromSeconds(90)};
   client.DefaultRequestHeaders.UserAgent.ParseAdd("FleetConnectivityMonitor/"+Assembly.GetExecutingAssembly().GetName().Version.ToString(3));
  }
  private async Task<HttpResponseMessage> Get(Uri uri,bool metadata,CancellationToken cancel) {
   for(int hop=0;hop<6;hop++) {
    if(!UpdateRules.AllowedDownloadHost(uri,metadata))throw new IOException("GitHub redirected to an unsupported download host.");
    using(var request=new HttpRequestMessage(HttpMethod.Get,uri)) {
     if(metadata){request.Headers.Accept.ParseAdd("application/vnd.github+json");request.Headers.Add("X-GitHub-Api-Version","2022-11-28");}
     var response=await client.SendAsync(request,HttpCompletionOption.ResponseHeadersRead,cancel);int status=(int)response.StatusCode;
     if(new[]{301,302,303,307,308}.Contains(status)) {
      var location=response.Headers.Location;response.Dispose();if(location==null)throw new IOException("The download redirect is missing a destination.");uri=location.IsAbsoluteUri?location:new Uri(uri,location);continue;
     }
     if(status==404){response.Dispose();throw new IOException("No public published release was found. Check the GitHub repository and publish a release first.");}
     if(status==403 || status==429){response.Dispose();throw new IOException("GitHub denied this request or the request limit was reached. Try again later.");}
     if(!response.IsSuccessStatusCode){response.Dispose();throw new IOException("GitHub returned HTTP "+status+". Try again later.");}
     return response;
    }
   }
   throw new IOException("Too many GitHub download redirects.");
  }
  public async Task<AvailableUpdate> Latest(string repository,Version current,CancellationToken cancel) {
   repository=UpdateRules.Repository(repository);
   using(var timeout=CancellationTokenSource.CreateLinkedTokenSource(cancel)) {
    timeout.CancelAfter(TimeSpan.FromSeconds(25));
    using(var response=await Get(new Uri("https://api.github.com/repos/"+repository+"/releases/latest"),true,timeout.Token))
    using(var stream=await response.Content.ReadAsStreamAsync())using(var buffer=new MemoryStream()) {
     byte[] block=new byte[8192];int count;while((count=await stream.ReadAsync(block,0,block.Length,timeout.Token))>0){if(buffer.Length+count>1024*1024)throw new IOException("The release response is too large.");buffer.Write(block,0,count);}
     return UpdateRules.Select(repository,Codec.Read<GitHubRelease>(Encoding.UTF8.GetString(buffer.ToArray())),current);
    }
   }
  }
  public async Task<string> Download(AvailableUpdate update,string directory,IProgress<int> progress,CancellationToken cancel) {
   Directory.CreateDirectory(directory);string folder=Path.Combine(directory,Guid.NewGuid().ToString("N"));Directory.CreateDirectory(folder);
   string partial=Path.Combine(folder,"installer.download"),final=Path.Combine(folder,update.Asset.name);
   try {
    using(var timeout=CancellationTokenSource.CreateLinkedTokenSource(cancel)) {
     timeout.CancelAfter(TimeSpan.FromMinutes(3));
     using(var response=await Get(UpdateRules.AssetUri(update.Repository,update.Asset.browser_download_url),false,timeout.Token)) {
      if(response.Content.Headers.ContentLength.HasValue && response.Content.Headers.ContentLength.Value!=update.Asset.size)throw new IOException("Unexpected installer download length.");
      using(var input=await response.Content.ReadAsStreamAsync())using(var output=new FileStream(partial,FileMode.CreateNew,FileAccess.Write,FileShare.None,65536,true)) {
       byte[] block=new byte[65536];int count;long total=0;while((count=await input.ReadAsync(block,0,block.Length,timeout.Token))>0){total+=count;if(total>update.Asset.size || total>UpdateRules.MaxInstallerBytes)throw new IOException("The download exceeds the expected installer size.");await output.WriteAsync(block,0,count,timeout.Token);if(progress!=null)progress.Report((int)(total*100/update.Asset.size));}
      }
     }
    }
    UpdateRules.VerifyInstaller(partial,update);File.Move(partial,final);return final;
   }catch{if(File.Exists(partial))File.Delete(partial);if(File.Exists(final))File.Delete(final);if(!Directory.EnumerateFileSystemEntries(folder).Any())Directory.Delete(folder,false);throw;}
  }
  public void Dispose(){client.Dispose();}
 }
 public sealed class UpdatesWindow {
  private Window dialog;private TextBlock status;private TextBox notes;private ProgressBar progress;private Button action;private UpdateClient client;private CancellationTokenSource cancel=new CancellationTokenSource();
  private AvailableUpdate available;private string installer,repository,directory;private bool busy,installed;private Action<AvailableUpdate,string> launch;
  public UpdatesWindow(Window owner,string repo,string updateDirectory,bool canInstall,Action<AvailableUpdate,string> install) {
   repository=repo;directory=updateDirectory;installed=canInstall;launch=install;client=new UpdateClient();
   dialog=new Window{Owner=owner,Title="Fleet Monitor updates",Width=650,Height=560,MinWidth=600,MinHeight=500,WindowStartupLocation=WindowStartupLocation.CenterOwner,Resources=owner.Resources,Background=(System.Windows.Media.Brush)owner.Resources["Bg"],Foreground=(System.Windows.Media.Brush)owner.Resources["Text"],FontFamily=new System.Windows.Media.FontFamily("Segoe UI"),FontSize=13};
   var dock=new DockPanel{Margin=new Thickness(24)};dialog.Content=dock;
   var bottom=new StackPanel{Margin=new Thickness(0,14,0,0)};DockPanel.SetDock(bottom,Dock.Bottom);dock.Children.Add(bottom);
   progress=new ProgressBar{Height=7,Minimum=0,Maximum=100,Visibility=Visibility.Collapsed,Margin=new Thickness(0,0,0,14)};bottom.Children.Add(progress);
   var buttons=new StackPanel{Orientation=Orientation.Horizontal,HorizontalAlignment=HorizontalAlignment.Right};bottom.Children.Add(buttons);
   var close=new Button{Content="Close",IsCancel=true};action=new Button{Content="Retry update"};buttons.Children.Add(close);buttons.Children.Add(action);
   var top=new StackPanel{Margin=new Thickness(0,0,0,16)};DockPanel.SetDock(top,Dock.Top);dock.Children.Add(top);
   top.Children.Add(new TextBlock{Text="Application updates",FontSize=24,FontWeight=FontWeights.SemiBold});
   top.Children.Add(new TextBlock{Text="Installed version: "+Assembly.GetExecutingAssembly().GetName().Version.ToString(3),Margin=new Thickness(0,10,0,8)});
   top.Children.Add(new TextBlock{Text=string.IsNullOrWhiteSpace(repo)?"Update source is not configured yet.":"Source: https://github.com/"+repo,TextWrapping=TextWrapping.Wrap});
   status=new TextBlock{Text="A newer version will be downloaded and installed, then the application will restart. Your reports stay on this computer.",TextWrapping=TextWrapping.Wrap,Margin=new Thickness(0,14,0,0)};top.Children.Add(status);
   notes=new TextBox{Text="Release notes will appear here.",IsReadOnly=true,TextWrapping=TextWrapping.Wrap,AcceptsReturn=true,VerticalScrollBarVisibility=ScrollBarVisibility.Auto,Padding=new Thickness(12)};dock.Children.Add(notes);
   close.Click+=(s,e)=>dialog.Close();action.Click+=async(s,e)=>await Act();
   dialog.Loaded+=async(s,e)=>await Act();
   dialog.Closed+=(s,e)=>{cancel.Cancel();if(!busy)client.Dispose();};
  }
  public void Show(){dialog.ShowDialog();}
  private async Task Act() {
   if(busy)return;
   if(installer!=null) {
    try {UpdateRules.VerifyInstaller(installer,available);
     launch(available,installer);dialog.Close();
    }catch(Exception e){MessageBox.Show(dialog,e.Message,"Update could not start",MessageBoxButton.OK,MessageBoxImage.Error);}return;
   }
   busy=true;action.IsEnabled=false;
   try {
    if(available==null) {
     if(string.IsNullOrWhiteSpace(repository))throw new IOException("The GitHub repository has not been configured for this build yet.");
     status.Text="Checking the latest published GitHub release…";available=await client.Latest(repository,Assembly.GetExecutingAssembly().GetName().Version,cancel.Token);
     if(available==null){status.Text="You are using the latest available version.";notes.Text="No newer stable release was found.";return;}
     notes.Text=available.Notes.Length==0?"No release notes were provided.":available.Notes;
     status.Text="Version "+available.Label+" is available."+(installed?" Download it to continue.":" Automatic installation is available in the installed edition; this portable copy will keep its database unchanged.");
     if(!installed){action.Content="Check again";available=null;return;}
    }
    if(installed) {
     status.Text="Downloading version "+available.Label+"…";progress.Visibility=Visibility.Visible;
     installer=await client.Download(available,directory,new Progress<int>(v=>{progress.Value=v;}),cancel.Token);
     status.Text="Download verified. Backing up reports and starting the update…";
     UpdateRules.VerifyInstaller(installer,available);launch(available,installer);dialog.Close();
    }
   }catch(OperationCanceledException){if(!cancel.IsCancellationRequested)status.Text="The update request timed out. Try again.";}
   catch(Exception e){status.Text="Update unavailable: "+e.Message;}
   finally{busy=false;if(cancel.IsCancellationRequested)client.Dispose();else action.IsEnabled=true;}
  }
 }
}
