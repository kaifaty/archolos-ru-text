use crate::{
    files::{Batch, read, sum},
    font::{checked, ensure, hash},
};
use std::{fs, io, path::Path};

#[cfg(windows)]
const DLL: &[u8] = include_bytes!(concat!(env!("OUT_DIR"), "/ArcholosConsole.dll"));
#[cfg(all(not(windows), not(test)))]
const DLL: &[u8] = &[];
#[cfg(all(not(windows), test))]
const DLL: &[u8] = b"console fixture";

const MODULE: &str = "System/Autorun/ArcholosConsole.dll";
const SETTINGS: &str = "System/ArcholosConsole.ini";

#[derive(Clone, Copy, Debug, PartialEq, Eq)]
pub struct Config {
    pub enabled: bool,
    pub grave: bool,
    pub hints: bool,
    pub commands: bool,
}
impl Default for Config {
    fn default() -> Self {
        Self {
            enabled: false,
            grave: false,
            hints: true,
            commands: false,
        }
    }
}
impl Config {
    fn encode(self) -> String {
        format!(
            "[ArcholosConsole]\r\nVersion=1\r\nKey={}\r\nHints={}\r\nCommands={}\r\n",
            u8::from(self.grave),
            u8::from(self.hints),
            u8::from(self.commands),
        )
    }
    pub fn key(self) -> &'static str {
        if self.grave { "Ё / ~" } else { "Shift + F2" }
    }
}

pub fn detect(root: &Path) -> io::Result<Config> {
    let dll = root.join(MODULE);
    let ini = root.join(SETTINGS);
    checked(&root.join("System"))?;
    let autorun = dll.parent().unwrap();
    if autorun.try_exists()? {
        checked(autorun)?;
    }
    if !dll.try_exists()? && !ini.try_exists()? {
        return Ok(Config::default());
    }
    ensure(
        !DLL.is_empty() && sum(&dll)? == hash(DLL),
        "Неизвестная версия ArcholosConsole.dll или файл отсутствует",
    )?;
    let invalid = "Проверьте версию и содержимое ArcholosConsole.ini";
    ensure(ini.is_file() && ini.metadata()?.len() < 512, invalid)?;
    let bytes = read(&ini)?;
    let text = std::str::from_utf8(&bytes).map_err(|_| io::Error::other(invalid))?;
    let on = |key| crate::files::get(text, "ArcholosConsole", key) == Some("1");
    let cfg = Config {
        enabled: true,
        grave: on("Key"),
        hints: on("Hints"),
        commands: on("Commands"),
    };
    ensure(cfg.encode() == text, invalid)?;
    Ok(cfg)
}

fn check_conflicts(root: &Path) -> io::Result<()> {
    for subdir in ["System/Autorun", "Data", "Data/Plugins"] {
        let path = root.join(subdir);
        if !path.try_exists()? {
            continue;
        }
        checked(&path)?;
        for entry in fs::read_dir(path)? {
            let name = entry?.file_name().to_string_lossy().to_ascii_lowercase();
            if matches!(name.rsplit_once('.'), Some((_, "dll" | "vdf" | "mod")))
                && name.replace([' ', '_', '-'], "").contains("marvinhelper")
            {
                return Err(io::Error::other(format!(
                    "Конфликт с {name}. Сначала отключите Marvin Helper."
                )));
            }
        }
    }
    Ok(())
}

pub fn apply(root: &Path, expected: Config, desired: Config) -> io::Result<()> {
    let mut batch = Batch::new(root)?;
    let dll = root.join(MODULE);
    let ini = root.join(SETTINGS);
    ensure(detect(root)? == expected, "Настройки консоли изменились")?;
    if desired.enabled {
        ensure(!DLL.is_empty(), "Плагин доступен в сборке Windows")?;
        ensure(
            root.join("Data/Union.vdf").is_file() && root.join("System/Union.patch").is_file(),
            "Проверьте штатные файлы Union",
        )?;
        check_conflicts(root)?;
        batch.put(&ini, desired.encode().as_bytes())?;
        batch.put(&dll, DLL)?;
    } else if expected.enabled {
        batch.file(&dll, None)?;
        batch.file(&ini, None)?;
    }
    ensure(detect(root)? == expected, "Папка игры изменилась")?;
    batch.commit()
}
