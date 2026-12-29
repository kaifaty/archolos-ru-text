use crate::font::{checked, closed, ensure, hash, stage};
use std::{
    fs,
    io::{self, Cursor, Read},
    path::{Path, PathBuf},
};
struct Plugin {
    file: &'static str,
    dll: &'static str,
    size: u64,
    digest: &'static str,
    drive: &'static str,
    alt_size: u64,
    alt: &'static str,
}
pub const COUNT: usize = 11;
pub const AUTO_LOOT: usize = 10;
const AUTO_HASH: &str = "18d746467ab0f25f6816209de480379d949ba6cf23dfb0c8d2b94ac89a13fe5a";

pub fn other_loot(i: usize) -> Option<usize> {
    match i {
        0 => Some(AUTO_LOOT),
        AUTO_LOOT => Some(0),
        _ => None,
    }
}

const ALL: [Plugin; COUNT] = [
    Plugin {
        file: "Union_QuickLoot.vdf",
        dll: "Union_QuickLoot.dll",
        size: 275658,
        digest: "211ab144842898558d5e5e630519e21aa9a86033e78d7d40a808eec97e5ea926",
        drive: "1ouhepPp6v1_Cd_tfdPvOqEa2j5YTxcLU",
        alt_size: 275658,
        alt: "211ab144842898558d5e5e630519e21aa9a86033e78d7d40a808eec97e5ea926",
    },
    Plugin {
        file: "Hedin_Union_Gothic_ScreenInfo.vdf",
        dll: "Union_Gothic_Screen_Info.dll",
        size: 536726,
        digest: "3f274a45d38e513cbed6ba554a83b0845bc6337562f6ba29f91781cc2b84899e",
        drive: "1egGcwtcasDny8-dsSBbCJmshOEvouJUx",
        alt_size: 544462,
        alt: "9a72de2bbafbf14e17990b782cc0aea1a3c4777e3608ef6f85870f517b7ab9c6",
    },
    Plugin {
        file: "Hedin_Union_XP_Bar.vdf",
        dll: "Union_XP_Bar.dll",
        size: 687071,
        digest: "13b3384b86f026a351d6ea2eca7df8c5b5aa4b9141b389ee09631e321f3018e8",
        drive: "1S3ZDxVbSzc1NSDz5UhIRhhWsaLhQo6-L",
        alt_size: 686279,
        alt: "d665a453fd6d6cf13bca470466023b281332454b3798903c5d2c1612a05dbac1",
    },
    Plugin {
        file: "zSavesBackuper.vdf",
        dll: "zSavesBackuper.dll",
        size: 209771,
        digest: "f8fa5212d1aecedc7356ece91d13f5db683ae671e542bc5277c8ed09bc58148e",
        drive: "1QdBeIzV5hyMKQ2sYAF8rQO7zQ_XAvnSy",
        alt_size: 209771,
        alt: "f8fa5212d1aecedc7356ece91d13f5db683ae671e542bc5277c8ed09bc58148e",
    },
    Plugin {
        file: "Hedin_Union_Adv_Inventory.vdf",
        dll: "Union_Adv_Inventory.dll",
        size: 3236750,
        digest: "80604070b9215aac23aa142a9e7245e23bce9f2cc03bd8d752c9d7fc566c6352",
        drive: "1irzwXRygAwtJkV71EooTdvJam3pxALgX",
        alt_size: 3237217,
        alt: "7fc7a164dc194245568e133b3be5a40d848cb03dff7a50b184cdf4609047f26e",
    },
    Plugin {
        file: "Hedin_Union_Thief_Helper.vdf",
        dll: "Union_Thief_Helper.dll",
        size: 1354978,
        digest: "5b5eebdbee82a72b3d2cbe9005f64de6ce6ba4a8b417b5108cad57a06696d1db",
        drive: "1oteK9Jd_tRmj22DSVZppHGpYUCaCyKAc",
        alt_size: 1960910,
        alt: "58393bd378dc73f76ad3f0564012ae383854ed0f81d41b4d826294a90609ea62",
    },
    Plugin {
        file: "Hedin_Union_Hitpoints_Monitor.vdf",
        dll: "Union_Hitpoints_Monitor.dll",
        size: 390682,
        digest: "e14ad9b6075d9e482f857541f861417ccd20660f436d67f3535fb3a67f4041bd",
        drive: "1tugkZPfyN9hWhwvM1MxupdqdC2KbmXBA",
        alt_size: 390736,
        alt: "58bfcf662d431c57bf16ed559bf5a6f7d45b35f2ab0c467781d4da727b302bd9",
    },
    Plugin {
        file: "zNoFriendlyFire.vdf",
        dll: "zNoFriendlyFire.dll",
        size: 313806,
        digest: "7a00d87916c1e551702c3a38676e1ea5a6f6b8cf24b7a880586f46fcee929348",
        drive: "1s7jpYLBGvw9d4jxhRE6YvJ7_s8jDoK3l",
        alt_size: 313806,
        alt: "7a00d87916c1e551702c3a38676e1ea5a6f6b8cf24b7a880586f46fcee929348",
    },
    Plugin {
        file: "Hedin_Union_Vob_Locator.vdf",
        dll: "Union_Item_Locator.dll",
        size: 2234983,
        digest: "2d14644aa12c2015edb6268d75536ce221ccaf69c47e4f19d3d0ddd4e1b1829e",
        drive: "1msrOtwhAnl7QZU2Xwnskdkh0EeKwUDST",
        alt_size: 2237370,
        alt: "e9c54a51e0bb3d65981f29d7727e038a49d66bc6e5506ed1175467b5c6256df2",
    },
    Plugin {
        file: "zGamePad.vdf",
        dll: "zGamePad.dll",
        size: 1157402,
        digest: "192f5dcf3087ab47577bf7d011ef5ed651d980e5246ebc9a8d87e00c4d5f6ec0",
        drive: "1zRhqB0C_RCo5KiwX_d7ig38450TuL-Fk",
        alt_size: 1157402,
        alt: "192f5dcf3087ab47577bf7d011ef5ed651d980e5246ebc9a8d87e00c4d5f6ec0",
    },
    Plugin {
        file: "Hedin_Union_AutoQuickLoot.vdf",
        dll: "Hedin_AutoQuickLoot.dll",
        size: 1401956,
        digest: AUTO_HASH,
        drive: "",
        alt_size: 1401956,
        alt: AUTO_HASH,
    },
];
#[derive(Clone, Copy, PartialEq, Debug)]
pub enum Status {
    Off,
    On,
    External,
    Repair,
}
fn unpack(data: &[u8], name: &str) -> io::Result<Vec<u8>> {
    let mut zip = zip::ZipArchive::new(Cursor::new(data))?;
    let mut buf = Vec::new();
    zip.by_name(name)?.take(16_000_000).read_to_end(&mut buf)?;
    Ok(buf)
}
fn fetch(url: &str, size: u64, digest: &str) -> io::Result<Vec<u8>> {
    let mut data = Vec::new();
    let mut response = crate::files::request(url, 0)?;
    crate::files::transfer(
        &mut response.body_mut().as_reader().take(size + 1),
        &mut data,
        Some(url),
        0,
        size,
    )?;
    ensure(
        data.len() as u64 == size && hash(&data) == digest,
        "Не совпала контрольная сумма загрузки",
    )?;
    Ok(data)
}
fn cache() -> io::Result<PathBuf> {
    let root = std::env::var_os("LOCALAPPDATA")
        .map(PathBuf::from)
        .or_else(|| std::env::var_os("HOME").map(|p| PathBuf::from(p).join(".cache")))
        .ok_or_else(|| io::Error::other("Нет папки кеша"))?;
    Ok(root.join("Archolos-RU/Union"))
}
fn union_enabled(root: &Path) -> io::Result<()> {
    checked(&root.join("System"))?;
    let ini = root.join("System/SystemPack.ini");
    checked(&ini)?;
    let bytes = fs::read(ini)?;
    let mut plugins = false;
    let mut enabled = None;
    for raw in String::from_utf8_lossy(&bytes)
        .trim_start_matches(char::from_u32(0xfeff).unwrap())
        .lines()
    {
        let line = raw.split(';').next().unwrap().trim();
        if line.starts_with('[') {
            plugins = line.eq_ignore_ascii_case("[PLUGINS]")
        }
        if plugins
            && let Some((name, value)) = line.split_once('=')
            && name.trim().eq_ignore_ascii_case("UseVDFS")
        {
            ensure(
                enabled.is_none(),
                "Проверьте дубликаты UseVDFS в SystemPack.ini",
            )?;
            enabled = Some(value.trim() == "1" || value.trim().eq_ignore_ascii_case("true"));
        }
    }
    ensure(enabled == Some(true), "Включите UseVDFS в SystemPack.ini")
}
impl Plugin {
    fn paths(&self, root: &Path) -> (PathBuf, PathBuf) {
        (
            root.join("Data/Plugins").join(self.file),
            root.join(format!("Archolos-RU-{}.installed", self.file)),
        )
    }
    fn accepts(&self, h: &str) -> bool {
        h == self.digest || h == self.alt
    }
    fn verify(&self, file: &Path) -> io::Result<String> {
        checked(file)?;
        let n = fs::metadata(file)?.len();
        ensure(
            n == self.size || n == self.alt_size,
            "Размер плагина изменился",
        )?;
        let h = hash(&fs::read(file)?);
        ensure(self.accepts(&h), "Плагин был изменён")?;
        Ok(h)
    }
    fn status(&self, root: &Path) -> io::Result<Status> {
        let (file, marker) = self.paths(root);
        let dir = root.join("Data/Plugins");
        if dir.try_exists()? {
            checked(&dir)?;
        }
        let legacy = root.join("Data").join(self.file);
        if root.join("System/Autorun").join(self.dll).try_exists()?
            || (legacy.try_exists()? && file.try_exists()?)
        {
            return Ok(Status::External);
        }
        let file = if legacy.try_exists()? { legacy } else { file };
        if !marker.try_exists()? {
            return Ok(if file.try_exists()? {
                Status::External
            } else {
                Status::Off
            });
        }
        checked(&marker)?;
        ensure(
            fs::metadata(&marker)?.len() < 128,
            "Неизвестный формат записи плагина",
        )?;
        let h = fs::read_to_string(marker)?;
        let h = h.trim_start_matches('\u{feff}');
        ensure(self.accepts(h), "Повреждена запись плагина")?;
        if !file.try_exists()? {
            return Ok(Status::Repair);
        }
        ensure(
            self.verify(&file)? == h,
            "Версия плагина не совпадает с записью",
        )?;
        Ok(Status::On)
    }
    fn download(&self, alt: bool) -> io::Result<Vec<u8>> {
        let drive = format!(
            "https://drive.usercontent.google.com/download?export=download&id={}&confirm=t",
            self.drive
        );
        if self.file == "zGamePad.vdf" {
            // Workshop 39510/2793815202. The Sefaris file matches the incompatible .bak.
            if !alt {
                #[cfg(windows)]
                {
                    use winreg::{RegKey, enums::HKEY_CURRENT_USER};
                    let steam: String = RegKey::predef(HKEY_CURRENT_USER)
                        .open_subkey(r"Software\Valve\Steam")?
                        .get_value("SteamPath")?;
                    for library in crate::game::libraries(Path::new(&steam)) {
                        let path = library.join(
                            "steamapps/workshop/content/39510/2793815202/Data/Plugins/zGamePad.vdf",
                        );
                        if self.verify(&path).is_ok() {
                            return fs::read(path);
                        }
                    }
                }
                return Err(io::Error::other(
                    "Нет совместимой версии zGamePad в мастерской",
                ));
            }
            return fetch(&drive, self.size, self.digest).map_err(|e| {
                io::Error::other(format!("Не удалось получить zGamePad. Установите плагин из мастерской Gothic II (2793815202) или повторите загрузку. {e}"))
            });
        }
        if self.file == "zNoFriendlyFire.vdf" {
            // Verified self-extractor is read as data only.
            let package = if alt {
                fetch(
                    &drive,
                    13989141,
                    "4f435d2aa320b81bfd38d51697d1c2e63f45e1b950628589abb68ff196e8acb9",
                )?
            } else {
                unpack(
                    &fetch(
                        "https://worldofplayers.ru/attachments/122943/",
                        13985726,
                        "6881d2aab98550fd26707bdbaea10c2a1504e998952e2998b32884abda61aa09",
                    )?,
                    "zNoFriendlyFire.exe",
                )?
            };
            ensure(package.len() > 4, "Повреждён пакет")?;
            let end = package.len() - 4;
            let len = u32::from_le_bytes(package[end..].try_into().unwrap()) as usize;
            ensure(len <= end, "Повреждён архив")?;
            let inner = unpack(&package[end - len..end], "zNoFriendlyFire.zip")?;
            let bytes = unpack(&inner, "Data/zNoFriendlyFire.vdf")?;
            ensure(hash(&bytes) == self.digest, "Повреждён плагин")?;
            return Ok(bytes);
        }
        if alt {
            fetch(&drive, self.alt_size, self.alt)
        } else {
            fetch(
                &format!("https://storage.sefaris.eu/static/{}?v=1", self.file),
                self.size,
                self.digest,
            )
        }
    }
    fn prepare(&self, dir: &Path) -> io::Result<Vec<u8>> {
        fs::create_dir_all(dir)?;
        checked(dir)?;
        let file = dir.join(self.file);
        if self.verify(&file).is_ok() {
            return fs::read(file);
        }
        let data = self.download(false).or_else(|e| {
            if self.drive.is_empty() {
                Err(e)
            } else {
                crate::files::checkpoint()?;
                crate::files::component(&format!(
                    "{} · резервный источник",
                    self.file.trim_end_matches(".vdf")
                ));
                self.download(true).map_err(|second| {
                    io::Error::other(format!("{e}. Резервный источник · {second}"))
                })
            }
        })?;
        let tmp = dir.join(format!("{}.{}.tmp", self.file, std::process::id()));
        stage(&tmp, &data)?;
        fs::rename(tmp, file)?;
        Ok(data)
    }
    fn change(&self, root: &Path, old: Status, dir: &Path) -> io::Result<()> {
        crate::files::checkpoint()?;
        checked(root)?;
        checked(&root.join("Data"))?;
        ensure(
            self.status(root)? == old && old != Status::External,
            "Состояние плагина изменилось",
        )?;
        let (file, marker) = self.paths(root);
        if old == Status::On {
            closed()?;
            // Recovery and deferred migrations can still refer to the old location.
            let legacy = root.join("Data").join(self.file);
            let file = if legacy.try_exists()? { legacy } else { file };
            ensure(self.status(root)? == Status::On, "Плагин изменился")?;
            let backup = marker.with_extension("removing");
            ensure(!backup.try_exists()?, "Обнаружена незавершённая операция")?;
            fs::rename(&file, &backup)?;
            if let Err(e) = fs::remove_file(&marker) {
                fs::rename(backup, file)?;
                return Err(e);
            }
            return fs::remove_file(backup);
        }
        let check_loot = || -> io::Result<()> {
            if let Some(other) = ALL
                .iter()
                .position(|p| p.file == self.file)
                .and_then(other_loot)
            {
                ensure(
                    matches!(ALL[other].status(root)?, Status::Off | Status::Repair),
                    "Сначала отключите другой QuickLoot",
                )?;
            }
            Ok(())
        };
        check_loot()?;
        for f in [
            "Data/Union.vdf",
            "System/Union.patch",
            "Data/KM_Plugins.mod",
        ] {
            ensure(root.join(f).is_file(), "Проверьте штатные файлы Union")?
        }
        union_enabled(root)?;
        let bytes = self.prepare(dir)?;
        crate::files::checkpoint()?;
        crate::files::phase("Установка плагина");
        let digest = hash(&bytes);
        ensure(self.accepts(&digest), "Кеш изменился")?;
        closed()?;
        ensure(self.status(root)? == old, "Папка игры изменилась")?;
        check_loot()?;
        crate::files::mkdir(&root.join("Data/Plugins"))?;
        let ini = root.join("System/Gothic.ini");
        let mut undo = None;
        let gamepad = self.file == "zGamePad.vdf";
        if gamepad || self.file == "zSavesBackuper.vdf" {
            checked(&ini)?;
            let before = fs::read(&ini)?;
            let (section, preset): (&str, &[u8]) = if gamepad {
                ("[ZGAMEPAD]", b"[ZGAMEPAD]\r\nEnabled=1\r\nVersion=1\r\n")
            } else {
                ("[ZSAVESBACKUPER]",b"[ZSAVESBACKUPER]\r\nBackupToDirPath=\\Archolos-RU-Backups\\\r\nBackupToDirLimit=10\r\nBackupToSlotMin=10\r\nBackupToSlotMax=1\r\n")
            };
            let upper = String::from_utf8_lossy(&before)
                .to_ascii_uppercase()
                .replace([' ', '\t'], "");
            if upper.contains(section) {
                if gamepad {
                    ensure(
                        upper.matches(section).count() == 1
                            && crate::files::get(&upper, "ZGAMEPAD", "Enabled") != Some("0"),
                        "Проверьте раздел [ZGAMEPAD] в Gothic.ini и задайте Enabled=1",
                    )?;
                } else {
                    ensure(
                        upper.matches("[ZSAVESBACKUPER]").count() == 1
                            && before.windows(preset.len()).any(|x| x == preset),
                        "Проверьте свои настройки zSavesBackuper",
                    )?;
                }
            } else {
                let mut next = before.clone();
                next.extend_from_slice(b"\r\n");
                next.extend_from_slice(preset);
                let fresh = ini.with_extension("ini.aru-new");
                stage(&fresh, &next)?;
                ensure(fs::read(&ini)? == before, "Gothic.ini изменился")?;
                fs::rename(fresh, &ini)?;
                undo = Some((before, next))
            }
        }
        let result = (|| -> io::Result<()> {
            let part = file.with_extension("vdf.aru-new");
            stage(&part, &bytes)?;
            let mark = marker.with_extension("installed.tmp");
            stage(&mark, digest.as_bytes())?;
            if let Err(e) = fs::rename(mark, &marker) {
                fs::remove_file(part)?;
                return Err(e);
            }
            // A hard link publishes the complete archive only if the destination is absent.
            if let Err(e) = fs::hard_link(&part, &file) {
                if old == Status::Off {
                    fs::remove_file(marker)?
                }
                fs::remove_file(part)?;
                return Err(e);
            }
            fs::remove_file(part)?;
            Ok(())
        })();
        if result.is_err()
            && !file.exists()
            && let Some((before, next)) = undo
            && fs::read(&ini)? == next
        {
            let undo = ini.with_extension("ini.aru-undo");
            stage(&undo, &before)?;
            fs::rename(undo, ini)?;
        }
        result
    }
}
// MoveFileW never replaces a competing destination. Both paths are on
// the same volume since we reject junctions under Data.
#[cfg(windows)]
fn move_archive(old: &Path, new: &Path) -> io::Result<()> {
    use std::os::windows::ffi::OsStrExt;
    #[link(name = "kernel32")]
    unsafe extern "system" {
        fn MoveFileW(from: *const u16, to: *const u16) -> i32;
    }
    let wide = |p: &Path| p.as_os_str().encode_wide().chain([0]).collect::<Vec<_>>();
    let (from, to) = (wide(old), wide(new));
    // SAFETY: Both NUL-terminated buffers live until the call returns.
    if unsafe { MoveFileW(from.as_ptr(), to.as_ptr()) } == 0 {
        return Err(io::Error::last_os_error());
    }
    Ok(())
}

#[cfg(not(windows))]
fn move_archive(old: &Path, new: &Path) -> io::Result<()> {
    fs::hard_link(old, new)?;
    if let Err(e) = fs::remove_file(old) {
        fs::remove_file(new)?;
        return Err(e);
    }
    Ok(())
}

pub fn migrate(root: &Path) -> io::Result<usize> {
    let data = root.join("Data");
    checked(root)?;
    checked(&data)?;
    let mut moved = 0;
    let mut failed = None;
    for plugin in &ALL {
        let old = data.join(plugin.file);
        let (new, marker) = plugin.paths(root);
        if !marker.try_exists()? || !old.try_exists()? {
            continue;
        }
        if moved == 0 {
            closed()?;
            union_enabled(root)?;
            crate::files::mkdir(&data.join("Plugins"))?;
        }
        // status checks the marker, hash and conflicting VDF/DLL copies.
        if !matches!(plugin.status(root), Ok(Status::On)) || !old.try_exists()? {
            continue;
        }
        match move_archive(&old, &new) {
            Ok(()) => moved += 1,
            Err(e) => failed = Some(io::Error::other(format!("{}: {e}", plugin.file))),
        }
    }
    failed.map_or(Ok(moved), Err)
}

pub fn states(root: &Path) -> [Status; COUNT] {
    std::array::from_fn(|i| ALL[i].status(root).unwrap_or(Status::External))
}
pub fn needed(i: usize) -> u64 {
    let p = &ALL[i];
    if cache().is_ok_and(|d| p.verify(&d.join(p.file)).is_ok()) {
        0
    } else if i == 7 {
        13985726
    } else {
        p.size
    }
}
pub fn change(root: &Path, i: usize, old: Status) -> io::Result<()> {
    ALL[i].change(root, old, &cache()?)
}

#[cfg(test)]
mod tests {
    use super::*;
    fn check_upgrade(
        root: &Path,
        kind: crate::owned::Kind,
        first: u8,
        detect: impl Fn() -> io::Result<()>,
    ) -> io::Result<()> {
        let dll = kind.module(root);
        let ini = kind.settings(root);
        let current = fs::read(&dll)?;
        let config = fs::read(&ini)?;
        if let Some(dir) = std::env::var_os("ARU_UPGRADE_FIXTURES") {
            for release in first..=12 {
                let old = Path::new(&dir)
                    .join(format!("02{release}"))
                    .join(dll.file_name().unwrap());
                fs::copy(&old, &dll)?;
                detect()?;
                crate::upgrade_plugins(root)?;
                assert!(fs::read(&dll)? == current);
                assert!(!kind.upgrade(root)?);
                assert_eq!(fs::read(&ini)?, config);
                detect()?;
                println!("0.2.{release} {kind:?} upgrade verified");
            }
        }
        let mut unknown = current.clone();
        unknown[0] ^= 1;
        fs::write(&dll, &unknown)?;
        assert!(!crate::owned::missing(&detect().unwrap_err()));
        assert!(!kind.upgrade(root)?);
        assert!(kind.repair(root).is_err());
        assert!(fs::read(&dll)? == unknown);
        fs::remove_file(&dll)?;
        assert!(crate::owned::missing(&detect().unwrap_err()));
        assert!(!kind.upgrade(root)?);
        fs::write(&ini, b"invalid")?;
        assert!(!crate::owned::missing(&detect().unwrap_err()));
        assert!(kind.repair(root).is_err());
        assert!(!dll.exists());
        fs::write(&ini, &config)?;
        kind.repair(root)?;
        assert!(fs::read(&dll)? == current);
        assert_eq!(fs::read(&ini)?, config);
        detect()
    }

    #[test]
    #[ignore = "requires ARCHOLOS_TEST_PLUGINS"]
    fn cache_repair_and_external_file() -> io::Result<()> {
        let temp = tempfile::tempdir()?;
        if std::env::var_os("ARU_CHECK_SOURCES").is_some() {
            let mut failed = Vec::new();
            for p in ALL.iter() {
                match p.prepare(&temp.path().join("online")) {
                    Ok(data) => println!("{} verified {}", p.file, data.len()),
                    Err(e) => failed.push(format!("{} {e}", p.file)),
                }
            }
            assert!(failed.is_empty(), "{failed:?}");
        }

        let root = temp.path().join("Архолос");
        let dir = temp.path().join("cache");
        for p in [root.join("System"), root.join("Data"), dir.clone()] {
            fs::create_dir_all(p)?;
        }
        for p in [
            "Data/Union.vdf",
            "System/Union.patch",
            "Data/KM_Plugins.mod",
        ] {
            fs::write(root.join(p), [])?;
        }
        fs::write(root.join("System/Gothic.ini"), b"[GAME]\r\n")?;
        {
            use crate::input::{self, Config};
            let off = Config::default();
            let on = Config {
                enabled: true,
                ..off
            };
            let custom = Config {
                x: 80,
                y: 120,
                ..on
            };
            let pack = root.join("System/SystemPack.ini");
            let original = b"[MOUSE]\r\nEnableWrapper = 1 ; keep\r\n";
            fs::write(&pack, original)?;
            let other = root.join("Data/Union_GRawInput.vdf");
            fs::write(&other, [])?;
            assert!(input::apply(&root, off, on).is_err());
            assert_eq!(fs::read(&pack)?, original);
            fs::remove_file(other)?;
            input::apply(&root, off, on)?;
            assert_eq!(fs::read(&pack)?, b"[MOUSE]\r\nEnableWrapper = 0 ; keep\r\n");
            input::apply(&root, on, custom)?;
            assert_eq!(input::detect(&root)?, custom);
            check_upgrade(&root, crate::owned::Kind::Input, 10, || {
                input::detect(&root).map(|_| ())
            })?;
            assert_eq!(input::detect(&root)?, custom);
            input::apply(&root, custom, off)?;
            assert_eq!(input::detect(&root)?, off);
            assert_eq!(fs::read(&pack)?, original);
            fs::write(&pack, "[MOUSE]\r\nEnableWrapper=0\r\n")?;
            input::apply(&root, off, on)?;
            fs::write(&pack, original)?;
            assert!(input::apply(&root, on, custom).is_err());
            input::apply(&root, on, off)?;
            assert_eq!(fs::read(&pack)?, original);
        }
        use crate::regen::{self, Config};
        let off = Config::default();
        let on = Config {
            enabled: true,
            ..off
        };
        let custom = Config {
            hp: 0,
            mana: 7,
            mana_interval: 2,
            combat: true,
            damage_delay: 12,
            magic_delay: 0,
            ..on
        };
        for (before, after) in [(off, on), (on, custom), (custom, off)] {
            regen::apply(&root, before, after)?;
            assert_eq!(regen::detect(&root)?, after);
            if after == custom {
                check_upgrade(&root, crate::owned::Kind::Regeneration, 8, || {
                    regen::detect(&root).map(|_| ())
                })?;
                assert_eq!(regen::detect(&root)?, custom);
            }
        }
        {
            use crate::console::{self, Config};
            let off = Config::default();
            let on = Config {
                enabled: true,
                ..off
            };
            let custom = Config {
                grave: true,
                hints: false,
                commands: true,
                ..on
            };
            let helper = root.join("Data/Union_MarvinHelper.vdf");
            fs::write(&helper, [])?;
            assert!(console::apply(&root, off, on).is_err());
            assert_eq!(console::detect(&root)?, off);
            fs::remove_file(helper)?;
            console::apply(&root, off, on)?;
            assert_eq!(console::detect(&root)?, on);
            let ini = root.join("System/ArcholosConsole.ini");
            let original = fs::read(&ini)?;
            fs::write(&ini, b"[ArcholosConsole]\r\nVersion=2\r\n")?;
            assert!(console::apply(&root, on, off).is_err());
            fs::write(&ini, original)?;
            console::apply(&root, on, custom)?;
            assert_eq!(console::detect(&root)?, custom);
            check_upgrade(&root, crate::owned::Kind::Console, 9, || {
                console::detect(&root).map(|_| ())
            })?;
            assert_eq!(console::detect(&root)?, custom);
            console::apply(&root, custom, off)?;
            assert_eq!(console::detect(&root)?, off);
            let module = root.join("System/Autorun/ArcholosConsole.dll");
            fs::write(&module, b"external")?;
            assert!(console::apply(&root, off, on).is_err());
            assert_eq!(fs::read(module)?, b"external");
        }
        let external = root.join("System/Autorun/ArcholosRegeneration.dll");
        fs::write(&external, b"external")?;
        assert!(regen::apply(&root, off, on).is_err());
        assert_eq!(fs::read(external)?, b"external");
        for (i, p) in ALL.iter().enumerate().filter(|(i, p)| {
            std::env::var_os("ARU_ALL_PLUGINS").is_some()
                || *i < 4
                || *i == AUTO_LOOT
                || p.file == "zGamePad.vdf" && std::env::var_os("ARU_TEST_GAMEPAD").is_some()
        }) {
            let (file, marker) = p.paths(&root);
            let ini = root.join("System/SystemPack.ini");
            fs::write(&ini, "[PLUGINS]\r\nUseVDFS=0")?;
            assert!(p.change(&root, Status::Off, &dir).is_err());
            fs::write(ini, "[PLUGINS]\r\nUseVDFS=1")?;
            let cached = dir.join(p.file);
            fs::copy(
                if p.file == "zGamePad.vdf"
                    && let Some(pad) = std::env::var_os("ARU_TEST_GAMEPAD")
                {
                    PathBuf::from(pad)
                } else {
                    PathBuf::from(std::env::var_os("ARCHOLOS_TEST_PLUGINS").unwrap()).join(p.file)
                },
                &cached,
            )?;
            p.verify(&cached)?;
            p.change(&root, Status::Off, &dir)?;
            assert_eq!(states(&root)[i], Status::On);
            assert_eq!(file, root.join("Data/Plugins").join(p.file));
            let old = root.join("Data").join(p.file);
            fs::rename(&file, &old)?;
            assert_eq!(states(&root)[i], Status::On);
            fs::write(&file, b"external")?;
            assert_eq!(migrate(&root)?, 0);
            assert_eq!(states(&root)[i], Status::External);
            assert_eq!(fs::read(&file)?, b"external");
            fs::remove_file(&file)?;
            let digest = fs::read(&marker)?;
            fs::write(&marker, b"unknown")?;
            assert_eq!(migrate(&root)?, 0);
            fs::write(&marker, digest)?;
            assert_eq!(migrate(&root)?, 1);
            assert_eq!(migrate(&root)?, 0);
            assert!(!old.exists());
            assert_eq!(states(&root)[i], Status::On);
            if p.file == "zGamePad.vdf" {
                let cfg = crate::files::ini(&root.join("System/Gothic.ini"))?;
                assert_eq!(crate::files::get(&cfg, "ZGAMEPAD", "Enabled"), Some("1"));
                assert_eq!(crate::files::get(&cfg, "ZGAMEPAD", "Version"), Some("1"));
            }
            if let Some(other) = other_loot(i) {
                assert!(
                    ALL[other]
                        .change(&root, Status::Off, &dir)
                        .unwrap_err()
                        .to_string()
                        .contains("QuickLoot")
                );
                assert_eq!(states(&root)[other], Status::Off);
            }
            fs::remove_file(&file)?;
            assert_eq!(states(&root)[i], Status::Repair);
            p.change(&root, Status::Repair, &dir)?;
            assert_eq!(fs::read(&file)?, fs::read(cached)?);
            if i == 0 {
                fs::rename(&file, &old)?;
                fs::write(root.join("System/SystemPack.ini"), "[PLUGINS]\r\nUseVDFS=0")?;
                assert!(migrate(&root).is_err());
            }
            p.change(&root, Status::On, &dir)?;
            assert!(!old.exists() && !file.exists() && !marker.exists());
            fs::write(&file, b"third party")?;
            assert_eq!(states(&root)[i], Status::External);
            assert!(p.change(&root, Status::Off, &dir).is_err());
            assert_eq!(fs::read(&file)?, b"third party");
            if let Some(other) = other_loot(i) {
                assert!(
                    ALL[other]
                        .change(&root, Status::Off, &dir)
                        .unwrap_err()
                        .to_string()
                        .contains("QuickLoot")
                );
            }
            fs::remove_file(file)?;
        }
        Ok(())
    }
}
