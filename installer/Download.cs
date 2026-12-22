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
        internal const string Tag="v2.0.1.27583160.3";
        const string CurrentRelease=Releases+"download/"+Tag+"/";
        const string SpeechRelease="https://github.com/kaifaty/archolos-ru-text/releases/download/v2.0.27571737/";
        const string Cache="ARU-27583160-A-download";
        const string Layout="Font-A.zip", Classic="GothicHR.zip";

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
        internal static bool CheckRelease() {
            ServicePointManager.SecurityProtocol=SecurityProtocolType.Tls12;
            var req=(HttpWebRequest)WebRequest.Create(Latest);
            req.Method="HEAD";
            req.UserAgent="Archolos-RU-Setup/"+Tag;
            req.Timeout=6000;
            req.AllowAutoRedirect=false;
            using(var response=(HttpWebResponse)req.GetResponse())
                return NewerRelease(response.Headers["Location"]);
        }
        static string Cached(string dir,string name) {
            string file=Path.Combine(dir,name+".part");
            Require(!File.Exists(file) || (File.GetAttributes(file)&FileAttributes.ReparsePoint)==0,"Недопустимая ссылка в папке загрузки.");
            return file;
        }
        static void Transfer(string url,string file,long total,Action<long> tick,CancellationToken cancel) {
            long start=File.Exists(file) ? new FileInfo(file).Length : 0;
            if(start>=total) start=0;
            ServicePointManager.SecurityProtocol=SecurityProtocolType.Tls12;
            var req=(HttpWebRequest)WebRequest.Create(url);
            req.UserAgent="Archolos-RU-Setup/"+Tag;
            req.Timeout=30000;
            req.ReadWriteTimeout=45000;
            if(url==ClassicUrl) req.Referer="https://worldofplayers.ru/resources/158/download";
            if(start>0) req.AddRange(start);
            using(cancel.Register(req.Abort))
            using(var response=(HttpWebResponse)req.GetResponse()) {
                Require(response.ResponseUri.Scheme=="https","Ожидалось защищённое соединение HTTPS.");
                if(response.StatusCode==HttpStatusCode.OK) start=0;
                else Require(response.StatusCode==HttpStatusCode.PartialContent &&
                    response.Headers["Content-Range"]=="bytes "+start+"-"+(total-1)+"/"+total,
                    "Сервер вернул неожиданный диапазон данных.");
                Require(response.ContentLength<0 || response.ContentLength==total-start,"Сервер вернул файл другой длины.");
                using(var input=response.GetResponseStream())
                using(var dest=new FileStream(file,start==0?FileMode.Create:FileMode.Append,FileAccess.Write,FileShare.None)) {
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
        internal static string Fetch(string dir,string name,string url,long total,string expected,Action<long> tick,CancellationToken cancel) {
            string file=Cached(dir,name);
            for(int attempt=0;;attempt++) {
                cancel.ThrowIfCancellationRequested();
                try {
                    if(!File.Exists(file) || new FileInfo(file).Length!=total)
                        Transfer(url,file,total,tick,cancel);
                    if(Hash(file)==expected) return file;
                    File.Delete(file);
                    throw new IOException("Не совпала контрольная сумма SHA-256.");
                } catch(Exception e) {
                    cancel.ThrowIfCancellationRequested();
                    if(attempt==2 || !(e is IOException || e is WebException))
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
                int pct=(int)(done*75/all);
                if(name==FontName) {
                    progress(pct,"Шрифт A  ·  Gothic HR 4.0");
                    string output=Cached(dir,FontName);
                    if(Hash(output)!=Assets[name]) {
                        var layout=Fetch(dir,Layout,CurrentRelease+Layout,28940,"93f7ba26ee72eb3ffb171481dff61ea4e0d15256a1ce94397c21b1ce508dc285",delegate{},cancel);
                        var classic=Fetch(dir,Classic,ClassicUrl,876394,"c28d09b96cc0a707960fe553e0bcfe692dc1be2a11f8d604b7a973a3084cafb9",delegate{},cancel);
                        if(File.Exists(output)) File.Delete(output);
                        BuildFont(layout,classic,output);
                        Require(Hash(output)==Assets[name],"Собранный шрифт отличается от варианта A.");
                        File.Delete(layout);File.Delete(classic);
                    }
                } else {
                    Action<long> tick=n=>progress((int)((done+n)*75/all),
                        "GitHub  ·  "+((done+n)/1000000)+" из "+(all/1000000)+" МБ\n"+name);
                    tick(0);
                    string release=name=="Archolos_RU_Text.mod" ? CurrentRelease : SpeechRelease;
                    Fetch(dir,name,release+name,Lengths[name],Assets[name],tick,cancel);
                }
                done+=Lengths[name];
            }
            cancel.ThrowIfCancellationRequested();
        }
    }
}
