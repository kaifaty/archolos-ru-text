use crate::{
    files::{Batch, read},
    font::ensure,
    owned::Kind,
};
use std::{io, path::Path};

#[cfg(windows)]
pub(super) const DLL: &[u8] = include_bytes!(concat!(env!("OUT_DIR"), "/ArcholosRegeneration.dll"));
#[cfg(all(not(windows), not(test)))]
pub(super) const DLL: &[u8] = &[];
#[cfg(all(not(windows), test))]
pub(super) const DLL: &[u8] = b"fixture";

const PLUGIN: Kind = Kind::Regeneration;

#[derive(Clone, Copy, Debug, PartialEq, Eq)]
pub struct Config {
    pub enabled: bool,
    pub hp: u32,
    pub mana: u32,
    pub hp_interval: u32,
    pub mana_interval: u32,
    pub combat: bool,
    pub damage_delay: u32,
    pub magic_delay: u32,
}
impl Default for Config {
    fn default() -> Self {
        Self {
            enabled: false,
            hp: 1,
            mana: 1,
            hp_interval: 5,
            mana_interval: 3,
            combat: false,
            damage_delay: 10,
            magic_delay: 5,
        }
    }
}
impl Config {
    fn encode(self) -> io::Result<String> {
        ensure(
            self.hp <= 10
                && self.mana <= 10
                && self.hp + self.mana > 0
                && (1..=30).contains(&self.hp_interval)
                && (1..=30).contains(&self.mana_interval)
                && self.damage_delay <= 60
                && self.magic_delay <= 60,
            "Проверьте параметры регенерации",
        )?;
        Ok(format!(
            "[ArcholosRegeneration]\r\nHealth={}\r\nMana={}\r\nHealthInterval={}\r\nManaInterval={}\r\nCombat={}\r\nDamageDelay={}\r\nMagicDelay={}\r\n",
            self.hp,
            self.mana,
            self.hp_interval,
            self.mana_interval,
            u32::from(self.combat),
            self.damage_delay,
            self.magic_delay
        ))
    }
}
pub fn detect(root: &Path) -> io::Result<Config> {
    PLUGIN.detect(root, settings)
}

pub(super) fn settings(ini: &Path) -> io::Result<Config> {
    let invalid = "Проверьте ArcholosRegeneration.ini";
    ensure(ini.is_file() && ini.metadata()?.len() < 512, invalid)?;
    let bytes = read(ini)?;
    let text = std::str::from_utf8(&bytes).map_err(|_| io::Error::other(invalid))?;
    let setting = |key| {
        crate::files::get(text, "ArcholosRegeneration", key)
            .and_then(|v| v.parse::<u32>().ok())
            .ok_or_else(|| io::Error::other(invalid))
    };
    let cfg = Config {
        enabled: true,
        hp: setting("Health")?,
        mana: setting("Mana")?,
        hp_interval: setting("HealthInterval")?,
        mana_interval: setting("ManaInterval")?,
        combat: setting("Combat")? == 1,
        damage_delay: setting("DamageDelay")?,
        magic_delay: setting("MagicDelay")?,
    };
    ensure(cfg.encode()? == text, invalid)?;
    Ok(cfg)
}
pub fn apply(root: &Path, expected: Config, desired: Config) -> io::Result<()> {
    let mut batch = Batch::new(root)?;
    let dll = PLUGIN.module(root);
    let ini = PLUGIN.settings(root);
    ensure(
        detect(root)? == expected,
        "Настройки регенерации изменились",
    )?;
    if desired.enabled {
        PLUGIN.ready(root)?;
        batch.put(&ini, desired.encode()?.as_bytes())?;
        batch.put(&dll, DLL)?;
    } else if expected.enabled {
        batch.file(&dll, None)?;
        batch.file(&ini, None)?;
    }
    ensure(detect(root)? == expected, "Папка игры изменилась")?;
    batch.commit()
}
