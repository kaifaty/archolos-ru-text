use crate::{
    files::{Batch, bytes, get, ini, read, set, sum},
    font::{checked, ensure, hash},
};
use std::{fs, io, path::Path};

#[cfg(windows)]
const DLL: &[u8] = include_bytes!(concat!(env!("OUT_DIR"), "/ArcholosInput.dll"));
#[cfg(all(not(windows), not(test)))]
const DLL: &[u8] = &[];
#[cfg(all(not(windows), test))]
const DLL: &[u8] = b"input fixture";

const MODULE: &str = "System/Autorun/ArcholosInput.dll";
const SETTINGS: &str = "System/ArcholosInput.ini";
const SECTION: &str = "ArcholosInput";
const INVALID: &str = "Проверьте версию и содержимое ArcholosInput.ini";
const WRAPPER: &str = "EnableWrapper";

#[derive(Clone, Copy, Debug, PartialEq, Eq)]
pub struct Config {
    pub enabled: bool,
    pub x: u16,
    pub y: u16,
}

impl Default for Config {
    fn default() -> Self {
        Self { enabled: false, x: 100, y: 100 }
    }
}

fn valid_wrapper(value: &str) -> bool {
    matches!(value, "0" | "1" | "missing" | "no-section")
        || value.eq_ignore_ascii_case("true")
        || value.eq_ignore_ascii_case("false")
}

impl Config {
    fn encode(self, previous: &str) -> io::Result<String> {
        ensure(
            [self.x, self.y].into_iter().all(|v| (10..=300).contains(&v) && v % 10 == 0),
            "Чувствительность мыши должна быть от 10 до 300 % с шагом 10 %",
        )?;
        ensure(valid_wrapper(previous), INVALID)?;
        Ok(format!(
            "[ArcholosInput]\r\nVersion=1\r\nSensitivityX={}\r\nSensitivityY={}\r\nPreviousWrapper={previous}\r\n",
            self.x, self.y,
        ))
    }
}

fn installed(root: &Path) -> io::Result<(Config, String)> {
    let dll = root.join(MODULE);
    let path = root.join(SETTINGS);
    checked(&root.join("System"))?;
    let autorun = dll.parent().unwrap();
    if autorun.try_exists()? {
        checked(autorun)?;
    }
    if !dll.try_exists()? && !path.try_exists()? {
        return Ok((Config::default(), String::new()));
    }
    ensure(
        !DLL.is_empty() && sum(&dll)? == hash(DLL),
        "Неизвестная версия ArcholosInput.dll или файл отсутствует",
    )?;
    ensure(path.is_file() && path.metadata()?.len() < 512, INVALID)?;
    let data = read(&path)?;
    let text = std::str::from_utf8(&data).map_err(|_| io::Error::other(INVALID))?;
    let field = |key| get(text, SECTION, key).unwrap_or_default();
    let cfg = Config {
        enabled: true,
        x: field("SensitivityX").parse().unwrap_or_default(),
        y: field("SensitivityY").parse().unwrap_or_default(),
    };
    let previous = field("PreviousWrapper");
    ensure(cfg.encode(previous)? == text, INVALID)?;
    Ok((cfg, previous.to_owned()))
}

pub fn detect(root: &Path) -> io::Result<Config> {
    Ok(installed(root)?.0)
}

fn check_conflicts(root: &Path) -> io::Result<()> {
    for subdir in ["System", "System/Autorun", "Data", "Data/Plugins"] {
        let path = root.join(subdir);
        if !path.try_exists()? {
            continue;
        }
        checked(&path)?;
        for entry in fs::read_dir(path)? {
            let name = entry?.file_name().to_string_lossy().to_ascii_lowercase();
            if matches!(name.rsplit_once('.'), Some((_, "dll" | "vdf" | "mod")))
                && name.replace([' ', '_', '-'], "").contains("grawinput")
            {
                return Err(io::Error::other(format!(
                    "Конфликт с {name}. Сначала отключите GRawInput."
                )));
            }
        }
    }
    Ok(())
}

// Keep the original value across sensitivity edits. Never restore an entire stale INI.
fn wrapper(text: &str) -> io::Result<&str> {
    let count = text.lines().filter(|l| l.trim().eq_ignore_ascii_case("[MOUSE]")).count();
    let invalid = "Проверьте секцию [MOUSE] и EnableWrapper в SystemPack.ini";
    ensure(!text.contains('\0') && count <= 1, invalid)?;
    if count == 0 {
        return Ok("no-section");
    }
    let Some(value) = get(text, "MOUSE", WRAPPER) else {
        return Ok("missing");
    };
    let mut rest = text.to_owned();
    set(&mut rest, "MOUSE", WRAPPER, None);
    ensure(get(&rest, "MOUSE", WRAPPER).is_none(), invalid)?;
    ensure(!matches!(value, "missing" | "no-section"), invalid)?;
    Ok(value)
}

pub fn apply(root: &Path, expected: Config, desired: Config) -> io::Result<()> {
    let mut batch = Batch::new(root)?;
    let state = installed(root)?;
    ensure(state.0 == expected, "Настройки мыши изменились")?;
    if !expected.enabled && !desired.enabled {
        return Ok(());
    }
    let dll = root.join(MODULE);
    let settings = root.join(SETTINGS);
    let pack = root.join("System/SystemPack.ini");
    let original = ini(&pack)?;
    let mut next = original.clone();
    if desired.enabled {
        ensure(!DLL.is_empty(), "Плагин доступен в сборке Windows")?;
        ensure(
            root.join("Data/Union.vdf").is_file() && root.join("System/Union.patch").is_file(),
            "Проверьте штатные файлы Union",
        )?;
        check_conflicts(root)?;
        ensure(pack.is_file(), "Не найден SystemPack.ini")?;
        let current = wrapper(&original)?;
        let previous = if expected.enabled {
            ensure(current == "0", "EnableWrapper изменён. Отключите плагин мыши и включите снова.")?;
            state.1.as_str()
        } else {
            ensure(valid_wrapper(current), "Проверьте EnableWrapper в SystemPack.ini")?;
            current
        };
        set(&mut next, "MOUSE", WRAPPER, Some("0"));
        batch.put(&settings, desired.encode(previous)?.as_bytes())?;
        batch.put(&dll, DLL)?;
    } else {
        if wrapper(&original).ok() == Some("0") {
            match state.1.as_str() {
                "missing" | "no-section" => {
                    set(&mut next, "MOUSE", WRAPPER, None);
                    if state.1 == "no-section" && next.ends_with("[MOUSE]\r\n") {
                        next.truncate(next.len() - "[MOUSE]\r\n".len());
                    }
                }
                value => set(&mut next, "MOUSE", WRAPPER, Some(value)),
            }
        }
        batch.file(&dll, None)?;
        batch.file(&settings, None)?;
    }
    if next != original {
        batch.put(&pack, &bytes(&next))?;
    }
    ensure(installed(root)? == state && ini(&pack)? == original, "Папка игры изменилась")?;
    batch.commit()
}
