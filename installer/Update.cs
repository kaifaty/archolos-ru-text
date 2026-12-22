using System;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Net;
using System.Reflection;
using System.Runtime.Serialization;
using System.Runtime.Serialization.Json;
using System.Text.RegularExpressions;
using System.Threading;

namespace ArcholosRu {
    internal static partial class Installer {
        const string ReleaseApi="https://api.github.com/repos/kaifaty/archolos-ru-text/releases/latest";
        const string SetupName="Archolos-RU-Setup.exe";

        [DataContract]
        sealed class ReleaseInfo {
            [DataMember(IsRequired=true)] public string tag_name { get; set; }
            [DataMember(IsRequired=true)] public bool draft { get; set; }
            [DataMember(IsRequired=true)] public bool prerelease { get; set; }
            [DataMember(IsRequired=true)] public SetupAsset[] assets { get; set; }
        }
        [DataContract]
        internal sealed class SetupAsset {
            [DataMember] public string name { get; set; }
            [DataMember] public string state { get; set; }
            [DataMember] public string digest { get; set; }
            [DataMember] public string browser_download_url { get; set; }
            [DataMember] public long size { get; set; }
        }
        internal static SetupAsset ReadRelease(Stream input) {
            var release=(ReleaseInfo)new DataContractJsonSerializer(typeof(ReleaseInfo)).ReadObject(input);
            if(release.draft || release.prerelease || !NewerRelease(Releases+"tag/"+release.tag_name)) return null;
            var asset=release.assets.SingleOrDefault(a=>a.name==SetupName);
            Require(asset!=null && asset.state=="uploaded" && asset.size>0 && asset.size<=16*1024*1024 &&
                    asset.browser_download_url==Releases+"download/"+release.tag_name+"/"+SetupName &&
                    Regex.IsMatch(asset.digest??"", @"\Asha256:[0-9a-f]{64}\z"),
                    "Не удалось проверить данные нового установщика на GitHub.");
            return asset;
        }
        internal static SetupAsset CheckRelease() {
            ServicePointManager.SecurityProtocol=SecurityProtocolType.Tls12;
            var req=(HttpWebRequest)WebRequest.Create(ReleaseApi);
            req.UserAgent="Archolos-RU-Setup/"+Tag;
            req.Timeout=req.ReadWriteTimeout=6000;
            req.AllowAutoRedirect=false;
            using(var response=(HttpWebResponse)req.GetResponse()) {
                Require(response.StatusCode==HttpStatusCode.OK,"Не удалось получить описание выпуска GitHub.");
                using(var input=response.GetResponseStream()) return ReadRelease(input);
            }
        }

        static string BackupExe(string exe,string id) { return exe+"."+id+".bak"; }
        static string ReadyEvent(string id) { return @"Local\ArcholosRU-Ready-"+id; }

        // Acknowledge startup before waiting for the old window to release the single-instance mutex.
        internal static bool AcknowledgeUpdate(string[] args) {
            if(args.Length!=2 || args[0]!="--updated" || !Regex.IsMatch(args[1],@"\A[0-9a-f]{32}\z")) return false;
            try {
                using(var ready=EventWaitHandle.OpenExisting(ReadyEvent(args[1]))) ready.Set();
                return true;
            } catch(WaitHandleCannotBeOpenedException) { return false; }
        }
        internal static void CleanPrevious(string id) {
            string backup=BackupExe(Assembly.GetExecutingAssembly().Location,id);
            for(int i=0;i<20;i++) {
                try { File.Delete(backup); return; }
                catch(IOException) {}
                catch(UnauthorizedAccessException) {}
                Thread.Sleep(100);
            }
        }

        internal static void UpdateSetup(SetupAsset asset, CancellationToken cancel) {
            string exe=Assembly.GetExecutingAssembly().Location;
            string id=Guid.NewGuid().ToString("N"), temp=exe+"."+id+".tmp";
            string original=Hash(exe);
            Require((File.GetAttributes(exe)&FileAttributes.ReparsePoint)==0,"Запустите установщик из обычной папки.");
            try {
                try { Transfer(asset.browser_download_url,temp,asset.size,delegate {},cancel,true); }
                catch(WebException) { cancel.ThrowIfCancellationRequested(); throw; }
                catch(IOException) { cancel.ThrowIfCancellationRequested(); throw; }
                cancel.ThrowIfCancellationRequested();
                Require(Hash(exe)==original,"Установщик на диске изменился во время загрузки.");
                ReplaceSetup(exe,temp,asset.digest,id,cancel);
            } finally { if(File.Exists(temp)) File.Delete(temp); }
        }
        internal static void ReplaceSetup(string exe,string temp,string digest,string id,CancellationToken cancel) {
            string backup=BackupExe(exe,id);
            using(var ready=new EventWaitHandle(false,EventResetMode.ManualReset,ReadyEvent(id))) {
                Require("sha256:"+Hash(temp)==digest,"Не совпала контрольная сумма нового установщика.");
                var next=AssemblyName.GetAssemblyName(temp);
                Require(next.Name==Path.GetFileNameWithoutExtension(SetupName) &&
                        next.Version>Assembly.GetExecutingAssembly().GetName().Version,
                        "В выпуске нет более новой версии установщика.");
                cancel.ThrowIfCancellationRequested();
                try { File.Replace(temp,exe,backup); }
                catch {
                    if(!File.Exists(exe) && File.Exists(backup)) File.Move(backup,exe);
                    throw;
                }
                try {
                    // Hold a read lock from the final integrity check through process creation.
                    using(var file=File.OpenRead(exe)) {
                        Require("sha256:"+Hash(file)==digest,"Файл установщика изменился перед запуском.");
                        var start=new ProcessStartInfo(exe,"--updated "+id) {
                            UseShellExecute=false, WorkingDirectory=Path.GetDirectoryName(exe)
                        };
                        using(var child=Process.Start(start)) {
                            for(int i=0;i<150;i++) {
                                if(ready.WaitOne(100)) return;
                                if(child.HasExited) break;
                            }
                            throw new IOException("Новая версия не подтвердила запуск.");
                        }
                    }
                } catch {
                    // The running image still maps the backup. ReplaceFile needs a writable source.
                    File.Copy(backup,temp);
                    File.Replace(temp,exe,null);
                    throw;
                }
            }
        }
    }
}
