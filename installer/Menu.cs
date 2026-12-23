using System;
using System.IO;
using System.Linq;
using System.Threading;
using System.Text;
using System.Collections.Generic;

namespace ArcholosRu {
    internal static partial class Installer {
        internal const string WideMenu="bf2a18d916835e6f7e72be6181570fda2d6399120c11e04d59bde210bf2e5b54";
        const string PreviousMenu="ce163915c95c23cb530189a4e477f09bd7d1b18e3937529238934e5c8889f5fd";
        const string PreviewMenu="66640ddd2c804c7b68733521625f26074b16581fae8d534af9859e966a6a99dd";

        // Union reads this companion file at startup. Only touch the two display-name
        // tables of the verified G2A executable. No key codes or INI bindings change.
        const string KeyPatch="ArcholosKeys.patch";
        const string KeyEngine="0655b4811e008a353ce372fde463ef00b6101f3e89be850e2f14980140447c7f";
        static byte[] KeyLabels() {
            var lines=new StringBuilder("#engine [G2A]\r\n    #patch [Archolos RU key labels]\r\n");
            var encoding=Encoding.GetEncoding(1251);
            Action<int,string> label=(offset,text)=>{
                var bytes=encoding.GetBytes(text+"\0");
                lines.AppendFormat("        HEX @0x{0:X8} = '{1}'\r\n",0x00899B48+offset,BitConverter.ToString(bytes).Replace('-',' '));
            };
            // US keyboard
            label(0,"Запятая"); // COMMA
            label(8,"|"); // PIPE
            label(16,"\\"); // BACKSLASH
            label(28,"'"); // APOSTROPHE
            label(40,";"); // SEMICOLON
            label(52,"]"); // RIGHT BRACKET
            label(68,"["); // LEFT BRACKET
            label(84,"="); // EQUALS
            label(92,"`"); // GRAVE ACCENT
            label(108,"Пр. Ctrl"); // RIGHT CTRL
            label(120,"Меню"); // CONTEXT
            label(128,"Пр. Win"); // RIGHT OS KEY
            label(144,"Пр. Alt"); // RIGHT ALT
            label(156,"Пробел"); // SPACE
            label(164,"Лев. Alt"); // LEFT ALT
            label(176,"Лев. Win"); // LEFT OS KEY
            label(188,"Лев. Ctrl"); // LEFT CTRL
            label(200,"Пр. Shift"); // RIGHT SHIFT
            label(212,"Лев. Shift"); // LEFT SHIFT
            label(268,"Вправо"); // CURSOR RIGHT
            label(284,"Вниз"); // CURSOR DOWN
            label(296,"Влево"); // CURSOR LEFT
            label(308,"Вверх"); // CURSOR UP
            label(320,"PgDn"); // PAGE DOWN
            label(336,"Del"); // DELETE
            label(344,"PgUp"); // PAGE UP
            label(360,"Ins"); // INSERT
            // German layout and joystick
            label(388,"POV вниз"); // POV-UNTEN
            label(400,"POV вверх"); // POV-OBEN
            label(412,"POV вправо"); // POV-RECHTS
            label(424,"POV влево"); // POV-LINKS
            label(436,"Руль вправо"); // RUDER RECHTS
            label(452,"Руль влево"); // RUDER LINKS
            label(464,"Тяга меньше"); // SCHUBREGLER AB
            label(480,"Тяга больше"); // SCHUBREGLER AUF
            label(496,"Джой вниз"); // JOY-UNTEN
            label(508,"Джой вверх"); // JOY-OBEN
            label(520,"Джой вправо"); // JOY-RECHTS
            label(532,"Джой влево"); // JOY-LINKS
            label(544,"-"); // MINUS
            label(552,"Точка"); // PUNKT
            label(560,"Запятая"); // KOMMA
            label(596,"<"); // KLEINER-ALS
            label(608,"#"); // RAUTE
            label(648,"+"); // PLUS
            label(696,"Акцент"); // AKZENT
            label(740,"Тильда"); // ZIRKUMFLEX
            label(752,"Пр. Ctrl"); // STRG RECHTS
            label(764,"Меню"); // KONTEXT
            label(772,"Пр. Win"); // OS-LOGO RECHTS
            label(788,"Пр. Alt"); // ALT GR
            label(796,"Пробел"); // LEERTASTE
            label(812,"Лев. Win"); // OS-LOGO LINKS
            label(828,"Лев. Ctrl"); // STRG LINKS
            label(840,"Пр. Shift"); // UMSCHALT RECHTS
            label(856,"Лев. Shift"); // UMSCHALT LINKS
            label(872,"Caps Lock"); // FESTSTELL
            label(892,"Tab"); // TABULATOR
            label(904,"Bksp"); // RÜCK
            label(992,"Num Del"); // NUM ENTF
            label(1040,"Num Lock"); // NUM-FESTSTELL
            label(1056,"Вправо"); // NACH-RECHTS
            label(1068,"Вниз"); // NACH-UNTEN
            label(1080,"Влево"); // NACH-LINKS
            label(1092,"Вверх"); // NACH-OBEN
            label(1104,"PgDn"); // BILD-AB
            label(1112,"End"); // ENDE
            label(1120,"Del"); // ENTFERNEN
            label(1132,"PgUp"); // BILD-AUF
            label(1144,"Home"); // POS1
            label(1152,"Ins"); // EINFÜGEN
            label(1172,"Scroll Lock"); // ROLLEN-FESTSTELL
            label(1192,"PrtSc"); // DRUCK
            // Mouse buttons and wheel
            label(1264,"Мышь 5"); // MOUSE X5
            label(1276,"Мышь 4"); // MOUSE X4
            label(1288,"Мышь 3"); // MOUSE X3
            label(1300,"Мышь 2"); // MOUSE X2
            label(1312,"Мышь 1"); // MOUSE X1
            label(1324,"СКМ"); // MOUSE MID
            label(1336,"ПКМ"); // MOUSE RIGHT
            label(1348,"ЛКМ"); // MOUSE LEFT
            label(1360,"Кол. вниз"); // WHEEL DOWN
            label(1372,"Кол. вверх"); // WHEEL UP
            label(1384,"Мышь Y"); // MOUSE-Y
            label(1392,"Мышь X"); // MOUSE-X
            label(1400,"Мышь 5"); // MAUS X5
            label(1408,"Мышь 4"); // MAUS X4
            label(1416,"Мышь 3"); // MAUS X3
            label(1424,"Мышь 2"); // MAUS X2
            label(1432,"Мышь 1"); // MAUS X1
            label(1440,"СКМ"); // MAUS MITTE
            label(1452,"ПКМ"); // MAUS RECHTS
            label(1464,"ЛКМ"); // MAUS LINKS
            label(1476,"Кол. вниз"); // MAUSRAD AB
            label(1488,"Кол. вверх"); // MAUSRAD AUF
            label(1500,"Мышь Y"); // MAUS-Y
            label(1508,"Мышь X"); // MAUS-X
            return Encoding.ASCII.GetBytes(lines.Append("    #/patch\r\n#/engine\r\n").ToString());
        }
        static readonly string KeyPatchHash=Hash(new MemoryStream(KeyLabels()));

        static void StageKeyLabels(string root,string staging,string[][] previous,List<string[]> plan,
                                   Dictionary<string,string> switches,bool wide) {
            var prior=previous==null ? null : previous.SingleOrDefault(a=>a[0]==KeyPatch);
            string current=Hash(Target(root,KeyPatch));
            if(current!="-" && (prior==null || prior[2]!=current || current!=KeyPatchHash))
                throw new InvalidDataException("Сохраните сторонний System\\ArcholosKeys.patch отдельно.");
            bool supported=wide && File.Exists(Path.Combine(root,"Data","Union.vdf")) &&
                File.Exists(Path.Combine(root,"System","Union.patch")) &&
                Hash(Path.Combine(root,"System","Gothic2.exe"))==KeyEngine;
            if(supported && current=="-") {
                File.WriteAllBytes(Path.Combine(staging,KeyPatch+".new"),KeyLabels());
                plan.Add(new[]{KeyPatch,"-",KeyPatchHash});
            } else if(!supported && current!="-") {
                // Keep it in staging until the entire menu transaction succeeds.
                switches.Add(KeyPatch,Path.Combine(staging,KeyPatch+".old"));
                plan.Add(new[]{KeyPatch,current,"-"});
            }
        }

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
            var current=Hash(file);
            if(wide && current==PreviousMenu) {
                SetMenuLayout(file,false);
                current=Hash(file);
            }
            bool legacy=!wide && current==PreviousMenu;
            Require(legacy || current==(wide ? Assets[TextArchive] : WideMenu),"Неизвестная версия русского меню.");
            const int start=48391012;
            using(var stream=File.Open(file,FileMode.Open,FileAccess.ReadWrite,FileShare.None))
            using(var writer=new BinaryWriter(stream)) {
                using(var reader=new BinaryReader(stream,Encoding.ASCII,true)) {
                    // Undo text edits first so the bytecode uses the original offsets.
                    if(!wide) MenuLabels(stream,reader,writer,start,false,legacy);
                    Action<int,int,int> set=(offset,original,adjusted)=>{
                        stream.Position=offset;
                        writer.Write(wide ? adjusted : original);
                    };
                    for(int i=0;i<MenuRows.GetLength(0);i++) {
                        set(MenuRows[i,0],1000,650);
                        set(MenuRows[i,0]+34,MenuRows[i,2],4700);
                        set(MenuRows[i,1],i<13 ? 5500 : 5000,5600);
                    }
                    if(!legacy) {
                        set(48474870,750,650);   // CTRL_SP1_1
                        set(48474921,4350,4240); // CTRL_SP1_2
                        set(48474971,3200,3450); // CTRL_DIMX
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
        static void MenuLabels(Stream stream,BinaryReader reader,BinaryWriter writer,int start,bool wide,bool legacy=false) {
            stream.Position=start;
            var bytes=new List<byte>(reader.ReadBytes((int)stream.Length-start));
            var enc=Encoding.GetEncoding(1251);
            // Keep each LF terminator. Bytecode addresses are relative to the code section.
            Action<int,string,string> change=(offset,original,shorter)=>{
                bytes.RemoveRange(offset-start,wide ? original.Length : shorter.Length);
                bytes.InsertRange(offset-start,enc.GetBytes(wide ? shorter : original));
            };
            var labels=new Action[]{
                ()=>{ if(!legacy) change(48431074,"Пассивность призванного существа","Приказ не атаковать"); },
                ()=>{ if(!legacy) change(48431183,"Атака призванного существа","Приказ атаковать"); },
                ()=>{ if(!legacy) change(48431284,"Отозвать призванное существо","Отозвать существо"); },
                ()=>{ if(!legacy) change(48431477,"Вкл./выкл. акробатику","Акробатика вкл./выкл."); },
                ()=>{ if(!legacy) change(48432543,"Смена раздела инвентаря","Вкладка инвентаря"); },
                ()=>{ if(!legacy) change(48432650,"SHIFT + КЛАВИШИ ПОВОРОТА","Shift + поворот"); },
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
            string before=wide ? Assets[TextArchive] : row!=null && row[2]==PreviousMenu ? PreviousMenu : WideMenu, after=wide ? WideMenu : Assets[TextArchive];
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
                if(row[0]==TextArchive && (row[2]==WideMenu || row[2]==PreviousMenu || row[2]==Assets[TextArchive]))
                    return row[2]!=Assets[TextArchive];
            return null;
        }
    }
}
