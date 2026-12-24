using System;
using System.IO;
using System.Linq;
using System.Threading;
using System.Text;
using System.Collections.Generic;

namespace ArcholosRu {
    internal static partial class Installer {
        internal const string WideMenu="bfba7e5ba58ce675e0c1e9ba44d3815463a131c8b67393b765192ecbe05e7e4b";
        const string ManaOriginal="789acf930bbdcd5c630b04f8ac22b899972b4168807beea16947973d2ed12417";
        const string ManaWide="3acd376c5881c9efbf550e391e7b4a9d51f647cffc31414e9e3a5c9c81ad6762";
        static bool HasMana(string hash) { return hash==ManaOriginal || hash==ManaWide; }
        static bool IsWide(string hash) { return hash==WideMenu || hash==ManaWide; }
        static bool CurrentText(string hash) { return hash==Assets[TextArchive] || hash==WideMenu || HasMana(hash); }
        static string TextHash(bool wide,bool mana) {
            return mana ? (wide ? ManaWide : ManaOriginal) : (wide ? WideMenu : Assets[TextArchive]);
        }
        internal static bool AlwaysMana(string root) {
            if(!Installed(root)) return false;
            var row=ReadPlan(Backup(root)).SingleOrDefault(a=>a[0]==TextArchive);
            return row!=null && HasMana(row[2]=="-" ? Hash(Disabled(Backup(root),TextArchive)) : row[2]);
        }
        // Only edit a staged copy of a known translation. In C_CANSHOWMANABAR
        // change the final return FALSE (11737) to TRUE (11736). No save variables change.
        static void SetTextOptions(string file,string expected) {
            string current=Hash(file);
            Require(CurrentText(current) && CurrentText(expected),"Сначала обновите русский текст.");
            if(HasMana(current)!=HasMana(expected)) {
                using(var stream=File.Open(file,FileMode.Open,FileAccess.ReadWrite,FileShare.None)) {
                    stream.Position=37397701;
                    Require(stream.ReadByte()==(HasMana(current) ? 216 : 217),"Неизвестная версия скрипта маны.");
                    stream.Position--;
                    stream.WriteByte((byte)(HasMana(expected) ? 216 : 217));
                }
            }
            if(IsWide(current)!=IsWide(expected)) SetMenuLayout(file,IsWide(expected));
            Require(Hash(file)==expected,"Не удалось проверить настройки русского текста.");
        }
        const string Menu25="bf2a18d916835e6f7e72be6181570fda2d6399120c11e04d59bde210bf2e5b54";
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

        // Offsets within MENU.DAT, independent of the preceding dialogue and game data.
        // Each pair locates the POSX immediate for a label and its control.
        static readonly int[,] MenuRows={
            // Game, pages 1 and 2
            {196341,196475,4000},{196634,196768,4000},{196927,197061,4000},
            {197220,197354,4000},{197513,197647,4000},{197806,197940,4000},
            {198632,198766,4500},{198925,199059,4000},{199218,199352,4000},
            {199511,199645,4500},{199804,199938,4500},{200097,200231,4500},
            {200390,200524,4000},
            // Graphics
            {201140,201252,3000},{201445,201557,3000},{201738,201872,3000},
            {202037,202171,8000},{202336,202470,5000},{202629,202763,3000},
            {202922,203056,5000},{203215,203349,5000}
        };
        static void SetMenuLayout(string file,bool wide) {
            int start;
            using(var stream=File.Open(file,FileMode.Open,FileAccess.ReadWrite,FileShare.None))
            using(var writer=new BinaryWriter(stream)) {
                using(var reader=new BinaryReader(stream,Encoding.ASCII,true)) {
                    stream.Position=1000;
                    start=reader.ReadInt32();
                    // Undo text edits first so the bytecode uses the original offsets.
                    if(!wide) MenuLabels(stream,reader,writer,start,false);
                    Action<int,int,int> set=(offset,original,adjusted)=>{
                        stream.Position=start+offset;
                        writer.Write(wide ? adjusted : original);
                    };
                    for(int i=0;i<MenuRows.GetLength(0);i++) {
                        set(MenuRows[i,0],1000,650);
                        set(MenuRows[i,0]+34,MenuRows[i,2],4700);
                        set(MenuRows[i,1],i<13 ? 5500 : 5000,5600);
                    }
                    set(83858,750,650);   // CTRL_SP1_1
                    set(83909,4350,4240); // CTRL_SP1_2
                    set(83959,3200,3450); // CTRL_DIMX
                    set(76337,600,580); // MENU_OPT_DY
                    set(76394,2200,2060); // MENU_OPT_START_Y
                    // Override only MENUITEM_OPT_BACK, preserving other menus' shared MENU_BACK_Y.
                    stream.Position=start+195918;
                    writer.Write((byte)(wide ? 64 : 65)); // PUSHINT or PUSHVAR
                    set(195919,99,6700);
                    // MENUITEM_GRA_BACK uses a separate reference. 243/8192 of the 675 px panel at 1080p.
                    stream.Position=start+203506;
                    writer.Write((byte)(wide ? 64 : 65));
                    set(203507,99,6857);
                    if(wide) MenuLabels(stream,reader,writer,start,true);
                    stream.Position=284; writer.Write((int)stream.Length-1016);
                    stream.Position=1004; writer.Write((int)stream.Length-start);
                }
            }
        }
        static void MenuLabels(Stream stream,BinaryReader reader,BinaryWriter writer,int start,bool wide) {
            stream.Position=start;
            var bytes=new List<byte>(reader.ReadBytes((int)stream.Length-start));
            var enc=Encoding.GetEncoding(1251);
            // Keep each LF terminator. Bytecode addresses are relative to the code section.
            Action<int,string,string> change=(offset,original,shorter)=>{
                bytes.RemoveRange(offset,wide ? original.Length : shorter.Length);
                bytes.InsertRange(offset,enc.GetBytes(wide ? shorter : original));
            };
            var labels=new Action[]{
                ()=>change(40062,"Пассивность призванного существа","Приказ не атаковать"),
                ()=>change(40171,"Атака призванного существа","Приказ атаковать"),
                ()=>change(40272,"Отозвать призванное существо","Отозвать существо"),
                ()=>change(40465,"Вкл./выкл. акробатику","Акробатика вкл./выкл."),
                ()=>change(41531,"Смена раздела инвентаря","Вкладка инвентаря"),
                ()=>change(41638,"SHIFT + КЛАВИШИ ПОВОРОТА","Shift + поворот"),
                ()=>change(46640,"Непрочитанные документы","Новые документы"),
                ()=>change(48347,"Дальность обзора","Дальность"),
                ()=>change(48530,"Исчезновение объектов","Объекты вдали"),
                ()=>change(48736,"Изменение дальности обзора","Автоподстройка")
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
            bool mana=row!=null && HasMana(row[2]);
            string before=TextHash(!wide,mana), after=TextHash(wide,mana);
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
                SetTextOptions(temp,after);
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
                if(row[0]==TextArchive && CurrentText(row[2]))
                    return IsWide(row[2]);
            return null;
        }
    }
}
