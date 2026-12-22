using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using System.Threading;

namespace ArcholosRu {
    internal static partial class Installer {
        internal sealed class Plugin {
            public readonly string Name, Caption, Dll, Digest;
            public readonly int Size;
            public Plugin(string name,string dll,string caption,int size,string digest) {
                Name=name; Dll=dll; Caption=caption; Size=size; Digest=digest;
            }
        }
        internal static readonly Plugin[] Plugins={
            new Plugin("Union_QuickLoot.vdf","Union_QuickLoot.dll","QuickLoot — собрать добычу клавишей V или правой кнопкой мыши",275658,
                "211ab144842898558d5e5e630519e21aa9a86033e78d7d40a808eec97e5ea926"),
            new Plugin("Hedin_Union_Gothic_ScreenInfo.vdf","Union_Gothic_Screen_Info.dll","Hedin Screen Info — Z включает и выключает ускорение мира ×3",536726,
                "3f274a45d38e513cbed6ba554a83b0845bc6337562f6ba29f91781cc2b84899e"),
            new Plugin("Hedin_Union_XP_Bar.vdf","Union_XP_Bar.dll","Hedin XP Bar — шкала опыта внизу экрана",687071,
                "13b3384b86f026a351d6ea2eca7df8c5b5aa4b9141b389ee09631e321f3018e8"),
            new Plugin("zSavesBackuper.vdf","zSavesBackuper.dll","zSavesBackuper — 10 копий сохранений в папке Archolos-RU-Backups",209771,
                "f8fa5212d1aecedc7356ece91d13f5db683ae671e542bc5277c8ed09bc58148e")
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
                    File.ReadAllText(marker)==p.Digest,"Повреждена запись установки "+p.Name);
                Require(!File.Exists(file) || ((File.GetAttributes(file)&FileAttributes.ReparsePoint)==0 && Hash(file)==p.Digest),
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
                    File.Exists(Path.Combine(root,"Data","KM_Plugins.mod")),"Нет штатных файлов Union. Проверьте файлы «Архолоса» в Steam.");
                Group vdfs=Field(ReadIni(Target(root,"SystemPack.ini")),"PLUGINS","UseVDFS");
                Require(vdfs!=null && (vdfs.Value=="1" || vdfs.Value.Equals("true",StringComparison.OrdinalIgnoreCase)),"В SystemPack.ini отключён UseVDFS.");
                if(add.Any(p=>p.Name=="zSavesBackuper.vdf")) {
                    before=ReadIni(ini);
                    after=BackupOptions(before);
                }
                Directory.CreateDirectory(cache);
                RealFolder(cache);
                foreach(var p in add) {
                    Require(!OtherPlugin(root,p),"Уже есть сторонняя копия "+p.Name);
                    Fetch(cache,p.Name,PluginHost+p.Name+"?v=1",p.Size,p.Digest,
                        n=>progress((int)(70*n/p.Size),"Sefaris  ·  "+p.Name),cancel);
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
                    Require(Hash(part)==p.Digest,"Изменился загруженный плагин "+p.Name);
                    if(!OwnPlugin(root,p)) {
                        string marker=PluginReceipt(root,p);
                        using(var f=new FileStream(marker,FileMode.CreateNew,FileAccess.Write))
                        using(var writer=new StreamWriter(f)) writer.Write(p.Digest);
                        undo.Push(()=>File.Delete(marker));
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
