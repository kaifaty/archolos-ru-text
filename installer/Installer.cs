using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Threading;
using System.Globalization;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using Microsoft.Win32;

namespace ArcholosRu {
    internal static partial class Installer {
        internal const string Bundle = "Archolos-RU-Full-27583160-A.zip";
        const string Manifest = "appmanifest_1467450.acf";
        const string RestoreName = "Archolos-RU-restore-27583160-A";
        const string FirstFontHash = "a098334d199aa6b986d85e5cf4d22a068d4d54563e353fe57526aeea3f8733dc";
        const string PreviousFontHash = "e18fd5bf81c6b87a692f0483cb63f4ae5bc3e60db97124501ff4c0714d04c487";
        const string Scripts = "e02d67203345cc6cffa2b53859b4d15e80e296b6ca8e7b5560dbab1ef2b72626";
        internal const string Reactions = "Archolos_RU_VoXtream3_Reactions_27571737.vdf";
        internal static readonly Dictionary<string,string> Assets = new Dictionary<string,string> {
            { "Archolos_RU_Speech_1.vdf", "e40bcb4822f4b8ad20cad35de1cd93be300afc8113a863e9eb8b45bf99120360" },
            { "Archolos_RU_Speech_2.vdf", "bcbf908532e21f49568514739804d9092541b7bb51993d4a477bfd1b8def222a" },
            { "Archolos_RU_Speech_3.vdf", "3bd369c582fc0be818d4844df0802eb7d721324d373c2f4e84eec6f2db7094cb" },
            { "Archolos_RU_Speech_4.vdf", "be292d33fc43d62569e0f427b29f64d687ca49d11db212f393b63847b5f0a94d" },
            { "Archolos_RU_VoXtream3_Speech_27571737.vdf", "2a5eae24b11cea694185575dee362be641ba1dac7e85449823f63981e12429b1" },
            { "Archolos_RU_VoXtream3_Reactions_27571737.vdf", "c395ecd078e0c4d06e9c1c59965882de9644bb28001996f4a488150d67bd2c33" },
            { "Archolos_RU_Text.mod", "7e46d9b1ca494199f71fac45dfd5fd35b30ac987b165e53364880113fc686918" },
            { "Archolos_RU_Fonts.vdf", "6046d621e81dbc82b525f5c315a75b2ef6ed8a1e736b5dc8682871000b5e108c" },
        };
        static readonly string[] Settings = { "Gothic.ini", "SystemPack.ini" };
        static readonly Encoding ByteText = Encoding.GetEncoding(28591);
        static void Require(bool ok, string why) { if (!ok) throw new InvalidDataException(why); }
        static string Hash(string path) {
            if (!File.Exists(path)) return "-";
            using (var stream = File.OpenRead(path))
            using (var sha = SHA256.Create())
                return BitConverter.ToString(sha.ComputeHash(stream)).Replace("-", "").ToLowerInvariant();
        }
        static string Value(string s, string key) {
            return Regex.Match(s, "(?im)^[ \\t]*\"" + key + "\"[ \\t]+\"([^\"]*)\"").Groups[1].Value;
        }
        internal static IEnumerable<string> Libraries(string steam) {
            yield return steam;
            var index = Path.Combine(steam, "steamapps", "libraryfolders.vdf");
            if (!File.Exists(index)) yield break;
            foreach (var line in File.ReadLines(index)) {
                string folder = Value(line, "path").Replace(@"\\", @"\");
                if (Path.IsPathRooted(folder)) yield return folder;
            }
        }
        internal static string Locate(string steam) {
            if (string.IsNullOrWhiteSpace(steam)) return null;
            foreach (string folder in Libraries(steam)) {
                string apps = Path.Combine(folder,"steamapps");
                string path = Path.Combine(apps,Manifest);
                if (!File.Exists(path)) continue;
                string dir = Value(File.ReadAllText(path),"installdir");
                if (dir == "" || dir == "." || dir == ".." || dir != Path.GetFileName(dir)) continue;
                string game = Path.GetFullPath(Path.Combine(apps,"common",dir));
                if (File.Exists(Path.Combine(game,"System","Gothic2.exe"))) return game;
            }
            return null;
        }
        internal static string FindGame() {
            foreach (var key in new[] { @"HKEY_CURRENT_USER\Software\Valve\Steam", @"HKEY_LOCAL_MACHINE\SOFTWARE\WOW6432Node\Valve\Steam", @"HKEY_LOCAL_MACHINE\SOFTWARE\Valve\Steam" }) {
                var game = Locate(Registry.GetValue(key,key.StartsWith("HKEY_CURRENT") ? "SteamPath" : "InstallPath",null) as string);
                if (game != null) return game;
            }
            return "";
        }
        internal static string FindBundle() {
            var downloads = Registry.GetValue(@"HKEY_CURRENT_USER\Software\Microsoft\Windows\CurrentVersion\Explorer\User Shell Folders",
                "{374DE290-123F-4565-9164-39C4925E467B}",null) as string;
            foreach (var dir in new[] { AppDomain.CurrentDomain.BaseDirectory, downloads,
                Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile),"Downloads"),
                Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory) }) {
                if (String.IsNullOrEmpty(dir)) continue;
                var path = Path.Combine(dir,Bundle);
                if (File.Exists(path)) return path;
            }
            return "";
        }
        internal static string Backup(string root) { return Path.Combine(root, RestoreName); }
        static void CheckClosed() {
            foreach (var p in Process.GetProcessesByName("Gothic2")) {
                p.Dispose();
                throw new InvalidOperationException("Сначала закройте игру Gothic II или Архолос.");
            }
        }
        static void RealFolder(string dir) {
            Require(Directory.Exists(dir) && (File.GetAttributes(dir) & FileAttributes.ReparsePoint)==0,
                    "Нужна обычная папка без перенаправления. Проверьте путь " + dir);
        }
        static string Target(string game, string name) {
            Require(Settings.Contains(name) || Assets.ContainsKey(name), "Неизвестный файл в списке восстановления.");
            var path = Path.Combine(game, Settings.Contains(name) ? "System" : "Data", name);
            Require(!Directory.Exists(path) && (!File.Exists(path) || (File.GetAttributes(path) & FileAttributes.ReparsePoint)==0),
                    "Путь занят папкой или ссылкой. Проверьте " + path);
            return path;
        }
        internal static void Validate(string game, bool restoring) {
            Require(!String.IsNullOrWhiteSpace(game) && Path.IsPathRooted(game),"Выберите папку установленной игры.");
            RealFolder(game);
            RealFolder(Path.Combine(game,"System"));
            RealFolder(Path.Combine(game,"Data"));
            Require(File.Exists(Path.Combine(game,"System","Gothic2.exe")),"В выбранной папке нет System\\Gothic2.exe.");
            CheckClosed();
            if (restoring) return; // A Steam update must not block removal.
            Require(!Directory.Exists(Path.Combine(game,"Archolos-RU-restore-27571737-C")),
                    "Сначала откатите предыдущую версию установщиком для сборки 27571737.");
            string acf = Path.GetFullPath(Path.Combine(game,"..","..",Manifest));
            Require(File.Exists(acf),"Выберите корневую папку Архолоса из библиотеки Steam.");
            string s = File.ReadAllText(acf);
            Require(Value(s,"appid")=="1467450" && Value(s,"buildid")=="27583160" &&
                    Value(s,"StateFlags")=="4" && string.Equals(Value(s,"installdir"),new DirectoryInfo(game).Name,StringComparison.OrdinalIgnoreCase),
                    "Нужна завершённая установка Архолоса из Steam, сборка 27583160.");
            var data = Path.Combine(game,"Data");
            Require(Hash(Path.Combine(data,"KM_ScriptsPL.mod"))==Scripts,
                    "Нужны польские файлы сборки 27583160. Выберите польский язык в Steam и дождитесь загрузки.");
            for (int i=1;i<=6;i++) {
                string speech=Path.Combine(data,"KM_Speech"+i+"PL.mod");
                Require(File.Exists(speech) && new FileInfo(speech).Length>0, "В Steam не установлена полная польская озвучка. Отсутствует " + Path.GetFileName(speech));
            }
            foreach (string name in Settings) Require(File.Exists(Target(game,name)),"Отсутствует System\\" + name + ". Запустите игру один раз и закройте её.");
            string vfs = File.ReadAllText(Path.Combine(game,"vdfs.cfg"));
            var paths = Regex.Split(vfs,@"\r?\n").Select(l=>l.Trim().ToUpperInvariant()).TakeWhile(l=>l!="[END]").ToList();
            Require(paths.Contains("[VDFS]") && paths.Contains(@"DATA\*.VDF") && paths.Contains(@"DATA\*.MOD"),
                    "Нестандартный vdfs.cfg. В игре требуется загрузка Data\\*.VDF и Data\\*.MOD.");
            foreach (string p in Directory.GetFiles(data)) {
                string file=Path.GetFileName(p);
                if (Assets.Keys.Any(x=>String.Equals(x,file,StringComparison.OrdinalIgnoreCase))) continue;
                Require(!Regex.IsMatch(file,@"(?i)^(Archolos_RU_|Archolos_Cyrillic_Fonts|KM_Speech\d*RU|FONT_High_Resolution|Fonts_Russian).*\.(mod|vdf)$"),
                        "Обнаружена другая русификация. Сначала переместите этот файл из Data в отдельную папку: " + file);
            }
        }
        // Byte-preserving INI edits. Keys and values touched by setup are ASCII.
        static readonly string[][] Options = {
            new[] {"Gothic.ini", "GAME", "subTitles", "1"},
            new[] {"Gothic.ini", "GAME", "subTitlesPlayer", "1"},
            new[] {"Gothic.ini", "GAME", "subTitlesNoise", "1"},
            new[] {"Gothic.ini", "SOUND", "soundEnabled", "1"},
            new[] {"Gothic.ini", "SOUND", "speechVolume", "0.500"},
            new[] {"Gothic.ini", "SOUND", "soundVolume", "0.500"},
            new[] {"SystemPack.ini", "CORE", "Language", "RUS"},
            new[] {"SystemPack.ini", "PLUGINS", "UseVDFS", "true"}
        };
        static Group Field(string text,string section,string key) {
            string zone=null;
            Group found=null;
            foreach (Match m in Regex.Matches(text,@"(?im)^[ \t]*(?:\[([^\]\r\n]+)\]|([a-z0-9_]+)[ \t]*=[ \t]*([^;#\r\n \t]*))")) {
                if (m.Groups[1].Success) zone=m.Groups[1].Value.Trim();
                if (String.Equals(zone,section,StringComparison.OrdinalIgnoreCase) && String.Equals(m.Groups[2].Value,key,StringComparison.OrdinalIgnoreCase)) {
                    Require(found==null,"Повторяющийся параметр " + key + " в настройках.");
                    found=m.Groups[3];
                }
            }
            return found;
        }
        static string ReadIni(string file) {
            var raw=File.ReadAllBytes(file);
            Require(raw.Length<4000000 && Array.IndexOf(raw,(byte)0)<0,"Неизвестная кодировка " + Path.GetFileName(file));
            return ByteText.GetString(raw);
        }
        static string Config(string name,string text,string original) {
            foreach(var opt in Options.Where(o=>o[0]==name)) {
                Group g=Field(text,opt[1],opt[2]);
                string val=opt[3];
                if (original!=null) {
                    var before=Field(original,opt[1],opt[2]);
                    if (g==null || before==null || g.Value!=val) continue;
                    if (opt[2].EndsWith("Volume") && !Muted(before.Value)) continue;
                    val=before.Value;
                } else {
                    Require(g!=null,"В " + name + " отсутствует параметр " + opt[2] + ". Нужна стандартная конфигурация игры.");
                    if (opt[2].EndsWith("Volume") && !Muted(g.Value)) continue;
                }
                text=text.Remove(g.Index,g.Length).Insert(g.Index,val);
            }
            return text;
        }
        static bool Muted(string value) {
            double n;
            return Double.TryParse(value.Replace(',','.'),NumberStyles.Float,CultureInfo.InvariantCulture,out n) && n==0;
        }
        static readonly Dictionary<string,long> Lengths = new Dictionary<string,long> {
            { "Archolos_RU_Speech_1.vdf", 525150957L },
            { "Archolos_RU_Speech_2.vdf", 525138600L },
            { "Archolos_RU_Speech_3.vdf", 525289421L },
            { "Archolos_RU_Speech_4.vdf", 487255356L },
            { "Archolos_RU_VoXtream3_Speech_27571737.vdf", 432640034L },
            { "Archolos_RU_VoXtream3_Reactions_27571737.vdf", 2637089L },
            { "Archolos_RU_Text.mod", 48575573L },
            { "Archolos_RU_Fonts.vdf", 1422541L },
        };
        static readonly string[] Known = Assets.Keys.Concat(Settings).ToArray();
        internal static bool Installed(string root) { return Directory.Exists(Backup(root)); }

        // Only predefined package members are eligible. ZIP paths are never used as disk paths.
        static void Extract(ZipArchive z, string name, string scratch) {
            var key=(name==Reactions ? "Optional/Data/" : "Data/") + name;
            var e=z.GetEntry(key);
            Require(e!=null && e.Length==Lengths[name],"Проверьте архив сборки A. Неверный файл " + name);
            using (var src=e.Open())
            using (var dest=new FileStream(scratch, FileMode.CreateNew, FileAccess.Write, FileShare.None)) {
                var buf=new byte[1024*256]; long left=e.Length;
                while (left>0) {
                    int n=src.Read(buf,0,(int)Math.Min(left,buf.Length));
                    if(n==0) throw new InvalidDataException("Архив обрывается на файле " + name);
                    dest.Write(buf,0,n); left-=n;
                }
                Require(src.ReadByte()==-1,"Неверная длина файла " + name);
                dest.Flush(true);
            }
            Require(Hash(scratch)==Assets[name],"Не совпала контрольная сумма " + name + ". Нужен полный ZIP версии A.");
        }
        static void Clean(string dir) {
            RealFolder(dir);
            foreach (var name in Known)
                foreach (string ext in new[]{".new",".old",".undo"}) {
                    string p=Path.Combine(dir,name+ext);
                    if (File.Exists(p)) File.Delete(p);
                }
            File.Delete(Path.Combine(dir,"plan.txt"));
            Directory.Delete(dir,false);
        }
        internal static string Install(string root, string zip, bool reactions, Action<int,string> progress, CancellationToken cancel=default(CancellationToken)) {
            Validate(root,false);
            Require(!Installed(root),"Сначала выполните откат предыдущей установки.");
            bool online=String.IsNullOrEmpty(zip);
            Require(online || File.Exists(zip),"Выберите полный ZIP русификатора с вариантом A.");
            var names=Assets.Keys.Where(n=>n!=Reactions || reactions).Concat(Settings).ToArray();
            var staging=Path.Combine(root,"ARU-"+Guid.NewGuid().ToString("N").Substring(0,12));
            var plan=new List<string[]>();
            string backup=Backup(root);
            Require(Path.Combine(backup,Reactions+".undo").Length<260,"Слишком длинный путь к игре для Windows. Выберите более короткий путь к библиотеке Steam.");
            Require(!Directory.Exists(staging),"Папка временной установки уже занята. Повторите попытку.");
            if (online) Download(root,names,progress,cancel);
            Directory.CreateDirectory(staging);
            try {
                using (var archive=online ? null : ZipFile.OpenRead(zip)) {
                    long free=new DriveInfo(Path.GetPathRoot(root)).AvailableFreeSpace;
                    for (int i=0;i<names.Length;i++) {
                        string name=names[i], dest=Target(root,name), scratch=Path.Combine(staging,name+".new");
                        cancel.ThrowIfCancellationRequested();
                        progress(online ? 75+i*7/names.Length : 5+i*76/names.Length, "Проверка  ·  " + name);
                        string before=Hash(dest), after;
                        if (Assets.TryGetValue(name,out after)) {
                            if (before==after) continue;
                            if (online) {
                                string part=Cached(Path.Combine(root,Cache),name);
                                Require(Hash(part)==after,"Изменился загруженный файл " + name);
                                plan.Add(new[]{name,before,after});
                                continue;
                            }
                            free-=Lengths[name];
                            Require(free>1024*1024,"Недостаточно места на диске с игрой. Для полной установки нужно 2,56 ГБ.");
                            Extract(archive,name,scratch);
                        } else {
                            string raw=ReadIni(dest), changed=Config(name,raw,null);
                            if (changed==raw) continue;
                            File.WriteAllBytes(scratch,ByteText.GetBytes(changed));
                            after=Hash(scratch);
                        }
                        plan.Add(new[]{name,before,after});
                    }
                }
                cancel.ThrowIfCancellationRequested();
                if (online) {
                    var cache=Path.Combine(root,Cache);
                    foreach(var row in plan.Where(a=>Assets.ContainsKey(a[0])))
                        File.Move(Cached(cache,row[0]),Path.Combine(staging,row[0]+".new"));
                    if (!Directory.EnumerateFileSystemEntries(cache).Any()) Directory.Delete(cache);
                }
                if (plan.Count==0) return "Все выбранные файлы и настройки уже на месте.";
                Validate(root,false);
                cancel.ThrowIfCancellationRequested();
                File.WriteAllLines(Path.Combine(staging,"plan.txt"),plan.Select(a=>String.Join("\t",a)),Encoding.UTF8);
                Directory.Move(staging,backup);
            } finally {
                if (Directory.Exists(staging)) Clean(staging);
            }
            try {
                for (int i=0;i<plan.Count;i++) {
                    cancel.ThrowIfCancellationRequested();
                    var item=plan[i]; string name=item[0], dest=Target(root,name), src=Path.Combine(backup,name+".new");
                    progress(82+i*17/plan.Count,"Установка  ·  " + name);
                    Require(Hash(dest)==item[1],"Во время установки изменился " + name);
                    if(item[1]=="-") File.Move(src,dest);
                    else File.Replace(src,dest,Path.Combine(backup,name+".old"));
                }
            } catch (Exception installError) {
                try { Restore(root,delegate {}); }
                catch(Exception undoError) {
                    throw new IOException(installError.Message + "\nОткат не завершён. Сохраните папку " + backup + "\n" + undoError.Message);
                }
                throw new IOException("Изменения отменены. " + installError.Message);
            }
            return "Готово. Запускайте «Архолос» через Steam. Для отката сохраните программу.";
        }
        internal static string Restore(string root, Action<int,string> progress) {
            Validate(root,true);
            string backup=Backup(root);
            RealFolder(backup);
            var plan=File.ReadAllLines(Path.Combine(backup,"plan.txt"),Encoding.UTF8).Select(l=>l.Split('\t')).ToArray();
            Require(plan.Length>0 && plan.Length<=Known.Length && plan.All(a=>a.Length==3 && Known.Contains(a[0])) &&
                    plan.Select(a=>a[0]).Distinct().Count()==plan.Length, "Повреждён список восстановления.");
            var work=new List<Action>();
            for(int i=0;i<plan.Length;i++) {
                string name=plan[i][0], before=plan[i][1], after=plan[i][2];
                string file=Target(root,name), old=Path.Combine(backup,name+".old");
                bool ini=Settings.Contains(name);
                bool previousFont=name==FontName && (after==FirstFontHash || after==PreviousFontHash);
                Require(ini ? before!="-" : Assets[name]==after || previousFont,
                        "Неизвестный файл в резервной копии.");
                progress(i*70/plan.Length,"Проверка  ·  " + name);
                if (File.Exists(Path.Combine(backup,name+".new"))) continue; // Swap did not start.
                string current=Hash(file);
                if (current==before) continue;
                if (before!="-") Require(Hash(old)==before,"Проверьте резервную копию " + name);
                Require(ini || current==after || current=="-",
                        "После установки изменился " + name + ". Переместите этот файл из Data и повторите откат.");
                work.Add(delegate {
                    Require(Hash(file)==current,"Во время отката изменился " + name);
                    if(before=="-") { File.Delete(file); return; }
                    string undo=Path.Combine(backup,name+".undo");
                    if (File.Exists(undo)) File.Delete(undo); // Uncommitted copy from a previous restore attempt.
                    if (ini && current!=after && current!="-") {
                        string live=ReadIni(file);
                        string edited=Config(name,live,ReadIni(old));
                        if (live==edited) return;
                        using(var f=new FileStream(undo,FileMode.CreateNew,FileAccess.Write)) {
                            byte[] bytes=ByteText.GetBytes(edited);
                            f.Write(bytes,0,bytes.Length);
                        }
                    } else File.Copy(old,undo,false);
                    if(current=="-") File.Move(undo,file);
                    else File.Replace(undo,file,null);
                });
            }
            CheckClosed();
            for(int i=0;i<work.Count;i++) {
                progress(70+i*28/work.Count,"Восстановление файлов и настроек");
                work[i]();
            }
            Clean(backup);
            return "Изменения установщика отменены. Можно запускать игру.";
        }
    }
}
