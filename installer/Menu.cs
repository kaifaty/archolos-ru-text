using System;
using System.IO;
using System.Linq;
using System.Threading;
using System.Text;
using System.Collections.Generic;

namespace ArcholosRu {
    internal static partial class Installer {
        internal const string WideMenu="ce163915c95c23cb530189a4e477f09bd7d1b18e3937529238934e5c8889f5fd";
        const string PreviewMenu="66640ddd2c804c7b68733521625f26074b16581fae8d534af9859e966a6a99dd";

        // Absolute offsets in the pinned Russian VDF. MENU.DAT is its final member.
        // Each pair locates the POSX immediate for a label and its control.
        static readonly int[,] MenuRows={
            // Game, pages 1 and 2
            {48587353,48587487,4000},{48587646,48587780,4000},{48587939,48588073,4000},
            {48588232,48588366,4000},{48588525,48588659,4000},{48588818,48588952,4000},
            {48589644,48589778,4500},{48589937,48590071,4000},{48590230,48590364,4000},
            {48590523,48590657,4500},{48590816,48590950,4500},{48591109,48591243,4500},
            {48591402,48591536,4000},
            // Graphics
            {48592152,48592264,3000},{48592457,48592569,3000},{48592750,48592884,3000},
            {48593049,48593183,8000},{48593348,48593482,5000},{48593641,48593775,3000},
            {48593934,48594068,5000},{48594227,48594361,5000}
        };
        static void SetMenuLayout(string file,bool wide) {
            Require(Hash(file)==(wide ? Assets[TextArchive] : WideMenu),"Неизвестная версия русского меню.");
            const int start=48391012;
            using(var stream=File.Open(file,FileMode.Open,FileAccess.ReadWrite,FileShare.None))
            using(var writer=new BinaryWriter(stream)) {
                using(var reader=new BinaryReader(stream,Encoding.ASCII,true)) {
                    // Undo text edits first so the bytecode uses the original offsets.
                    if(!wide) MenuLabels(stream,reader,writer,start,false);
                    Action<int,int,int> set=(offset,original,adjusted)=>{
                        stream.Position=offset;
                        writer.Write(wide ? adjusted : original);
                    };
                    for(int i=0;i<MenuRows.GetLength(0);i++) {
                        set(MenuRows[i,0],1000,650);
                        set(MenuRows[i,0]+34,MenuRows[i,2],4700);
                        set(MenuRows[i,1],i<13 ? 5500 : 5000,5600);
                    }
                    set(48467349,600,580); // MENU_OPT_DY
                    set(48467406,2200,2060); // MENU_OPT_START_Y
                    // Override only MENUITEM_OPT_BACK, preserving other menus' shared MENU_BACK_Y.
                    stream.Position=48586930;
                    writer.Write((byte)(wide ? 64 : 65)); // PUSHINT or PUSHVAR
                    set(48586931,99,6700);
                    // MENUITEM_GRA_BACK uses a separate reference. 243/8192 of the 675 px panel at 1080p.
                    stream.Position=48594518;
                    writer.Write((byte)(wide ? 64 : 65));
                    set(48594519,99,6857);
                    if(wide) MenuLabels(stream,reader,writer,start,true);
                    stream.Position=284; writer.Write((int)stream.Length-1016);
                    stream.Position=1004; writer.Write((int)stream.Length-start);
                }
            }
            Require(Hash(file)==(wide ? WideMenu : Assets[TextArchive]),"Не удалось проверить разметку меню.");
        }
        static void MenuLabels(Stream stream,BinaryReader reader,BinaryWriter writer,int start,bool wide) {
            stream.Position=start;
            var bytes=new List<byte>(reader.ReadBytes((int)stream.Length-start));
            var enc=Encoding.GetEncoding(1251);
            // Keep each LF terminator. Bytecode addresses are relative to the code section.
            Action<int,string,string> change=(offset,original,shorter)=>{
                bytes.RemoveRange(offset-start,wide ? original.Length : shorter.Length);
                bytes.InsertRange(offset-start,enc.GetBytes(wide ? shorter : original));
            };
            var labels=new Action[]{
                ()=>change(48437652,"Непрочитанные документы","Новые документы"),
                ()=>change(48439359,"Дальность обзора","Дальность"),
                ()=>change(48439542,"Исчезновение объектов","Объекты вдали"),
                ()=>change(48439748,"Изменение дальности обзора","Автоподстройка")
            };
            if(wide) Array.Reverse(labels);
            foreach(var edit in labels) edit();
            stream.Position=start;
            writer.Write(bytes.ToArray());
            stream.SetLength(stream.Position);
        }

        internal static void ChangeMenu(string root,bool wide,Action<int,string> progress) {
            Validate(root,false);
            CheckClosed(root);
            string backup=Backup(root), file=Target(root,TextArchive);
            var previous=ReadPlan(backup);
            var row=previous.SingleOrDefault(a=>a[0]==TextArchive);
            string before=wide ? Assets[TextArchive] : WideMenu, after=wide ? WideMenu : Assets[TextArchive];
            Require(row!=null && row[2]==before && Hash(file)==before,
                    "Архив русского текста изменён или отключён. Проверьте установку.");
            Require(!File.Exists(Disabled(backup,TextArchive)) && !File.Exists(Path.Combine(backup,TextArchive+".new")) &&
                    (row[1]=="-" || Hash(Path.Combine(backup,TextArchive+".old"))==row[1]),
                    "Проверьте резервную копию русского текста.");
            string staging=Path.Combine(root,"ARU-"+Guid.NewGuid().ToString("N").Substring(0,12));
            Directory.CreateDirectory(staging);
            bool applied=false;
            try {
                string temp=Path.Combine(staging,TextArchive+".new");
                File.Copy(file,temp);
                SetMenuLayout(temp,wide);
                CheckClosed(root);
                Apply(root,staging,backup,new List<string[]>{AssetRow(TextArchive,before,after,!wide)},previous,
                      new Dictionary<string,string>(),progress,CancellationToken.None);
                applied=true;
            } finally {
                if(applied || !File.Exists(Path.Combine(staging,TextArchive+".old"))) Clean(staging);
            }
        }

        internal static bool? MenuLayout(string root) {
            if(!Installed(root)) return null;
            foreach(var row in ReadPlan(Backup(root)))
                if(row[0]==TextArchive && (row[2]==WideMenu || row[2]==Assets[TextArchive]))
                    return row[2]==WideMenu;
            return null;
        }
    }
}
