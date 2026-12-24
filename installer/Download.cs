using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Net;
using System.Threading;

namespace ArcholosRu {
    internal static partial class Installer {
        const string Releases="https://github.com/kaifaty/archolos-ru-text/releases/";
        internal const string Latest=Releases+"latest";
        internal const string Tag="v2.0.1.27583160.26";
        const string TextRelease=Releases+"download/"+Tag+"/";
        const string FontRelease=Releases+"download/v2.0.1.27583160.4/";
        const string SpeechRelease="https://github.com/kaifaty/archolos-ru-text/releases/download/v2.0.27571737/";
        const string Cache="ARU-27583160-A-download";

        internal static bool NewerRelease(string location) {
            const string prefix=Releases+"tag/v";
            Require(location!=null && location.StartsWith(prefix,StringComparison.Ordinal),"Неизвестный адрес выпуска GitHub.");
            var parts=location.Substring(prefix.Length).Split('.');
            var current=Tag.Substring(1).Split('.');
            Require((parts.Length==4 || parts.Length==5) && parts.All(p=>p.Length>0 && p.Length<=9 && p.All(c=>c>='0' && c<='9')),
                    "Неизвестный номер выпуска GitHub.");
            for (int i=0;i<parts.Length;i++) {
                int n=Int32.Parse(parts[i]), old=Int32.Parse(current[i]);
                if(n!=old) return n>old;
            }
            return false;
        }
        static string Cached(string dir,string name) {
            string file=Path.Combine(dir,name+".part");
            Require(!File.Exists(file) || (File.GetAttributes(file)&FileAttributes.ReparsePoint)==0,"Недопустимая ссылка в папке загрузки.");
            return file;
        }
        // A stalled HTTPS proxy can outlive HttpWebRequest.Timeout during CONNECT.
        static WebResponse PluginResponse(HttpWebRequest req) {
            var pending=req.BeginGetResponse(null,null);
            using(var ready=pending.AsyncWaitHandle) {
                if(!ready.WaitOne(req.Timeout)) req.Abort();
                return req.EndGetResponse(pending);
            }
        }
        static void Transfer(string url,string file,long total,Action<long> tick,CancellationToken cancel,bool newFile=false,bool plugin=false) {
            long start=!newFile && !plugin && File.Exists(file) ? new FileInfo(file).Length : 0;
            if(start>=total) start=0;
            ServicePointManager.SecurityProtocol=SecurityProtocolType.Tls12;
            var req=(HttpWebRequest)WebRequest.Create(url);
            req.UserAgent="Archolos-RU-Setup/"+Tag;
            req.Timeout=plugin?6000:30000;
            req.ReadWriteTimeout=plugin?8000:45000;
            if(start>0) req.AddRange(start);
            using(cancel.Register(req.Abort))
            using(var response=(HttpWebResponse)(plugin?PluginResponse(req):req.GetResponse())) {
                Require(response.ResponseUri.Scheme=="https","Ожидалось защищённое соединение HTTPS.");
                if(response.StatusCode==HttpStatusCode.OK) start=0;
                else Require(response.StatusCode==HttpStatusCode.PartialContent &&
                    response.Headers["Content-Range"]=="bytes "+start+"-"+(total-1)+"/"+total,
                    "Сервер вернул неожиданный диапазон данных.");
                Require(response.ContentLength<0 || response.ContentLength==total-start,"Сервер вернул файл другой длины.");
                using(var input=response.GetResponseStream())
                using(var dest=new FileStream(file,newFile?FileMode.CreateNew:start==0?FileMode.Create:FileMode.Append,FileAccess.Write,FileShare.None)) {
                    byte[] buf=new byte[128*1024];
                    long pos=start;
                    var timer=Stopwatch.StartNew();
                    while(pos<total) {
                        cancel.ThrowIfCancellationRequested();
                        int n=input.Read(buf,0,(int)Math.Min(total-pos,buf.Length));
                        if(n==0) throw new EndOfStreamException("Ответ сервера прервался.");
                        dest.Write(buf,0,n); pos+=n;
                        if(timer.ElapsedMilliseconds>=200) {tick(pos);timer.Restart();}
                    }
                    dest.Flush(true);
                    tick(total);
                }
            }
        }
        static void Fetch(string dir,string name,string url,long total,string expected,Action<long> tick,CancellationToken cancel,bool plugin=false) {
            string file=Cached(dir,name);
            for(int attempt=0;;attempt++) {
                cancel.ThrowIfCancellationRequested();
                try {
                    if(plugin || !File.Exists(file) || new FileInfo(file).Length!=total)
                        Transfer(url,file,total,tick,cancel,plugin:plugin);
                    if(Hash(file)==expected) return;
                    File.Delete(file);
                    throw new IOException("Не совпала контрольная сумма SHA-256.");
                } catch(Exception e) {
                    cancel.ThrowIfCancellationRequested();
                    if(plugin || attempt==2 || !(e is IOException || e is WebException))
                        throw new IOException("Не удалось получить "+name+" с "+new Uri(url).Host+". "+e.Message+
                            "\nПроверьте соединение и повторите установку. Загруженные части сохранены.",e);
                    if(cancel.WaitHandle.WaitOne(1200*(attempt+1))) cancel.ThrowIfCancellationRequested();
                }
            }
        }
        static void Download(string root,string[] names,Action<int,string> progress,CancellationToken cancel) {
            string dir=Path.Combine(root,Cache);
            Directory.CreateDirectory(dir);
            RealFolder(dir);
            string[] pending=names.OrderBy(n=>Lengths[n]).ToArray();
            long all=pending.Sum(n=>Lengths[n]),done=0;
            long needed=all;
            foreach(string item in pending) {
                var f=new FileInfo(Cached(dir,item));
                if(f.Exists && f.Length<=Lengths[item]) needed-=f.Length;
            }
            Require(new DriveInfo(Path.GetPathRoot(root)).AvailableFreeSpace>needed+8*1024*1024,
                    "Для полной установки освободите до 2,56 ГБ на диске игры.");
            foreach(string name in pending) {
                cancel.ThrowIfCancellationRequested();
                Action<long> tick=n=>progress((int)((done+n)*75/all),
                    "GitHub  ·  "+((done+n)/1000000)+" из "+(all/1000000)+" МБ\n"+name);
                tick(0);
                string release=name==TextArchive || name==SyntheticSpeech ? TextRelease : name==FontName ? FontRelease : SpeechRelease;
                Fetch(dir,name,release+name,Lengths[name],Assets[name],tick,cancel);
                done+=Lengths[name];
            }
            cancel.ThrowIfCancellationRequested();
        }
    }
}
