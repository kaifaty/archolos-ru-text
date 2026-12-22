using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Text.RegularExpressions;
using System.Threading;

namespace ArcholosRu {
    internal static partial class Installer {
        internal sealed class Plugin {
            public readonly string Name, Label, Caption, Dll, Digest;
            public readonly int Size, DriveSize;
            public readonly string DriveId, DriveDigest;
            public bool Accepts(string digest) { return digest==Digest || digest==DriveDigest; }
            public Plugin(string name,string dll,string label,string caption,int size,string digest,
                          string driveId,int driveSize=0,string driveDigest=null) {
                Name=name; Dll=dll; Label=label; Caption=caption; Size=size; Digest=digest;
                DriveId=driveId; DriveSize=driveSize==0?size:driveSize; DriveDigest=driveDigest??digest;
            }
        }
        internal static readonly Plugin[] Plugins={
            new Plugin("Union_QuickLoot.vdf","Union_QuickLoot.dll","QuickLoot · быстрый сбор","QuickLoot — собрать добычу клавишей V или правой кнопкой мыши",275658,
                "211ab144842898558d5e5e630519e21aa9a86033e78d7d40a808eec97e5ea926",
                "1ouhepPp6v1_Cd_tfdPvOqEa2j5YTxcLU"),
            new Plugin("Hedin_Union_Gothic_ScreenInfo.vdf","Union_Gothic_Screen_Info.dll","Hedin Screen Info · ускорение ×3","Hedin Screen Info — Z включает и выключает ускорение мира ×3",536726,
                "3f274a45d38e513cbed6ba554a83b0845bc6337562f6ba29f91781cc2b84899e",
                "1egGcwtcasDny8-dsSBbCJmshOEvouJUx",544462,"9a72de2bbafbf14e17990b782cc0aea1a3c4777e3608ef6f85870f517b7ab9c6"),
            new Plugin("Hedin_Union_XP_Bar.vdf","Union_XP_Bar.dll","Hedin XP Bar · шкала опыта","Hedin XP Bar — шкала опыта внизу экрана",687071,
                "13b3384b86f026a351d6ea2eca7df8c5b5aa4b9141b389ee09631e321f3018e8",
                "1S3ZDxVbSzc1NSDz5UhIRhhWsaLhQo6-L",686279,"d665a453fd6d6cf13bca470466023b281332454b3798903c5d2c1612a05dbac1"),
            new Plugin("zSavesBackuper.vdf","zSavesBackuper.dll","zSavesBackuper · копии сохранений","zSavesBackuper — 10 копий сохранений в папке Archolos-RU-Backups",209771,
                "f8fa5212d1aecedc7356ece91d13f5db683ae671e542bc5277c8ed09bc58148e",
                "1QdBeIzV5hyMKQ2sYAF8rQO7zQ_XAvnSy"),
            new Plugin("Hedin_Union_Adv_Inventory.vdf","Union_Adv_Inventory.dll","Advanced Inventory · инвентарь","Advanced Inventory — поиск, категории и избранное в инвентаре",3236750,
                "80604070b9215aac23aa142a9e7245e23bce9f2cc03bd8d752c9d7fc566c6352",
                "1irzwXRygAwtJkV71EooTdvJam3pxALgX",3237217,"7fc7a164dc194245568e133b3be5a40d848cb03dff7a50b184cdf4609047f26e"),
            new Plugin("Hedin_Union_Thief_Helper.vdf","Union_Thief_Helper.dll","Thief Helper · помощь вору","Thief Helper — подсказки при взломе и карманных кражах",1354978,
                "5b5eebdbee82a72b3d2cbe9005f64de6ce6ba4a8b417b5108cad57a06696d1db",
                "1oteK9Jd_tRmj22DSVZppHGpYUCaCyKAc",1960910,"58393bd378dc73f76ad3f0564012ae383854ed0f81d41b4d826294a90609ea62"),
            new Plugin("Hedin_Union_Hitpoints_Monitor.vdf","Union_Hitpoints_Monitor.dll","HP Monitor · урон и лечение","HP Monitor — урон и восстановление здоровья в цифрах",390682,
                "e14ad9b6075d9e482f857541f861417ccd20660f436d67f3535fb3a67f4041bd",
                "1tugkZPfyN9hWhwvM1MxupdqdC2KbmXBA",390736,"58bfcf662d431c57bf16ed559bf5a6f7d45b35f2ab0c467781d4da727b302bd9"),
            new Plugin("zNoFriendlyFire.vdf","zNoFriendlyFire.dll","zNoFriendlyFire · защита союзников","zNoFriendlyFire — защита союзников от случайных ударов",313806,
                "7a00d87916c1e551702c3a38676e1ea5a6f6b8cf24b7a880586f46fcee929348",
                "1s7jpYLBGvw9d4jxhRE6YvJ7_s8jDoK3l"),
            new Plugin("Hedin_Union_Vob_Locator.vdf","Union_Item_Locator.dll","Vob Locator · поиск предметов","Vob Locator — клавиша «−» переключает подсветку предметов, сундуков и существ",2234983,
                "2d14644aa12c2015edb6268d75536ce221ccaf69c47e4f19d3d0ddd4e1b1829e",
                "1msrOtwhAnl7QZU2Xwnskdkh0EeKwUDST",2237370,"e9c54a51e0bb3d65981f29d7727e038a49d66bc6e5506ed1175467b5c6256df2")
        };
        const string PluginHost="https://storage.sefaris.eu/static/";
        const string SaveSection="ZSAVESBACKUPER";
        const string SavePreset="[ZSAVESBACKUPER]\r\nBackupToDirPath=\\Archolos-RU-Backups\\\r\nBackupToDirLimit=10\r\nBackupToSlotMin=10\r\nBackupToSlotMax=1\r\n";
        static string PluginReceipt(string root,Plugin p) {
            return Path.Combine(root,"Archolos-RU-"+p.Name+".installed");
        }
        internal static bool OwnPlugin(string root,Plugin p) {
            return File.Exists(PluginReceipt(root,p));
        }
        internal static bool OtherPlugin(string root,Plugin p) {
            return (!OwnPlugin(root,p) && File.Exists(Path.Combine(root,"Data",p.Name))) ||
                File.Exists(Path.Combine(root,"Data","Plugins",p.Name)) ||
                File.Exists(Path.Combine(root,"System","Autorun",p.Dll));
        }
        static void CheckPlugin(string root,Plugin p) {
            string marker=PluginReceipt(root,p), file=Path.Combine(root,"Data",p.Name);
            Require(!Directory.Exists(file) && !Directory.Exists(marker),"Путь плагина занят папкой. "+p.Name);
            if(OwnPlugin(root,p)) {
                Require((File.GetAttributes(marker)&FileAttributes.ReparsePoint)==0 &&
                    p.Accepts(File.ReadAllText(marker)),"Повреждена запись установки "+p.Name);
                Require(!File.Exists(file) || ((File.GetAttributes(file)&FileAttributes.ReparsePoint)==0 && Hash(file)==File.ReadAllText(marker)),
                    "Плагин изменён вручную. Перед продолжением переместите его из Data. "+p.Name);
            }
        }
        static string BackupOptions(string ini) {
            if(!Regex.IsMatch(ini,@"(?im)^[ \t]*\[[ \t]*ZSAVESBACKUPER[ \t]*\]"))
                return ini+"\r\n"+SavePreset;
            // Do not activate the plugin's default rotation through the player's slots 10 to 20.
            foreach(var pair in SavePreset.Split(new[]{"\r\n"},StringSplitOptions.RemoveEmptyEntries).Skip(1)) {
                var kv=pair.Split('=');
                Group value=Field(ini,SaveSection,kv[0]);
                Require(value!=null && value.Value==kv[1],
                    "В Gothic.ini есть свои параметры zSavesBackuper. Снимите флажок, чтобы сохранить их и не занимать слоты.");
            }
            return ini;
        }
        internal static string PluginCache=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"Archolos-RU","Union");
        const string Drive="https://drive.usercontent.google.com/download?export=download&id=";

        // Both Gratt downloads contain a self-extractor. Never launch it.
        static void FetchFriendlyFire(string cache,Plugin p,bool drive,Action<long> tick,CancellationToken cancel) {
            const string archive="zNoFriendlyFire.zip";
            string name=drive?"zNoFriendlyFire.exe":archive;
            Fetch(cache,name,drive?Drive+p.DriveId+"&confirm=t":"https://worldofplayers.ru/attachments/122943/",
                drive?13989141:13985726,drive?"4f435d2aa320b81bfd38d51697d1c2e63f45e1b950628589abb68ff196e8acb9":
                "6881d2aab98550fd26707bdbaea10c2a1504e998952e2998b32884abda61aa09",tick,cancel,plugin:true);
            string source=Cached(cache,name);
            using(var buffer=new MemoryStream()) {
                if(drive) {
                    using(var file=File.OpenRead(source)) file.CopyTo(buffer);
                } else {
                    using(var zip=ZipFile.OpenRead(source))
                    using(var stub=zip.GetEntry("zNoFriendlyFire.exe").Open()) stub.CopyTo(buffer);
                }
                // The final four bytes of this verified package store the size of the inner ZIP.
                byte[] bytes=buffer.GetBuffer();
                int end=(int)buffer.Length-4, length=BitConverter.ToInt32(bytes,end);
                using(var embedded=new MemoryStream(bytes,end-length,length,false))
                using(var payload=new ZipArchive(embedded,ZipArchiveMode.Read))
                using(var inner=payload.GetEntry(archive).Open())
                using(var data=new ZipArchive(inner,ZipArchiveMode.Read))
                using(var plugin=data.GetEntry("Data/"+p.Name).Open())
                using(var output=File.Create(Cached(cache,p.Name))) plugin.CopyTo(output);
            }
            Require(Hash(Cached(cache,p.Name))==p.Digest,"Не совпала контрольная сумма "+p.Name);
            File.Delete(source);
        }
        static void DownloadPlugin(Plugin p,bool drive,Action<int,string> progress,CancellationToken cancel) {
            bool gratt=p.Name=="zNoFriendlyFire.vdf";
            string label=(drive?"Google Drive":gratt?"World of Players":"Sefaris")+"  ·  "+p.Name;
            int size=drive?p.DriveSize:p.Size;
            progress(0,label);
            Action<long> tick=n=>progress((int)(70*n/(gratt?14000000:size)),label);
            if(gratt) FetchFriendlyFire(PluginCache,p,drive,tick,cancel);
            else Fetch(PluginCache,p.Name,drive?Drive+p.DriveId:PluginHost+p.Name+"?v=1",size,
                drive?p.DriveDigest:p.Digest,tick,cancel,plugin:true);
        }
        static void PreparePlugin(string staging,Plugin p,ref bool preferDrive,Action<int,string> progress,CancellationToken cancel) {
            cancel.ThrowIfCancellationRequested();
            string file=Path.Combine(PluginCache,p.Name);
            Require(!File.Exists(file) || (File.GetAttributes(file)&FileAttributes.ReparsePoint)==0,"Недопустимая ссылка в кеше "+p.Name);
            if(File.Exists(file) && p.Accepts(Hash(file))) {
                progress(0,"Локальный кеш  ·  "+p.Name);
            } else {
                bool sefaris=p.Name!="zNoFriendlyFire.vdf";
                bool drive=sefaris && preferDrive;
                try {
                    DownloadPlugin(p,drive,progress,cancel);
                } catch(IOException first) {
                    cancel.ThrowIfCancellationRequested();
                    try {
                        DownloadPlugin(p,!drive,progress,cancel);
                    } catch(IOException second) {
                        throw new IOException("Оба источника недоступны или вернули другую версию "+p.Name+".\n"+
                            (first.InnerException??first).Message+"\n"+(second.InnerException??second).Message+"\nПовторите попытку или снимите флажок этого плагина.",second);
                    }
                    if(sefaris) preferDrive=!drive;
                }
                cancel.ThrowIfCancellationRequested();
                string part=Cached(PluginCache,p.Name);
                if(File.Exists(file)) File.Replace(part,file,null);
                else File.Move(part,file);
            }
            cancel.ThrowIfCancellationRequested();
            File.Copy(file,Cached(staging,p.Name),true);
        }
        internal static bool ChangePlugins(string root,IEnumerable<Plugin> selected,Action<int,string> progress,CancellationToken cancel) {
            var wanted=selected.ToArray();
            var add=wanted.Where(p=>!OwnPlugin(root,p) || !File.Exists(Path.Combine(root,"Data",p.Name))).ToArray();
            var remove=Plugins.Where(p=>OwnPlugin(root,p) && !wanted.Contains(p)).ToArray();
            if(add.Length+remove.Length==0) return false;
            Validate(root,add.Length==0);
            CheckClosed(root);
            foreach(var p in add.Concat(remove)) CheckPlugin(root,p);
            string ini=Target(root,"Gothic.ini"), before=null, after=null;
            string cache=Path.Combine(root,Cache);
            if(add.Length>0) {
                Require(File.Exists(Path.Combine(root,"Data","Union.vdf")) && File.Exists(Path.Combine(root,"System","Union.patch")) &&
                    File.Exists(Path.Combine(root,"Data","KM_Plugins.mod")),"Нет штатных файлов Union. Проверьте целостность файлов «Архолоса».");
                Group vdfs=Field(ReadIni(Target(root,"SystemPack.ini")),"PLUGINS","UseVDFS");
                Require(vdfs!=null && (vdfs.Value=="1" || vdfs.Value.Equals("true",StringComparison.OrdinalIgnoreCase)),"В SystemPack.ini отключён UseVDFS.");
                if(add.Any(p=>p.Name=="zSavesBackuper.vdf")) {
                    before=ReadIni(ini);
                    after=BackupOptions(before);
                }
                Directory.CreateDirectory(cache);
                RealFolder(cache);
                Directory.CreateDirectory(PluginCache);
                RealFolder(PluginCache);
                bool preferDrive=false;
                foreach(var p in add) {
                    Require(!OtherPlugin(root,p),"Уже есть сторонняя копия "+p.Name);
                    PreparePlugin(cache,p,ref preferDrive,progress,cancel);
                }
            }
            CheckClosed(root);
            cancel.ThrowIfCancellationRequested();
            progress(80,"Применение настроек плагинов Union");
            var undo=new Stack<Action>();
            try {
                if(before!=after) {
                    string temp=Path.Combine(cache,Guid.NewGuid().ToString("N")+".ini");
                    Require(ReadIni(ini)==before,"Во время установки изменился Gothic.ini.");
                    File.WriteAllBytes(temp,ByteText.GetBytes(after));
                    File.Replace(temp,ini,null);
                    undo.Push(()=>{if(ReadIni(ini)==after) File.WriteAllBytes(ini,ByteText.GetBytes(before));});
                }
                foreach(var p in add) {
                    string dest=Path.Combine(root,"Data",p.Name), part=Cached(cache,p.Name);
                    string digest=Hash(part);
                    Require(p.Accepts(digest),"Изменился загруженный плагин "+p.Name);
                    if(!OwnPlugin(root,p)) {
                        string marker=PluginReceipt(root,p);
                        using(var f=new FileStream(marker,FileMode.CreateNew,FileAccess.Write))
                        using(var writer=new StreamWriter(f)) writer.Write(digest);
                        undo.Push(()=>File.Delete(marker));
                    } else {
                        // A missing managed file may be restored from a different verified source.
                        CheckPlugin(root,p);
                        string marker=PluginReceipt(root,p), prior=File.ReadAllText(marker);
                        if(prior!=digest) {
                            undo.Push(()=>File.WriteAllText(marker,prior));
                            File.WriteAllText(marker,digest);
                        }
                    }
                    File.Move(part,dest);
                    undo.Push(()=>File.Move(dest,part));
                }
                foreach(var p in remove) {
                    CheckPlugin(root,p);
                    string dest=Path.Combine(root,"Data",p.Name), marker=PluginReceipt(root,p);
                    if(File.Exists(dest)) File.Delete(dest);
                    File.Delete(marker);
                }
            } catch {
                foreach(var action in undo) action();
                throw;
            }
            if(add.Length>0 && !Directory.EnumerateFileSystemEntries(cache).Any()) Directory.Delete(cache);
            return true;
        }
    }
}
