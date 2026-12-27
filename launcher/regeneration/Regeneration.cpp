#include "Plugin/plugin.h"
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

namespace {
struct Timer {
    int previous = -1;
    int remainder = 0;
    float elapsed = 0;

    void tick(int stat, int percent, int interval, int delay, float seconds, bool blocked) {
        const int value = player->attribute[stat];
        const int limit = player->attribute[stat + 1];
        const bool spent = previous >= 0 && value < previous;
        previous = value;
        if (!percent || value >= limit || value < 0) {
            remainder = 0;
            elapsed = 0;
            return;
        }
        if (spent) {
            elapsed = delay > 0 ? float(interval - delay) : 0;
            return;
        }
        if (blocked) return;
        elapsed += seconds;
        if (elapsed < interval) return;
        elapsed -= interval;
        // Keep sub-point credit, but never bank a tick at full health or mana.
        const long long credit = (long long)limit * percent + remainder;
        remainder = int(credit % 100);
        int amount = int(credit / 100);
        if (amount > limit - value) amount = limit - value;
        if (amount) player->ChangeAttribute(stat, amount);
        previous = player->attribute[stat];
        if (previous >= limit) remainder = 0;
    }
};
Timer health, mana;
oCNpc* hero = nullptr;
bool enabled, combat;
int hpRate, manaRate, hpInterval, manaInterval, damageDelay, magicDelay;

void reset() {
    hero = nullptr;
    health = Timer{};
    mana = Timer{};
}
}

cexport void Game_Init() {
    if (UnionCore::Union.GetEngineVersion() != UnionCore::Gothic2Addon) return;
    wchar_t path[MAX_PATH];
    const DWORD n = GetModuleFileNameW(nullptr, path, MAX_PATH);
    if (!n || n >= MAX_PATH) return;
    wchar_t* name = wcsrchr(path, L'\\');
    if (!name || name - path + 1 + _countof(L"ArcholosRegeneration.ini") > MAX_PATH) return;
    wcscpy_s(name + 1, MAX_PATH - (name + 1 - path), L"ArcholosRegeneration.ini");
    auto read = [&](const wchar_t* key) {
        return int(GetPrivateProfileIntW(L"ArcholosRegeneration", key, -1, path));
    };
    hpRate = read(L"Health");
    manaRate = read(L"Mana");
    hpInterval = read(L"HealthInterval");
    manaInterval = read(L"ManaInterval");
    damageDelay = read(L"DamageDelay");
    magicDelay = read(L"MagicDelay");
    combat = read(L"Combat") == 1;
    enabled = hpRate >= 0 && hpRate <= 10 && manaRate >= 0 && manaRate <= 10
        && hpInterval >= 1 && hpInterval <= 30 && manaInterval >= 1 && manaInterval <= 30
        && damageDelay >= 0 && damageDelay <= 60 && magicDelay >= 0 && magicDelay <= 60;
}

cexport void Game_LoadBegin_NewGame() { reset(); }
cexport void Game_LoadBegin_SaveGame() { reset(); }
cexport void Game_LoadBegin_ChangeLevel() { reset(); }
cexport void Game_LoadBegin_Trigger() { reset(); }

cexport void Game_Loop() {
    if (!enabled || !ogame || !player || ogame->IsOnPause()) return;
    if (player->IsDead() || player->IsUnconscious() || player->attribute[NPC_ATR_HITPOINTS] <= 0) {
        reset();
        return;
    }
    if (player != hero) {
        reset();
        hero = player;
    }
    const float dt = ztimer->frameTimeFloatSecs;
    if (!(dt > 0 && dt < 1) || player->IsInGlobalCutscene()) return;
    const bool blocked = !combat && ogame->GetHeroStatus() != oHERO_STATUS_STD;
    health.tick(NPC_ATR_HITPOINTS, hpRate, hpInterval, damageDelay, dt, blocked);
    mana.tick(NPC_ATR_MANA, manaRate, manaInterval, magicDelay, dt, blocked);
}
