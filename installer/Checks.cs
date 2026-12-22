using System;
using System.IO;
using System.Threading;
using System.Text;
using System.Linq;
using System.IO.Compression;
using System.Security.Cryptography;
using System.Text.RegularExpressions;
using ArcholosRu;
class Checks {
    static void Check(bool state,string note) { if(!state) throw new Exception(note); }
    static string Sum(string path) {
        using(var src=File.OpenRead(path))
        using(var sha=SHA256.Create()) return BitConverter.ToString(sha.ComputeHash(src)).Replace("-","").ToLowerInvariant();
    }
    static string Quiet(string p) { return File.ReadAllText(p, Encoding.GetEncoding(28591)); }
    static void Main(string[] args) {
        try { Run(args); }
        catch(Exception ex) { Console.WriteLine(ex.ToString()); Environment.ExitCode=1; }
    }
    static void Run(string[] args) {
        string live=args.Length>0 && !String.IsNullOrEmpty(args[0]) ? Path.GetFullPath(args[0]) : Installer.FindGame();
        Console.WriteLine("Read-only source " + live);
        string library=Path.GetFullPath(Path.Combine(live,"..","..",".."));
        Check(String.Equals(Installer.Locate(library),live,StringComparison.OrdinalIgnoreCase),"Wrong library path");
        Installer.Validate(live,false);
        string zip=args.Length==2 && !string.IsNullOrEmpty(args[1]) ? args[1] : null;
        if(zip!=null) Check(File.Exists(zip),"Missing offline ZIP");
        Console.WriteLine("PASS read-only Steam discovery and build validation");
        string scratch=Path.Combine(Path.GetTempPath(),"Archolos check "+Guid.NewGuid().ToString("N"));
        Console.WriteLine("Test directory " + scratch);
        string apps=Path.Combine(scratch,"Тестовая библиотека","steamapps");
        string root=Path.Combine(apps,"common","TheChroniclesOfMyrtana");
        string gameDir=Path.Combine(root,"System"),data=Path.Combine(root,"Data");
        string sys=Path.Combine(gameDir,"SystemPack.ini"),ini=Path.Combine(gameDir,"Gothic.ini");
        string manifest=Path.Combine(apps,"appmanifest_1467450.acf");
        string font=Path.Combine(data,"Archolos_RU_Fonts.vdf");
        string scripts=Path.Combine(data,"KM_ScriptsPL.mod");
        string save=Path.Combine(root,"saves_thechroniclesofmyrtana_motd","savegame1","world.sav");
        Directory.CreateDirectory(gameDir); Directory.CreateDirectory(data);
        Directory.CreateDirectory(Path.GetDirectoryName(save));
        File.WriteAllText(save,"test save");
        File.WriteAllText(Path.Combine(gameDir,"Gothic2.exe"),"empty game marker");
        for (int i=1;i<=6;i++) File.WriteAllText(Path.Combine(data,"KM_Speech"+i+"PL.mod"),"original speech marker");
        File.Copy(Path.Combine(live,"Data","KM_ScriptsPL.mod"),scripts);
        File.Copy(Path.Combine(live,"vdfs.cfg"),Path.Combine(root,"vdfs.cfg"));
        File.WriteAllText(font,"previous font");
        File.WriteAllText(manifest,"\"appid\" \"1467450\"\r\n\"installdir\" \"TheChroniclesOfMyrtana\"\r\n\"StateFlags\" \"4\"\r\n\"buildid\" \"27583160\"\r\n");
        string steam=Path.Combine(scratch,"Test Steam");
        Directory.CreateDirectory(Path.Combine(steam,"steamapps"));
        File.WriteAllText(Path.Combine(steam,"steamapps","libraryfolders.vdf"),"\"libraryfolders\"\r\n{\r\n\t\"path\" \""+Path.GetDirectoryName(apps).Replace(@"\",@"\\")+"\"\r\n}\r\n");
        Check(Installer.Locate(steam)==root,"Cyrillic library path");
        string s=Regex.Replace(Quiet(Path.Combine(live,"System","SystemPack.ini")),@"(?im)^Language[ \t]*=[ \t]*\w+","Language = POL");
        string g=Regex.Replace(Quiet(Path.Combine(live,"System","Gothic.ini")),@"(?im)^(subTitles|subTitlesPlayer|subTitlesNoise|soundEnabled|speechVolume)=[\d.]+","$1=0");
        var bytes=Encoding.GetEncoding(28591);
        File.WriteAllText(sys,s,bytes); File.WriteAllText(ini,g,bytes);
        var original=Directory.GetFiles(root,"*",SearchOption.AllDirectories).ToDictionary(p=>p,p=>Sum(p));
        Action assertClean=delegate {
            Check(original.Count==Directory.GetFiles(root,"*",SearchOption.AllDirectories).Length,"Extra files after restore");
            foreach(var pair in original) Check(Sum(pair.Key)==pair.Value,"Unrestored: "+Path.GetFileName(pair.Key));
            Check(!Installer.Installed(root),"Restore folder left behind");
        };
        string correct=File.ReadAllText(manifest);
        string link="https://github.com/kaifaty/archolos-ru-text/releases/tag/";
        Check(!Installer.NewerRelease(link+Installer.Tag) && !Installer.NewerRelease(link+"v2.0.1.27583160.2") &&
              Installer.NewerRelease(link+"v2.0.1.27583160.10") && Installer.NewerRelease(link+"v2.0.2.27583161"),"Release versions");
        string patch=correct.Replace("27583160","27583161") + "\"language\" \"polish\"\r\n";
        File.WriteAllText(manifest,patch);
        Installer.Validate(root,false);
        foreach (var invalid in new[]{patch.Replace("1467450","1467451"),patch.Replace("\"4\"","\"6\""),
                patch+"\"TargetBuildID\" \"27583162\"\r\n",patch+"\"language\" \"english\"\r\n"}) {
            File.WriteAllText(manifest,invalid);
            try { Installer.Validate(root,false); throw new Exception("Invalid Steam installation accepted"); }
            catch(InvalidDataException){}
        }
        File.WriteAllText(manifest,correct);
        File.AppendAllText(scripts,"new Steam scripts");
        try { Installer.Install(root,zip,true,delegate {}); throw new Exception("Changed scripts accepted"); }
        catch(InvalidDataException ex){ Check(ex.Message.Contains("KM_ScriptsPL.mod"),"Wrong error"); }
        File.Copy(Path.Combine(live,"Data","KM_ScriptsPL.mod"),scripts,true);
        File.WriteAllText(manifest,patch);
        assertClean();
        string bad=Path.Combine(scratch,"invalid.zip");
        using(var z=ZipFile.Open(bad,ZipArchiveMode.Create)) {
            var entry=z.CreateEntry("Data/Archolos_RU_Speech_1.vdf");
            using(var w=new StreamWriter(entry.Open())) w.Write("bad");
        }
        try { Installer.Install(root,bad,true,delegate {}); throw new Exception("Incomplete ZIP accepted"); }
        catch(InvalidDataException){}
        assertClean();
        Console.WriteLine("PASS release check, Cyrillic path, compatible patch, wrong language, incomplete Steam update, changed scripts and bad ZIP");
        if (zip==null) {
            using (var stop=new CancellationTokenSource()) {
                try {
                    Installer.Install(root,null,true,delegate(int pct,string msg){
                        if (pct>=1 && pct<75) stop.Cancel();
                    },stop.Token);
                    throw new Exception("Download not cancelled");
                } catch (OperationCanceledException) { }
            }
            Check(!Installer.Installed(root) && Directory.GetFiles(data).Length==8,"Cancelled installation changed Data");
            Check(original.All(p=>Sum(p.Key)==p.Value),"Files changed on cancellation");
            Console.WriteLine("PASS cancellation before deployment. Resuming download.");
        }
        int last=-5;
        Installer.Install(root,zip,true,delegate(int i,string msg) {
            if(i>=last+5) {last=i;Console.WriteLine(i+"% "+msg.Replace("\n"," "));}
        });
        Check(Installer.Installed(root),"No journal");
        foreach(var asset in Installer.Assets) Check(Sum(Path.Combine(data,asset.Key))==asset.Value,"Incorrect asset "+asset.Key);
        Check(Quiet(sys).Contains("Language = RUS"),"Language");
        foreach (var value in new[]{"subTitles=1","subTitlesPlayer=1","subTitlesNoise=1","soundEnabled=1","speechVolume=0.500"}) Check(Quiet(ini).Contains(value),"Missing "+value);
        Check(Sum(save)==original[save] && Sum(scripts)==original[scripts],"Other files changed");
        Console.WriteLine("PASS 8 payloads match SHA-256, settings enabled, saves and PL scripts unchanged");
        string journal=Path.Combine(Installer.Backup(root),"plan.txt");
        string initial=Sum(journal), originalFont=Sum(Path.Combine(Installer.Backup(root),Path.GetFileName(font)+".old"));
        string voice=Path.Combine(data,"Archolos_RU_Speech_1.vdf");
        var stamp=File.GetLastWriteTimeUtc(voice);
        File.AppendAllText(ini,"\r\n;kept-after-game-launch\r\n",bytes);
        string edited=Sum(ini);
        Installer.Install(root,null,false,delegate(int i,string msg){Check(i==0,"Unnecessary download or write");});
        Check(Sum(journal)==initial && File.Exists(Path.Combine(data,Installer.Reactions)),"Unnecessary reinstall");
        File.Move(font,Path.Combine(scratch,"saved-font.vdf"));
        string reactions=Path.Combine(data,Installer.Reactions);
        File.Move(reactions,Path.Combine(scratch,"saved-reactions.vdf"));
        bool interrupted=false;
        try {
            Installer.Install(root,zip,false,delegate(int i,string msg){
                if(i>82){ interrupted=true; throw new IOException("test update failure"); }
            });
        } catch(IOException) { if(!interrupted) throw; }
        Check(interrupted && !File.Exists(font) && !File.Exists(reactions) && Sum(journal)==initial,"Failed update not rolled back");
        Installer.Install(root,zip,false,delegate{});
        Check(Sum(font)==Installer.Assets[Path.GetFileName(font)] && Sum(reactions)==Installer.Assets[Installer.Reactions],"Missing files not repaired");
        Check(File.GetLastWriteTimeUtc(voice)==stamp && Sum(ini)==edited && Sum(journal)==initial &&
              Sum(Path.Combine(Installer.Backup(root),Path.GetFileName(font)+".old"))==originalFont,"Modified previous installation");
        Console.WriteLine("PASS no-op, interrupted update, repair, original backup, settings and unchanged voice");
        string protectedPath=Path.Combine(data,"Archolos_RU_Text.mod");
        File.AppendAllText(protectedPath,"user edit");
        try { Installer.Install(root,zip,true,delegate{}); throw new Exception("Modified file overwritten"); } catch(InvalidDataException){}
        try { Installer.Restore(root,delegate{}); throw new Exception("Modified file deleted"); } catch(InvalidDataException){}
        Check(File.Exists(protectedPath) && Installer.Installed(root),"Edit lost");
        File.Move(protectedPath,Path.Combine(scratch,"user-edited.mod"));
        File.WriteAllText(manifest,patch.Replace("polish","english"));
        Installer.Restore(root,delegate{});
        Check(Quiet(ini)==g+"\r\n;kept-after-game-launch\r\n","Config merge");
        File.WriteAllText(ini,g,bytes); File.WriteAllText(manifest,correct); assertClean();
        Console.WriteLine("PASS restore after Steam update, previous font and config restored, user edits preserved");
        if(zip==null) { Console.WriteLine("Online checks passed.");return; }
        bool fault=false;
        try {
            Installer.Install(root,zip,false,delegate(int i,string msg){
                if(i>=96) { Check(!File.Exists(Path.Combine(data,Installer.Reactions)),"Unwanted reactions"); fault=true; throw new IOException("test interruption"); }
            });
        } catch(IOException) { if(!fault) throw; }
        Check(fault,"Fault test not triggered");assertClean();
        Console.WriteLine("PASS automatic rollback after partial installation, reactions deselected");
        Console.WriteLine("All checks passed.");
    }
}
