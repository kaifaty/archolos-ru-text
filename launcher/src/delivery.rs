use crate::{files::*, font::ensure};
use std::{
    fs, io,
    path::{Path, PathBuf},
    process::Command,
};
const RELEASE: &str = "https://github.com/kaifaty/archolos-ru-text/releases/download";
const NAME: &str = "Archolos-Launcher.exe";
#[derive(Clone)]
pub struct Asset {
    url: String,
    len: u64,
    digest: String,
}
fn parse(j: &serde_json::Value) -> Result<Option<Asset>> {
    ensure(
        j["draft"] == false && j["prerelease"] == false,
        "Нужен стабильный выпуск",
    )?;
    let tag = j["tag_name"].as_str().unwrap_or("");
    let v = tag
        .strip_prefix('v')
        .unwrap_or("")
        .split('.')
        .map(|x| x.parse::<u32>())
        .collect::<std::result::Result<Vec<_>, _>>()
        .map_err(io::Error::other)?;
    ensure((4..=5).contains(&v.len()), "Неизвестный тег")?;
    if v.as_slice() <= &[2, 0, 1, 27583160, 40][..] {
        return Ok(None);
    }
    let url = format!("{RELEASE}/{tag}/{NAME}");
    let a = j["assets"]
        .as_array()
        .and_then(|a| a.iter().find(|x| x["name"] == NAME))
        .ok_or_else(|| io::Error::other("В выпуске нет лаунчера"))?;
    let digest = a["digest"]
        .as_str()
        .and_then(|s| s.strip_prefix("sha256:"))
        .unwrap_or("");
    let len = a["size"].as_u64().unwrap_or(0);
    ensure(
        a["state"] == "uploaded"
            && a["browser_download_url"] == url
            && digest.len() == 64
            && digest.bytes().all(|c| c.is_ascii_hexdigit())
            && (1..=268435456).contains(&len),
        "Проверьте данные выпуска",
    )?;
    Ok(Some(Asset {
        url,
        len,
        digest: digest.into(),
    }))
}
pub fn update(accept: Option<Asset>) -> Result<Option<Asset>> {
    let Some(a) = accept else {
        let bytes =
            ureq::get("https://api.github.com/repos/kaifaty/archolos-ru-text/releases/latest")
                .header("User-Agent", "ArcholosLauncher")
                .config()
                .timeout_global(Some(std::time::Duration::from_secs(12)))
                .build()
                .call()
                .map_err(|e| network_error("api.github.com", e))?
                .body_mut()
                .read_to_vec()
                .map_err(|e| network_error("api.github.com", e))?;
        return parse(&serde_json::from_slice(&bytes)?);
    };
    let exe = std::env::current_exe()?;
    let tmp = tempfile::tempdir_in(exe.parent().unwrap())?;
    let new = tmp.path().join(NAME);
    download(&new, &a.url, a.len, &a.digest)?;
    let old = tmp.path().join("previous.exe");
    let ready = tmp.path().join("ready");
    fs::rename(&exe, &old)?;
    let result = (|| -> Result {
        fs::rename(&new, &exe)?;
        ensure(sum(&exe)? == a.digest, "Проверьте новый EXE")?;
        let mut child = Command::new(&exe).env("ARCHOLOS_READY", &ready).spawn()?;
        for _ in 0..150 {
            if ready.is_file() {
                return Ok(());
            }
            if child.try_wait()?.is_some() {
                break;
            }
            std::thread::sleep(std::time::Duration::from_millis(100))
        }
        if child.try_wait()?.is_none() {
            child.kill()?;
            child.wait()?;
        }
        Err(io::Error::other("Новая версия не запустилась"))
    })();
    if let Err(e) = result {
        if fs::rename(&old, &exe).is_err() {
            return Err(io::Error::other(format!(
                "Исходный EXE в {}",
                tmp.keep().display()
            )));
        }
        return Err(e);
    }
    std::process::exit(0)
}
pub fn ready() {
    if let Some(p) = std::env::var_os("ARCHOLOS_READY") {
        let path = Path::new(&p);
        if path.file_name().is_some_and(|x| x == "ready")
            && path.parent().and_then(Path::parent)
                == std::env::current_exe()
                    .ok()
                    .as_deref()
                    .and_then(Path::parent)
        {
            let _ = fs::OpenOptions::new()
                .write(true)
                .create_new(true)
                .open(path);
        }
    }
}
#[cfg(windows)]
pub fn shortcut() -> Result {
    use std::os::windows::process::CommandExt;
    let exe = std::env::current_exe()?;
    let folder = std::env::var_os("LOCALAPPDATA")
        .map(PathBuf::from)
        .ok_or_else(|| io::Error::other("Нет папки профиля"))?
        .join("Archolos-RU/Launcher");
    mkdir(&folder)?;
    let target = folder.join(NAME);
    if !target.try_exists()? {
        let staging = tempfile::tempdir_in(&folder)?;
        let copy = staging.path().join(NAME);
        fs::copy(&exe, &copy)?;
        ensure(sum(&copy)? == sum(&exe)?, "Ошибка копирования лаунчера")?;
        fs::hard_link(copy, &target)?;
    }
    ensure(
        sum(&target)? == sum(&exe)?,
        "В профиле уже находится другой лаунчер",
    )?;
    let status=Command::new("powershell.exe").creation_flags(0x08000000).env("ARU_TARGET",&target).args(["-NoProfile","-Command",r#"$ErrorActionPreference='Stop'
$path=Join-Path ([Environment]::GetFolderPath('DesktopDirectory')) 'Архолос — Лаунчер.lnk'
$link=(New-Object -ComObject WScript.Shell).CreateShortcut($path)
if((Test-Path $path) -and ($link.TargetPath -ne $env:ARU_TARGET -or $link.Arguments)){throw 'Shortcut exists'}
$link.TargetPath=$env:ARU_TARGET
$link.WorkingDirectory=Split-Path $env:ARU_TARGET
$link.Save()"#]).status()?;
    ensure(status.success(), "Не удалось создать ярлык")
}
#[cfg(not(windows))]
pub fn shortcut() -> Result {
    Err(io::Error::other("Ярлык доступен в Windows"))
}
pub fn media() -> Result<PathBuf> {
    let root = std::env::var_os("LOCALAPPDATA")
        .map(PathBuf::from)
        .ok_or_else(|| io::Error::other("Нет папки кеша"))?
        .join("Archolos-RU/media");
    let dest = root.join("v30");
    if dest.is_dir() {
        return Ok(dest);
    }
    mkdir(&root)?;
    let tmp = tempfile::tempdir_in(&root)?;
    let archive = tmp.path().join("Archolos-Media.zip");
    download(
        &archive,
        &format!("{RELEASE}/v2.0.1.27583160.40/Archolos-Media.zip"),
        24826458,
        "0fa5cfcf8fd646f6af3054286c215187fb93e9e1a5a01064ced38be9b0f8b76e",
    )?;
    let mut zip = zip::ZipArchive::new(fs::File::open(archive)?)?;
    let stage = tmp.path().join("media");
    zip.extract(&stage)?;
    fs::rename(stage, &dest)?;
    Ok(dest)
}
