// The last .NET installer validates the assembly name, version and ready event.
using System;
using System.IO;
using System.Net;
using System.Diagnostics;
using System.Threading;
using System.Reflection;
using System.Security.Cryptography;
using System.Windows.Forms;
[assembly: AssemblyVersion("2.0.1.30")]
static class Bridge {
    const string Name="Archolos-Launcher.exe";
    static string Digest(string file) {
        using(var stream=File.OpenRead(file))
        using(var sha=SHA256.Create())
            return BitConverter.ToString(sha.ComputeHash(stream)).Replace("-","").ToLowerInvariant();
    }
    static void Check(bool ok,string message) {
        if(!ok) throw new IOException(message);
    }
    static void Main(string[] args) {
        try {
            Guid id; if(args.Length==2 && args[0]=="--updated" && Guid.TryParseExact(args[1],"N",out id))
                using(var e=EventWaitHandle.OpenExisting(@"Local\ArcholosRU-Ready-"+args[1])) e.Set();
            string folder=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"Archolos-RU","Launcher");
            Directory.CreateDirectory(folder);
            string exe=Path.Combine(folder,Name);
            string expected;
            using(var sr=new StreamReader(Assembly.GetExecutingAssembly().GetManifestResourceStream("launcher.sha256")))
                expected=sr.ReadToEnd().Trim().ToLowerInvariant();
            if(!File.Exists(exe)){
                string temp=Path.Combine(folder,Guid.NewGuid().ToString("N"));
                try {
                    ServicePointManager.SecurityProtocol=SecurityProtocolType.Tls12;
                    using(var client=new WebClient())
                        client.DownloadFile("https://github.com/kaifaty/archolos-ru-text/releases/download/v2.0.1.27583160.30/"+Name,temp);
                    Check(Digest(temp)==expected,"Не совпала контрольная сумма лаунчера.");
                    File.Move(temp,exe);
                } finally { if(File.Exists(temp)) File.Delete(temp); }
            }
            Check(Digest(exe)==expected,"В папке уже есть другая версия. Запустите её из "+folder);
            string dir=Directory.CreateDirectory(Path.Combine(folder,Guid.NewGuid().ToString("N"))).FullName;
            string ready=Path.Combine(dir,"ready");
            var si=new ProcessStartInfo(exe){UseShellExecute=false,WorkingDirectory=folder};
            si.EnvironmentVariables["ARCHOLOS_READY"]=ready;
            using(var child=Process.Start(si)){
                for(int i=0;i<300&&!File.Exists(ready)&&!child.HasExited;i++) Thread.Sleep(100);
                Check(File.Exists(ready),"Запустите программу перехода снова.");
            }
            File.Delete(ready); Directory.Delete(dir);
            dynamic shell=Activator.CreateInstance(Type.GetTypeFromProgID("WScript.Shell"));
            var desktop=Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory);
            var prior=Path.Combine(desktop,"Архолос — Русификатор.lnk");
            var path=Path.Combine(desktop,"Архолос — Лаунчер.lnk");
            if(File.Exists(path))return;
            dynamic link=shell.CreateShortcut(path);
            link.TargetPath=exe;
            link.WorkingDirectory=folder;
            link.Save();
            if(File.Exists(prior)){
                dynamic old=shell.CreateShortcut(prior);
                var installed=Path.Combine(Path.GetDirectoryName(folder),"Archolos-RU-Setup.exe");
                if(String.Equals(old.TargetPath,installed,StringComparison.OrdinalIgnoreCase)&&String.IsNullOrEmpty(old.Arguments)){
                    old.TargetPath=exe;
                    old.WorkingDirectory=folder;
                    old.IconLocation=exe+",0";
                    old.Save();
                }
            }
        } catch(Exception e) { MessageBox.Show(e.Message,"Архолос"); }
    }
}
