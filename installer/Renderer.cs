using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Threading;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.RegularExpressions;

namespace ArcholosRu {
    internal static partial class Installer {
        sealed class GraphicsPack {
            internal readonly string Name,FileName,Url,Digest;
            internal readonly int Size;
            internal GraphicsPack(string name,string url,int size,string digest) {
                Name=name; Url="https://github.com/"+url; FileName=Path.GetFileName(url);
                Size=size; Digest=digest;
            }
            internal string Receipt(string root) { return Path.Combine(root,"Archolos-RU-restore-"+FileName); }
        }
        static readonly GraphicsPack Sk9=new GraphicsPack("SaiyansKing SK9",
            "SaiyansKing/GD3D11/releases/download/v17.8-rev%27SK9/GD3D11-17.8-rev.SK9.zip",
            12830352,"efad11ce6266ea57c900653fb65363b0744736781ce40019ac8b3577b0b76547");
        static readonly GraphicsPack Kirides=new GraphicsPack("Kirides 17.9.7",
            "kirides/GD3D11/releases/download/v17.9.7/GD3D11-v17.9.7.zip",
            14813177,"44ca8ea5966cf5e793525cca6385114d67016fafbf66b10e23c1f15b811f9bd0");
        static readonly GraphicsPack Nightly=new GraphicsPack("Kirides b1cf53c58 (тестовая)",
            "kirides/GD3D11/releases/download/nightly-50929433720/GD3D11-git-b1cf53c58.zip",
            62233596,"77cd09188caced26975abb998d5d1288e6f6998f35bb7e4cef7e173c4a5f6fd7");
        static readonly GraphicsPack Dxvk=new GraphicsPack("DXVK 2.7.1",
            "doitsujin/dxvk/releases/download/v2.7.1/dxvk-2.7.1.tar.gz",
            10310666,"d85ce7c79f57ecd765aaa1b9e7007cb875e6fde9f6d331df799bce73d513ce87");
        static readonly GraphicsPack[] Renderers={null,Sk9,Kirides,Nightly};
        internal const int Nightly11=3, Nightly12=4, Aces12=5;
        internal static readonly string[] RendererNames={
            "Без GD3D11","DX11 · "+Sk9.Name,"DX11 · "+Kirides.Name,
            "DX11 · "+Nightly.Name,"DX12 · Kirides (экспериментальный)",
            "DX12 · Kirides · ACES Fitted"
        };
        const string ApiIni="System/GD3D11/UserSettings.ini";
        const string ApiBackup="Archolos-RU-restore-GraphicsAPI.ini";
        const string LightBackup="Archolos-RU-restore-DX12-Light.ini";
        static readonly string[][] LightSettings={
            // Kirides b1cf53c58: ACES Fitted, with the original auto-exposure ceiling.
            new[]{"HDRToneMap","5"}, new[]{"Exposure","0.75"}, new[]{"AutoExposureMax","2.00"},
            new[]{"EnableBloom","0"}, new[]{"EnableGodRays","0"}
        };
        [DllImport("kernel32.dll",CharSet=CharSet.Unicode)]
        static extern uint GetPrivateProfileString(string section,string key,string fallback,StringBuilder value,uint size,string file);
        static string GraphicsApi(string path) {
            var value=new StringBuilder(64);
            GetPrivateProfileString("Display","GraphicsAPI","D3D11",value,64,path);
            return value.ToString().ToUpperInvariant();
        }
        internal static int CurrentRenderer(string root) {
            int pack=Array.FindLastIndex(Renderers,p=>p==null || File.Exists(p.Receipt(root)));
            if(pack!=Nightly11 || GraphicsApi(Path.Combine(root,ApiIni))!="D3D12") return pack;
            // The previous Simple preset used the same backup. Allow switching directly to ACES.
            if(!File.Exists(Path.Combine(root,LightBackup))) return Nightly12;
            var toneMap=new StringBuilder(16);
            GetPrivateProfileString("General","HDRToneMap","",toneMap,16,Path.Combine(root,ApiIni));
            return toneMap.ToString()=="5" ? Aces12 : Nightly12;
        }
        internal static bool OwnDxvk(string root) { return File.Exists(Dxvk.Receipt(root)); }
        internal static bool OwnRenderer(string root) { return CurrentRenderer(root)>0 || OwnDxvk(root); }
        internal static bool HasProxy(string root) { return File.Exists(Path.Combine(root,"System","ddraw.dll")); }

        static string GraphicsPath(string root,string relative,bool create) {
            string path=root;
            var parts=relative.Split('/');
            for(int i=0;i<parts.Length-1;i++) {
                path=Path.Combine(path,parts[i]);
                if(create) Directory.CreateDirectory(path);
                if(Directory.Exists(path)) RealFolder(path);
                else Require(!File.Exists(path),"Путь занят файлом. Проверьте "+path);
            }
            path=Path.Combine(path,parts.Last());
            Require(!Directory.Exists(path) && (!File.Exists(path) || (File.GetAttributes(path)&FileAttributes.ReparsePoint)==0),
                    "Путь занят папкой или ссылкой. Проверьте "+path);
            return path;
        }

        // Only the pinned, verified archives supply paths. Older GD3D11 archives lack the System/ prefix.
        static void ReadPack(GraphicsPack pack,string file,Action<string,Stream> entry) {
            Require((File.GetAttributes(file)&FileAttributes.ReparsePoint)==0,"Архив заменён ссылкой.");
            using(var src=File.OpenRead(file)) {
                Require(src.Length==pack.Size && Hash(src)==pack.Digest,"Повреждён архив. Проверьте "+file);
                src.Position=0;
                if(pack==Dxvk) {
                    using(var gzip=new GZipStream(src,CompressionMode.Decompress)) {
                        // Offsets and lengths inside this exact tar. Never extract x64 or unrelated wrappers.
                        DxvkFile(gzip,4495872,4890638,"d3d11.dll","7406e13d2694244499783d2e9fb1be285b6324890a348137fe5b5042c64b5913",entry);
                        DxvkFile(gzip,11236864-4495872-4890638,3194894,"dxgi.dll","53defc65dd2e53d05924a960c0891e15692ca8780ed0509a1a7efda71f4d631e",entry);
                    }
                } else using(var zip=new ZipArchive(src,ZipArchiveMode.Read)) {
                    foreach(var e in zip.Entries.Where(x=>x.Name!="")) {
                        string path=pack==Nightly ? e.FullName : "System/"+e.FullName;
                        Require(path.StartsWith("System/",StringComparison.Ordinal) || path=="Data/GD3D11_Snow.vdf","Неизвестный путь GD3D11.");
                        using(var stream=e.Open()) entry(path,stream);
                    }
                }
            }
        }
        static void DxvkFile(Stream stream,int skip,int length,string name,string expected,Action<string,Stream> entry) {
            using(var reader=new BinaryReader(stream,System.Text.Encoding.UTF8,true)) {
                if(reader.ReadBytes(skip).Length!=skip) throw new EndOfStreamException();
                using(var data=new MemoryStream(reader.ReadBytes(length))) {
                    Require(data.Length==length && Hash(data)==expected,"Ошибка распаковки DXVK. Проверьте "+name);
                    data.Position=0;
                    entry("System/"+name,data);
                }
            }
        }

        // Keep the original bytes, including any non-ASCII comments and unrelated settings.
        static string SetSetting(string text,string section,string name,string value) {
            var key=Field(text,section,name);
            if(key!=null) {
                if(value!=null) return text.Remove(key.Index,key.Length).Insert(key.Index,value);
                int start=text.LastIndexOf('\n',key.Index-1)+1, end=text.IndexOf('\n',key.Index);
                return text.Remove(start,(end<0 ? text.Length : end+1)-start);
            }
            if(value==null) return text;
            string nl=text.Contains("\n") && !text.Contains("\r\n") ? "\n" : "\r\n";
            var header=Regex.Match(text,@"(?im)^[ \t]*\["+section+@"\][^\r\n]*(?:\r?\n|$)");
            string line=name+"="+value+nl;
            if(!header.Success) return "["+section+"]"+nl+line+text;
            return text.Insert(header.Index+header.Length,(header.Value.EndsWith("\n") ? "" : nl)+line);
        }
        static string SetApi(string text,string api) {
            return SetSetting(text,"Display","GraphicsAPI",api);
        }
        static string Lighting(string text,string original=null) {
            foreach(var setting in LightSettings) {
                var old=original==null ? null : Field(original,"General",setting[0]);
                text=SetSetting(text,"General",setting[0],original==null ? setting[1] : old==null ? null : old.Value);
            }
            return text;
        }
        static void StageApi(string root,string stage,bool hadNightly,int choice,int preset,
                             Dictionary<string,string> before,Dictionary<string,string> after) {
            bool installing=choice>=Nightly11;
            if(!hadNightly && !installing && preset==0) return;
            if(preset!=0) StageWorld(root,stage,preset,before,after);
            string file=GraphicsPath(root,ApiIni,false), backup=GraphicsPath(root,ApiBackup,false);
            bool exists=File.Exists(file);
            string raw=exists ? ReadIni(file) : "";
            string light=GraphicsPath(root,LightBackup,false);
            string next=preset<0 ? StagePreset(root,stage,raw,preset,false,before,after) : raw;
            if(File.Exists(light)) {
                Require(hadNightly,"Сохраните прежнюю копию настроек вне игры: "+light);
                before.Add(LightBackup,Hash(light));
                string saved=ReadIni(light);
                // Keep unrelated edits made in F11 while this profile was active.
                if(exists) next=raw==Lighting(saved) ? saved : Lighting(raw,saved);
            }
            if(installing) {
                if(!hadNightly || !File.Exists(backup)) {
                    Require(!File.Exists(backup),"Сохраните прежнюю копию настроек вне игры: "+backup);
                    string original=Path.Combine(stage,"original.ini");
                    File.WriteAllBytes(original,ByteText.GetBytes(next));
                    after.Add(ApiBackup,original);
                }
                next=SetApi(next,choice==Nightly11 ? "D3D11" : "D3D12");
                if(choice==Aces12) {
                    string saved=Path.Combine(stage,"light.ini");
                    File.WriteAllBytes(saved,ByteText.GetBytes(next));
                    after.Add(LightBackup,saved);
                    next=Lighting(next);
                }
            } else if(File.Exists(backup)) {
                before.Add(ApiBackup,Hash(backup));
                string original=ReadIni(backup);
                var key=Field(next,"Display","GraphicsAPI");
                if(key!=null && (key.Value=="D3D11" || key.Value=="D3D12")) {
                    var previous=Field(original,"Display","GraphicsAPI");
                    next=next==SetApi(original,key.Value) ? original : SetApi(next,previous==null ? null : previous.Value);
                }
            }
            if(preset>0) next=StagePreset(root,stage,next,preset,false,before,after);
            if(next==raw) return;
            if(exists) before.Add(ApiIni,Hash(new MemoryStream(ByteText.GetBytes(raw))));
            if(next.Length==0) return;
            string prepared=Path.Combine(stage,"settings.ini");
            File.WriteAllBytes(prepared,ByteText.GetBytes(next));
            if(installing) Require(GraphicsApi(prepared)==(choice==Nightly11 ? "D3D11" : "D3D12"),
                "Не удалось задать GraphicsAPI. Проверьте "+file);
            after.Add(ApiIni,prepared);
        }

        internal const string ExternalZip="Archolos-RU-restore-External.zip";
        const string ExternalHash=ExternalZip+".sha256";
        internal static bool HasExternalBackup(string root) {
            return File.Exists(Path.Combine(root,ExternalZip)) || File.Exists(Path.Combine(root,ExternalHash));
        }

        // Only names from a verified renderer pack may be restored. Keep originals
        // for overlapping paths across switches, and return the rest immediately.
        static void StageExternal(string root,string stage,HashSet<string> outgoing,
                                  Dictionary<string,string> originals,Dictionary<string,string> before,
                                  Dictionary<string,string> after,CancellationToken cancel) {
            string file=GraphicsPath(root,ExternalZip,false), stamp=GraphicsPath(root,ExternalHash,false);
            const string proxy="System/ddraw.dll";
            if(HasExternalBackup(root)) {
                string problem="Проверьте резервную копию прежней графики: "+file;
                Require(outgoing.Contains(proxy) && File.Exists(file) && File.Exists(stamp),problem);
                before.Add(ExternalHash,Hash(stamp));
                string digest=File.ReadAllText(stamp);
                before.Add(ExternalZip,digest);
                using(var src=File.OpenRead(file)) {
                    Require(Hash(src)==digest,problem);
                    src.Position=0;
                    using(var zip=new ZipArchive(src,ZipArchiveMode.Read)) {
                        bool found=false;
                        int index=0;
                        foreach(var e in zip.Entries) {
                            cancel.ThrowIfCancellationRequested();
                            string name=e.FullName;
                            Require(outgoing.Remove(name),problem);
                            if(String.Equals(name,proxy,StringComparison.OrdinalIgnoreCase)) found=true;
                            string dest=Path.Combine(stage,index+++".original");
                            e.ExtractToFile(dest);
                            if(after.ContainsKey(name)) originals.Add(name,dest);
                            else after.Add(name,dest);
                        }
                        Require(found,problem);
                    }
                }
            }
            if(originals.Count==0) return;
            Require(originals.ContainsKey(proxy),"Нет исходного ddraw.dll в резервной копии.");
            string saved=Path.Combine(stage,"external.zip");
            using(var zip=ZipFile.Open(saved,ZipArchiveMode.Create)) {
                foreach(var pair in originals) {
                    cancel.ThrowIfCancellationRequested();
                    zip.CreateEntryFromFile(pair.Value,pair.Key,CompressionLevel.NoCompression);
                }
            }
            string checksum=Path.Combine(stage,"external.sha256");
            File.WriteAllText(checksum,Hash(saved));
            after.Add(ExternalZip,saved);
            after.Add(ExternalHash,checksum);
        }

        static void RemoveRenderer(string root,Action<int,string> progress) {
            ChangeRenderer(root,0,false,progress,CancellationToken.None);
        }
        internal static bool ChangeRenderer(string root,int choice,bool dxvk,Action<int,string> progress,CancellationToken cancel,bool replaceExternal=false,int preset=0) {
            bool dx11=choice>=1 && choice<=Nightly11;
            Require(preset>=-1 && preset<=4 && (dx11 || preset==0),"Выберите профиль DX11.");
            bool hasPreset=HasPreset(root);
            Require(hasPreset==File.Exists(Path.Combine(root,WorldBackup)),
                    "Для профиля DX11 нужны обе резервные копии настроек. Проверьте файлы Archolos-RU-restore-DX11*.ini.");
            if(!dx11 && hasPreset) preset=-1;
            Require(preset!=-1 || hasPreset,"В этой папке нет резервной копии профиля DX11.");
            Require(choice>=0 && choice<RendererNames.Length && (!dxvk || (choice==1 || choice==2)),"Сначала выберите GD3D11.");
            Validate(root,choice==0);
            CheckClosed(root);
            var active=Renderers.Skip(1).Where(p=>File.Exists(p.Receipt(root))).ToList();
            Require(active.Count<=1,"Найдено несколько резервных архивов GD3D11. Проверьте папку игры.");
            bool external=active.Count==0 && HasProxy(root);
            if(external && choice!=0 && !replaceExternal) return false;
            bool saved=HasExternalBackup(root);
            Require(!saved || active.Count==1,"Найдена прежняя резервная копия графики. Проверьте "+ExternalZip);
            if(OwnDxvk(root)) active.Add(Dxvk);
            var target=new List<GraphicsPack>();
            int packIndex=choice>=Nightly11 ? Nightly11 : choice;
            if(choice>0) target.Add(Renderers[packIndex]);
            if(dxvk) target.Add(Dxvk);
            var add=target.Except(active).ToList();
            var remove=active.Except(target).ToList();
            if(preset==0 && add.Count==0 && remove.Count==0 && choice==CurrentRenderer(root)) return false;
            if(choice>0 && active.Contains(Renderers[packIndex]))
                Require(HasProxy(root),"Файлы GD3D11 неполны. Выберите «Без GD3D11», затем установите заново.");
            string cache=Path.Combine(root,Cache);
            Directory.CreateDirectory(cache);
            RealFolder(cache);
            long total=add.Sum(p=>p.Size),done=0;
            if(add.Count>0) Require(new DriveInfo(Path.GetPathRoot(root)).AvailableFreeSpace>total*4+10*1024*1024,
                "Недостаточно места для рендерера и временных файлов.");
            foreach(var pack in add) {
                string label="Загрузка "+pack.Name+" с GitHub";
                Fetch(cache,pack.FileName,pack.Url,pack.Size,pack.Digest,
                    n=>progress((int)(65*(done+n)/total),label),cancel);
                done+=pack.Size;
            }

            var before=new Dictionary<string,string>(StringComparer.OrdinalIgnoreCase);
            var after=new Dictionary<string,string>(StringComparer.OrdinalIgnoreCase);
            var outgoing=new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            var originals=new Dictionary<string,string>(StringComparer.OrdinalIgnoreCase);
            foreach(var pack in remove) {
                progress(66,"Проверка "+pack.Name);
                ReadPack(pack,pack.Receipt(root),(name,input)=>{
                    cancel.ThrowIfCancellationRequested();
                    string path=GraphicsPath(root,name,false);
                    if(pack!=Dxvk) outgoing.Add(name);
                    if(!File.Exists(path)) return;
                    string expected=Hash(input);
                    Require(Hash(path)==expected,"Файл изменён. Перед заменой переместите его из игры.\n"+path);
                    before.Add(name,expected);
                });
                before.Add(Path.GetFileName(pack.Receipt(root)),pack.Digest);
            }
            string stage=Path.Combine(cache,Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(stage);
            bool retain=false;
            try {
                foreach(var pack in add) {
                    progress(70,"Подготовка "+pack.Name);
                    string file=Cached(cache,pack.FileName);
                    ReadPack(pack,file,(name,input)=>{
                        cancel.ThrowIfCancellationRequested();
                        string path=GraphicsPath(root,name,false);
                        if(File.Exists(path) && !before.ContainsKey(name)) {
                            Require(pack!=Dxvk && replaceExternal && (external || saved),
                                "Сторонний файл не будет заменён.\n"+path);
                            originals.Add(name,path);
                            before.Add(name,Hash(path));
                        }
                        string dest=Path.Combine(stage,after.Count+".new");
                        using(var output=new FileStream(dest,FileMode.CreateNew,FileAccess.Write)) input.CopyTo(output);
                        after.Add(name,dest);
                    });
                    after.Add(Path.GetFileName(pack.Receipt(root)),file);
                }
                if((saved && outgoing.Count!=0) || (external && choice>0))
                    StageExternal(root,stage,outgoing,originals,before,after,cancel);
                StageApi(root,stage,active.Contains(Nightly),choice,preset,before,after);
                CheckClosed(root);
                cancel.ThrowIfCancellationRequested();
                progress(75,"Применение настроек графики");
                var undo=new Stack<Action>();
                try {
                    int count=0;
                    foreach(var pair in before.OrderByDescending(x=>x.Key=="System/ddraw.dll")) {
                        string path=GraphicsPath(root,pair.Key,false),old=Path.Combine(stage,count+++".old");
                        Require(Hash(path)==pair.Value,"Во время замены изменился "+path);
                        File.Move(path,old);
                        undo.Push(()=>File.Move(old,path));
                    }
                    foreach(var pair in after.OrderBy(x=>x.Key=="System/ddraw.dll")) {
                        string path=GraphicsPath(root,pair.Key,true),src=pair.Value;
                        File.Move(src,path);
                        undo.Push(()=>File.Move(path,src));
                        if(++count%50==0) progress(75+count*24/(before.Count+after.Count),"Установка GD3D11");
                    }
                    progress(100,"Настройки графики применены");
                } catch {
                    retain=true;
                    while(undo.Count>0) undo.Pop()();
                    retain=false;
                    throw;
                }
            } finally {
                if(!retain) Directory.Delete(stage,true);
                if(!Directory.EnumerateFileSystemEntries(cache).Any()) Directory.Delete(cache);
            }
            return true;
        }
    }
}
