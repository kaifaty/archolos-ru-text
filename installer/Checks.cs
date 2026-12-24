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
        bool english=File.Exists(Path.Combine(live,"Data","KM_ScriptsEN.mod"));
        string language=english ? "english" : "polish";
        string scriptName=english ? "KM_ScriptsEN.mod" : "KM_ScriptsPL.mod";
        string scripts=Path.Combine(data,scriptName);
        string save=Path.Combine(root,"saves_thechroniclesofmyrtana_motd","savegame1","world.sav");
        Directory.CreateDirectory(gameDir); Directory.CreateDirectory(data);
        Directory.CreateDirectory(Path.GetDirectoryName(save));
        File.WriteAllText(save,"test save");
        File.WriteAllText(Path.Combine(gameDir,"Gothic2.exe"),"empty game marker");
        for (int i=1;i<=6;i++) File.WriteAllText(Path.Combine(data,"KM_Speech"+i+"PL.mod"),"original speech marker");
        File.Copy(Path.Combine(live,"Data",scriptName),scripts);
        File.Copy(Path.Combine(live,"vdfs.cfg"),Path.Combine(root,"vdfs.cfg"));
        File.WriteAllText(font,"previous font");
        File.WriteAllText(manifest,"\"appid\" \"1467450\"\r\n\"installdir\" \"TheChroniclesOfMyrtana\"\r\n\"StateFlags\" \"4\"\r\n\"buildid\" \"27583160\"\r\n");
        string steam=Path.Combine(scratch,"Test Steam");
        Directory.CreateDirectory(Path.Combine(steam,"steamapps"));
        File.WriteAllText(Path.Combine(steam,"steamapps","libraryfolders.vdf"),"\"libraryfolders\"\r\n{\r\n\t\"path\" \""+Path.GetDirectoryName(apps).Replace(@"\",@"\\")+"\"\r\n}\r\n");
        Check(Installer.Locate(steam)==root,"Cyrillic library path");
        string s=Regex.Replace(Quiet(Path.Combine(live,"System","SystemPack.ini")),@"(?im)^Language[ \t]*=[ \t]*\w+",english ? "Language = ENG" : "Language = POL");
        string g=Regex.Replace(Quiet(Path.Combine(live,"System","Gothic.ini")),@"(?im)^(subTitles|subTitlesPlayer|subTitlesNoise|soundEnabled|speechVolume)=[\d.]+","$1=0");
        var bytes=Encoding.GetEncoding(28591);
        File.WriteAllText(sys,s,bytes); File.WriteAllText(ini,g,bytes);
        var original=Directory.GetFiles(root,"*",SearchOption.AllDirectories).ToDictionary(p=>p,p=>Sum(p));
        Action assertClean=delegate {
            Check(original.Count==Directory.GetFiles(root,"*",SearchOption.AllDirectories).Length,"Extra files after restore");
            foreach(var pair in original) Check(Sum(pair.Key)==pair.Value,"Unrestored: "+Path.GetFileName(pair.Key));
            Check(!Installer.Installed(root),"Restore folder left behind");
        };
        Check(Installer.Recommend("NVIDIA GeForce GTX 1050 Ti",4096,1920,1080)==1 &&
              Installer.Recommend("GeForce GTX 1660 Ti",6144,1920,1080)==2 &&
              Installer.Recommend("AMD Radeon RX 6700 XT",12288,1920,1080)==3 &&
              Installer.Recommend("Intel Arc A770",16384,1920,1080)==3 &&
              Installer.Recommend("NVIDIA GeForce RTX 3080",10240,1920,1080)==4 &&
              Installer.Recommend("NVIDIA GeForce RTX 3080",10240,3840,2160)==3 &&
              Installer.Recommend("unknown",0,1920,1080)==0,"DX11 recommendation");
        // Exercise the same-renderer path without downloading or launching the game.
        string gd=Path.Combine(gameDir,"GD3D11"),userIni=Path.Combine(gd,"UserSettings.ini");
        string worldIni=Path.Combine(gd,"ZENResources","TheChroniclesOfMyrtana","ARCHOLOS_MAINLAND.INI");
        string receipt=Path.Combine(root,"Archolos-RU-restore-GD3D11-git-b1cf53c58.zip");
        string proxyMarker=Path.Combine(gameDir,"ddraw.dll");
        Directory.CreateDirectory(Path.GetDirectoryName(worldIni));
        File.WriteAllText(proxyMarker,"test marker");
        File.WriteAllText(receipt,"test marker");
        string originalUser="[Display]\r\nGraphicsAPI=D3D11\r\nVSync=1\r\n[Shadows]\r\nShadowMapSize=512\r\nWorldShadowRangeScale=8.000000\r\n[General]\r\nFpsLimit=48\r\n";
        string originalWorld="[General]\nSectionDrawRadius=2\n; keep\n";
        File.WriteAllText(userIni,originalUser,bytes);
        File.WriteAllText(worldIni,originalWorld,bytes);
        Action<int> selectPreset=n=>Installer.ChangeRenderer(root,Installer.Nightly11,false,
            delegate(int pct,string msg){Check(pct>=75,"Preset downloaded renderer");},CancellationToken.None,preset:n);
        foreach(int n in new[]{1,2,3,4}) {
            selectPreset(n);
            Check(Quiet(userIni).Contains("ShadowMapSize="+new[]{0,1024,2048,4096,4096}[n]) &&
                  Quiet(userIni).Contains("WorldShadowRangeScale=1.000000") &&
                  Quiet(userIni).Contains("FpsLimit=48") && Quiet(userIni).Contains("VSync=1") &&
                  Quiet(worldIni).Contains("SectionDrawRadius="+new[]{0,3,4,5,7}[n]),"DX11 preset settings");
        }
        try {
            Installer.ChangeRenderer(root,Installer.Nightly11,false,delegate(int pct,string msg){
                if(pct==100) throw new IOException("preset test");},CancellationToken.None,preset:1);
            throw new Exception("Preset rollback not triggered");
        } catch(IOException ex) { if(ex.Message!="preset test") throw; }
        Check(Quiet(userIni).Contains("ShadowMapSize=4096") && Quiet(worldIni).Contains("SectionDrawRadius=7"),"Partial profile rollback");
        selectPreset(-1);
        Check(Quiet(userIni)==originalUser && Quiet(worldIni)==originalWorld && !Installer.HasPreset(root),"DX11 restore");
        selectPreset(2);
        File.WriteAllText(userIni,Quiet(userIni).Replace("VSync=1","VSync=0").Replace("ShadowMapSize=2048","ShadowMapSize=1024"),bytes);
        Installer.ChangeRenderer(root,Installer.Nightly12,false,delegate{},CancellationToken.None);
        Check(!Installer.HasPreset(root) && Quiet(userIni).Contains("VSync=0") && Quiet(userIni).Contains("ShadowMapSize=1024") &&
              Quiet(userIni).Contains("GraphicsAPI=D3D12") && Quiet(worldIni)==originalWorld,"Lost F11 edits going to DX12");
        foreach(string path in new[]{receipt,proxyMarker,userIni,worldIni,Path.Combine(root,"Archolos-RU-restore-GraphicsAPI.ini")})
            File.Move(path,Path.Combine(scratch,Path.GetFileName(path)));
        assertClean();
        Console.WriteLine("PASS DX11 automatic selection, four presets, rollback, F11 edits, DX12 transition");
        string correct=File.ReadAllText(manifest);
        string link="https://github.com/kaifaty/archolos-ru-text/releases/tag/";
        Check(!Installer.NewerRelease(link+Installer.Tag) && !Installer.NewerRelease(link+"v2.0.1.27583160.2") &&
              Installer.NewerRelease(link+"v2.0.1.27583160.99") && Installer.NewerRelease(link+"v2.0.2.27583161"),"Release versions");
        var metadata="{\"tag_name\":\"v2.0.2.27583161\",\"draft\":false,\"prerelease\":false,\"assets\":["+
            "{\"name\":\"Archolos-RU-Setup.exe\",\"state\":\"uploaded\",\"size\":81920,\"digest\":\"sha256:"+new string('a',64)+
            "\",\"browser_download_url\":\"https://github.com/kaifaty/archolos-ru-text/releases/download/v2.0.2.27583161/Archolos-RU-Setup.exe\"}]}";
        Func<string,Installer.SetupAsset> readRelease=json=>Installer.ReadRelease(new MemoryStream(Encoding.UTF8.GetBytes(json)));
        Check(readRelease(metadata).size==81920 && readRelease(metadata.Replace("false","true"))==null,"Setup release channel");
        foreach(var invalid in new[]{metadata.Replace("sha256:","md5:"),metadata.Replace("github.com","example.org")}) {
            try {readRelease(invalid);throw new Exception("Invalid update metadata accepted");} catch(InvalidDataException){}
        }
        string setup=Path.Combine(scratch,"setup.exe"),candidate=setup+".tmp";
        File.WriteAllText(setup,"old");File.WriteAllText(candidate,"corrupt");
        try {
            Installer.ReplaceSetup(setup,candidate,"sha256:"+new string('a',64),Guid.NewGuid().ToString("N"),CancellationToken.None);
            throw new Exception("Invalid setup accepted");
        } catch(InvalidDataException){}
        Check(Quiet(setup)=="old","Invalid update changed setup");
        Console.WriteLine("PASS self-update metadata, release channel and damaged download");
        string patch=correct.Replace("27583160","27583161") + "\"language\" \""+language+"\"\r\n";
        string otherLanguage=english ? "polish" : "english";
        string mismatch=patch.Replace(language,otherLanguage);
        File.WriteAllText(manifest,patch);
        Installer.Validate(root,false);
        foreach (var invalid in new[]{patch.Replace("1467450","1467451"),patch.Replace("\"4\"","\"6\""),
                patch+"\"TargetBuildID\" \"27583162\"\r\n",mismatch,patch+"\"language\" \""+otherLanguage+"\"\r\n"}) {
            File.WriteAllText(manifest,invalid);
            try { Installer.Validate(root,false); throw new Exception("Invalid Steam installation accepted"); }
            catch(InvalidDataException){}
        }
        File.WriteAllText(manifest,correct);
        string otherScript=Path.Combine(data,english ? "KM_ScriptsPL.mod" : "KM_ScriptsEN.mod");
        File.WriteAllText(otherScript,"other language");
        try { Installer.Validate(root,false); throw new Exception("Mixed language archives accepted"); }
        catch(InvalidDataException){}
        File.Move(otherScript,Path.Combine(scratch,"other.mod"));
        File.AppendAllText(scripts,"new Steam scripts");
        try { Installer.Install(root,zip,true,delegate {}); throw new Exception("Changed scripts accepted"); }
        catch(InvalidDataException ex){ Check(ex.Message.Contains(scriptName),"Wrong error"); }
        File.Copy(Path.Combine(live,"Data",scriptName),scripts,true);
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
        if(zip!=null) {
            File.Move(font,Path.Combine(scratch,"saved-foreign.vdf"));
            original.Remove(font);
            Installer.Install(root,zip,false,delegate{},fontOnlyCompact:true);
            Check(Installer.FontStatus(root).Contains("компактный") && original.All(x=>Sum(x.Key)==x.Value) &&
                  !File.Exists(Path.Combine(data,"Archolos_RU_Text.mod")),"Font-only install touched game files");
            Installer.Install(root,zip,false,delegate{},fontOnlyCompact:false);
            Check(Sum(font)==Installer.Assets[Path.GetFileName(font)],"Regular font not restored");
            Installer.Install(root,zip,false,delegate{},voice:VoiceMode.Polish);
            Check(Sum(font)==Installer.Assets[Path.GetFileName(font)] && Quiet(sys).Contains("Language = RUS") && Quiet(ini).Contains("subTitles=1"),"Settings after font-only install");
            Installer.Restore(root,delegate{});
            assertClean();
            File.Move(Path.Combine(scratch,"saved-foreign.vdf"),font);
            original.Add(font,Sum(font));
            Console.WriteLine("PASS compact font only, regular font, promotion to Russian text and full rollback");
        }
        string russian=correct+"\"language\" \"russian\"\r\n";
        File.WriteAllText(manifest,russian);
        Installer.Validate(root,false);
        File.WriteAllText(manifest,russian+"\"1467459\" { \"manifest\" \"3746995019238733048\" }\r\n");
        try {Installer.Validate(root,false); throw new Exception("Active Russian depot accepted");} catch(InvalidDataException){}
        File.WriteAllText(manifest,russian);
        string oldVoice=Path.Combine(data,"KM_Speech1RU.mod");
        File.WriteAllText(oldVoice,"old Russian speech"); original.Add(oldVoice,Sum(oldVoice));
        int last=-5;
        Installer.Install(root,zip,true,delegate(int i,string msg) {
            if(i>=last+5) {last=i;Console.WriteLine(i+"% "+msg.Replace("\n"," "));}
        });
        Check(Installer.Installed(root),"No journal");
        foreach(var asset in Installer.Assets) {
            string expected=asset.Key==Path.GetFileName(font) ? Installer.CompactFont :
                asset.Key=="Archolos_RU_Text.mod" ? Installer.WideMenu : asset.Value;
            Check(Sum(Path.Combine(data,asset.Key))==expected,"Incorrect asset "+asset.Key);
        }
        Check(Quiet(sys).Contains("Language = RUS"),"Language");
        Check(Regex.IsMatch(Quiet(sys),@"(?im)^FPS_Limit[ \t]*=[ \t]*60\b"),"Default limit");
        foreach (var value in new[]{"subTitles=1","subTitlesPlayer=1","subTitlesNoise=1","soundEnabled=1","speechVolume=0.500"}) Check(Quiet(ini).Contains(value),"Missing "+value);
        Check(Sum(save)==original[save] && Sum(scripts)==original[scripts],"Other files changed");
        Console.WriteLine("PASS 9 payloads match SHA-256, settings enabled, saves and "+language+" scripts unchanged");
        string journal=Path.Combine(Installer.Backup(root),"plan.txt");
        string archived=Path.Combine(Installer.Backup(root),Path.GetFileName(oldVoice)+".old");
        Check(!File.Exists(oldVoice) && Sum(archived)==original[oldVoice],"Missing migration backup");
        File.WriteAllText(oldVoice,"user archive");
        try {Installer.Restore(root,delegate{}); throw new Exception("New archive overwritten");} catch(InvalidDataException){}
        Check(Quiet(oldVoice)=="user archive" && Sum(archived)==original[oldVoice] && File.Exists(font),"Partial restore");
        File.Move(oldVoice,Path.Combine(scratch,"user archive"));
        Console.WriteLine("PASS Russian Steam setting with fallback scripts, legacy backup and restore conflict");
        string sound=Path.Combine(data,"KM_SoundRU.mod");
        File.WriteAllText(sound,"legacy sound"); original.Add(sound,Sum(sound));
        Installer.Install(root,null,true,delegate{});
        Check(!File.Exists(sound) && Sum(Path.Combine(Installer.Backup(root),"KM_SoundRU.mod.old"))==original[sound],
              "Migration during update failed");
        string initial=Sum(journal), originalFont=Sum(Path.Combine(Installer.Backup(root),Path.GetFileName(font)+".old"));
        string voice=Path.Combine(data,"Archolos_RU_Speech_1.vdf");
        var stamp=File.GetLastWriteTimeUtc(voice);
        File.AppendAllText(ini,"\r\n;kept-after-game-launch\r\n",bytes);
        string edited=Sum(ini);
        Installer.Install(root,null,true,delegate(int i,string msg){Check(i==0,"Unnecessary download or write");});
        Check(Sum(journal)==initial && File.Exists(Path.Combine(data,Installer.Reactions)),"Unnecessary reinstall");
        string reactions=Path.Combine(data,Installer.Reactions);
        string inactive=Path.Combine(Installer.Backup(root),Installer.Reactions+".off");
        bool textOn,extraOn;
        VoiceMode voiceOn;
        Action<int,string> onlyReactions=delegate(int pct,string msg){
            Check(pct==0 || (pct>=82 && msg.Contains(Installer.Reactions)),"Unexpected download or unrelated change");
        };
        Installer.Install(root,null,false,onlyReactions);
        Installer.ReadLanguages(root,out textOn,out voiceOn,out extraOn);
        Check(textOn && voiceOn==VoiceMode.Russian && !extraOn && !File.Exists(reactions) && Sum(inactive)==Installer.Assets[Installer.Reactions],"Reactions still active");
        Installer.Install(root,null,extraOn,delegate(int pct,string msg){Check(pct==0,"Disabled reactions reinstalled");});
        Installer.Install(root,null,true,onlyReactions);
        Installer.ReadLanguages(root,out textOn,out voiceOn,out extraOn);
        Check(extraOn && !File.Exists(inactive) && Sum(reactions)==Installer.Assets[Installer.Reactions] && Sum(journal)==initial,"Reactions not restored");
        Console.WriteLine("PASS reactions disabled, remembered and re-enabled without changing dialogue or downloading");
        File.Move(font,Path.Combine(scratch,"saved-font.vdf"));
        File.Move(reactions,Path.Combine(scratch,"saved-reactions.vdf"));
        bool interrupted=false;
        try {
            Installer.Install(root,zip,true,delegate(int i,string msg){
                if(i>82){ interrupted=true; throw new IOException("test update failure"); }
            });
        } catch(IOException) { if(!interrupted) throw; }
        Check(interrupted && !File.Exists(font) && !File.Exists(reactions) && Sum(journal)==initial,"Failed update not rolled back");
        Installer.Install(root,zip,true,delegate{});
        Check(Sum(font)==Installer.CompactFont && Sum(reactions)==Installer.Assets[Installer.Reactions],"Missing files not repaired");
        Check(File.GetLastWriteTimeUtc(voice)==stamp && Sum(ini)==edited && Sum(journal)==initial &&
              Sum(Path.Combine(Installer.Backup(root),Path.GetFileName(font)+".old"))==originalFont,"Modified previous installation");
        Console.WriteLine("PASS no-op, interrupted update, repair, original backup, settings and unchanged voice");
        if (zip==null || Environment.GetEnvironmentVariable("ARCHOLOS_CHECK_DX11")=="1") {
            foreach(var file in new[]{@"Data\Union.vdf",@"Data\KM_Plugins.mod",@"System\Union.patch"}) {
                var dest=Path.Combine(root,file);
                File.Copy(Path.Combine(live,file),dest);
                original.Add(dest,Sum(dest));
            }
            var none=new Installer.Plugin[0];
            var all=Installer.Plugins;
            var first=all[0];
            string foreign=Path.Combine(data,first.Name);
            File.WriteAllText(foreign,"foreign");
            try {Installer.ChangePlugins(root,all,delegate{},CancellationToken.None);throw new Exception("Conflict accepted");}
            catch(InvalidDataException){}
            Check(Quiet(foreign)=="foreign" && !Installer.OwnPlugin(root,first),"Foreign file claimed");
            File.Delete(foreign);
            string baseIni=Quiet(ini);
            File.AppendAllText(ini,"\r\n[ZSAVESBACKUPER]\r\nBackupToSlotMax=20\r\n",bytes);
            try {Installer.ChangePlugins(root,all,delegate{},CancellationToken.None);throw new Exception("Conflicting slot backup enabled");}
            catch(InvalidDataException){}
            File.WriteAllText(ini,baseIni,bytes);
            Installer.PluginCache=Path.Combine(scratch,"Union");
            var oldProxy=System.Net.WebRequest.DefaultWebProxy;
            var stalled=new System.Net.Sockets.TcpListener(System.Net.IPAddress.Loopback,0);
            stalled.Start();
            try {
                // Both primary hosts stall. Only the authors' Drive links can complete.
                var blocked=new System.Net.WebProxy("http://"+stalled.LocalEndpoint,false,
                    new[]{@"^https://drive\.usercontent\.google\.com", @"^https://[^/]+\.googleusercontent\.com"});
                System.Net.WebRequest.DefaultWebProxy=blocked;
                int primary=0;
                Check(Installer.ChangePlugins(root,all,(pct,msg)=>{
                    if(pct==0 && (msg.StartsWith("Sefaris") || msg.StartsWith("World of Players"))) primary++;
                },CancellationToken.None),"Missing plugins");
                Check(primary==2,"Repeated timeout");
                foreach(var p in all)
                    Check(Installer.OwnPlugin(root,p) && Sum(Path.Combine(data,p.Name))==p.DriveDigest &&
                        Sum(Path.Combine(Installer.PluginCache,p.Name))==p.DriveDigest,"Wrong mirror plugin "+p.Name);
                Console.WriteLine("PASS both primary hosts stalled, 9 author downloads, pinned hashes");
                Installer.ChangePlugins(root,none,delegate{},CancellationToken.None);
                System.Net.WebRequest.DefaultWebProxy=new System.Net.WebProxy("http://"+stalled.LocalEndpoint);
                int hits=0;
                Installer.ChangePlugins(root,all,(pct,msg)=>{
                    if(msg.StartsWith("Локальный кеш")) hits++;
                },CancellationToken.None);
                Check(hits==all.Length,"Offline plugin cache miss");
                Installer.ChangePlugins(root,none,delegate{},CancellationToken.None);
                File.WriteAllText(Path.Combine(Installer.PluginCache,first.Name),"corrupt");
                using(var cancelled=new CancellationTokenSource()) {
                    try {
                        Installer.ChangePlugins(root,all.Take(1),(pct,msg)=>cancelled.Cancel(),cancelled.Token);
                        throw new Exception("Cancellation ignored");
                    } catch(OperationCanceledException){}
                }
                Check(!File.Exists(foreign) && !Installer.OwnPlugin(root,first),"Corrupt cache installed");
                Console.WriteLine("PASS offline reinstall, corrupt cache refusal and cancellation");
            } finally {
                System.Net.WebRequest.DefaultWebProxy=oldProxy;
                stalled.Stop();
            }
            Installer.ChangePlugins(root,all.Take(1),delegate{},CancellationToken.None);
            Check(Sum(Path.Combine(Installer.PluginCache,first.Name))==first.Digest,"Cache not repaired");
            Installer.ChangePlugins(root,none,delegate{},CancellationToken.None);
            Installer.PluginCache=Path.Combine(scratch,"Primary");
            Check(Installer.ChangePlugins(root,all,delegate{},CancellationToken.None),"Missing primary plugins");
            foreach(var p in all)
                Check(Installer.OwnPlugin(root,p) && p.Accepts(Sum(Path.Combine(data,p.Name))),"Wrong plugin "+p.Name);
            Check(!Installer.ChangePlugins(root,all,delegate{},CancellationToken.None),"Redundant change");
            Check(Quiet(ini).Contains("BackupToSlotMax=1\r\n") && Quiet(ini).Contains("BackupToDirLimit=10"),"Unsafe save settings");
            Installer.ChangePlugins(root,all.Skip(1),delegate{},CancellationToken.None);
            Check(!File.Exists(foreign) && all.Skip(1).All(p=>Installer.OwnPlugin(root,p)),"Independent selection");
            Installer.ChangePlugins(root,all.Take(1),delegate{},CancellationToken.None);
            Check(File.Exists(foreign) && all.Skip(1).All(p=>!File.Exists(Path.Combine(data,p.Name))),"Removal");
            foreach(var p in all.Skip(4)) {
                Installer.ChangePlugins(root,new[]{first,p},delegate{},CancellationToken.None);
                foreach(var option in all) {
                    bool expected=option==first || option==p;
                    Check(Installer.OwnPlugin(root,option)==expected &&
                          File.Exists(Path.Combine(data,option.Name))==expected,"Independent toggle "+option.Name);
                }
            }
            Installer.ChangePlugins(root,all.Take(1),delegate{},CancellationToken.None);
            var copy=Path.Combine(scratch,"copy.vdf");
            File.Copy(foreign,copy);
            File.WriteAllText(foreign,"edit");
            try {Installer.ChangePlugins(root,none,delegate{},CancellationToken.None);throw new Exception("Edited plugin removed");}
            catch(InvalidDataException){}
            Check(Quiet(foreign)=="edit","Edit lost");
            File.Copy(copy,foreign,true);
            File.WriteAllText(ini,baseIni,bytes);
            Check(Sum(save)==original[save] && Sum(journal)==initial,"Plugin changed save or journal");
            Console.WriteLine("PASS plugin selection, downloads, hashes, slot protection and user edits");
            int systemFiles=Directory.GetFiles(gameDir,"*",SearchOption.AllDirectories).Length;
            string proxy=Path.Combine(gameDir,"ddraw.dll"), ownSettings=Path.Combine(gameDir,"GD3D11","UserSettings.ini");
            File.WriteAllText(proxy,"different renderer");
            Installer.ChangeRenderer(root,1,false,delegate {throw new Exception("Replaced existing renderer");},CancellationToken.None);
            Check(!Installer.OwnRenderer(root) && Quiet(proxy)=="different renderer","Existing renderer affected");
            string other=Path.Combine(gameDir,"d3dcompiler_47.dll");
            File.WriteAllText(other,"other app");
            string external=Path.Combine(root,Installer.ExternalZip);
            bool failed=false;
            try {
                Installer.ChangeRenderer(root,1,false,delegate(int pct,string msg){
                    if (pct==100) {failed=true; throw new IOException("renderer fault");}
                },CancellationToken.None,true);
            } catch(IOException) {if(!failed) throw;}
            Check(failed && Directory.GetFiles(gameDir,"*",SearchOption.AllDirectories).Length==systemFiles+2 &&
                  Quiet(proxy)=="different renderer" && Quiet(other)=="other app" && !Installer.OwnRenderer(root) &&
                  !Installer.HasExternalBackup(root),"Partial external renderer replacement");
            Installer.ChangeRenderer(root,1,false,delegate{},CancellationToken.None,true);
            Check(Installer.CurrentRenderer(root)==1 && File.Exists(external),"Missing external backup");
            Installer.ChangeRenderer(root,Installer.Nightly12,false,delegate{},CancellationToken.None,true);
            Check(Installer.CurrentRenderer(root)==Installer.Nightly12,"External DX11 to DX12");
            string checksum=File.ReadAllText(external+".sha256");
            File.WriteAllText(external+".sha256","bad");
            try {Installer.ChangeRenderer(root,0,false,delegate{},CancellationToken.None);throw new Exception("Corrupt backup accepted");}
            catch(InvalidDataException){}
            Check(Installer.CurrentRenderer(root)==Installer.Nightly12 && Sum(external)==checksum,"Corrupt backup affected DX12");
            File.WriteAllText(external+".sha256",checksum);
            Installer.ChangeRenderer(root,0,false,delegate{},CancellationToken.None);
            Check(Quiet(proxy)=="different renderer" && Quiet(other)=="other app" && !Installer.OwnRenderer(root) &&
                !Installer.HasExternalBackup(root) && !File.Exists(ownSettings),"External renderer not restored");
            Console.WriteLine("PASS external renderer consent, transaction failure, DX11 to DX12, damaged backup and restore");
            File.Delete(proxy);
            try { Installer.ChangeRenderer(root,1,false,delegate{},CancellationToken.None); throw new Exception("Conflict ignored"); }
            catch(InvalidDataException) {}
            Check(!Installer.OwnRenderer(root) && Quiet(other)=="other app" && !File.Exists(proxy),"Shared DLL overwritten");
            File.Delete(other);
            Check(Installer.ChangeRenderer(root,1,false,delegate{},CancellationToken.None),"Skipped eligible DX11");
            Check(Installer.OwnRenderer(root) && Sum(proxy)=="1a4a402c1ea303807cfcae8c8a10487051f7d6c5d82afa74f98efa31a223e627" &&
                    Directory.GetFiles(gameDir,"*",SearchOption.AllDirectories).Length==systemFiles+1416,"Renderer files");
            string saved=Path.Combine(scratch,"saved-compiler.dll");
            File.Move(other,saved);
            File.WriteAllText(other,"edited by user");
            try { Installer.Restore(root,delegate{}); throw new Exception("Changed renderer overwritten"); }
            catch(InvalidDataException) {}
            Check(Quiet(other)=="edited by user" && File.Exists(proxy) && Sum(journal)==initial,"Partial rollback");
            File.Delete(other);
            File.Move(saved,other);
            File.WriteAllText(ownSettings,"test settings");
            Installer.ChangeRenderer(root,1,false,delegate {throw new Exception("Unnecessary DX11 download");},CancellationToken.None);
            Check(Quiet(ownSettings)=="test settings" && Sum(journal)==initial,"Settings or language journal changed");
            string vk=Path.Combine(gameDir,"dxgi.dll"),d11=Path.Combine(gameDir,"d3d11.dll");
            string snow=Path.Combine(data,"GD3D11_Snow.vdf");
            File.WriteAllText(vk,"external");
            try { Installer.ChangeRenderer(root,2,true,delegate{},CancellationToken.None); throw new Exception("DXVK conflict ignored"); }
            catch(InvalidDataException){}
            Check(Quiet(vk)=="external" && Installer.CurrentRenderer(root)==1 && File.Exists(proxy),"DXVK conflict affected SK9");
            File.Delete(vk);
            try {
                Installer.ChangeRenderer(root,2,true,delegate(int pct,string msg){if(pct>=90) throw new IOException("switch fault");},CancellationToken.None);
                throw new Exception("Missing switch fault");
            } catch(IOException e) { if(e.Message!="switch fault") throw; }
            Check(Installer.CurrentRenderer(root)==1 && !File.Exists(vk) && !File.Exists(d11) &&
                Sum(proxy)=="1a4a402c1ea303807cfcae8c8a10487051f7d6c5d82afa74f98efa31a223e627","Failed switch rollback");
            Installer.ChangeRenderer(root,2,true,delegate{},CancellationToken.None);
            Check(Installer.OwnDxvk(root) && File.Exists(d11) && File.Exists(vk) &&
                Sum(proxy)=="3a6969e4bb9ca97984cda1aea9bec721bbbe06222454b22e63e8ae4cac8b5460","Stable Kirides + DXVK");
            Installer.ChangeRenderer(root,2,false,delegate{},CancellationToken.None);
            Check(!Installer.OwnDxvk(root) && !File.Exists(d11) && !File.Exists(vk) && File.Exists(proxy),"DXVK removal");
            const string initialIni="[Display]\r\nWidth=1600\r\nGraphicsAPI=Vulkan\r\n[Other]\r\nGraphicsAPI=Keep\r\n";
            File.WriteAllText(ownSettings,initialIni);
            Installer.ChangeRenderer(root,Installer.Nightly12,false,delegate{},CancellationToken.None);
            Check(File.Exists(snow) && !File.Exists(Path.Combine(gameDir,"System","ddraw.dll")) &&
                Sum(proxy)=="0cf17f1365a0ba9495f631f41fe5cc9f4b40587d8f232901439aecc9ad0920f6","Nightly layout");
            string dx12Ini=initialIni.Replace("Vulkan","D3D12");
            Check(File.ReadAllText(ownSettings)==dx12Ini && Installer.CurrentRenderer(root)==Installer.Nightly12,"Automatic DX12");
            string lightBackup=Path.Combine(root,"Archolos-RU-restore-DX12-Light.ini");
            string custom=dx12Ini+"[General]\r\nHDRToneMap=4\r\nExposure=1.30 ; custom\r\nEnableGodRays=1\r\n";
            File.WriteAllText(lightBackup,custom);
            File.WriteAllText(ownSettings,custom.Replace("1.30","0.80").Replace("EnableGodRays=1","EnableGodRays=0")+
                "AutoExposureMax=1.15\r\nEnableBloom=0\r\n");
            Installer.ChangeRenderer(root,Installer.Aces12,false,delegate(int pct,string msg){Check(pct>=75,"Profile downloaded pack");},CancellationToken.None);
            string aces=File.ReadAllText(ownSettings);
            Check(Installer.CurrentRenderer(root)==Installer.Aces12 && File.ReadAllText(lightBackup)==custom &&
                aces.Contains("HDRToneMap=5") && aces.Contains("Exposure=0.75 ; custom") &&
                aces.Contains("AutoExposureMax=2.00") && aces.Contains("EnableBloom=0") &&
                aces.Contains("EnableGodRays=0") && aces.Contains("GraphicsAPI=Keep"),"DX12 lighting settings");
            try {
                Installer.ChangeRenderer(root,Installer.Nightly12,false,delegate(int pct,string msg){if(pct==100) throw new IOException("profile fault");},CancellationToken.None);
                throw new Exception("Missing profile fault");
            } catch(IOException e) { if(e.Message!="profile fault") throw; }
            Check(File.ReadAllText(ownSettings)==aces && File.ReadAllText(lightBackup)==custom,"Profile rollback");
            File.WriteAllText(ownSettings,aces.Replace("1600","1920"));
            Installer.ChangeRenderer(root,Installer.Nightly12,false,delegate{},CancellationToken.None);
            Check(!File.Exists(lightBackup) && File.ReadAllText(ownSettings)==custom.Replace("1600","1920"),"Restore lighting and keep display edits");
            File.WriteAllText(ownSettings,dx12Ini);
            try {
                Installer.ChangeRenderer(root,Installer.Nightly11,false,delegate(int pct,string msg){if(pct==100) throw new IOException("API fault");},CancellationToken.None);
                throw new Exception("Missing API fault");
            } catch(IOException e) { if(e.Message!="API fault") throw; }
            Check(File.ReadAllText(ownSettings)==dx12Ini,"API rollback");
            Installer.ChangeRenderer(root,Installer.Nightly11,false,delegate(int pct,string msg){Check(pct>=75,"API switch downloaded pack");},CancellationToken.None);
            Check(File.ReadAllText(ownSettings)==initialIni.Replace("Vulkan","D3D11") && Installer.CurrentRenderer(root)==Installer.Nightly11,"Return to DX11");
            File.WriteAllText(ownSettings,File.ReadAllText(ownSettings).Replace("1600","1920"));
            Installer.ChangeRenderer(root,0,false,delegate{},CancellationToken.None);
            Check(File.ReadAllText(ownSettings)==initialIni.Replace("1600","1920"),"Preserve display settings and restore original API");
            File.Delete(ownSettings);
            Installer.ChangeRenderer(root,Installer.Nightly12,false,delegate{},CancellationToken.None);
            Check(Installer.CurrentRenderer(root)==Installer.Nightly12 && File.ReadAllText(ownSettings)=="[Display]\r\nGraphicsAPI=D3D12\r\n","Create DX12 settings");
            Installer.ChangeRenderer(root,Installer.Aces12,false,delegate{},CancellationToken.None);
            Installer.ChangeRenderer(root,0,false,delegate{},CancellationToken.None);
            Check(!File.Exists(lightBackup) && !File.Exists(ownSettings) && !File.Exists(Path.Combine(root,"Archolos-RU-restore-GraphicsAPI.ini")),"Remove installer-created settings");
            File.WriteAllText(ownSettings,"test settings");
            Console.WriteLine("PASS DX12 ACES Fitted profile, automatic DX12, API switch rollback, offline DX11, existing and new settings");
            Check(!Installer.OwnRenderer(root) && !File.Exists(snow) && !File.Exists(proxy) && Quiet(ownSettings)=="test settings" &&
                Sum(save)==original[save] && Sum(journal)==initial && File.GetLastWriteTimeUtc(voice)==stamp,"Standalone graphics removal");
            Installer.ChangeRenderer(root,1,true,delegate{},CancellationToken.None);
            Console.WriteLine("PASS failed switch rollback, Kirides stable and nightly, DXVK, independent removal, save and translation");
            original.Add(ownSettings,Sum(ownSettings));
            Console.WriteLine("PASS GD3D11 SK9 download, existing renderer, conflict, partial failure, edited DLL, 1416 files, no-op and user settings");
        }
        File.AppendAllText(sys,"\r\n;keep-user-option\r\n",bytes);
        bool? keep=Installer.KeepBodies(root);
        if(keep.HasValue) {
            string savedOptions=Quiet(ini);
            Installer.Install(root,null,true,delegate{},keepBodies:!keep.Value);
            Check(Installer.KeepBodies(root)==!keep.Value,"Loot option");
            Installer.Install(root,null,true,delegate{},keepBodies:keep);
            Check(Quiet(ini)==savedOptions,"Loot option restore");
            Console.WriteLine("PASS corpse option and byte-exact toggle");
        }
        foreach (var fps in new[]{"90","120","0"}) {
            Installer.Install(root,null,true,delegate(int pct,string msg){
                Check(pct==0 || msg.Contains("SystemPack.ini"),"Unexpected file transfer");
            },fps:fps);
            Check(Installer.FrameLimit(root)==fps && File.GetLastWriteTimeUtc(voice)==stamp,"Limit change");
        }
        Console.WriteLine("PASS 60, 90, 120 and uncapped, settings-only updates");
        string protectedPath=Path.Combine(data,"Archolos_RU_Text.mod");
        Installer.ReadLanguages(root,out textOn,out voiceOn,out extraOn);
        Check(textOn && voiceOn==VoiceMode.Russian && extraOn,"Previous full install not recognized");
        if(zip!=null) {
            Installer.Install(root,zip,false,delegate{},fontOnlyCompact:true);
            Check(Installer.FontStatus(root).Contains("компактный") && File.Exists(reactions) &&
                  Installer.FrameLimit(root)=="0" && File.GetLastWriteTimeUtc(voice)==stamp,"Font changed voice or settings");
        }
        string originalMenu=Installer.Assets["Archolos_RU_Text.mod"];
        if(zip!=null) {
            Installer.ChangeMenu(root,false,delegate{});
            Installer.Install(root,null,true,delegate(int pct,string msg){Check(pct==0,"Menu rollback lost");},fps:"0");
            Check(Sum(protectedPath)==originalMenu,"Original menu lost");
            Installer.Install(root,null,true,delegate{},fps:"0",alwaysMana:true);
            Check(Installer.AlwaysMana(root) && Installer.MenuLayout(root)==false,"Mana without wide menu");
            Installer.ChangeMenu(root,true,delegate{});
            Check(Installer.AlwaysMana(root) && Installer.MenuLayout(root)==true,"Mana with wide menu");
            Installer.Install(root,null,true,delegate{},fps:"0",russianText:false);
            Installer.Install(root,null,true,delegate{},fps:"0");
            Check(Installer.AlwaysMana(root),"Mana after language switch");
            Installer.Install(root,null,true,delegate{},fps:"0",alwaysMana:false);
            Check(Sum(protectedPath)==Installer.WideMenu && File.GetLastWriteTimeUtc(voice)==stamp,"Mana restore");
            Installer.ChangeMenu(root,false,delegate{});
            Console.WriteLine("PASS mana, both layouts, language switch and byte-exact restore");
            Installer.Install(root,null,true,delegate{},fps:"0",russianText:false);
            Installer.Install(root,null,true,delegate{},fps:"0");
            Check(Sum(protectedPath)==originalMenu,"Rollback lost on language switch");
            Installer.ChangeMenu(root,true,delegate{});
            Check(Installer.MenuLayout(root)==true && Sum(protectedPath)==Installer.WideMenu,"Menu patch");
        }
        string beforeSwitch=Sum(journal);
        bool switchFault=false;
        try {
            Installer.Install(root,null,false,delegate(int i,string msg){
                if(i>82){switchFault=true; throw new IOException("switch failure");}
            },fps:"0",voice:VoiceMode.Polish);
        } catch(IOException) { if(!switchFault) throw; }
        Check(switchFault && File.Exists(voice) && File.Exists(reactions) && Sum(journal)==beforeSwitch,"Failed switch rollback");
        Installer.Install(root,null,true,delegate{},fps:"0",voice:VoiceMode.Hybrid);
        Installer.ReadLanguages(root,out textOn,out voiceOn,out extraOn);
        Check(textOn && voiceOn==VoiceMode.Hybrid && !extraOn && !File.Exists(reactions) &&
              !File.Exists(Path.Combine(data,Installer.SyntheticSpeech)) &&
              Directory.GetFiles(data,"Archolos_RU_Speech_*.vdf").Length==4,"Hybrid speech selection");
        Installer.Install(root,null,false,delegate(int pct,string msg){Check(pct==0,"Hybrid mode changed on update");},fps:"0",voice:voiceOn);
        Installer.Install(root,null,false,delegate{},fps:"0",voice:VoiceMode.Polish);
        Installer.ReadLanguages(root,out textOn,out voiceOn,out extraOn);
        Check(textOn && voiceOn==VoiceMode.Polish && !extraOn && File.Exists(font) && File.Exists(protectedPath),"Text-only selection");
        Check(Installer.Assets.Keys.Where(n=>n.EndsWith(".vdf") && n!=Path.GetFileName(font) && n!=Installer.Maps).All(n=>!File.Exists(Path.Combine(data,n))),"Russian speech still active");
        Installer.Install(root,null,false,delegate{},fps:"0",russianText:false,voice:VoiceMode.Polish);
        Check(!File.Exists(Path.Combine(data,Installer.Maps)) && !File.Exists(font) && !File.Exists(protectedPath) && Quiet(sys).Contains(english ? "Language = ENG" : "Language = POL"),"Original text not restored");
        Installer.Install(root,null,false,delegate{},fps:"0",russianText:false,voice:VoiceMode.Hybrid);
        Check(File.Exists(voice) && !File.Exists(Path.Combine(data,Installer.SyntheticSpeech)) &&
              !File.Exists(protectedPath),"Hybrid speech with original text");
        Console.WriteLine("PASS hybrid voice, persisted selection and original text");
        Installer.Install(root,null,true,delegate{},fps:"0",russianText:false);
        Check(File.Exists(Path.Combine(data,Installer.SyntheticSpeech)) && File.Exists(voice) && File.Exists(reactions) && !File.Exists(protectedPath),"Standalone Russian speech");
        Installer.Install(root,null,true,delegate{},fps:"0");
        Check(Sum(Path.Combine(data,Installer.Maps))==Installer.Assets[Installer.Maps],"Russian maps not restored");
        Check(File.GetLastWriteTimeUtc(voice)==stamp && Quiet(sys).Contains("Language = RUS") && Sum(ini)==edited,"Local switch lost prior settings");
        if(keep.HasValue) Installer.Install(root,null,true,delegate{},fps:"0",keepBodies:!keep.Value);
        if(zip!=null) Check(Installer.FontStatus(root).Contains("компактный"),"Font selection lost");
        Console.WriteLine("PASS independent text and voice, interrupted switch, reactivation without downloading");
        if(zip!=null) {
            Check(Sum(protectedPath)==Installer.WideMenu,"Menu selection lost");
            Installer.ChangeMenu(root,false,delegate{});
            Check(Installer.MenuLayout(root)==false && Sum(protectedPath)==originalMenu,"Menu restore");
            Console.WriteLine("PASS menu layout, language switch and byte-exact restore");
        }
        File.AppendAllText(protectedPath,"user edit");
        try { Installer.Install(root,zip,true,delegate{}); throw new Exception("Modified file overwritten"); } catch(InvalidDataException){}
        try { Installer.Restore(root,delegate{}); throw new Exception("Modified file deleted"); } catch(InvalidDataException){}
        Check(File.Exists(protectedPath) && Installer.Installed(root),"Edit lost");
        File.Move(protectedPath,Path.Combine(scratch,"user-edited.mod"));
        File.WriteAllText(manifest,mismatch);
        Installer.Restore(root,delegate{});
        Check(Quiet(ini)==g+"\r\n;kept-after-game-launch\r\n","Config merge");
        Check(Quiet(sys)==s+"\r\n;keep-user-option\r\n","FPS restore");
        File.WriteAllText(sys,s,bytes);
        File.WriteAllText(ini,g,bytes); File.WriteAllText(manifest,correct); assertClean();
        Console.WriteLine("PASS restore after Steam update, previous font and config restored, user edits preserved");
        if(zip==null) { Console.WriteLine("Online checks passed.");return; }
        string common=Path.Combine(data,"KM_Scripts.mod");
        File.Copy(Path.Combine(live,"Data","KM_Scripts.mod"),common);
        original.Add(common,Sum(common));
        File.Move(scripts,Path.Combine(scratch,scriptName)); original.Remove(scripts);
        File.WriteAllText(manifest,russian);
        try { Installer.Validate(root,false); throw new Exception("Unknown Russian base accepted"); }
        catch(InvalidDataException){}
        File.WriteAllText(manifest,russian+"\"1467451\" { \"manifest\" \"9090212941722485628\" }\r\n");
        Installer.Validate(root,false);
        bool fault=false;
        try {
            Installer.Install(root,zip,false,delegate(int i,string msg){
                if(i>=95) { Check(!File.Exists(Path.Combine(data,Installer.Reactions)),"Unwanted reactions"); fault=true; throw new IOException("test interruption"); }
            });
        } catch(IOException) { if(!fault) throw; }
        Check(fault,"Fault test not triggered");assertClean();
        Check(!File.Exists(scripts) && Sum(oldVoice)==original[oldVoice],"Legacy restore failed");
        Console.WriteLine("PASS automatic rollback after partial installation, reactions deselected");
        File.Move(Path.Combine(scratch,scriptName),scripts);
        original.Add(scripts,Sum(scripts));
        string info=Path.Combine(root,"goggame-1565201708.info");
        const string product="{\"gameId\":\"1565201708\"}";
        File.WriteAllText(info,product,Encoding.UTF8);
        File.WriteAllText(manifest,patch.Replace("\"4\"","\"6\""));
        try {Installer.Validate(root,false); throw new Exception("GOG bypassed incomplete Steam update");}
        catch(InvalidDataException){}
        File.Move(manifest,Path.Combine(scratch,"steam.acf"));
        File.WriteAllText(info,"{\"gameId\":\"123\"}");
        try {Installer.Validate(root,false); throw new Exception("Wrong GOG product accepted");}
        catch(InvalidDataException){}
        File.WriteAllText(info,product,Encoding.UTF8);
        original.Add(info,Sum(info));
        Installer.Install(root,zip,false,delegate{});
        Check(Installer.Installed(root) && Sum(Path.Combine(data,"Archolos_RU_Text.mod"))==Installer.WideMenu,"GOG text missing");
        Installer.Install(root,zip,false,delegate{});
        Installer.Restore(root,delegate{});
        assertClean();
        Console.WriteLine("PASS GOG product, Steam update guard, install, update and rollback");
        File.Move(info,Path.Combine(scratch,"gog.info"));
        original.Remove(info);
        File.AppendAllText(common,"modified");
        try {Installer.Validate(root,false); throw new Exception("Unknown standalone scripts accepted");}
        catch(InvalidDataException ex){Check(ex.Message.Contains("KM_Scripts.mod"),"Wrong standalone error");}
        File.Copy(Path.Combine(live,"Data","KM_Scripts.mod"),common,true);
        Installer.Install(root,zip,false,delegate{},voice:VoiceMode.Polish);
        Check(Installer.Installed(root) && File.Exists(protectedPath) && File.Exists(font) &&
              !File.Exists(voice) && !File.Exists(reactions),"Standalone text-only install failed");
        Installer.Install(root,null,false,delegate(int pct,string msg){Check(pct==0,"Unexpected file transfer");},voice:VoiceMode.Polish);
        Installer.ChangeMenu(root,false,delegate{});
        Installer.Install(root,null,false,delegate{},russianText:false,voice:VoiceMode.Polish);
        // Simulate an older installer that parked the unmodified Russian archive.
        File.WriteAllText(journal,File.ReadAllText(journal).Replace("\toriginal",""),Encoding.UTF8);
        Installer.Install(root,null,false,delegate{},voice:VoiceMode.Polish);
        Check(Sum(protectedPath)==Installer.WideMenu,"Parked menu not upgraded");
        Installer.Restore(root,delegate{});
        assertClean();
        Console.WriteLine("PASS standalone folder without store metadata, common scripts check, install and rollback");
        Console.WriteLine("All checks passed.");
    }
}
