use std::{
    fs,
    path::{Path, PathBuf},
};
const ACF: &str = "appmanifest_1467450.acf";
const GOG: &str = "goggame-1565201708.info";
#[derive(Clone, Debug, PartialEq)]
pub enum Store {
    Steam,
    Gog,
    Folder,
    Recovery,
}
#[derive(Clone, Debug)]
pub struct Game {
    pub root: PathBuf,
    pub store: Store,
}
fn value<'a>(s: &'a str, key: &str) -> Option<&'a str> {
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
    libraries(steam).into_iter().find_map(|dir| {
        let apps = dir.join("steamapps");
        let s = fs::read_to_string(apps.join(ACF)).ok()?;
        let name = value(&s, "installdir")?;
        if name.is_empty() || name.contains(['/', '\\', ':']) || matches!(name, "." | "..") {
            return None;
        }
        Some(apps.join("common").join(name))
    })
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

fn validate_steam(root: &Path, acf: &str) -> Result<(), GameError> {
    let en = root.join("Data/KM_ScriptsEN.mod").exists();
    let pl = root.join("Data/KM_ScriptsPL.mod").exists();
    let compact = acf.split_whitespace().collect::<String>();
    let has =
        |id: &str, manifest: &str| compact.contains(&format!(r#""{id}"{{"manifest""{manifest}""#));
    if value(acf, "buildid") == Some("27561147") || value(acf, "BetaKey") == Some("v1.2.11") {
        return Err(GameError::Steam("Выбрана версия 1.2.11", PUBLIC));
    }
    let crowdin = value(acf, "buildid") == Some("27582660")
        && value(acf, "BetaKey") == Some("crowdin")
        && value(acf, "language") == Some("russian")
        && has("1467451", "189161924252818948")
        && has("1467459", "3746995019238733048");
    if compact.contains(r#""1467459"{"#) && !has("1467459", "6845797264646423072") && !crowdin {
        if has("1467459", "5141579198161183302") {
            return Err(GameError::Steam(
                "Остался русский пакет версии 1.2.11",
                VERIFY,
            ));
        }
        if has("1467459", "3746995019238733048") {
            return Err(GameError::Steam(
                "Пакет Crowdin не совпадает с версией игры",
                "Откройте «Версии и бета-версии» в свойствах игры. Выберите основную версию или, для тестового перевода, ветку crowdin и русский язык. Дождитесь обновления и снова выберите папку игры.",
            ));
        }
        return Err(GameError::Steam("Неизвестный русский пакет Steam", VERIFY));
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
    Ok(())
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
impl Game {
    pub fn inspect(root: &Path) -> Result<Self, GameError> {
        let root = locate(root).unwrap_or_else(|| root.to_owned());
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
            if value(&acf, "appid") != Some("1467450")
                || !value(&acf, "installdir").is_some_and(|s| {
                    root.file_name()
                        .unwrap_or_default()
                        .to_string_lossy()
                        .eq_ignore_ascii_case(s)
                })
            {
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
            validate_steam(&root, &acf)?;
            Store::Steam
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
                if store == Store::Steam {
                    return Err(GameError::Steam("Не хватает файлов Архолоса", VERIFY));
                }
                return Err(GameError::Other(format!("В папке игры отсутствует {name}")));
            }
        }
        Ok(Self { root, store })
    }
    pub fn label(&self) -> &'static str {
        match self.store {
            Store::Steam => "Steam",
            Store::Gog => "GOG",
            Store::Folder => "Папка игры",
            Store::Recovery => "Только откат",
        }
    }
    pub fn status(&self) -> String {
        let d = self.root.join("Data");
        let language = if d.join("Archolos_RU_Text.mod").exists() {
            "Русский текст"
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
        let mut cmd = if self.store == Store::Steam {
            if detect().as_deref().and_then(|p| p.canonicalize().ok())
                != Some(self.root.canonicalize().map_err(|e| e.to_string())?)
            {
                return Err(GameError::Other(
                    "Steam зарегистрировал другую папку игры".into(),
                ));
            }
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
        fs::write(root.join(GOG), r#"{"gameId":"1565201708"}"#).unwrap();
        assert_eq!(Game::inspect(&root).unwrap().store, Store::Gog);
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
"1467451" { "manifest" "9090212941722485628" }
"1467459" { "manifest" "6845797264646423072" }"#;
        fs::write(&acf, russian).unwrap();
        assert!(empty_russian(&root));
        let beta = russian
            .replace("27583160", "27582660")
            .replace("9090212941722485628", "189161924252818948")
            .replace("6845797264646423072", "3746995019238733048");
        fs::write(&acf, format!("{beta}\n\"BetaKey\" \"crowdin\"")).unwrap();
        assert_eq!(Game::inspect(&root).unwrap().store, Store::Steam);
        assert!(!empty_russian(&root));
        fs::write(&acf, russian.replace("6845797264646423072", "123")).unwrap();
        assert!(Game::inspect(&root).is_err());
    }
}
