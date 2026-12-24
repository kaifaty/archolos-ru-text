using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Threading;
using System.Globalization;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Runtime.Serialization;
using System.Runtime.Serialization.Json;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using Microsoft.Win32;

namespace ArcholosRu {
    internal enum VoiceMode { Russian, Polish, Hybrid }

    internal static partial class Installer {
        internal const string Maps = "Archolos_RU_Maps.vdf";
        internal const string Bundle = "Archolos-RU-Full-27583160-Train.zip";
        const string GogId = "1565201708";
        const string GogInfo = "goggame-"+GogId+".info";
        const string CommonScripts = "16e5435bd9da4e4ec41143039d864373c71c32088c9dbea33427e8c0d4491f5d";
        const string Manifest = "appmanifest_1467450.acf";
        const string RestoreName = "Archolos-RU-restore-27583160-A";
        const string LegacyRestore = "Archolos-RU-restore-27571737-C";
        const string Speech25 = "2a5eae24b11cea694185575dee362be641ba1dac7e85449823f63981e12429b1";
        const string Text25 = "0ea8aff325c873bf60d2196db6d1878d2fb50783817c0f63e20eaa9c6cb756e1";
        const string AstraTextHash = "b97a2d31b9ead44147af12ae897190ccbbe75122c3879349239f4ef8ff70129f";
        const string PreviousTextHash = "7e46d9b1ca494199f71fac45dfd5fd35b30ac987b165e53364880113fc686918";
        const string LegacyTextHash = "269bda48d648280ec8509ca58afb073a2cd7ffd1be97e36cc3bf85bbffdcf450";
        const string EnglishScripts = "fa66ed27a8a73be2b5ce6e43ad52ad9351c87046583d4665e102bf42d8151e42";
        const string PolishScripts = "e02d67203345cc6cffa2b53859b4d15e80e296b6ca8e7b5560dbab1ef2b72626";
        internal const string SyntheticSpeech = "Archolos_RU_VoXtream3_Speech_27571737.vdf";
        internal const string Reactions = "Archolos_RU_VoXtream3_Reactions_27571737.vdf";
        internal static readonly Dictionary<string,string> Assets = new Dictionary<string,string> {
            { "Archolos_RU_Speech_1.vdf", "e40bcb4822f4b8ad20cad35de1cd93be300afc8113a863e9eb8b45bf99120360" },
            { "Archolos_RU_Speech_2.vdf", "bcbf908532e21f49568514739804d9092541b7bb51993d4a477bfd1b8def222a" },
            { "Archolos_RU_Speech_3.vdf", "3bd369c582fc0be818d4844df0802eb7d721324d373c2f4e84eec6f2db7094cb" },
            { "Archolos_RU_Speech_4.vdf", "be292d33fc43d62569e0f427b29f64d687ca49d11db212f393b63847b5f0a94d" },
            { SyntheticSpeech, "781550af61acedabda4c9acf9b5e0b3891f918102ec5897605f984fec9adb0d2" },
            { "Archolos_RU_VoXtream3_Reactions_27571737.vdf", "c395ecd078e0c4d06e9c1c59965882de9644bb28001996f4a488150d67bd2c33" },
            { "Archolos_RU_Text.mod", "11e009b10a37bddcfadc71ab7cbb0672d15f7122ec99ade210db6b48c329ba8e" },
            { Maps, "a18164e882594e6b6c6e31160fdcfb05a5b5f86586dfa97d68e8f02fcaf25a22" },
            { FontName, "b76f78ce224c946bbe36f4ad8778f8ccb873179a743df0a2be06c384ee669dfb" },
        };
        static readonly string[] Settings = { "Gothic.ini", "SystemPack.ini" };
        static readonly Encoding ByteText = Encoding.GetEncoding(28591);
        static void Require(bool ok, string why) { if (!ok) throw new InvalidDataException(why); }
        static string Hash(string path) {
            if (!File.Exists(path)) return "-";
            using (var stream = File.OpenRead(path)) return Hash(stream);
        }
        static string Hash(Stream stream) {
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
            foreach(var key in new[]{@"HKEY_LOCAL_MACHINE\SOFTWARE\WOW6432Node\GOG.com\Games\", @"HKEY_LOCAL_MACHINE\SOFTWARE\GOG.com\Games\"}) {
                var game=Registry.GetValue(key+GogId,"path",null) as string;
                if(!String.IsNullOrWhiteSpace(game) && Path.IsPathRooted(game) &&
                    File.Exists(Path.Combine(game,GogInfo)) && File.Exists(Path.Combine(game,"System","Gothic2.exe"))) return game;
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
        internal static string Backup(string root) {
            var legacy=Path.Combine(root,LegacyRestore);
            return Directory.Exists(legacy) ? legacy : Path.Combine(root,RestoreName);
        }
        static void CheckClosed(string game) {
            string system=Path.GetFullPath(Path.Combine(game,"System"));
            foreach (var p in Process.GetProcessesByName("Gothic2")) {
                using (p) {
                    try {
                        if (!String.Equals(Path.GetDirectoryName(p.MainModule.FileName),system,StringComparison.OrdinalIgnoreCase)) continue;
                    } catch (System.ComponentModel.Win32Exception) { } // Fail closed if the process path is unavailable.
                    throw new InvalidOperationException("Сначала закройте игру Gothic II или Архолос.");
                }
            }
        }
        static void RealFolder(string dir) {
            Require(Directory.Exists(dir) && (File.GetAttributes(dir) & FileAttributes.ReparsePoint)==0,
                    "Нужна обычная папка без перенаправления. Проверьте путь " + dir);
        }
        static string Target(string game, string name) {
            Require(Known.Contains(name), "Неизвестный файл в списке восстановления.");
            var path = Path.Combine(game, Settings.Contains(name) || name==KeyPatch ? "System" : "Data", name);
            Require(!Directory.Exists(path) && (!File.Exists(path) || (File.GetAttributes(path) & FileAttributes.ReparsePoint)==0),
                    "Путь занят папкой или ссылкой. Проверьте " + path);
            return path;
        }
        const string VerifyFiles="Дождитесь окончания загрузки и проверьте целостность файлов «Архолоса».";
        [DataContract]
        sealed class GogGame {
            [DataMember(Name="gameId")] public string Id { get; set; }
        }
        static void ValidateGog(string info) {
            const string invalid="Не удалось подтвердить установку «Архолоса» по файлу "+GogInfo+". "+VerifyFiles;
            GogGame product;
            try {
                using(var stream=new MemoryStream(Encoding.UTF8.GetBytes(File.ReadAllText(info))))
                    product=(GogGame)new DataContractJsonSerializer(typeof(GogGame)).ReadObject(stream);
            } catch(SerializationException) { throw new InvalidDataException(invalid); }
            Require(product!=null && product.Id==GogId,invalid);
        }
        static string ValidateSteam(string game,string acf,bool english,bool polish) {
            string s = File.ReadAllText(acf);
            string build=Value(s,"buildid"), target=Value(s,"TargetBuildID");
            Require(Value(s,"appid")=="1467450" && string.Equals(Value(s,"installdir"),new DirectoryInfo(game).Name,StringComparison.OrdinalIgnoreCase),
                    "Папка игры не соответствует записи «Архолоса» в Steam.");
            Require(Value(s,"StateFlags")=="4" && Regex.IsMatch(build,@"^[1-9][0-9]*$") &&
                    (target=="" || target=="0" || target==build),
                    "Steam ещё не завершил установку или обновление «Архолоса». Дождитесь окончания загрузки и повторите попытку.");
            bool russian=false;
            foreach (Match m in Regex.Matches(s,"(?im)^[ \t]*\"language\"[ \t]+\"([^\"]*)\"")) {
                string language=m.Groups[1].Value.ToLowerInvariant();
                if (language=="russian") russian=true;
                else Require((english && language=="english") || (polish && language=="polish"),
                             "Язык в Steam не совпадает с файлами игры. " + VerifyFiles);
            }
            // A non-empty Russian depot (e.g. a translation beta) is not a leftover.
            var ruDepot=Regex.Match(s,@"""1467459""\s*\{([^}]*)\}");
            Require(!ruDepot.Success || Regex.IsMatch(ruDepot.Groups[1].Value,@"""manifest""\s*""6845797264646423072"""),
                    "Установлен отдельный русский пакет Steam. Дождитесь обновления до общедоступной версии 2.0.");
            if (!english && !polish) {
                // Steam can keep the Russian language setting with an empty language depot after 1.2.11.
                Require(russian && build=="27583160" &&
                        Regex.IsMatch(s,@"""1467451""\s*\{\s*""manifest""\s*""9090212941722485628""") &&
                        Hash(Path.Combine(game,"Data","KM_Scripts.mod"))==CommonScripts,
                        "Не удалось подтвердить обновление «Архолоса» до версии 2.0. " + VerifyFiles);
            }
            return "Сборка Steam "+build;
        }
        internal static void Validate(string game, bool restoring) {
            Require(!String.IsNullOrWhiteSpace(game) && Path.IsPathRooted(game),"Выберите папку установленной игры.");
            RealFolder(game);
            RealFolder(Path.Combine(game,"System"));
            RealFolder(Path.Combine(game,"Data"));
            Require(File.Exists(Path.Combine(game,"System","Gothic2.exe")),"В выбранной папке нет System\\Gothic2.exe.");
            Require(!(Directory.Exists(Path.Combine(game,LegacyRestore)) && Directory.Exists(Path.Combine(game,RestoreName))),
                    "Найдены две резервные копии русификатора. Проверьте папку игры перед продолжением.");
            if (restoring) return; // A game update must not block removal.
            string acf = Path.GetFullPath(Path.Combine(game,"..","..",Manifest));
            var data = Path.Combine(game,"Data");
            string pl=Path.Combine(data,"KM_ScriptsPL.mod"), en=Path.Combine(data,"KM_ScriptsEN.mod");
            bool english=File.Exists(en), polish=File.Exists(pl);
            Require(!(english && polish),"В Data одновременно английские и польские скрипты. " + VerifyFiles);
            // An existing store manifest must still pass its checks.
            string source="Выбранная папка";
            if(File.Exists(acf)) source=ValidateSteam(game,acf,english,polish);
            else {
                string info=Path.Combine(game,GogInfo);
                if(File.Exists(info)) {
                    ValidateGog(info);
                    source="GOG";
                }
                Require(Hash(Path.Combine(data,"KM_Scripts.mod"))==CommonScripts,
                        "В выбранной папке отсутствует или изменён Data\\KM_Scripts.mod. Нужен «Архолос» 2.0.1.");
                Require(english || polish,"Нужна английская или польская версия «Архолоса» 2.0.1. В Data нет KM_ScriptsEN.mod или KM_ScriptsPL.mod.");
            }
            if (english || polish) {
                string scripts=english ? en : pl;
                Require(Hash(scripts)==(english ? EnglishScripts : PolishScripts),
                        source + ". Изменились скрипты " + Path.GetFileName(scripts) + ". Перед запуском игры откатите установленный перевод. " +
                        "Проверьте файлы игры и найдите совместимый выпуск на GitHub.");
            }
            for (int i=1;i<=6;i++) {
                string speech=Path.Combine(data,"KM_Speech"+i+"PL.mod");
                Require(File.Exists(speech) && new FileInfo(speech).Length>0, "Нет файла польской озвучки " + Path.GetFileName(speech) + ". " + VerifyFiles);
            }
            foreach (string name in Settings) Require(File.Exists(Target(game,name)),"Отсутствует System\\" + name + ". Запустите игру один раз и закройте её.");
            string vfs = File.ReadAllText(Path.Combine(game,"vdfs.cfg"));
            var paths = Regex.Split(vfs,@"\r?\n").Select(l=>l.Trim().ToUpperInvariant()).TakeWhile(l=>l!="[END]").ToList();
            Require(paths.Contains("[VDFS]") && paths.Contains(@"DATA\*.VDF") && paths.Contains(@"DATA\*.MOD"),
                    "Нестандартный vdfs.cfg. В игре требуется загрузка Data\\*.VDF и Data\\*.MOD.");
            foreach (string p in Directory.GetFiles(data)) {
                string file=Path.GetFileName(p);
                if (Assets.Keys.Concat(LegacyFiles).Contains(file,StringComparer.OrdinalIgnoreCase)) continue;
                Require(!Regex.IsMatch(file,@"(?i)^KM_Scripts(?!EN\.mod$|PL\.mod$).+\.(mod|vdf)$"),
                        "Обнаружен другой архив скриптов в Data: " + file);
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
        internal static readonly string[] FrameLimits = { "60", "90", "120", "0" };
        internal static string FrameLimit(string root) {
            var limit=Field(ReadIni(Target(root,"SystemPack.ini")),"PARAMETERS","FPS_Limit");
            return limit!=null && FrameLimits.Contains(limit.Value) ? limit.Value : "60";
        }
        const string LootKey="spawnRemoveNpcOnlyIfEmpty";
        internal static bool? KeepBodies(string root) {
            var key=Field(ReadIni(Target(root,"Gothic.ini")),"GAME",LootKey);
            return key==null || (key.Value!="0" && key.Value!="1") ? (bool?)null : key.Value=="1";
        }
        static string SetLimit(string text,string value,string expected=null) {
            var limit=Field(text,"PARAMETERS","FPS_Limit");
            if (expected!=null && (limit==null || expected!=limit.Value)) return text;
            Require(limit!=null,"В SystemPack.ini нет FPS_Limit в разделе [PARAMETERS]. Нужна стандартная конфигурация игры.");
            return text.Remove(limit.Index,limit.Length).Insert(limit.Index,value);
        }
        static string Config(string name,string text,string original,string language="RUS") {
            foreach(var opt in Options.Where(o=>o[0]==name)) {
                Group g=Field(text,opt[1],opt[2]);
                string val=opt[2]=="Language" ? language : opt[3];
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
            { SyntheticSpeech, 432754590L },
            { "Archolos_RU_VoXtream3_Reactions_27571737.vdf", 2637089L },
            { "Archolos_RU_Text.mod", 48636528L },
            { FontName, 3017037L },
        };
        // Only these active Data archives can be moved out of the VDFS search path.
        static readonly string[] LegacyFiles = {
            "KM_ScriptsRU.mod", "KM_LocalizationRU.mod", "KM_FontsRU.mod", "KM_SoundRU.mod",
            "KM_Speech1RU.mod", "KM_Speech2RU.mod", "KM_Speech3RU.mod", "KM_Speech4RU.mod",
            "KM_Speech5RU.mod", "KM_Speech6RU.mod"
        };
        static readonly string[] Known = Assets.Keys.Concat(Settings).Concat(new[]{KeyPatch}).Concat(LegacyFiles).ToArray();
        internal static bool Installed(string root) { return Directory.Exists(Backup(root)); }

        // Only predefined package members are eligible. ZIP paths are never used as disk paths.
        static void Extract(ZipArchive z, string name, string scratch) {
            var key=(name==Reactions ? "Optional/Data/" : "Data/") + name;
            var e=z.GetEntry(key);
            Require(e!=null && e.Length==Lengths[name],"Проверьте архив Train Studio. Неверный файл " + name);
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
            Require(Hash(scratch)==Assets[name],"Не совпала контрольная сумма " + name + ". Нужен полный ZIP с шрифтом Train Studio.");
        }
        static void Clean(string dir) {
            RealFolder(dir);
            foreach (var name in Assets.Keys.Concat(Settings).Concat(new[]{KeyPatch}))
                foreach (string ext in new[]{".new",".old",".undo"}) {
                    string p=Path.Combine(dir,name+ext);
                    if (File.Exists(p)) File.Delete(p);
                }
            File.Delete(Path.Combine(dir,"plan.txt"));
            Directory.Delete(dir,false);
        }
        static bool Released(string name,string hash) {
            if(name==KeyPatch) return hash==KeyPatchHash;
            return Assets[name]==hash || (name==SyntheticSpeech && hash==Speech25) ||
                   (name==FontName && (hash==CompactFont || PreviousFont(hash))) ||
                   (name=="Archolos_RU_Text.mod" && (hash==Text25 || hash==Menu25 || IsWide(hash) || hash==ManaOriginal || hash==PreviousMenu || hash==PreviewMenu || hash==LegacyTextHash || hash==PreviousTextHash || hash==AstraTextHash));
        }
        // An explicit rollback must survive updates, missing files and language switches.
        static string[] AssetRow(string name,string before,string after,bool original) {
            return original ? new[]{name,before,after,"original"} : new[]{name,before,after};
        }
        static string[][] ReadPlan(string backup) {
            RealFolder(backup);
            var plan=File.ReadAllLines(Path.Combine(backup,"plan.txt"),Encoding.UTF8).Select(l=>l.Split('\t')).ToArray();
            Require(plan.Length>0 && plan.Length<=Known.Length && plan.All(a=>
                    (a.Length==3 || (a.Length==4 && (a[0]=="SystemPack.ini" ? FrameLimits.Contains(a[3]) :
                        a[0]=="Gothic.ini" ? (a[3]=="0" || a[3]=="1") :
                        (a[0]==TextArchive || a[0]==FontName) && a[3]=="original" && (a[2]=="-" || a[2]==Assets[a[0]] || (a[0]==TextArchive && (a[2]==Text25 || a[2]==ManaOriginal)))))) && Known.Contains(a[0])) &&
                    plan.Select(a=>a[0]).Distinct().Count()==plan.Length, "Повреждён список восстановления.");
            foreach (string name in LegacyFiles)
                Require(!File.Exists(Path.Combine(backup,name+".old")) || plan.Any(row=>row[0]==name),
                        "В резервной папке есть незарегистрированный файл " + name + ". Сохраните его отдельно.");
            foreach(var row in plan)
                Require(LegacyFiles.Contains(row[0]) ? row[2]=="-" && Regex.IsMatch(row[1],@"\A[0-9a-f]{64}\z") :
                        Settings.Contains(row[0]) ? row[1]!="-" : row[2]=="-" || Released(row[0],row[2]),
                        "Неизвестный файл в резервной копии.");
            return plan;
        }
        const string TextArchive="Archolos_RU_Text.mod", VoiceArchive="Archolos_RU_Speech_1.vdf";
        internal static string BaseLanguage(string root) {
            if(File.Exists(Path.Combine(root,"Data","KM_ScriptsEN.mod"))) return "ENG";
            if(File.Exists(Path.Combine(root,"Data","KM_ScriptsPL.mod"))) return "POL";
            return null;
        }
        // Older versions installed both components and skipped files already in Data.
        static bool Active(string[][] plan,string name) {
            return !plan.Any(a=>a[0]==name && a[2]=="-");
        }
        static bool OnlyFont(string[][] plan) {
            return plan.Length==1 && plan[0][0]==FontName;
        }
        internal static void ReadLanguages(string root,out bool text,out VoiceMode voice,out bool reactions) {
            var plan=ReadPlan(Backup(root));
            if(OnlyFont(plan)) { text=true; voice=VoiceMode.Polish; reactions=false; return; }
            text=Active(plan,TextArchive);
            voice=!Active(plan,VoiceArchive) ? VoiceMode.Polish :
                  Active(plan,SyntheticSpeech) ? VoiceMode.Russian : VoiceMode.Hybrid;
            reactions=plan.Any(a=>a[0]==Reactions && a[2]!="-") || File.Exists(Target(root,Reactions));
        }
        static string Disabled(string backup,string name) {
            string path=Path.Combine(backup,name+".off");
            Require(!Directory.Exists(path) && (!File.Exists(path) || (File.GetAttributes(path)&FileAttributes.ReparsePoint)==0),
                    "Проверьте отключённый архив " + path);
            return path;
        }
        static void Apply(string root,string staging,string backup,List<string[]> plan,string[][] previous,Dictionary<string,string> switches,Action<int,string> progress,CancellationToken cancel) {
            var menu=plan.FirstOrDefault(a=>a[0]==TextArchive);
            if(menu!=null) StageKeyLabels(root,staging,previous,plan,switches,IsWide(menu[2]));
            // Keep the first installation's originals. Only this update's replacements go into staging.
            bool update=previous!=null;
            var journal=update ? previous.ToList() : plan;
            if (update) {
                foreach(var item in plan) {
                    int index=journal.FindIndex(a=>a[0]==item[0]);
                    if (index<0) journal.Add(item);
                    else {
                        var replacement=(string[])item.Clone();
                        replacement[1]=journal[index][1];
                        journal[index]=replacement;
                    }
                }
            }
            File.WriteAllLines(Path.Combine(staging,"plan.txt"),journal.Select(a=>String.Join("\t",a)),Encoding.UTF8);
            if (!update) Directory.Move(staging,backup);
            string source=update ? staging : backup;
            int done=0;
            var addedBackups=new List<string>();
            var upgraded=new List<string>();
            try {
                for (;done<plan.Count;done++) {
                    cancel.ThrowIfCancellationRequested();
                    var item=plan[done]; string name=item[0], dest=Target(root,name), src=Path.Combine(source,name+".new");
                    progress(82+done*17/plan.Count,"Установка  ·  " + name);
                    Require(Hash(dest)==item[1],"Во время установки изменился " + name);
                    string inactive;
                    if(switches.TryGetValue(name,out inactive)) {
                        if(item[2]=="-") File.Move(dest,inactive);
                        else File.Move(inactive,dest);
                    }
                    else if (item[2]=="-") {
                        if(item[1]!="-") File.Move(dest,Path.Combine(backup,name+".old"));
                    }
                    else if (item[1]=="-") File.Move(src,dest);
                    else File.Replace(src,dest,Path.Combine(source,name+".old"));
                }
                // Preserve first edits to settings after a font-only installation.
                if(update) foreach(string setting in Settings) {
                    if(!plan.Any(a=>a[0]==setting) || previous.Any(a=>a[0]==setting)) continue;
                    string saved=Path.Combine(backup,setting+".old");
                    File.Copy(Path.Combine(staging,setting+".old"),saved);
                    addedBackups.Add(saved);
                }
                // Retire a parked pre-upgrade file only once its replacement is installed.
                if(update) foreach(var item in plan) {
                    string name=item[0];
                    if(item[1]!="-" || item[2]=="-" || switches.ContainsKey(name) || (name!=FontName && name!=TextArchive && name!=SyntheticSpeech)) continue;
                    string parked=Disabled(backup,name);
                    if(!File.Exists(parked)) continue;
                    Require(Released(name,Hash(parked)),"Изменён отключённый архив " + name);
                    File.Move(parked,Path.Combine(staging,name+".old"));
                    upgraded.Add(name);
                }
                if (update) File.Replace(Path.Combine(staging,"plan.txt"),Path.Combine(backup,"plan.txt"),null);
            } catch (Exception installError) {
                try {
                    foreach(string name in upgraded) File.Move(Path.Combine(staging,name+".old"),Disabled(backup,name));
                    foreach(string saved in addedBackups) File.Delete(saved);
                    if (!update) Restore(root,delegate {},false);
                    while (update && done>0) {
                        var item=plan[--done];
                        string dest=Target(root,item[0]);
                        Require(Hash(dest)==item[2],"Во время обновления изменился " + item[0]);
                        string inactive;
                        if(switches.TryGetValue(item[0],out inactive)) {
                            if(item[2]=="-") File.Move(inactive,dest);
                            else File.Move(dest,inactive);
                        }
                        else if (item[2]=="-") {
                            if(item[1]!="-") File.Move(Path.Combine(backup,item[0]+".old"),dest);
                        }
                        else if (item[1]=="-") File.Delete(dest);
                        else File.Replace(Path.Combine(staging,item[0]+".old"),dest,null);
                    }
                } catch(Exception undoError) {
                    throw new IOException(installError.Message + "\nОткат не завершён. Сохраните папку " + source + "\n" + undoError.Message);
                }
                throw new IOException("Изменения отменены. " + installError.Message);
            }
        }
        internal static string Install(string root, string zip, bool reactions, Action<int,string> progress, CancellationToken cancel=default(CancellationToken), string fps="60", bool russianText=true, VoiceMode voice=VoiceMode.Russian, bool? fontOnlyCompact=null, bool? alwaysMana=null, bool? keepBodies=null) {
            bool fontOnly=fontOnlyCompact.HasValue;
            Require(FrameLimits.Contains(fps),"Выберите допустимый лимит FPS.");
            Validate(root,false);
            CheckClosed(root);
            bool online=String.IsNullOrEmpty(zip);
            string backup=Backup(root);
            bool update=Directory.Exists(backup);
            var previous=update ? ReadPlan(backup) : null;
            if (update) {
                foreach(var a in previous) {
                    Require(!File.Exists(Path.Combine(backup,a[0]+".new")) &&
                            (a[1]=="-" || Hash(Path.Combine(backup,a[0]+".old"))==a[1]),
                            "Установка не завершена или повреждена резервная копия. Сначала выполните откат.");
                }
            }
            bool configuring=!update || OnlyFont(previous);
            string language=russianText ? "RUS" : BaseLanguage(root);
            Require(language!=null,"Для исходного текста установите английскую или польскую версию игры.");
            var plan=new List<string[]>();
            var changes=new List<string[]>();
            var local=new List<string[]>();
            var switches=new Dictionary<string,string>();
            foreach (var asset in Assets) {
                string name=asset.Key;
                if(fontOnly && name!=FontName) continue;
                bool wanted=name==TextArchive || name==FontName || name==Maps ? russianText :
                            name==SyntheticSpeech ? voice==VoiceMode.Russian :
                            name==Reactions ? voice==VoiceMode.Russian && reactions :
                            voice!=VoiceMode.Polish;
                var prior=update ? previous.FirstOrDefault(a=>a[0]==name) : null;
                cancel.ThrowIfCancellationRequested();
                progress(0,"Проверка  ·  " + name);
                string before=Hash(Target(root,name));
                string inactive=Disabled(backup,name);
                bool original=fontOnly ? !fontOnlyCompact.Value : prior!=null && prior.Length==4;
                string expected=original ? asset.Value : name==FontName ? CompactFont : asset.Value;
                if(name==TextArchive) {
                    bool mana=alwaysMana ?? HasMana(before=="-" ? Hash(inactive) : before);
                    expected=TextHash(!original,mana);
                }
                if(fontOnly && before!="-") Require(Released(name,before),"Неизвестный Archolos_RU_Fonts.vdf. Сохраните его отдельно перед заменой.");
                if(File.Exists(inactive)) {
                    Require(!fontOnly,"Шрифт отключён вместе с русским текстом. Сначала включите русский текст.");
                    Require(prior!=null && prior[2]=="-" && before=="-","Найдены две копии архива " + name + ". Проверьте папку игры.");
                    if(!wanted) continue;
                    string stored=Hash(inactive);
                    Require(Released(name,stored),"Изменён отключённый архив " + name + ". Сохраните его отдельно.");
                    if(stored!=expected) {
                        var replacement=AssetRow(name,"-",expected,original);
                        if(name==TextArchive ? CurrentText(stored) : stored==asset.Value && !original) local.Add(replacement);
                        else plan.Add(replacement);
                        continue;
                    }
                    switches.Add(name,inactive);
                    changes.Add(AssetRow(name,"-",stored,original));
                    continue;
                }
                if(!wanted) {
                    if(before=="-" && prior!=null && prior[2]=="-") continue;
                    if(before!="-") {
                        Require(Released(name,before) && (prior==null || prior[2]==before),
                                "Чтобы переключить язык, сохраните изменённый архив отдельно: " + name);
                        // Only park our own verified archives. Keep pre-existing files in the original backup.
                        if(prior!=null) switches.Add(name,inactive);
                    }
                    changes.Add(AssetRow(name,before,"-",original));
                    continue;
                }
                if (before==expected && !(fontOnly && original && (prior==null || prior.Length==3))) {
                    Require(prior==null || prior[2]!="-","В Data вернулся отключённый файл " + name + ". Сохраните его отдельно.");
                    continue;
                }
                if (update && before!="-")
                    Require(previous.Any(a=>a[0]==name && a[2]==before),
                            "После установки изменился " + name + ". Для обновления переместите этот файл из Data в отдельную папку.");
                var row=AssetRow(name,before,expected,original);
                if(name==Maps || (name==TextArchive ? CurrentText(before) : before==asset.Value && name==FontName)) local.Add(row);
                else plan.Add(row);
            }
            var legacy=new List<string[]>();
            if(!fontOnly) foreach(string name in LegacyFiles) {
                cancel.ThrowIfCancellationRequested();
                string path=Target(root,name);
                if (!File.Exists(path)) continue;
                Require(!File.Exists(Path.Combine(backup,name+".old")) && (!update || !previous.Any(a=>a[0]==name)),
                        "Старая копия уже сохранена. Переместите повторно появившийся файл из Data и повторите установку: " + name);
                progress(0,"Проверка старой русской версии  ·  " + name);
                string before=Hash(path);
                Require(before!="-","Во время проверки исчез " + name);
                legacy.Add(new[]{name,before,"-"});
            }
            Require(online || plan.Count==0 || File.Exists(zip),"Выберите полный ZIP русификатора с шрифтом Train Studio.");
            var staging=Path.Combine(root,"ARU-"+Guid.NewGuid().ToString("N").Substring(0,12));
            Require(Path.Combine(backup,Reactions+".undo").Length<260,"Слишком длинный путь к игре для Windows. Выберите более короткий путь к игре.");
            Require(!Directory.Exists(staging),"Папка временной установки уже занята. Повторите попытку.");
            if (online && plan.Count>0) Download(root,plan.Select(a=>a[0]).ToArray(),progress,cancel);
            Directory.CreateDirectory(staging);
            bool applied=false;
            try {
                using (var archive=online || plan.Count==0 ? null : ZipFile.OpenRead(zip)) {
                    long free=new DriveInfo(Path.GetPathRoot(root)).AvailableFreeSpace;
                    for (int i=0;i<plan.Count;i++) {
                        string name=plan[i][0], scratch=Path.Combine(staging,name+".new");
                        cancel.ThrowIfCancellationRequested();
                        progress(online ? 75+i*7/plan.Count : 5+i*76/plan.Count, "Подготовка  ·  " + name);
                        if (online) {
                            string part=Cached(Path.Combine(root,Cache),name);
                            Require(Hash(part)==Assets[name],"Изменился загруженный файл " + name);
                        } else {
                            free-=Lengths[name];
                            Require(free>1024*1024,"Недостаточно места на диске с игрой. Для полной установки нужно 2,56 ГБ.");
                            Extract(archive,name,scratch);
                        }
                    }
                }
                if (online && plan.Count>0) {
                    var cache=Path.Combine(root,Cache);
                    foreach(var row in plan)
                        File.Move(Cached(cache,row[0]),Path.Combine(staging,row[0]+".new"));
                    if (!Directory.EnumerateFileSystemEntries(cache).Any()) Directory.Delete(cache);
                }
                foreach(var item in local) {
                    var path=Path.Combine(staging,item[0]+".new");
                    if(item[0]==Maps) {
                        using(var source=typeof(Installer).Assembly.GetManifestResourceStream(Maps))
                        using(var output=File.Create(path)) {
                            Require(source!=null,"В установщике отсутствуют карты Архолоса.");
                            source.CopyTo(output);
                        }
                        Require(Hash(path)==Assets[Maps],"Повреждены карты Архолоса. Скачайте установщик заново.");
                    } else File.Copy(item[1]=="-" ? Disabled(backup,item[0]) : Target(root,item[0]),path);
                }
                plan.AddRange(local);
                if(plan.Any(row=>row[0]==FontName && row[2]==CompactFont))
                    CompactMenu(Path.Combine(staging,FontName+".new"));
                var textRow=plan.SingleOrDefault(row=>row[0]==TextArchive);
                if(textRow!=null) SetTextOptions(Path.Combine(staging,TextArchive+".new"),textRow[2]);
                plan.AddRange(changes);
                if(!fontOnly) foreach (string name in Settings) {
                    if (!configuring && name!="SystemPack.ini" && !keepBodies.HasValue) continue;
                    string loot=null;
                    string dest=Target(root,name), scratch=Path.Combine(staging,name+".new");
                    string before=Hash(dest), raw=ReadIni(dest), changed=!configuring ? raw : Config(name,raw,null,language);
                    if (name=="SystemPack.ini") {
                        if(!configuring && Active(previous,TextArchive)!=russianText) {
                            var key=Field(changed,"CORE","Language");
                            Require(key!=null,"В SystemPack.ini нет параметра Language.");
                            changed=changed.Remove(key.Index,key.Length).Insert(key.Index,language);
                        }
                        changed=SetLimit(changed,fps);
                    } else if(keepBodies.HasValue) {
                        var key=Field(changed,"GAME",LootKey);
                        Require(key!=null && (key.Value=="0" || key.Value=="1"),"Проверьте "+LootKey+" в разделе [GAME] файла Gothic.ini.");
                        string next=keepBodies.Value ? "1" : "0";
                        if(key.Value!=next) {
                            var prior=update ? previous.FirstOrDefault(row=>row[0]==name && row.Length==4) : null;
                            if(prior==null || prior[3]!=key.Value) loot=next;
                            changed=changed.Remove(key.Index,key.Length).Insert(key.Index,next);
                        }
                    }
                    if (changed==raw) continue;
                    File.WriteAllBytes(scratch,ByteText.GetBytes(changed));
                    plan.Add(name=="SystemPack.ini" ? new[]{name,before,Hash(scratch),fps} :
                        loot!=null ? new[]{name,before,Hash(scratch),loot} : new[]{name,before,Hash(scratch)});
                }
                // Move originals only after all replacement files have been verified.
                plan.InsertRange(0,legacy);
                if (plan.Count==0) return "Все выбранные файлы и настройки уже на месте.";
                Validate(root,false);
                CheckClosed(root);
                cancel.ThrowIfCancellationRequested();
                Apply(root,staging,backup,plan,previous,switches,progress,cancel);
                applied=true;
            } finally {
                // Leave the prior files for recovery if rolling back an update failed.
                if (Directory.Exists(staging) && (applied || !Directory.EnumerateFiles(staging,"*.old").Any())) Clean(staging);
            }
            if(fontOnly) return "Установлен только шрифт. Перезапустите игру.";
            if (legacy.Count>0) return "Русификатор установлен. Файлы прежней русской версии сохранены в папке " +
                Path.GetFileName(backup) + ". Вернуть их можно кнопкой «Откатить установку».";
            return update ? "Обновление завершено. Исходная резервная копия сохранена." :
                "Готово. Запускайте «Архолос» как обычно. Для отката сохраните программу.";
        }
        internal static string Restore(string root, Action<int,string> progress,bool renderer=true) {
            CheckClosed(root);
            Validate(root,true);
            if (renderer && !Installed(root) && (OwnRenderer(root) || Plugins.Any(p=>OwnPlugin(root,p)))) {
                if(OwnRenderer(root)) RemoveRenderer(root,progress);
                ChangePlugins(root,new Plugin[0],progress,CancellationToken.None);
                return "Дополнительные компоненты удалены.";
            }
            string backup=Backup(root);
            var plan=ReadPlan(backup);
            var work=new List<Action>();
            for(int i=0;i<plan.Length;i++) {
                string name=plan[i][0], before=plan[i][1], after=plan[i][2];
                string file=Target(root,name), old=Path.Combine(backup,name+".old");
                bool ini=Settings.Contains(name);
                string setting=ini && plan[i].Length==4 ? plan[i][3] : null;
                progress(i*70/plan.Length,"Проверка  ·  " + name);
                if(Assets.ContainsKey(name)) {
                    string inactive=Disabled(backup,name);
                    if(File.Exists(inactive)) {
                        string stored=Hash(inactive);
                        Require(after=="-" && (Released(name,stored)),"Изменён отключённый архив " + name + ". Сохраните его отдельно.");
                        work.Add(delegate { File.Delete(inactive); });
                    }
                }
                if (LegacyFiles.Contains(name)) {
                    string present=Hash(file);
                    if (present==before && !File.Exists(old)) continue; // Not moved or already restored.
                    Require(present=="-","В Data появился файл " + name + ". Переместите его перед откатом.");
                    Require(Hash(old)==before,"Проверьте резервную копию " + name);
                    Require((File.GetAttributes(old) & FileAttributes.ReparsePoint)==0,"Проверьте резервную копию " + name);
                    work.Add(delegate { File.Move(old,file); });
                    continue;
                }
                if (File.Exists(Path.Combine(backup,name+".new"))) continue; // Swap did not start.
                string current=Hash(file);
                if (current==before) continue;
                if (before!="-") Require(Hash(old)==before,"Проверьте резервную копию " + name);
                Require(ini || current==after || current=="-" || (name!=KeyPatch && current==Assets[name]),
                        "После установки изменился " + name + ". Переместите этот файл из Data и повторите откат.");
                work.Add(delegate {
                    Require(Hash(file)==current,"Во время отката изменился " + name);
                    if(before=="-") { File.Delete(file); return; }
                    string undo=Path.Combine(backup,name+".undo");
                    if (File.Exists(undo)) File.Delete(undo); // Uncommitted copy from a previous restore attempt.
                    if (ini && (current!=after || setting!=null || name=="Gothic.ini") && current!="-") {
                        string live=ReadIni(file), original=ReadIni(old);
                        string edited=Config(name,live,original,Active(plan,TextArchive) ? "RUS" : BaseLanguage(root));
                        if (setting!=null && name=="SystemPack.ini") {
                            var saved=Field(original,"PARAMETERS","FPS_Limit");
                            if (saved!=null) edited=SetLimit(edited,saved.Value,setting);
                        } else if(setting!=null && name=="Gothic.ini") {
                            var key=Field(edited,"GAME",LootKey);
                            if(key!=null && key.Value==setting)
                                edited=edited.Remove(key.Index,key.Length).Insert(key.Index,setting=="1" ? "0" : "1");
                        }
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
            CheckClosed(root);
            if(renderer) {
                foreach(var p in Plugins.Where(p=>OwnPlugin(root,p))) CheckPlugin(root,p);
                if(OwnRenderer(root)) RemoveRenderer(root,progress);
                ChangePlugins(root,new Plugin[0],progress,CancellationToken.None);
            }
            for(int i=0;i<work.Count;i++) {
                progress(70+i*28/work.Count,"Восстановление файлов и настроек");
                work[i]();
            }
            Clean(backup);
            return plan.Any(a=>LegacyFiles.Contains(a[0])) ?
                "Установка отменена. Архивы прежней русской версии возвращены в Data. Версия игры не изменилась." :
                "Изменения установщика отменены. Можно запускать игру.";
        }
    }
}
