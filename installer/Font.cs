namespace ArcholosRu {
    internal static partial class Installer {
        const string FontName="Archolos_RU_Fonts.vdf";

        // Only accept font hashes from the four earlier releases on upgrade and rollback.
        static bool PreviousFont(string hash) {
            return hash=="e553df59b1e781c1497b4be27700b86bd5f218c506d511680ab2a566ca0db9ed" ||
                   hash=="a098334d199aa6b986d85e5cf4d22a068d4d54563e353fe57526aeea3f8733dc" ||
                   hash=="e18fd5bf81c6b87a692f0483cb63f4ae5bc3e60db97124501ff4c0714d04c487" ||
                   hash=="6046d621e81dbc82b525f5c315a75b2ef6ed8a1e736b5dc8682871000b5e108c";
        }
    }
}
