using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Threading;

namespace ArcholosRu {
    internal static partial class Installer {
        const string RendererZip="GD3D11-17.8-rev.SK9.zip";
        const string RendererUrl="https://github.com/SaiyansKing/GD3D11/releases/download/v17.8-rev%27SK9/"+RendererZip;
        const string RendererHash="efad11ce6266ea57c900653fb65363b0744736781ce40019ac8b3577b0b76547";
        const int RendererSize=12830352;
        const string Proxy="ddraw.dll";

        // The archive doubles as a pinned, offline list of paths and file contents for rollback.
        static string RendererReceipt(string root) { return Path.Combine(root,"Archolos-RU-restore-"+RendererZip); }
        internal static bool OwnRenderer(string root) { return File.Exists(RendererReceipt(root)); }
        internal static bool HasProxy(string root) { return File.Exists(Path.Combine(root,"System",Proxy)); }

        static string RendererTarget(string root,ZipArchiveEntry entry,bool create) {
            // Only called on entries from the exact SK9 archive, verified on the same open stream.
            string path=Path.Combine(root,"System");
            RealFolder(path);
            var parts=entry.FullName.Split('/');
            for(int i=0;i<parts.Length-1;i++) {
                path=Path.Combine(path,parts[i]);
                if(create) Directory.CreateDirectory(path);
                if(Directory.Exists(path)) RealFolder(path);
                else Require(!File.Exists(path),"Путь DX11 занят файлом. Проверьте "+path);
            }
            path=Path.Combine(path,entry.Name);
            Require(!Directory.Exists(path) && (!File.Exists(path) || (File.GetAttributes(path)&FileAttributes.ReparsePoint)==0),
                    "Путь DX11 занят папкой или ссылкой. Проверьте "+path);
            return path;
        }

        static ZipArchive OpenRenderer(string path) {
            Require((File.GetAttributes(path)&FileAttributes.ReparsePoint)==0,"Архив DX11 заменён ссылкой.");
            var file=File.OpenRead(path);
            try {
                Require(file.Length==RendererSize && Hash(file)==RendererHash,"Повреждён архив DX11. Проверьте "+path);
                file.Position=0;
                return new ZipArchive(file,ZipArchiveMode.Read);
            } catch {file.Dispose(); throw;}
        }

        internal static bool InstallRenderer(string root,Action<int,string> progress,CancellationToken cancel) {
            Validate(root,false);
            CheckClosed(root);
            if(OwnRenderer(root) || HasProxy(root)) return false;
            string cache=Path.Combine(root,Cache);
            Directory.CreateDirectory(cache);
            RealFolder(cache);
            Require(new DriveInfo(Path.GetPathRoot(root)).AvailableFreeSpace>60L*1024*1024,
                    "Для установки DX11 освободите 60 МБ на диске игры.");
            Fetch(cache,RendererZip,RendererUrl,RendererSize,RendererHash,
                n=>progress((int)(70*n/RendererSize),"Загрузка GD3D11 SK9 с GitHub  ·  "+n/1000000+" из 12,8 МБ"),cancel);
            cancel.ThrowIfCancellationRequested();
            string zip=Cached(cache,RendererZip), receipt=RendererReceipt(root);
            string temp=Path.Combine(cache,Guid.NewGuid().ToString("N")+".tmp");
            using(var archive=OpenRenderer(zip)) {
                // Do not claim existing files, even when their contents match.
                foreach(var e in archive.Entries.Where(e=>e.Name!="")) {
                    string path=RendererTarget(root,e,false);
                    Require(!File.Exists(path),"Файл уже существует. DX11 не будет перезаписан.\n"+path);
                }
            }
            CheckClosed(root);
            cancel.ThrowIfCancellationRequested();
            // Keep the receipt before the first write, so an interrupted install can be undone offline.
            File.Move(zip,receipt);
            try {
                using(var archive=OpenRenderer(receipt)) {
                    int done=0;
                    foreach(var e in archive.Entries.Where(e=>e.Name!="").OrderBy(e=>e.FullName==Proxy)) {
                        if(done%50==0) progress(75+done*24/archive.Entries.Count,"Установка GD3D11 SK9");
                        string dest=RendererTarget(root,e,true);
                        e.ExtractToFile(temp);
                        File.Move(temp,dest);
                        done++;
                    }
                }
            } catch {
                RemoveRenderer(root,delegate {},zip);
                throw;
            } finally {File.Delete(temp);}
            if(!Directory.EnumerateFileSystemEntries(cache).Any()) Directory.Delete(cache);
            return true;
        }

        static void RemoveRenderer(string root,Action<int,string> progress,string retry=null) {
            string receipt=RendererReceipt(root);
            var remove=new List<KeyValuePair<string,string>>();
            using(var archive=OpenRenderer(receipt)) {
                progress(0,"Проверка файлов GD3D11 SK9");
                foreach(var entry in archive.Entries.Where(e=>e.Name!="").OrderByDescending(e=>e.FullName==Proxy)) {
                    string path=RendererTarget(root,entry,false);
                    if(!File.Exists(path)) continue;
                    string expected;
                    using(var src=entry.Open()) expected=Hash(src);
                    Require(expected==Hash(path),"Файл DX11 изменён. Перед откатом переместите его из игры.\n"+path);
                    remove.Add(new KeyValuePair<string,string>(entry.FullName,expected));
                }
                CheckClosed(root);
                progress(5,"Откат GD3D11 SK9");
                foreach(var item in remove) {
                    var path=RendererTarget(root,archive.GetEntry(item.Key),false);
                    Require(Hash(path)==item.Value,"Во время отката изменился "+path);
                    File.Delete(path);
                }
            }
            if(retry==null) File.Delete(receipt);
            else File.Move(receipt,retry);
        }
    }
}
