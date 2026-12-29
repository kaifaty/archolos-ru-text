#include <string>
#include <vector>
#include <algorithm>
#include <cstdint>
#include <cstring>
#include "Plugin/plugin.h"
#include "Catalog.h"

// The pinned Union header declares uint, but both its import library and
// Archolos' Shw32 export the enum-returning version of GetEngineVersion.
namespace UnionCore {
    enum TEngineVersion : unsigned { Gothic2Addon = Engine_G2A };
    class __declspec(dllimport) CUnion {
    public:
        TEngineVersion GetEngineVersion();
    };
    extern __declspec(dllimport) CUnion Union;
}
#pragma comment(lib, "Shw32.lib")

// MSVC embeds a source-path hash in RTTI for anonymous-namespace types.
// Give Controls a stable name so /Brepro also works across checkout paths.
namespace archolos_console {
using std::string;
bool grave, hints, commands, enabled;
bool active, confirm, locked, skipList, toggleHeld, acceptHeld;
oCNpc* owner;
zCView* panel;
string line, focus, message, pending, draft;
std::vector<string> history;
int cursor, recall;
struct Choice { string label, detail, text; };
std::vector<Choice> choices;
constexpr int rows = 6;
bool foreground() {
    DWORD pid = 0;
    GetWindowThreadProcessId(GetForegroundWindow(), &pid);
    return pid == GetCurrentProcessId();
}
string str(const zSTRING& s) { return s.Length() ? s.ToChar() : ""; }
string lower(string s) {
    for (char& ch : s) {
        unsigned char c = ch;
        if (c == 0xA8 || c == 0xB8) ch = char(0xE5);
        else if ((c >= 'A' && c <= 'Z') || (c >= 192 && c <= 223)) ch = char(c+32);
    }
    return s;
}
string layout(string s,bool toLatin) {
    static const string us = "qwertyuiop[]asdfghjkl;'zxcvbnm,.";
    static const string ru = "йцукенгшщзхъфывапролджэячсмитьбю";
    for (auto& ch : s) {
        auto i = (toLatin ? ru : us).find(ch);
        if (i != string::npos) ch = (toLatin ? us : ru)[i];
    }
    return s;
}
string inspect() {
    auto v = player->GetFocusVob();
    if (!v) return "Нет цели. Наведитесь на предмет или персонажа.";
    if (auto item = v->CastTo<oCItem>())
        return "Предмет   " + str(item->name) + "   x" + std::to_string(item->amount) + "   " + str(item->GetInstanceName());
    if (auto npc = v->CastTo<oCNpc>())
        return "Персонаж   " + str(npc->GetName(0)) + "   " + str(npc->GetInstanceName());
    return "Объект   " + str(v->GetObjectName());
}
void remember() {
    if (history.empty() || history.back() != line) history.push_back(line);
    if (history.size() > 30) history.erase(history.begin());
    recall = int(history.size());
    draft.clear();
}
void search() {
    choices.clear();
    cursor = 0;
    if (skipList || !hints) return;
    string q = lower(line);
    auto latin=layout(q,true);
    for (const Choice& c : {Choice{"help","Как пользоваться поиском","help"},
                            Choice{"focus","Осмотреть цель","focus"},
                            Choice{"insert","Создать один предмет","insert "}}) {
        if (c.label == "insert" && !commands) continue;
        if (c.label.find(latin) == 0) choices.push_back(c);
    }
    bool inserting = latin.find("insert ") == 0;
    if (inserting) { q.erase(0,7); latin.erase(0,7); }
    if (q.empty() || (inserting && !commands)) return;
    const auto alt = layout(q,false);
    std::vector<Choice> rest;
    for (const auto& item : catalog::items) {
        const auto code = lower(item.code), name = lower(item.name);
        auto a = code.find(latin), b = name.find(q), c = name.find(alt);
        if (a == string::npos && b == string::npos && c == string::npos) continue;
        auto& dst = (a == 0 || b == 0 || c == 0) ? choices : rest;
        dst.push_back({name.empty() ? "Предмет" : item.name, item.code,
                      (commands ? "insert " : "") + item.code});
    }
    choices.insert(choices.end(),rest.begin(),rest.end());
}
// Use the typed world API. No console command or user text is evaluated.
bool spawnItem(oCWorld* world,int index) {
    auto object = world->CreateVob(zVOB_TYPE_ITEM,index);
    if (!object) return false;
    auto item = object->CastTo<oCItem>();
    bool added=false;
    if (item && item->GetInstance()==index && !item->GetHomeWorld()) {
        auto pos=player->GetPositionWorld();
        auto forward=player->GetAtVectorWorld();
        pos[0]+=forward[0]*110.f;
        pos[2]+=forward[2]*110.f;
        item->amount=1;
        item->SetPositionWorld(pos);
        world->AddVob(item);
        if (item->GetHomeWorld()==world) {
            item->SetOnFloor(pos);
            added=true;
        }
    }
    object->Release();
    return added;
}
void execute(bool approved) {
    const auto q = layout(lower(line),true);
    if (q=="help") {
        message="Введите название или код. Tab - выбрать, focus - осмотреть цель.";
        remember();
        return;
    }
    if (q=="focus") { line="focus"; message=focus; remember(); return; }
    bool insert = q.find("insert ") == 0;
    if (insert && !commands) { message="Создание отключено в лаунчере."; return; }
    auto key = insert ? q.substr(7) : q;
    for (const auto& item : catalog::items) {
        if (key.empty() || lower(item.code) != key) continue;
        if (!insert) { message=item.code + "   " + item.name; remember(); return; }
        if (item.name.empty() || key.find("itfs_")==0 || key.find("itgr_")==0) {
            message="Служебный или неизвестный предмет. Доступен только просмотр.";
            return;
        }
        if (item.code.find_first_not_of("ABCDEFGHIJKLMNOPQRSTUVWXYZabcdefghijklmnopqrstuvwxyz0123456789_") != string::npos) break;
        if (!approved) {
            confirm = true;
            pending = item.code;
            message = "Создать один предмет в мире?   " + item.name;
            return;
        }
        auto world = ogame->GetGameWorld();
        int sym = parser->GetIndex(item.code.c_str());
        if (!world || !world->voblist_items || pending != item.code ||
            !catalog::ready() || sym < 0 || sym >= catalog::count ||
            !catalog::isItem(parser->GetSymbol(sym))) break;
        if (spawnItem(world,sym)) {
            message="Создано   " + item.code + "   x1";
            remember();
        } else message="Не удалось подтвердить создание. Проверьте мир.";
        return;
    }
    message="Проверьте команду или код предмета.";
}
void closePanel() {
    if (!active) return;
    active=false;
    confirm=false;
    if (locked && owner == player && player && player->IsMovLock()) player->SetMovLock(0);
    locked=false;
    owner=nullptr;
    if (panel) {
        if (screen) screen->RemoveItem(panel);
        panel->ClrPrintwin();
    }
    if (zinput) zinput->ClearKeyBuffer();
}
bool available() {
    if (!player || !ogame || !screen || !zinput || !foreground() || ogame->IsOnPause()
        || player->IsDead() || player->IsUnconscious() || player->IsInGlobalCutscene()
        || player->inventory2.IsOpen() || zCMenu::activeList.GetNumInList()
        || (zCConsole::cur_console && zCConsole::cur_console->IsVisible())) return false;
    auto& dialog = oCInformationManager::GetInformationManager();
    return !dialog.IsWaitingForSelection && !dialog.IsWaitingForScript &&
           !dialog.IsWaitingForOpen && !(dialog.Npc && !dialog.IsDone);
}
void openPanel() {
    focus=inspect();
    line.clear(); message.clear(); draft.clear();
    recall=int(history.size());
    skipList=false;
    search();
    owner=player;
    locked=!player->IsMovLock();
    if (locked) player->SetMovLock(1);
    // Keep one view for the Union session. Engine-owned UI objects must
    // not cross CRT allocators through a deleting virtual destructor.
    if (!panel) {
        panel=new zCView(950,3500,7242,7480);
        panel->InsertBack("BLACK.TGA");
        panel->SetAlphaBlendFunc(zRND_ALPHA_FUNC_BLEND);
        panel->SetTransparency(220);
        panel->SetFont("FONT_OLD_10_WHITE.TGA");
    }
    screen->InsertItem(panel);
    active=true;
}
void draw() {
    const zCOLOR gold(250,198,116), white(246,239,222), muted(186,187,178);
    auto print = [&](int x,int y,int width,string s,zCOLOR color) {
        zSTRING text(s.c_str());
        if (!s.empty() && panel->FontSize(text)>width) {
            do {
                s.pop_back();
                text = (s+"...").c_str();
            } while (!s.empty() && panel->FontSize(text)>width);
        }
        panel->SetFontColor(color);
        panel->Print(x,y,text);
    };
    panel->ClrPrintwin();
    print(420,425,4800,"ARCHOLOS   /   Консоль",gold);
    print(5450,425,2350,commands ? "Игровые команды" : "Только просмотр",muted);
    print(420,1140,7270,focus,muted);
    print(420,1950,7270,">  "+line+(confirm ? "" : "_"),white);
    if (!confirm && !choices.empty()) {
        int start=(cursor/rows)*rows;
        for (int i=start;i<int(choices.size()) && i<start+rows;++i) {
            auto& opt=choices[i];
            int y=2700+(i-start)*570;
            bool selected=i==cursor;
            print(420,y,3660,(selected ? ">   " : "     ")+opt.label,selected ? gold : white);
            print(4200,y,3500,opt.detail,selected ? gold : muted);
        }
    }
    string tip = message;
    if (tip.empty() && !catalog::ready()) tip="Загружаем список предметов...";
    else if (tip.empty() && !choices.empty() && !line.empty())
        tip=std::to_string(cursor+1)+" / "+std::to_string(choices.size())+"     "+choices[cursor].text;
    else if (tip.empty() && skipList && line.find("insert ")==0)
        tip="Enter - проверить создание предмета.";
    else if (tip.empty() && hints && !skipList && !line.empty()) tip="Совпадений нет. Проверьте название или код.";
    else if (tip.empty()) tip="Поиск по названию или коду. Введите help для справки.";
    print(420,6250,7250,tip,gold);
    print(420,6970,7300,confirm ? "F3   Подтвердить       Esc   Отмена" :
        (choices.empty() ? "Вверх / вниз   История      Enter   Выполнить      Esc   Назад" :
                           "Вверх / вниз   Выбор      Tab   Подставить      Esc   Назад"),muted);
}
bool opening(int key) {
    return grave ? key==KEY_GRAVE : key==KEY_F2 && (zinput->KeyPressed(KEY_LSHIFT) || zinput->KeyPressed(KEY_RSHIFT));
}
char typed(int key) {
    if (key<2 || key>0x56) return 0;
    BYTE state[256]={};
    if (zinput->KeyPressed(KEY_LSHIFT) || zinput->KeyPressed(KEY_RSHIFT)) state[VK_SHIFT]=128;
    HKL layout=GetKeyboardLayout(0);
    WCHAR chars[4];
    auto vk=MapVirtualKeyExW(key,MAPVK_VSC_TO_VK,layout);
    if (ToUnicodeEx(vk,key,state,chars,4,4,layout)!=1 || chars[0]<32) return 0;
    char c=0;
    BOOL lost=FALSE;
    return WideCharToMultiByte(1251,WC_NO_BEST_FIT_CHARS,chars,1,&c,1,nullptr,&lost)==1 && !lost ? c : 0;
}
struct Controls : zCInputCallback {
    int HandleEvent(int key) override {
        if (opening(key) && toggleHeld) return 1;
        if (!active) {
            if (!opening(key) || !available()) return 0;
            toggleHeld=true;
            openPanel();
            return 1;
        }
        if (opening(key)) toggleHeld=true;
        if (!available() || owner!=player || opening(key)) { closePanel(); return 1; }
        if (key==KEY_RETURN || key==KEY_NUMPADENTER || key==KEY_F3) {
            if (acceptHeld) return 1;
            acceptHeld=true;
        }
        if (confirm) {
            if (key==KEY_ESCAPE || key==KEY_F3) {
                confirm=false;
                message.clear();
                if (key==KEY_F3) execute(true);
            }
            return 1;
        }
        if (key==KEY_ESCAPE) {
            if (!choices.empty() && !line.empty()) { skipList=true; search(); }
            else closePanel();
            return 1;
        }
        if (key==KEY_UP || key==KEY_DOWN) {
            int dir=key==KEY_UP ? -1 : 1;
            if (!choices.empty() && (!line.empty() || history.empty())) {
                int n=int(choices.size());
                cursor=(cursor+n+dir)%n;
            } else if (!history.empty()) {
                if (recall==int(history.size())) draft=line;
                recall=std::clamp(recall+dir,0,int(history.size()));
                line=recall==int(history.size()) ? draft : history[recall];
                skipList=true; message.clear(); search();
            }
            return 1;
        }
        if (key==KEY_TAB || key==KEY_RETURN || key==KEY_NUMPADENTER) {
            if (!choices.empty()) {
                line=choices[cursor].text;
                skipList=true; message.clear(); search();
            } else if (key!=KEY_TAB) execute(false);
            return 1;
        }
        if (key==KEY_BACK) {
            if (!line.empty()) line.pop_back();
            if (zinput->KeyPressed(KEY_LCONTROL) || zinput->KeyPressed(KEY_RCONTROL))
                while (!line.empty() && line.back()!=' ') line.pop_back();
        } else {
            auto c=typed(key);
            if (!c || line.size()>=135) return 1;
            line+=c;
        }
        message.clear(); skipList=false; recall=int(history.size());
        search();
        return 1;
    }
};
Controls* input;
void reset() {
    closePanel();
    if (input) input->SetEnableHandleEvent(0);
    catalog::reset();
    history.clear();
}
} // namespace archolos_console

using namespace archolos_console;

cexport void Game_Init() {
    if (UnionCore::Union.GetEngineVersion()!=UnionCore::Gothic2Addon) return;
    wchar_t file[MAX_PATH];
    auto n=GetModuleFileNameW(nullptr,file,MAX_PATH);
    if (!n || n>=MAX_PATH) return;
    auto leaf=wcsrchr(file,L'\\');
    if (!leaf || leaf-file+1+_countof(L"ArcholosConsole.ini")>MAX_PATH) return;
    wcscpy_s(leaf+1,MAX_PATH-(leaf+1-file),L"ArcholosConsole.ini");
    auto read=[&](const wchar_t* name){return GetPrivateProfileIntW(L"ArcholosConsole",name,2,file);};
    if (read(L"Version")!=1 || read(L"Key")>1 || read(L"Hints")>1 || read(L"Commands")>1) return;
    grave=read(L"Key")==1;
    hints=read(L"Hints")==1;
    commands=read(L"Commands")==1;
    enabled=true;
}
cexport void Game_LoadBegin_NewGame(){ reset(); }
cexport void Game_LoadBegin_SaveGame(){ reset(); }
cexport void Game_LoadBegin_ChangeLevel(){ reset(); }
cexport void Game_LoadBegin_Trigger(){ reset(); }
cexport void Game_Pause(){ closePanel(); }
cexport void Game_SaveBegin(){ closePanel(); }
cexport void Game_Exit(){ reset(); }
cexport void Game_Loop() {
    if (!enabled || !player || !ogame || !zinput || !screen) return;
    if (toggleHeld && !zinput->KeyPressed(grave ? KEY_GRAVE : KEY_F2)) toggleHeld=false;
    if (acceptHeld && !zinput->KeyPressed(KEY_RETURN) && !zinput->KeyPressed(KEY_NUMPADENTER)
        && !zinput->KeyPressed(KEY_F3)) acceptHeld=false;
    if (!input) input=new Controls;
    if (!input->GetEnableHandleEvent()) {
        input->SetEnableHandleEvent(1);
        input->SetHandleEventTop();
    }
    bool built=catalog::ready();
    catalog::step();
    if (active) {
        if (player!=owner || !available()) { closePanel(); return; }
        if (!built && catalog::ready()) search();
        draw();
    }
}
