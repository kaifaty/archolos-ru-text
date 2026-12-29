use std::{
    mem::{size_of, zeroed},
    os::windows::io::{AsRawHandle, FromRawHandle, OwnedHandle},
    path::Path,
    ptr::{null, null_mut},
};
use windows_sys::Win32::{
    Foundation::{ERROR_NO_MORE_FILES, GetLastError, INVALID_HANDLE_VALUE},
    System::{
        Diagnostics::ToolHelp::*,
        Threading::{OpenProcess, PROCESS_QUERY_LIMITED_INFORMATION, QueryFullProcessImageNameW},
    },
    UI::WindowsAndMessaging::{FindWindowExW, GetWindowThreadProcessId, IsWindowVisible},
};

fn text(buf: &[u16]) -> String {
    let end = buf.iter().position(|&c| c == 0).unwrap_or(buf.len());
    String::from_utf16_lossy(&buf[..end])
}

fn snapshot(flags: u32, pid: u32) -> Result<OwnedHandle, u32> {
    unsafe {
        let handle = CreateToolhelp32Snapshot(flags, pid);
        if handle == INVALID_HANDLE_VALUE {
            return Err(GetLastError());
        }
        Ok(OwnedHandle::from_raw_handle(handle))
    }
}

fn is_game(root: &Path, pid: u32) -> Result<bool, u32> {
    let mut path = [0; 32768];
    let mut len = path.len() as u32;
    unsafe {
        let handle = OpenProcess(PROCESS_QUERY_LIMITED_INFORMATION, 0, pid);
        if handle.is_null() {
            return Err(GetLastError());
        }
        let process = OwnedHandle::from_raw_handle(handle);
        if QueryFullProcessImageNameW(process.as_raw_handle(), 0, path.as_mut_ptr(), &mut len) == 0
        {
            return Err(GetLastError());
        }
    }
    let exe = root.join("System/Gothic2.exe");
    let image = text(&path[..len as usize]);
    match (exe.canonicalize(), Path::new(&image).canonicalize()) {
        (Ok(a), Ok(b)) => Ok(a.as_os_str().eq_ignore_ascii_case(b.as_os_str())),
        (Err(e), _) | (_, Err(e)) => Err(e.raw_os_error().unwrap_or_default() as u32),
    }
}

fn modules(root: &Path, pid: u32) -> Result<String, u32> {
    let snap = snapshot(TH32CS_SNAPMODULE | TH32CS_SNAPMODULE32, pid)?;
    let mut paths = Vec::new();
    unsafe {
        let mut entry: MODULEENTRY32W = zeroed();
        entry.dwSize = size_of::<MODULEENTRY32W>() as u32;
        let mut ok = Module32FirstW(snap.as_raw_handle(), &mut entry);
        while ok != 0 {
            if text(&entry.szModule).eq_ignore_ascii_case("binkw32.dll") {
                paths.push(super::location(root, Path::new(&text(&entry.szExePath))));
            }
            ok = Module32NextW(snap.as_raw_handle(), &mut entry);
        }
        let error = GetLastError();
        if error != ERROR_NO_MORE_FILES {
            return Err(error);
        }
    }
    Ok(if paths.is_empty() {
        "нет в списке модулей".into()
    } else {
        paths.join(", ")
    })
}

pub(super) fn sample(root: &Path) -> Vec<String> {
    let mut lines = Vec::new();
    let mut owners = Vec::new();
    unsafe {
        let mut window = null_mut();
        loop {
            window = FindWindowExW(null_mut(), window, null(), windows_sys::w!("Bink Error"));
            if window.is_null() {
                break;
            }
            let mut pid = 0;
            if IsWindowVisible(window) != 0 && GetWindowThreadProcessId(window, &mut pid) != 0 {
                owners.push(pid);
            }
        }
    }
    match snapshot(TH32CS_SNAPPROCESS, 0) {
        Err(e) => lines.push(format!("Список процессов недоступен (код {e})")),
        Ok(snap) => unsafe {
            let mut entry: PROCESSENTRY32W = zeroed();
            entry.dwSize = size_of::<PROCESSENTRY32W>() as u32;
            let mut ok = Process32FirstW(snap.as_raw_handle(), &mut entry);
            while ok != 0 {
                let pid = entry.th32ProcessID;
                let name = text(&entry.szExeFile);
                let owner = owners.contains(&pid);
                if owner {
                    owners.retain(|&id| id != pid);
                }
                let game = name.eq_ignore_ascii_case("Gothic2.exe")
                    && match is_game(root, pid) {
                        Ok(found) => found,
                        Err(e) => {
                            lines
                                .push(format!("Gothic2.exe PID {pid} · путь недоступен (код {e})"));
                            false
                        }
                    };
                if owner || game {
                    let dll = modules(root, pid)
                        .unwrap_or_else(|e| format!("список модулей недоступен (код {e})"));
                    if owner {
                        lines.push(format!("Окно Bink Error · {name} PID {pid} · DLL: {dll}"));
                    }
                    if game {
                        lines.push(format!("Игра · {name} PID {pid} · DLL: {dll}"));
                    }
                }
                ok = Process32NextW(snap.as_raw_handle(), &mut entry);
            }
            let error = GetLastError();
            if error != ERROR_NO_MORE_FILES {
                lines.push(format!("Не удалось прочитать все процессы (код {error})"));
            }
        },
    }
    for pid in owners {
        lines.push(format!("Окно Bink Error · PID {pid} · процесс недоступен"));
    }
    lines
}
