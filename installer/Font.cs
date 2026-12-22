using System;
using System.IO;
using System.IO.Compression;

namespace ArcholosRu {
    internal static partial class Installer {
        const string FontName="Archolos_RU_Fonts.vdf";
        const string ClassicUrl="https://worldofplayers.ru/resources/158/version/389/download?file=93118";

        static byte[] Member(string zip,string key,int size) {
            using (var z=ZipFile.OpenRead(zip)) {
                var member=z.GetEntry(key);
                Require(member!=null && member.Length==size,"Неизвестный формат комплекта шрифтов.");
                using (var r=new BinaryReader(member.Open())) {
                    var bytes=r.ReadBytes(size);
                    Require(bytes.Length==size,"Загрузка шрифта прервалась.");
                    return bytes;
                }
            }
        }
        // Layout.bin holds blank slots for the original glyphs,
        // coordinates in both atlases and a BGRA palette per style.
        internal static void BuildFont(string layout,string classic,string destination) {
            var vdf=Member(classic,"FONT_High_Resolution_4_0_Cyrillic.vdf",1042919);
            using (var r=new BinaryReader(new MemoryStream(Member(layout,"Layout.bin",5639373)))) {
                int paletteSize=r.ReadInt32(),count=r.ReadInt32();
                byte[] colors=r.ReadBytes(paletteSize);
                var spans=r.ReadBytes(count*40);
                byte[] output=r.ReadBytes((int)Lengths[FontName]);
                using (var map=new BinaryReader(new MemoryStream(spans))) {
                    for (int i=0;i<count;i++) {
                        int src=map.ReadInt32(), pitch=map.ReadInt32();
                        int x0=map.ReadInt32(),y0=map.ReadInt32();
                        int w=map.ReadInt32(),sourceHeight=map.ReadInt32();
                        // Small book glyphs have one extra transparent row in the game atlas.
                        int h=sourceHeight==16 ? 17 : sourceHeight;
                        int dst=map.ReadInt32(),stride=map.ReadInt32();
                        int targetWidth=map.ReadInt32(),palette=map.ReadInt32();
                        // DXT3 stores the 4-bit alpha of each 4x4 block in its first 8 bytes.
                        byte[,] mask=new byte[h+2,targetWidth+2];
                        for(int y=0;y<sourceHeight;y++) for(int x=0;x<w;x++) {
                            int u=x0+x,v=y0+y;
                            int block=src+((v/4)*(pitch/4)+u/4)*16;
                            int bit=((v%4)*4+u%4)*4;
                            // Nonzero layout samples replace thin Cyrillic descenders before outlining.
                            byte ink=output[dst+4*(y*stride+x)];
                            mask[y+1,x+1]=ink==0 ? (byte)((vdf[block+bit/8]>>(bit%8))&15) : ink;
                        }
                        for(int y=0;y<h;y++) for(int x=0;x<targetWidth;x++) {
                            int outline=0;
                            for(int dy=0;dy<3;dy++) for(int dx=0;dx<3;dx++)
                                outline=Math.Max(outline,(int)mask[y+dy,x+dx]);
                            int index=16*mask[y+1,x+1]+outline;
                            Buffer.BlockCopy(colors,palette+4*index,output,dst+4*(y*stride+x),4);
                        }
                    }
                }
                using (var f=new FileStream(destination,FileMode.CreateNew,FileAccess.Write))
                    f.Write(output,0,output.Length);
            }
        }
    }
}
