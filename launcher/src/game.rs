use std::{
    fs,
    path::{Path, PathBuf},
};
pub(crate) const ACF: &str = "appmanifest_1467450.acf";
const GOG: &str = "goggame-1565201708.info";
#[derive(Clone, Debug, PartialEq)]
pub enum Store {
    Steam,
    Testing,
    SteamNative,
    Gog,
    Folder,
    Recovery,
}
#[derive(Clone, Debug)]
pub struct Game {
    pub root: PathBuf,
    pub store: Store,
}
pub(crate) fn value<'a>(s: &'a str, key: &str) -> Option<&'a str> {
    s.lines().find_map(|line| {
        let mut parts = line.split('"');
        parts.next()?;
        if !parts.next()?.eq_ignore_ascii_case(key) {
            return None;
        }
        parts.next()?;
        parts.next()
    })
}
pub fn libraries(steam: &Path) -> Vec<PathBuf> {
    let mut folders = vec![steam.to_owned()];
    if let Ok(index) = fs::read_to_string(steam.join("steamapps/libraryfolders.vdf")) {
        folders.extend(
            index
                .lines()
                .filter_map(|line| value(line, "path"))
                .map(|s| PathBuf::from(s.replace("\\\\", "\\")))
                .filter(|p| p.is_absolute()),
        );
    }
    folders
}
pub fn locate(steam: &Path) -> Option<PathBuf> {
    let mut fallback = None;
    for dir in libraries(steam) {
        let apps = dir.join("steamapps");
        let Ok(s) = fs::read_to_string(apps.join(ACF)) else {
            continue;
        };
        let Some(name) = value(&s, "installdir") else {
            continue;
        };
        if name.is_empty() || name.contains(['/', '\\', ':']) || matches!(name, "." | "..") {
            continue;
        }
        let root = apps.join("common").join(name);
        if Game::inspect_root(&root)
            .is_ok_and(|g| matches!(g.store, Store::Steam | Store::Testing | Store::SteamNative))
        {
            return Some(root);
        }
        // Keep a useful error if none of the libraries has a complete installation.
        if fallback.is_none() || root.join("System/Gothic2.exe").is_file() {
            fallback = Some(root);
        }
    }
    fallback
}
#[cfg(windows)]
pub fn detect() -> Option<PathBuf> {
    use winreg::{RegKey, enums::*};
    for (h, key, field) in [
        (HKEY_CURRENT_USER, r"Software\Valve\Steam", "SteamPath"),
        (
            HKEY_LOCAL_MACHINE,
            r"SOFTWARE\WOW6432Node\Valve\Steam",
            "InstallPath",
        ),
        (HKEY_LOCAL_MACHINE, r"SOFTWARE\Valve\Steam", "InstallPath"),
    ] {
        if let Ok(path) = RegKey::predef(h)
            .open_subkey(key)
            .and_then(|k| k.get_value::<String, _>(field))
        {
            if let Some(game) = locate(Path::new(&path)) {
                return Some(game);
            }
        }
    }
    for key in [
        r"SOFTWARE\WOW6432Node\GOG.com\Games\1565201708",
        r"SOFTWARE\GOG.com\Games\1565201708",
    ] {
        if let Ok(path) = RegKey::predef(HKEY_LOCAL_MACHINE)
            .open_subkey(key)
            .and_then(|k| k.get_value::<String, _>("path"))
        {
            let root = PathBuf::from(path);
            if root.join(GOG).is_file() {
                return Some(root);
            }
        }
    }
    None
}
#[cfg(not(windows))]
pub fn detect() -> Option<PathBuf> {
    None
}
#[derive(Debug)]
pub enum GameError {
    Steam(&'static str, &'static str),
    Other(String),
}
impl From<String> for GameError {
    fn from(message: String) -> Self {
        Self::Other(message)
    }
}
const VERIFY: &str = "В свойствах игры откройте «Установленные файлы» → «Проверить целостность файлов игры». Дождитесь окончания загрузки и снова выберите папку игры.";
const PUBLIC: &str = "В свойствах игры откройте «Версии и бета-версии» и выберите основную версию Архолоса 2.0. Дождитесь обновления и снова выберите папку игры. Язык менять не нужно.";

pub fn steam_properties() -> std::io::Result<()> {
    if !cfg!(windows) {
        return Err(std::io::ErrorKind::Unsupported.into());
    }
    std::process::Command::new("explorer.exe")
        .arg("steam://gameproperties/1467450")
        .spawn()
        .map(|_| ())
}

fn testing(acf: &str) -> bool {
    value(acf, "BetaKey").is_some_and(|s| s.eq_ignore_ascii_case("publictesting"))
}

// A new Steam translation is safe to keep in place, not to patch with old scripts.
pub(crate) fn archive_size(path: &Path) -> Option<u64> {
    use std::io::Read;
    crate::font::checked(path).ok()?;
    let mut file = fs::File::open(path).ok()?;
    let meta = file.metadata().ok()?;
    if !meta.is_file() || !(296..=u32::MAX as u64).contains(&meta.len()) {
        return None;
    }
    let mut header = [0; 296];
    file.read_exact(&mut header).ok()?;
    header[256..]
        .starts_with(b"PSVDSC_V2.00")
        .then_some(meta.len())
}

fn native_russian(root: &Path, compact: &str) -> bool {
    let Some((depot, _)) = compact
        .split_once(r#""1467459"{"#)
        .and_then(|(_, tail)| tail.split_once('}'))
    else {
        return false;
    };
    let number = |name: &str| {
        depot
            .split_once(name)?
            .1
            .strip_prefix('"')?
            .split('"')
            .next()?
            .parse::<u64>()
            .ok()
    };
    let Some(manifest) = number(r#""manifest""#) else {
        return false;
    };
    if matches!(
        manifest,
        0 | 5141579198161183302 | 3746995019238733048 | 6845797264646423072
    ) {
        return false;
    }
    let data = root.join("Data");
    let mut total = 0u64;
    for name in &crate::packages::LEGACY[..3] {
        let Some(size) = archive_size(&data.join(name)) else {
            return false;
        };
        total += size;
    }
    number(r#""size""#) == Some(total)
}

fn validate_steam(root: &Path, acf: &str) -> Result<Store, GameError> {
    let en = root.join("Data/KM_ScriptsEN.mod").exists();
    let pl = root.join("Data/KM_ScriptsPL.mod").exists();
    let compact = acf.split_whitespace().collect::<String>();
    let has =
        |id: &str, manifest: &str| compact.contains(&format!(r#""{id}"{{"manifest""{manifest}""#));
    if value(acf, "buildid") == Some("27561147") || value(acf, "BetaKey") == Some("v1.2.11") {
        return Err(GameError::Steam("Выбрана версия 1.2.11", PUBLIC));
    }
    let public_test = testing(acf);
    let crowdin = value(acf, "buildid") == Some("27582660")
        && value(acf, "BetaKey") == Some("crowdin")
        && value(acf, "language") == Some("russian")
        && has("1467451", "189161924252818948")
        && has("1467459", "3746995019238733048");
    let language = value(acf, "language");
    let ru = compact.contains(r#""1467459"{"#);
    let common = compact.contains(r#""1467451"{"manifest""#);
    let mut store = Store::Steam;
    if ru && !has("1467459", "6845797264646423072") && !crowdin {
        if has("1467459", "5141579198161183302") {
            return Err(GameError::Steam(
                "Остался русский пакет версии 1.2.11",
                VERIFY,
            ));
        }
        if has("1467459", "3746995019238733048") {
            return Err(GameError::Steam(
                "Пакет Crowdin не совпадает с версией игры",
                VERIFY,
            ));
        }
        if !common || language != Some("russian") || en || pl || !native_russian(root, &compact) {
            return Err(GameError::Steam("Неполный русский пакет Steam", VERIFY));
        }
        store = Store::SteamNative;
    } else if common && !ru && matches!(language, Some("english" | "polish")) {
        let (file, digest) = if language == Some("english") {
            ("KM_ScriptsEN.mod", crate::packages::ENGLISHSCRIPTS)
        } else {
            ("KM_ScriptsPL.mod", crate::packages::POLISHSCRIPTS)
        };
        let script = root.join("Data").join(file);
        if en == pl || archive_size(&script).is_none() {
            return Err(GameError::Steam("Неполный языковой пакет Steam", VERIFY));
        }
        if public_test
            || crate::files::sum(&script).as_deref().ok() != Some(digest)
            || crate::files::sum(&root.join("Data/KM_Scripts.mod"))
                .as_deref()
                .ok()
                != Some(crate::packages::COMMONSCRIPTS)
        {
            store = Store::SteamNative;
        }
    }
    if public_test {
        if store != Store::SteamNative {
            return Err(GameError::Steam(
                "Неполный языковой пакет publictesting",
                VERIFY,
            ));
        }
        store = Store::Testing;
    }
    for line in acf.lines() {
        if let Some(language) = value(line, "language") {
            match language.to_ascii_lowercase().as_str() {
                "english" if en => {}
                "polish" if pl => {}
                "russian" => {}
                _ => {
                    return Err(GameError::Steam(
                        "Язык Steam не совпадает с файлами игры",
                        VERIFY,
                    ));
                }
            }
        }
    }
    Ok(store)
}
pub fn empty_russian(root: &Path) -> bool {
    let Some(p) = root.ancestors().nth(2) else {
        return false;
    };
    let Ok(s) = fs::read_to_string(p.join(ACF)) else {
        return false;
    };
    value(&s, "buildid") == Some("27583160")
        && value(&s, "language") == Some("russian")
        && s.split_whitespace()
            .collect::<String>()
            .contains(r#""1467451"{"manifest""9090212941722485628""#)
        && validate_steam(root, &s).is_ok()
}
pub(crate) fn matches_install(root: &Path, acf: &str) -> bool {
    value(acf, "appid") == Some("1467450")
        && value(acf, "installdir").is_some_and(|d| {
            root.file_name()
                .unwrap_or_default()
                .to_string_lossy()
                .eq_ignore_ascii_case(d)
        })
}

// Gothic2 imports Bink at startup. Restore only the exact file from the verified Steam depot.
#[cfg(any(windows, test))]
fn restore_bink(root: &Path, windows: &Path) -> std::io::Result<()> {
    use crate::font::{checked, closed, ensure, hash};
    use std::io::{Read, Write};
    const SIZE: u64 = 339456;
    const SHA256: &str = "b0a26df589edc62a660fc53649ad0f2ecb5f01cff9ec5ba8b21c917627f5e826";
    let system = root.join("System");
    let target = system.join("BinkW32.dll");
    if target.try_exists()? {
        return ensure(target.is_file(), "BinkW32.dll не является файлом");
    }
    checked(root)?;
    checked(&system)?;
    ensure(
        !system.canonicalize()?.starts_with(windows.canonicalize()?),
        "Папка игры находится в Windows",
    )?;
    let apps = root
        .ancestors()
        .nth(2)
        .ok_or(std::io::ErrorKind::NotFound)?;
    let acf = fs::read_to_string(apps.join(ACF))?;
    if !acf
        .split_whitespace()
        .collect::<String>()
        .contains(r#""1467455"{"manifest""3382023914576189832""#)
    {
        return Err(std::io::ErrorKind::InvalidData.into());
    }
    for dir in [
        root.to_owned(),
        windows.join("SysWOW64"),
        windows.join("System32"),
        windows.to_owned(),
    ] {
        let source = dir.join("BinkW32.dll");
        if checked(&source).is_err()
            || !fs::metadata(&source).is_ok_and(|m| m.is_file() && m.len() == SIZE)
        {
            continue;
        }
        let mut bytes = Vec::new();
        if fs::File::open(source)
            .and_then(|f| f.take(SIZE + 1).read_to_end(&mut bytes))
            .is_err()
            || bytes.len() as u64 != SIZE
            || hash(&bytes) != SHA256
        {
            continue;
        }
        closed()?;
        let mut tmp = tempfile::NamedTempFile::new_in(&system)?;
        tmp.write_all(&bytes)?;
        tmp.as_file().sync_all()?;
        tmp.persist_noclobber(target)?;
        return Ok(());
    }
    Err(std::io::ErrorKind::NotFound.into())
}

pub fn diagnostic_bink(root: &Path, windows: Option<&Path>) -> String {
    use std::fmt::Write;
    let mut report = String::from("BinkW32.dll\n");
    let mut check = |label: &str, dir: &Path| {
        let status = match fs::metadata(dir.join("BinkW32.dll")) {
            Ok(file) if file.is_file() => format!("{} байт", file.len()),
            Err(e) if e.kind() == std::io::ErrorKind::NotFound => "нет".into(),
            _ => "файл недоступен".into(),
        };
        let _ = writeln!(report, "{label} · {status}");
    };
    check("Игра (System)", &root.join("System"));
    if let Some(win) = windows {
        check("Windows", win);
        check("Windows (System32)", &win.join("System32"));
        check("Windows (SysWOW64)", &win.join("SysWOW64"));
    } else {
        report.push_str("Папки Windows не проверены\n");
    }
    report
}

// Report only game archive names, never arbitrary filenames or OS error details.
pub fn diagnostic_archives(root: &Path) -> String {
    use std::fmt::Write;
    let data = root.join("Data");
    let mut report = String::from("Языковые архивы (Data)\n");
    let Ok(entries) = crate::font::checked(&data).and_then(|_| fs::read_dir(&data)) else {
        report.push_str("Папка Data недоступна\n");
        return report;
    };
    let mut names = Vec::new();
    for entry in entries {
        let Ok(entry) = entry else {
            report.push_str("Не удалось прочитать часть списка файлов\n");
            continue;
        };
        let name = entry.file_name();
        let Some(name) = name.to_str() else { continue };
        let lower = name.to_ascii_lowercase();
        let Some((stem, "mod" | "vdf")) = lower.rsplit_once('.') else {
            continue;
        };
        if stem == "archolos_ru_text"
            || ["km_scripts", "km_localization", "km_fonts"]
                .iter()
                .any(|prefix| {
                    stem.strip_prefix(prefix).is_some_and(|lang| {
                        lang.is_empty()
                            || lang.len() == 2 && lang.bytes().all(|b| b.is_ascii_lowercase())
                    })
                })
        {
            names.push(name.to_owned());
        }
    }
    if names.is_empty() {
        report.push_str("Языковые архивы не найдены\n");
    }
    names.sort_by_key(|name| name.to_ascii_lowercase());
    for name in names {
        let path = data.join(&name);
        let meta = crate::font::checked(&path).and_then(|_| fs::metadata(&path));
        match meta {
            Ok(m) if m.is_file() => {
                let digest = crate::files::sum(&path).ok().filter(|h| h != "-");
                let _ = writeln!(
                    report,
                    "{name} · {} байт · SHA-256 {}",
                    m.len(),
                    digest.as_deref().unwrap_or("недоступен")
                );
            }
            _ => {
                let _ = writeln!(report, "{name} · файл недоступен");
            }
        }
    }
    report
}

pub fn diagnostic_version(root: &Path) -> String {
    if let Some(acf) = root
        .ancestors()
        .nth(2)
        .and_then(|p| fs::read_to_string(p.join(ACF)).ok())
        .filter(|s| matches_install(root, s))
        && let Some(id) = value(&acf, "buildid").and_then(|v| v.parse::<u64>().ok())
    {
        let branch = if testing(&acf) {
            " · publictesting"
        } else {
            ""
        };
        return format!("Steam{branch}, сборка {id}");
    }
    if let Some(info) = fs::read(root.join(GOG)).ok()
        && let Ok(json) = serde_json::from_slice::<serde_json::Value>(
            info.strip_prefix(&[0xef, 0xbb, 0xbf]).unwrap_or(&info),
        )
        && json["gameId"] == "1565201708"
        && let Some(v) = json["version"].as_str().filter(|v| {
            !v.is_empty() && v.len() <= 32 && v.bytes().all(|c| c.is_ascii_digit() || c == b'.')
        })
    {
        return format!("GOG {v}");
    }
    "не определена".into()
}

impl Game {
    pub fn native_scripts(&self) -> bool {
        matches!(self.store, Store::Testing | Store::SteamNative)
    }

    pub fn inspect(root: &Path) -> Result<Self, GameError> {
        Self::inspect_root(locate(root).as_deref().unwrap_or(root))
    }

    pub(crate) fn inspect_root(root: &Path) -> Result<Self, GameError> {
        if !root.is_absolute() {
            return Err(GameError::Other("Укажите полный путь к игре".into()));
        }
        let manifest = root
            .ancestors()
            .nth(2)
            .map(|p| p.join(ACF))
            .filter(|p| p.is_file());
        let store = if let Some(file) = manifest {
            let acf = fs::read_to_string(file).map_err(|e| e.to_string())?;
            if !matches_install(root, &acf) {
                return Err(GameError::Steam(
                    "Папка не совпадает с библиотекой Steam",
                    "В свойствах игры откройте «Установленные файлы» → «Обзор». Выберите в лаунчере эту папку с каталогами Data и System.",
                ));
            }
            if !value(&acf, "buildid").is_some_and(|id| id.parse::<u64>().is_ok_and(|n| n > 0))
                || value(&acf, "StateFlags") != Some("4")
                || value(&acf, "TargetBuildID").is_some_and(|id| {
                    id != "0" && !id.is_empty() && Some(id) != value(&acf, "buildid")
                })
            {
                return Err(GameError::Steam(
                    "Установка в Steam не завершена",
                    "Откройте «Загрузки» в Steam и дождитесь завершения установки или обновления Архолоса. Затем снова выберите папку игры.",
                ));
            }
            validate_steam(root, &acf)?
        } else {
            match fs::read(root.join(GOG)) {
                Ok(bytes) => {
                    let json = bytes.strip_prefix(b"\xEF\xBB\xBF").unwrap_or(&bytes);
                    let info: serde_json::Value = serde_json::from_slice(json)
                        .map_err(|_| format!("Некорректный {GOG}. Проверьте файлы игры в GOG."))?;
                    if info["gameId"] != "1565201708" {
                        return Err(GameError::Other(format!(
                            "В {GOG} нет ID Архолоса. Проверьте папку игры."
                        )));
                    }
                    Store::Gog
                }
                Err(e) if e.kind() == std::io::ErrorKind::NotFound => Store::Folder,
                Err(_) => {
                    return Err(GameError::Other(format!(
                        "Не удалось прочитать {GOG}. Проверьте доступ к файлу."
                    )));
                }
            }
        };
        for name in [
            "System/Gothic2.exe",
            "System/TheChroniclesOfMyrtana.ini",
            "Data/KM_Scripts.mod",
        ] {
            if !root.join(name).is_file() {
                if matches!(store, Store::Steam | Store::Testing | Store::SteamNative) {
                    return Err(GameError::Steam("Не хватает файлов Архолоса", VERIFY));
                }
                return Err(GameError::Other(format!("В папке игры отсутствует {name}")));
            }
        }
        Ok(Self {
            root: root.to_owned(),
            store,
        })
    }
    pub fn label(&self) -> &'static str {
        match self.store {
            Store::Steam | Store::SteamNative => "Steam",
            Store::Testing => "Steam · publictesting",
            Store::Gog => "GOG",
            Store::Folder => "Папка игры",
            Store::Recovery => "Только откат",
        }
    }
    pub fn status(&self) -> String {
        let d = self.root.join("Data");
        let language = if d.join("Archolos_RU_Text.mod").exists() {
            "Русский текст"
        } else if self.native_scripts() && d.join("KM_ScriptsRU.mod").exists() {
            "Русский текст Steam"
        } else if d.join("KM_ScriptsEN.mod").exists() {
            "Английский текст"
        } else if d.join("KM_ScriptsPL.mod").exists() {
            "Польский текст"
        } else {
            "Язык игры"
        };
        format!("{}   ·   {}", self.label(), language)
    }
    #[cfg(windows)]
    pub fn launch(&self) -> Result<(), GameError> {
        use std::{os::windows::process::CommandExt, process::Command};
        let now = Self::inspect(&self.root)?;
        if now.store != self.store {
            return Err(GameError::Other("Выберите папку игры повторно".into()));
        }
        if now.native_scripts() && self.root.join("Data/Archolos_RU_Text.mod").exists() {
            return Err(GameError::Other("В разделе «Локализация» нажмите «Выбрать весь комплект», затем «Применить изменения». Лаунчер отключит старые скрипты.".into()));
        }
        crate::official::refresh(&self.root, false).map_err(|e| GameError::Other(e.to_string()))?;
        let mut cmd = if matches!(
            self.store,
            Store::Steam | Store::Testing | Store::SteamNative
        ) {
            if detect().as_deref().and_then(|p| p.canonicalize().ok())
                != Some(self.root.canonicalize().map_err(|e| e.to_string())?)
            {
                return Err(GameError::Other(
                    "Steam зарегистрировал другую папку игры".into(),
                ));
            }
            let windows = std::env::var_os("SystemRoot")
                .map(PathBuf::from)
                .ok_or_else(|| GameError::Other("Не удалось определить папку Windows".into()))?;
            restore_bink(&self.root, &windows).map_err(|e| match e.kind() {
                std::io::ErrorKind::NotFound | std::io::ErrorKind::InvalidData => {
                    GameError::Steam("Не удалось восстановить BinkW32.dll", VERIFY)
                }
                std::io::ErrorKind::Other => GameError::Other(e.to_string()),
                _ => GameError::Other("Проверьте доступ к папке System игры".into()),
            })?;
            let mut c = Command::new("explorer.exe");
            c.arg("steam://rungameid/1467450");
            c
        } else {
            let sys = self.root.join("System");
            let mut c = Command::new(sys.join("Gothic2.exe"));
            c.current_dir(sys).arg("-game:TheChroniclesOfMyrtana.ini");
            c
        };
        cmd.creation_flags(0x08000000)
            .spawn()
            .map(|_| ())
            .map_err(|e| GameError::Other(e.to_string()))
    }
    #[cfg(not(windows))]
    pub fn launch(&self) -> Result<(), GameError> {
        Err(GameError::Other("Запуск игры доступен в Windows".into()))
    }
}
#[cfg(test)]
mod tests {
    use super::*;
    #[test]
    fn stores_and_incomplete_updates() {
        let dir = tempfile::tempdir().unwrap();
        let root = dir.path().join("steamapps/common/Архолос");
        for name in [
            "System/Gothic2.exe",
            "System/TheChroniclesOfMyrtana.ini",
            "Data/KM_Scripts.mod",
        ] {
            let f = root.join(name);
            fs::create_dir_all(f.parent().unwrap()).unwrap();
            fs::write(f, []).unwrap()
        }
        assert_eq!(Game::inspect(&root).unwrap().store, Store::Folder);
        fs::write(root.join(GOG), r#"{"gameId":"1565201708","version":"2.0"}"#).unwrap();
        assert_eq!(Game::inspect(&root).unwrap().store, Store::Gog);
        assert_eq!(diagnostic_version(&root), "GOG 2.0");
        let acf = dir.path().join("steamapps").join(ACF);
        let s = r#""appid" "1467450"
"installdir" "Архолос"
"StateFlags" "4"
"buildid" "1""#;
        fs::write(&acf, s).unwrap();
        assert_eq!(Game::inspect(dir.path()).unwrap().store, Store::Steam);
        fs::write(&acf, format!("{s}\n\"TargetBuildID\" \"2\"")).unwrap();
        assert!(Game::inspect(&root).is_err());
        let russian = r#""appid" "1467450"
"installdir" "Архолос"
"StateFlags" "4"
"buildid" "27583160"
"language" "russian"
"1467455" { "manifest" "3382023914576189832" }
"1467451" { "manifest" "9090212941722485628" }
"1467459" { "manifest" "6845797264646423072" }"#;
        fs::write(&acf, russian).unwrap();
        assert!(empty_russian(&root));
        let old = dir.path().join("old");
        let apps = old.join("steamapps");
        fs::create_dir_all(&apps).unwrap();
        fs::write(apps.join(ACF), russian.replace("\"4\"", "\"1062\"")).unwrap();
        fs::write(
            apps.join("libraryfolders.vdf"),
            format!(r#""path" "{}""#, dir.path().display()),
        )
        .unwrap();
        assert_eq!(locate(&old).as_deref(), Some(root.as_path()));
        fs::write(apps.join(ACF), russian).unwrap();
        assert_eq!(Game::inspect(&old).unwrap().root, root);
        fs::write(root.join("Archolos-RU-restore-GD3D11-17.8-rev.SK9.zip"), []).unwrap();
        fs::create_dir_all(root.join("System/Autorun")).unwrap();
        fs::write(root.join("System/Autorun/Union_QuickLoot.dll"), []).unwrap();
        let mut state = crate::State::init();
        state.choose(&root, false);
        state.gfx.renderer = 4;
        state.last_error = r"Графика · C:\Users\Private\example".into();
        let report = state.diagnostics();
        assert!(report.contains("Steam, сборка 27583160") && report.contains("DX11 · SK9"));
        assert!(report.contains("QuickLoot") && !report.contains("Private"));
        assert!(report.contains("BinkW32.dll\nИгра (System) · нет"));
        let win = dir.path().join("Private");
        fs::create_dir_all(win.join("SysWOW64")).unwrap();
        fs::write(win.join("SysWOW64/BinkW32.dll"), vec![0; 339456]).unwrap();
        assert!(restore_bink(&root, &win).is_err());
        assert!(!root.join("System/BinkW32.dll").exists());
        fs::write(win.join("SysWOW64/BinkW32.dll"), b"test").unwrap();
        fs::write(root.join("System/BinkW32.dll"), b"abc").unwrap();
        restore_bink(&root, &win).unwrap();
        let bink = diagnostic_bink(&root, Some(&win));
        assert!(bink.contains("Игра (System) · 3 байт"));
        assert!(bink.contains("Windows (SysWOW64) · 4 байт") && !bink.contains("Private"));

        state.game.as_mut().unwrap().store = Store::SteamNative;
        assert!(state.foreign_text().is_none());
        fs::write(root.join("Data/KM_ScriptsPL.mod"), b"pl").unwrap();
        assert!(state.foreign_text().unwrap().contains("польский"));
        fs::rename(
            root.join("Data/KM_ScriptsPL.mod"),
            root.join("Data/KM_ScriptsEN.mod"),
        )
        .unwrap();
        assert!(state.foreign_text().unwrap().contains("английский"));
        fs::write(root.join("Data/KM_ScriptsEN.mod"), b"abc").unwrap();
        fs::write(root.join("Data/KM_ScriptsPL.mod"), b"pl").unwrap();
        fs::write(root.join("Data/KM_ScriptsPrivate.mod"), b"private").unwrap();
        fs::create_dir(root.join("Data/KM_FontsRU.mod")).unwrap();
        let archives = state.diagnostics();
        assert!(archives.contains("KM_ScriptsEN.mod · 3 байт · SHA-256 ba7816bf8f01cfea414140de5dae2223b00361a396177a9cb410ff61f20015ad"));
        assert!(archives.contains("KM_ScriptsPL.mod · 2 байт"));
        assert!(archives.contains("KM_FontsRU.mod · файл недоступен"));
        assert!(!archives.contains("Private") && !archives.contains(root.to_str().unwrap()));

        let beta = russian
            .replace("27583160", "27582660")
            .replace("9090212941722485628", "189161924252818948")
            .replace("6845797264646423072", "3746995019238733048");
        fs::write(&acf, format!("{beta}\n\"BetaKey\" \"crowdin\"")).unwrap();
        assert_eq!(Game::inspect(&root).unwrap().store, Store::Steam);
        assert!(!empty_russian(&root));
        fs::write(&acf, russian.replace("6845797264646423072", "123")).unwrap();
        assert!(Game::inspect(&root).is_err());
        state.choose(&root, false);
        let report = state.diagnostics();
        assert!(report.contains("KM_ScriptsEN.mod · 3 байт"));
        assert!(report.contains("Неполный русский пакет Steam") && !report.contains("QuickLoot"));
    }
}
