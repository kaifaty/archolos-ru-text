using System.IO;

namespace ArcholosRu {
    internal static partial class Installer {
        const string FontName="Archolos_RU_Fonts.vdf";

        internal const string CompactFont="5a80fab00c535af4331a5f226e75598f451056f605e72c2cd9d246305d193191";
        internal static string FontStatus(string root) {
            var hash=Hash(Target(root,FontName));
            if(hash==Assets[FontName]) return "Train Studio · обычный";
            if(hash==CompactFont) return "Train Studio · компактный";
            if(PreviousFont(hash)) return "Прежняя версия шрифта";
            if(hash!="-") return "Неизвестный архив";
            return File.Exists(Disabled(Backup(root),FontName)) ? "Шрифт отключён" : "Наш шрифт не найден";
        }
        // Only the two large FONT_OLD_20_WHITE FNT tables in the pinned Train Studio VDF.
        // Leave the UVs, textures, journal and small font metrics untouched.
        static void CompactMenu(string path) {
            Require(Hash(path)==Assets[FontName],"Неизвестный архив шрифта.");
            var bytes=File.ReadAllBytes(path);
            foreach(int widths in new[]{2483974,3012685}) {
                bytes[widths-8]=31;
                for(int i=widths;i<widths+256;i++) bytes[i]=(byte)((bytes[i]*31+17)/35);
            }
            File.WriteAllBytes(path,bytes);
            Require(Hash(path)==CompactFont,"Не удалось проверить компактный шрифт.");
        }

        // Only accept font hashes from the four earlier releases on upgrade and rollback.
        static bool PreviousFont(string hash) {
            return hash=="e553df59b1e781c1497b4be27700b86bd5f218c506d511680ab2a566ca0db9ed" ||
                   hash=="a098334d199aa6b986d85e5cf4d22a068d4d54563e353fe57526aeea3f8733dc" ||
                   hash=="e18fd5bf81c6b87a692f0483cb63f4ae5bc3e60db97124501ff4c0714d04c487" ||
                   hash=="6046d621e81dbc82b525f5c315a75b2ef6ed8a1e736b5dc8682871000b5e108c";
        }
    }
}
