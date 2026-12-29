use crate::{
    files::{Batch, read},
    font::{checked, ensure},
    owned::Kind,
};
use std::{fs, io, path::Path};

#[cfg(windows)]
pub(super) const DLL: &[u8] = include_bytes!(concat!(env!("OUT_DIR"), "/ArcholosConsole.dll"));
#[cfg(all(not(windows), not(test)))]
pub(super) const DLL: &[u8] = &[];
#[cfg(all(not(windows), test))]
pub(super) const DLL: &[u8] = b"console fixture";

const PLUGIN: Kind = Kind::Console;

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
    PLUGIN.detect(root, settings)
}

pub(super) fn settings(ini: &Path) -> io::Result<Config> {
    let invalid = "Проверьте версию и содержимое ArcholosConsole.ini";
    ensure(ini.is_file() && ini.metadata()?.len() < 512, invalid)?;
    let bytes = read(ini)?;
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

pub(super) fn check_conflicts(root: &Path) -> io::Result<()> {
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
    let dll = PLUGIN.module(root);
    let ini = PLUGIN.settings(root);
    ensure(detect(root)? == expected, "Настройки консоли изменились")?;
    if desired.enabled {
        PLUGIN.ready(root)?;
        batch.put(&ini, desired.encode().as_bytes())?;
        batch.put(&dll, DLL)?;
    } else if expected.enabled {
        batch.file(&dll, None)?;
        batch.file(&ini, None)?;
    }
    ensure(detect(root)? == expected, "Папка игры изменилась")?;
    batch.commit()
}
