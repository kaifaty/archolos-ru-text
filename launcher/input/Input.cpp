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
#include <commctrl.h>

// Union's hook API, with the same ABI as UnionSDK/hook/Hook.h.
namespace UnionCore {
enum HookType { Hook_Detours, Hook_CallPatch, Hook_Auto = 0x1000 };
struct __declspec(dllimport) HookInformation {
    void* GetReturnAddress() const;
    void Disable() const;
    static const HookInformation& Create(void*, void*, const HookType&);
};
}

namespace {
HWND window;
bool registered;
long long dx, dy;
int scaleX, scaleY;
const UnionCore::HookInformation* mouseHook;
using Mouse = void(__thiscall*)(zCInput*, float&, float&, float&);
Mouse original;

DWORD frame;
float frameX, frameY;
void clearMotion() {
    dx = dy = 0;
    frameX = frameY = 0;
}

LRESULT CALLBACK mouseProc(HWND h, UINT msg, WPARAM w, LPARAM l, UINT_PTR id, DWORD_PTR) {
    if (msg == WM_INPUT && GET_RAWINPUT_CODE_WPARAM(w) == RIM_INPUT && GetForegroundWindow() == h) {
        RAWINPUT packet{};
        UINT size = sizeof(packet);
        if (GetRawInputData(reinterpret_cast<HRAWINPUT>(l), RID_INPUT, &packet, &size,
                            sizeof(RAWINPUTHEADER)) != UINT(-1) && packet.header.dwType == RIM_TYPEMOUSE) {
            const auto& m = packet.data.mouse;
            if (!(m.usFlags & MOUSE_MOVE_ABSOLUTE)) {
                dx += m.lLastX;
                dy += m.lLastY;
            }
        }
    } else if (msg == WM_KILLFOCUS || msg == WM_SETFOCUS || msg == WM_ACTIVATEAPP || msg == WM_NCDESTROY) {
        clearMotion();
        if (msg == WM_NCDESTROY) {
            RemoveWindowSubclass(h, mouseProc, id);
            window = nullptr;
        }
    }
    return DefSubclassProc(h, msg, w, l);
}

// Leave the wheel, buttons and all menu input to Gothic.
void __fastcall mousePosition(zCInput* input, void*, float& x, float& y, float& wheel) {
    original(input, x, y, wheel);
    if (window && GetForegroundWindow() == window && player && ogame && !ogame->IsOnPause()
        && input->GetDeviceEnabled(zINPUT_MOUSE)) {
        // Gothic reads both axes multiple times per tick and applies elapsed
        // time to rotation. Present one stable sample, consuming each packet once.
        if (frame != ztimer->totalTime) {
            frame = ztimer->totalTime;
            const float ms = ztimer->frameTimeFloat;
            const float factor = ms > 0 && ms < 250 ? 0.025f / ms : 0.f;
            int flipX = 0, flipY = 0;
            input->GetMouseFlipXY(flipX, flipY);
            frameX = float(dx) * scaleX * (flipX ? -factor : factor);
            frameY = float(dy) * scaleY * (flipY ? -factor : factor);
            dx = dy = 0;
        }
        x = frameX;
        y = frameY;
    } else {
        clearMotion();
    }
}

enum class Target { None, Game, Other };
Target mouseTarget() {
    RAWINPUTDEVICE devices[32];
    UINT count = _countof(devices);
    UINT n = GetRegisteredRawInputDevices(devices, &count, sizeof(RAWINPUTDEVICE));
    if (n == UINT(-1)) return Target::Other;
    for (UINT i = 0; i < n; ++i) {
        const auto& d = devices[i];
        if (d.usUsagePage == 1 && d.usUsage == 2)
            return (!d.hwndTarget || d.hwndTarget == window) ? Target::Game : Target::Other;
    }
    return Target::None;
}

void shutdown() {
    if (mouseHook) mouseHook->Disable();
    mouseHook = nullptr;
    if (window) {
        if (registered && mouseTarget() == Target::Game) {
            RAWINPUTDEVICE remove{1, 2, RIDEV_REMOVE, nullptr};
            RegisterRawInputDevices(&remove, 1, sizeof(remove));
        }
        RemoveWindowSubclass(window, mouseProc, 1);
    }
    registered = false;
    window = nullptr;
    clearMotion();
}
}

cexport void Game_Init() {
    if (UnionCore::Union.GetEngineVersion() != UnionCore::Gothic2Addon || !hWndApp || window) return;
    wchar_t path[MAX_PATH];
    DWORD n = GetModuleFileNameW(nullptr, path, MAX_PATH);
    if (!n || n >= MAX_PATH) return;
    wchar_t* name = wcsrchr(path, L'\\');
    if (!name || name - path + 1 + _countof(L"ArcholosInput.ini") > MAX_PATH) return;
    wcscpy_s(name + 1, MAX_PATH - (name + 1 - path), L"ArcholosInput.ini");
    auto read = [&](const wchar_t* key) {
        return int(GetPrivateProfileIntW(L"ArcholosInput", key, 0, path));
    };
    scaleX = read(L"SensitivityX");
    scaleY = read(L"SensitivityY");
    if (read(L"Version") != 1 || scaleX < 10 || scaleX > 300 || scaleY < 10 || scaleY > 300) return;
    window = hWndApp;
    const auto target = mouseTarget();
    if (target == Target::Other || !SetWindowSubclass(window, mouseProc, 1, 0)) {
        window = nullptr;
        return;
    }
    if (target == Target::None) {
        RAWINPUTDEVICE device{1, 2, 0, window};
        if (!RegisterRawInputDevices(&device, 1, sizeof(device))) {
            shutdown();
            return;
        }
        registered = true;
    }
    // zCInput_Win32::GetMousePos in the G2A SDK.
    mouseHook = &UnionCore::HookInformation::Create(reinterpret_cast<void*>(0x004D5730),
        reinterpret_cast<void*>(&mousePosition), UnionCore::Hook_Detours);
    original = reinterpret_cast<Mouse>(mouseHook->GetReturnAddress());
    if (!original) shutdown();
}

cexport void Game_Exit() { shutdown(); }
cexport void Game_Pause() { clearMotion(); }
cexport void Game_Unpause() { clearMotion(); }
cexport void Game_LoadEnd() { clearMotion(); }
