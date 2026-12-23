using System;
using System.IO;
using System.Collections.Generic;
using System.Text.RegularExpressions;

namespace ArcholosRu {
    internal static partial class Installer {
        internal static readonly string[] Presets={"Оставить текущие настройки","Производительность","Баланс","Качество","Ультра"};
        const string WorldIni="System/GD3D11/ZENResources/TheChroniclesOfMyrtana/ARCHOLOS_MAINLAND.INI";
        const string PresetBackup="Archolos-RU-restore-DX11.ini", WorldBackup="Archolos-RU-restore-DX11-Mainland.ini";
        static readonly string[][] Effects={
            new[]{"Shadows","EnableShadows","1","1","1","1"},
            // SK9 uses the legacy switches. Kirides also reads mode keys.
            new[]{"General","AntiAliasing","1","1","1","1"},
            new[]{"AO","Mode","0","1","1","1"},
            new[]{"Shadows","ShadowFilterMode","0","1","1","1"},
            new[]{"Shadows","EnableSoftShadows","0","1","1","1"},
            new[]{"Shadows","ShadowMapSize","1024","2048","4096","4096"},
            // Kirides multiplies the cascade range by this value. SK9 may leave it at 8.
            new[]{"Shadows","WorldShadowRangeScale","1.000000","1.000000","1.000000","1.000000"},
            new[]{"Shadows","PointlightShadows","0","0","1","2"},
            new[]{"General","EnableGodRays","0","1","1","1"},
            new[]{"SMAA","Enabled","1","1","1","1"},
            new[]{"HBAO","Enabled","0","1","1","1"},
            new[]{"HBAO","SsaoStepCount","0","0","1","1"}
        };
        static readonly string[][] Distance={
            new[]{"General","SectionDrawRadius","3","4","5","7"},
            new[]{"General","OutdoorVobDrawRadius","16000","24000","30000","40000"},
            new[]{"General","OutdoorSmallVobDrawRadius","5000","8000","10000","14000"}
        };
        static string PresetValues(string text,int preset,bool world) {
            foreach(var key in world ? Distance : Effects)
                text=SetSetting(text,key[0],key[1],key[1].StartsWith("Outdoor") ? key[preset+1]+".000000" : key[preset+1]);
            return text;
        }
        // Starting points for desktop GPUs at 1080p, not a frame-rate guarantee.
        internal static int Recommend(string gpu,long memoryMb,int width,int height) {
            string model=gpu.ToUpperInvariant();
            int level=0;
            if(Regex.IsMatch(model,@"\b(RTX\s*(30[89]|40[789]|50[789])\d|RX\s*(6[89]|79|90)\d\d)\b")) level=4;
            else if(Regex.IsMatch(model,@"\b(RTX\s*(20[78]|30[67]|40[56]|50[56])\d|RX\s*(57|6[67]|7[678])\d\d|ARC\s+[AB][57]\d\d)\b")) level=3;
            else if(Regex.IsMatch(model,@"\b(RTX\s*(2060|3050)|GTX\s*(1660|1070|1080)|RX\s*(5[89]0|5[56]00|6500)|ARC\s+A3\d\d)\b")) level=2;
            else if(Regex.IsMatch(model,@"\b(GTX|GEFORCE GT|RADEON (RX|VEGA)|IRIS|UHD|HD GRAPHICS)\b")) level=1;
            else if(memoryMb>0) level=memoryMb>=8192 ? 3 : memoryMb>=4096 ? 2 : 1;
            else return 0;
            if(memoryMb>0) level=Math.Min(level,memoryMb<3072 ? 1 : memoryMb<6144 ? 2 : memoryMb<8192 ? 3 : 4);
            if((long)width*height>4000000 || model.Contains("LAPTOP")) level--;
            return Math.Max(1,level);
        }

        internal static bool HasPreset(string root) {
            return File.Exists(Path.Combine(root,PresetBackup));
        }
        static int SavedPreset(string saved,string name) {
            Require(saved.Length>=3 && saved[0]==';' && saved[1]>='1' && saved[1]<='4' && saved[2]=='\n',
                "Проверьте резервную копию профиля DX11: "+name);
            return saved[1]-'0';
        }
        internal static string PresetStatus(string root) {
            if(!HasPreset(root)) return Presets[0];
            try {
                string saved=ReadIni(GraphicsPath(root,PresetBackup,false));
                return Presets[0]+" · последний профиль «"+Presets[SavedPreset(saved,PresetBackup)]+"»";
            } catch(Exception) {
                // A missing or unreadable backup must not prevent opening the installer.
                return "Проверьте резервную копию профиля DX11";
            }
        }
        // Keep F11 edits. Only put back keys that still match our last preset.
        static string UndoPreset(string current,string original,int preset,bool world) {
            if(current==PresetValues(original,preset,world)) return original;
            foreach(var key in world ? Distance : Effects) {
                var value=Field(current,key[0],key[1]);
                if(value==null) continue;
                decimal live,expected;
                var culture=System.Globalization.CultureInfo.InvariantCulture;
                var format=System.Globalization.NumberStyles.Float;
                if(!Decimal.TryParse(value.Value,format,culture,out live) ||
                   !Decimal.TryParse(key[preset+1],format,culture,out expected) || live!=expected) continue;
                var old=Field(original,key[0],key[1]);
                current=SetSetting(current,key[0],key[1],old==null ? null : old.Value);
            }
            return current;
        }

        // 0 keeps the current DX11 settings. -1 restores the pre-profile values.
        static string StagePreset(string root,string stage,string raw,int preset,bool world,
            Dictionary<string,string> before,Dictionary<string,string> after) {
            string name=world ? WorldBackup : PresetBackup;
            string file=GraphicsPath(root,name,false);
            if(File.Exists(file)) {
                string saved=ReadIni(file);
                int previous=SavedPreset(saved,name);
                before.Add(name,Hash(new MemoryStream(ByteText.GetBytes(saved))));
                raw=UndoPreset(raw,saved.Substring(3),previous,world);
            }
            if(preset<1) return raw;
            string path=Path.Combine(stage,name);
            File.WriteAllBytes(path,ByteText.GetBytes(";"+preset+"\n"+raw));
            after.Add(name,path);
            return PresetValues(raw,preset,world);
        }
        static void StageWorld(string root,string stage,int preset,Dictionary<string,string> before,Dictionary<string,string> after) {
            string path=GraphicsPath(root,WorldIni,false);
            bool exists=File.Exists(path);
            string raw=exists ? ReadIni(path) : "";
            string next=StagePreset(root,stage,raw,preset,true,before,after);
            if(next==raw) return;
            if(exists) before.Add(WorldIni,Hash(new MemoryStream(ByteText.GetBytes(raw))));
            if(next.Length==0) return;
            string temp=Path.Combine(stage,"mainland.ini");
            File.WriteAllBytes(temp,ByteText.GetBytes(next));
            after.Add(WorldIni,temp);
        }
    }
}
