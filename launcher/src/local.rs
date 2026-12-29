use crate::{
    files::*,
    font::{ensure, hash},
    official,
    packages::*,
};
use std::{
    collections::BTreeMap,
    fs,
    io::{self, Read},
    path::{Path, PathBuf},
};
pub const BACK: &str = "Archolos-RU-restore-27583160-A";
const OLD: &str = "Archolos-RU-restore-27571737-C";
const KEYS: &str = "ArcholosKeys.patch";
const SETTINGS: [&str; 2] = ["Gothic.ini", "SystemPack.ini"];
pub const FPS: [&str; 4] = ["60", "90", "120", "0"];
const BODY: &str = "spawnRemoveNpcOnlyIfEmpty";
// Keep 0.2.2 layouts as local upgrade and rollback sources.
const TEXT: [&str; 6] = [
    ASSETS[6].1,
    QUICK_WIDE,
    MANAORIGINAL,
    QUICK_MANA,
    WIDEMENU,
    MANAWIDE,
];
const COMMUNITY: [&str; 4] = [
    "crowdin",
    "crowdin-wide",
    "crowdin-mana",
    "crowdin-wide-mana",
];
fn crowdin_index(row: &[String]) -> Option<usize> {
    let flag = row.get(3)?;
    COMMUNITY.iter().position(|v| v == flag)
}
const MAP: &[u8] = include_bytes!("../assets/maps.data");
const LABELS: &[u8] = include_bytes!("../assets/keys.table");
// MENUITEM_LOAD_SLOT0 follows slot 20 and uses Gothic's GAME/useQuickSaveKeys visibility rule.
const QUICK: &[u8] = include_bytes!("../assets/quick.delta");
const DELTA: &[u8] = include_bytes!("../assets/menu.delta");
#[derive(Clone, Copy, PartialEq, Debug)]
pub enum Translation {
    Astra,
    Crowdin,
    Steam,
    Original,
}
impl Translation {
    pub fn label(self) -> &'static str {
        match self {
            Self::Astra => "Русский · Astra",
            Self::Crowdin => "Русский · Crowdin",
            Self::Steam => "Текст Steam",
            Self::Original => "Исходный",
        }
    }
}
#[derive(Clone, Copy, PartialEq, Debug)]
pub struct Options {
    pub translation: Translation,
    pub voice: usize,
    pub reactions: bool,
    pub compact: bool,
    pub stock_font: bool,
    pub fixes: bool,
    pub wide: bool,
    pub mana: bool,
    pub bodies: bool,
    pub fps: usize,
}
impl Default for Options {
    fn default() -> Self {
        Self {
            translation: Translation::Astra,
            voice: 2,
            reactions: false,
            compact: true,
            stock_font: false,
            fixes: false,
            wide: true,
            mana: false,
            bodies: false,
            fps: 0,
        }
    }
}
pub fn current(game: &crate::game::Game) -> Options {
    let mut o = detect(&game.root);
    if game.native_scripts() {
        let data = game.root.join("Data");
        let ru = data.join("KM_ScriptsRU.mod").is_file()
            && !data.join("KM_ScriptsEN.mod").is_file()
            && !data.join("KM_ScriptsPL.mod").is_file();
        let wide = ru.then(|| official::selected(&game.root)).flatten();
        o.translation = Translation::Steam;
        o.fixes = wide.is_some();
        o.wide = wide.unwrap_or(false);
        o.stock_font = !data.join(ASSETS[8].0).is_file();
        o.mana = ru
            && ini(&game.root.join("System/Gothic.ini"))
                .ok()
                .is_some_and(|ini| get(&ini, "GAME", official::MANA) == Some("1"));
    }
    o
}

pub fn detect(root: &Path) -> Options {
    let mut o = Options::default();
    let d = root.join("Data");
    let has = |i: usize| d.join(ASSETS[i].0).is_file();
    if has(6) || has(0) || root.join(BACK).is_dir() || root.join(OLD).is_dir() {
        if !has(6) {
            o.translation = Translation::Original;
        }
        o.voice = if has(4) { 2 } else { usize::from(has(0)) };
        o.reactions = has(5);
        let backup = if root.join(BACK).is_dir() { BACK } else { OLD };
        if let Ok(plan) = fs::read_to_string(root.join(backup).join("plan.txt")) {
            for line in plan.trim_start_matches('\u{feff}').lines() {
                let cols: Vec<_> = line.split('\t').collect();
                // Keep the selected voice even if Steam removed its files.
                if cols.len() >= 3 && cols[2] != "-" {
                    if cols[0] == ASSETS[0].0 && cols[2] == ASSETS[0].1 {
                        o.voice = o.voice.max(1);
                    } else if cols[0] == ASSETS[4].0 && variant(4, cols[2]) {
                        o.voice = 2;
                    } else if cols[0] == ASSETS[5].0 && cols[2] == ASSETS[5].1 {
                        o.reactions = true;
                    }
                }
                if cols.len() >= 3 && cols[0] == ASSETS[6].0 {
                    if has(6)
                        && let Some(index) = COMMUNITY.iter().position(|v| Some(v) == cols.get(3))
                    {
                        o.translation = Translation::Crowdin;
                        o.wide = index & 1 != 0;
                        o.mana = index & 2 != 0;
                        continue;
                    }
                    o.wide = cols.get(3) != Some(&"original");
                    o.mana = matches!(cols[2], MANAORIGINAL | MANAWIDE | QUICK_MANA)
                }
            }
        }
        o.compact = !has(8) || sum(&d.join(ASSETS[8].0)).ok().as_deref() == Some(COMPACTFONT);
    }
    if let Ok(raw) = ini(&root.join("System/Gothic.ini")) {
        o.bodies = get(&raw, "GAME", BODY) == Some("1")
    }
    if let Ok(raw) = ini(&root.join("System/SystemPack.ini")) {
        o.fps = FPS
            .iter()
            .position(|v| get(&raw, "PARAMETERS", "FPS_Limit") == Some(*v))
            .unwrap_or(0)
    }
    o
}
fn inspect_game(root: &Path) -> Result<crate::game::Game> {
    crate::game::Game::inspect_root(root).map_err(|e| match e {
        crate::game::GameError::Steam(title, _) => io::Error::other(title),
        crate::game::GameError::Other(message) => io::Error::other(message),
    })
}
fn validate(root: &Path, native: bool, mode: Mode) -> Result<&'static str> {
    let d = root.join("Data");
    let common = d.join("KM_Scripts.mod");
    let audio = matches!(mode, Mode::Voice | Mode::Reactions);
    if native || audio {
        let game = inspect_game(root)?;
        ensure(
            !native || game.native_scripts(),
            "Папка игры изменилась. Выберите её заново",
        )?;
        ensure(
            crate::game::archive_size(&common).is_some(),
            "Проверьте KM_Scripts.mod",
        )?;
    } else {
        ensure(
            sum(&common)? == COMMONSCRIPTS,
            "Неизвестная версия скриптов. Озвучку можно установить отдельно",
        )?;
    }
    let en = d.join("KM_ScriptsEN.mod");
    let pl = d.join("KM_ScriptsPL.mod");
    let lang = if audio {
        ""
    } else {
        match (en.is_file(), pl.is_file()) {
            (true, false) if native || sum(&en)? == ENGLISHSCRIPTS => "ENG",
            (false, true) if native || sum(&pl)? == POLISHSCRIPTS => "POL",
            (false, false) if native || crate::crowdin::native(&d)? => "RUS",
            (false, false) if crate::game::empty_russian(root) => "RUS",
            _ => {
                return Err(io::Error::other("Проверьте языковые скрипты Архолоса"));
            }
        }
    };
    for i in 1..=6 {
        ensure(
            fs::metadata(d.join(format!("KM_Speech{i}PL.mod")))?.len() > 0,
            "Не хватает польской озвучки",
        )?
    }
    let cfg = ini(&root.join("vdfs.cfg"))?.to_uppercase();
    let list: Vec<_> = cfg
        .lines()
        .map(str::trim)
        .take_while(|s| *s != "[END]")
        .collect();
    ensure(
        ["[VDFS]", r"DATA\*.VDF", r"DATA\*.MOD"]
            .iter()
            .all(|v| list.contains(v)),
        "Нестандартный vdfs.cfg",
    )?;
    for f in fs::read_dir(d)? {
        let name = f?.file_name().to_string_lossy().to_ascii_lowercase();
        if name.starts_with("km_scripts") && (name.ends_with(".mod") || name.ends_with(".vdf")) {
            ensure(
                [
                    "km_scripts.mod",
                    "km_scriptsen.mod",
                    "km_scriptspl.mod",
                    "km_scriptsru.mod",
                ]
                .contains(&name.as_str()),
                "Сторонние скрипты в Data",
            )?
        }
    }
    Ok(lang)
}
fn variant(i: usize, h: &str) -> bool {
    h == ASSETS[i].1
        || match i {
            4 => h == SPEECH25,
            6 => {
                TEXT.contains(&h)
                    || [
                        TEXT25,
                        MENU25,
                        PREVIOUSMENU,
                        PREVIEWMENU,
                        ASTRATEXTHASH,
                        PREVIOUSTEXTHASH,
                        LEGACYTEXTHASH,
                    ]
                    .contains(&h)
            }
            8 => h == COMPACTFONT || OLD_FONTS.contains(&h),
            _ => false,
        }
}
fn menu_delta(b: &mut Vec<u8>, mut ops: &[u8], forward: bool) {
    let mut shift = 0isize;
    while !ops.is_empty() {
        let p = u32::from_le_bytes(ops[..4].try_into().unwrap()) as usize;
        let pos = if forward {
            p.wrapping_add_signed(shift)
        } else {
            p
        };
        let (x, y) = (ops[4] as usize, ops[5] as usize);
        let (n, data) = if forward {
            (x, &ops[6 + x..6 + x + y])
        } else {
            (y, &ops[6..6 + x])
        };
        b.splice(pos..pos + n, data.iter().copied());
        shift += y as isize - x as isize;
        ops = &ops[6 + x + y..];
    }
}
fn transform(i: usize, b: &mut Vec<u8>, o: Options) -> Result {
    let h = hash(b);
    if i == 6 {
        let target = usize::from(o.wide) + 2 * usize::from(o.mana);
        ensure(TEXT.contains(&h.as_str()), "Неизвестная версия меню")?;
        let quick = matches!(h.as_str(), QUICK_WIDE | QUICK_MANA);
        let wide = quick || matches!(h.as_str(), WIDEMENU | MANAWIDE);
        if quick && !o.wide {
            menu_delta(b, QUICK, false);
        }
        if wide != o.wide {
            menu_delta(b, DELTA, o.wide);
        }
        if !quick && o.wide {
            menu_delta(b, QUICK, true);
        }
        b[37397701] = if o.mana { 216 } else { 217 };
        ensure(hash(b) == TEXT[target], "Не удалось проверить меню")
    } else {
        ensure(
            h == ASSETS[8].1 || h == COMPACTFONT,
            "Неизвестная версия шрифта",
        )?;
        crate::font::resize(b, !o.compact);
        ensure(
            hash(b) == if o.compact { COMPACTFONT } else { ASSETS[8].1 },
            "Не удалось проверить шрифт",
        )
    }
}
const LEGACY_CACHE: &str = "ARU-27583160-A-download";

fn speech_dir() -> Result<PathBuf> {
    std::env::var_os("LOCALAPPDATA")
        .map(PathBuf::from)
        .or_else(|| std::env::var_os("HOME").map(|p| PathBuf::from(p).join(".cache")))
        .map(|p| p.join("Archolos-RU/Speech"))
        .ok_or_else(|| io::Error::other("Нет папки кеша озвучки"))
}

// Keep a separate copy: hard links would let a game patch corrupt the cache.
pub fn cache_voice(root: &Path, i: usize) -> Result<bool> {
    ensure(i < 6, "Неизвестный архив озвучки")?;
    let (n, digest, len) = ASSETS[i];
    let dir = speech_dir()?;
    let part = format!("{n}.part");
    let path = dir.join(&part);
    mkdir(&dir)?;
    if path.try_exists()? {
        crate::font::checked(&path)?;
        if fs::metadata(&path)?.len() == len && sum(&path)? == digest {
            return Ok(true);
        }
    }
    for source in [
        root.join(LEGACY_CACHE).join(&part),
        target(root, n),
        root.join(BACK).join(format!("{n}.off")),
        root.join(OLD).join(format!("{n}.off")),
    ] {
        if !source.try_exists()? || fs::metadata(&source)?.len() != len {
            continue;
        }
        crate::font::checked(source.parent().unwrap())?;
        if sum(&source)? != digest {
            continue;
        }
        phase(format!("Сохранение в кеш · {n}"));
        let stage = tempfile::tempdir_in(&dir)?;
        let tmp = stage.path().join(n);
        ensure(
            fs::copy(&source, &tmp)? == len && sum(&tmp)? == digest,
            "Не удалось проверить кеш озвучки",
        )?;
        fs::rename(tmp, &path)?;
        return Ok(true);
    }
    Ok(false)
}

fn obtain(root: &Path, i: usize, zip: Option<&Path>) -> Result<PathBuf> {
    let (n, h, len) = ASSETS[i];
    let dir = if i < 6 {
        speech_dir()?
    } else {
        root.join(LEGACY_CACHE)
    };
    let path = dir.join(format!("{n}.part"));
    let cached = if i < 6 {
        cache_voice(root, i)?
    } else {
        mkdir(&dir)?;
        sum(&path)? == h
    };
    if cached {
        return Ok(path);
    }
    let stage = tempfile::tempdir_in(&dir)?;
    let tmp = stage.path().join(n);
    if let Some(z) = zip {
        let mut archive = zip::ZipArchive::new(fs::File::open(z)?)?;
        let key = format!("{}Data/{n}", if i == 5 { "Optional/" } else { "" });
        let mut item = archive.by_name(&key)?;
        ensure(item.size() == len, "Неверный размер файла в ZIP")?;
        phase(format!("Распаковка · {n}"));
        transfer(
            &mut item.by_ref().take(len + 1),
            &mut fs::File::create(&tmp)?,
            None,
            0,
            len,
        )?;
        ensure(sum(&tmp)? == h, "Проверьте версию ZIP")?;
    } else {
        let tag = match i {
            4 | 6 => "v2.0.1.27583160.26",
            8 => "v2.0.1.27583160.4",
            _ => "v2.0.27571737",
        };
        let url =
            format!("https://github.com/kaifaty/archolos-ru-text/releases/download/{tag}/{n}");
        let target = dir.join(n);
        download(&target, &url, len, h).map_err(|e| io::Error::other(format!("{n} · {e}")))?;
        fs::rename(target, &tmp)?;
    }
    fs::rename(tmp, &path)?;
    Ok(path)
}
pub(crate) type Plan = BTreeMap<String, Vec<String>>;
fn target(root: &Path, n: &str) -> PathBuf {
    root.join(if SETTINGS.contains(&n) || n == KEYS {
        "System"
    } else {
        "Data"
    })
    .join(n)
}
pub(crate) fn load(root: &Path) -> Result<(PathBuf, Plan)> {
    let mut dir = root.join(BACK);
    if root.join(OLD).exists() {
        ensure(!dir.exists(), "Две копии восстановления")?;
        dir = root.join(OLD)
    }
    let mut plan = Plan::new();
    if dir.try_exists()? {
        crate::font::checked(&dir)?;
        let text = fs::read_to_string(dir.join("plan.txt"))?;
        ensure(!text.trim().is_empty(), "Пустой журнал восстановления")?;
        for line in text.trim_start_matches('\u{feff}').lines() {
            let row: Vec<_> = line.split('\t').map(String::from).collect();
            let n = row[0].as_str();
            ensure(
                (3..=4).contains(&row.len())
                    && (SETTINGS.contains(&n)
                        || LEGACY.contains(&n)
                        || ASSETS.iter().any(|a| a.0 == n)
                        || n == KEYS
                        || n == official::NAME)
                    && !plan.contains_key(n),
                "Неизвестная запись восстановления",
            )?;
            ensure(
                !dir.join(format!("{n}.new")).exists()
                    && sum(&dir.join(format!("{n}.old")))? == row[1],
                "Повреждена резервная копия",
            )?;
            plan.insert(n.to_string(), row);
        }
    }
    Ok((dir, plan))
}

fn repair_settings(root: &Path, i: usize, digest: &str) -> Result<Option<Options>> {
    let mut options = Options::default();
    let native = inspect_game(root)?.native_scripts();
    match i {
        6 if !native => {
            let Some(index) = TEXT[..4].iter().position(|&v| v == digest) else {
                return Ok(None);
            };
            options.wide = index & 1 != 0;
            options.mana = index & 2 != 0;
        }
        7 if digest == ASSETS[7].1 => {}
        8 if digest == ASSETS[8].1 || digest == COMPACTFONT => {
            options.compact = digest == COMPACTFONT;
        }
        _ => return Ok(None),
    }
    let Ok(_) = validate(root, native, Mode::Text) else {
        return Ok(None);
    };
    if native && i == 7 {
        return Ok(None);
    }
    Ok(Some(options))
}

pub fn repair_cost(root: &Path, i: usize, digest: &str) -> Result<Option<u64>> {
    if repair_settings(root, i, digest)?.is_none() {
        return Ok(None);
    }
    let (n, base, size) = ASSETS[i];
    let cached = root.join(LEGACY_CACHE).join(format!("{n}.part"));
    Ok(Some(if i == 7 || sum(&cached)? == base {
        0
    } else {
        size
    }))
}

pub fn repair_components(root: &Path, indices: &[usize]) -> Result {
    checkpoint()?;
    validate(root, false, Mode::Voice)?;
    let (dir, plan) = load(root)?;
    let mut batch = Batch::new(root)?;
    for &i in indices {
        checkpoint()?;
        let &(n, base, _) = ASSETS
            .get(i)
            .ok_or_else(|| io::Error::other("Неизвестный архив"))?;
        let row = plan
            .get(n)
            .ok_or_else(|| io::Error::other(format!("Нет записи · {n}")))?;
        let digest = row[2].as_str();
        ensure(
            (i >= 6 || digest == base)
                && crowdin_index(row).is_none()
                && !dir.join(format!("{n}.off")).try_exists()?,
            &format!("Проверьте журнал установки · {n}"),
        )?;
        let path = target(root, n);
        phase(format!("Проверка · {n}"));
        let live = sum(&path)?;
        if live == digest {
            continue;
        }
        ensure(live == "-", &format!("Проверьте сторонний файл {n}"))?;
        phase(format!("Восстановление · {n}"));
        if i < 6 {
            let source = obtain(root, i, None)?;
            batch.file(&path, Some(&source))?;
        } else {
            let options = repair_settings(root, i, digest)?
                .ok_or_else(|| io::Error::other(format!("Несовместимый архив · {n}")))?;
            if i == 7 {
                ensure(hash(MAP) == digest, "Повреждены карты")?;
                batch.put(&path, MAP)?;
            } else {
                let mut bytes = read(&obtain(root, i, None)?)?;
                transform(i, &mut bytes, options)?;
                ensure(hash(&bytes) == digest, "Архив не совпадает с журналом")?;
                batch.put(&path, &bytes)?;
            }
        }
        ensure(!path.try_exists()?, "Файлы игры изменились")?;
    }
    validate(root, false, Mode::Voice)?;
    for &i in indices.iter().filter(|&&i| i >= 6) {
        let n = ASSETS[i].0;
        ensure(
            repair_settings(root, i, &plan[n][2])?.is_some(),
            "Версия игры изменилась во время восстановления",
        )?;
    }
    ensure(load(root)? == (dir, plan), "Журнал установки изменился")?;
    batch.commit()
}
fn settings(
    k: usize,
    o: Options,
    language: &str,
) -> Vec<(&'static str, &'static str, &'static str)> {
    if k == 0 {
        vec![
            ("GAME", "subTitles", "1"),
            ("GAME", "subTitlesPlayer", "1"),
            ("GAME", "subTitlesNoise", "1"),
            ("SOUND", "soundEnabled", "1"),
            ("SOUND", "speechVolume", "0.500"),
            ("SOUND", "soundVolume", "0.500"),
            ("GAME", BODY, if o.bodies { "1" } else { "0" }),
        ]
    } else {
        vec![
            (
                "CORE",
                "Language",
                match language {
                    "POL" => "POL",
                    "ENG" => "ENG",
                    _ => "RUS",
                },
            ),
            ("PLUGINS", "UseVDFS", "true"),
            ("PARAMETERS", "FPS_Limit", FPS[o.fps]),
        ]
    }
}
#[derive(Clone, Copy, PartialEq)]
pub enum Mode {
    Font,
    Text,
    Voice,
    Reactions,
}
fn wanted(i: usize, o: Options) -> bool {
    match i {
        0..=3 => o.voice != 0,
        4 => o.voice == 2,
        5 => o.voice == 2 && o.reactions,
        6 | 7 if o.translation == Translation::Steam => false,
        8 if o.translation == Translation::Steam => !o.stock_font,
        _ => o.translation != Translation::Original,
    }
}
fn includes(i: usize, m: Mode) -> bool {
    match m {
        Mode::Font => i == 8,
        Mode::Voice => i < 5,
        Mode::Reactions => i == 5,
        Mode::Text => i >= 6,
    }
}
pub fn cost(root: &Path, o: Options, m: Mode) -> u64 {
    let speech = speech_dir().ok();
    ASSETS
        .iter()
        .enumerate()
        .filter(|(i, _)| {
            *i != 7 && includes(*i, m) && ((m == Mode::Font && !o.stock_font) || wanted(*i, o))
        })
        .filter(|(i, (n, _, len))| {
            // This estimate is rendered on every frame. Verify hashes in the worker.
            let part = format!("{n}.part");
            let profile = speech.as_ref().filter(|_| *i < 6).map(|p| p.join(&part));
            ![
                target(root, n),
                root.join(BACK).join(format!("{n}.off")),
                root.join(OLD).join(format!("{n}.off")),
                root.join(LEGACY_CACHE).join(&part),
            ]
            .into_iter()
            .chain(profile)
            .any(|p| {
                p.metadata()
                    .is_ok_and(|m| m.is_file() && (*i >= 6 || m.len() == *len))
            })
        })
        .map(|(_, a)| a.2)
        .sum()
}
pub fn install(root: &Path, o: Options, m: Mode, zip: Option<&Path>) -> Result {
    checkpoint()?;
    let steam_text = o.translation == Translation::Steam;
    let base = validate(root, steam_text, m)?;
    let mut batch = Batch::new(root)?;
    let (dir, mut plan) = load(root)?;
    ensure(
        m != Mode::Text
            || o.translation != Translation::Original
            || base != "RUS"
            || crate::crowdin::native(&root.join("Data"))?,
        "Нет исходного текста EN или PL",
    )?;
    let lang = if !steam_text && o.translation != Translation::Original {
        "RUS"
    } else {
        base
    };
    let ru = steam_text && base == "RUS";
    let mana_option = m == Mode::Text && ru && official::supports_mana(root);
    let previous_crowdin = plan
        .get(ASSETS[6].0)
        .filter(|r| crowdin_index(r).is_some())
        .map(|r| r[2].clone());
    let mut record = |n: &str, after: String, flag: Option<&str>, batch: &mut Batch| -> Result {
        let path = target(root, n);
        let before = if let Some(row) = plan.get(n) {
            row[1].clone()
        } else {
            let h = sum(&path)?;
            if h != "-" {
                batch.file(&dir.join(format!("{n}.old")), Some(&path))?
            }
            h
        };
        let mut row = vec![n.into(), before, after];
        if let Some(f) = flag {
            row.push(f.into())
        }
        plan.insert(n.into(), row);
        Ok(())
    };
    for (i, &(n, digest, _)) in ASSETS.iter().enumerate() {
        if !includes(i, m) {
            continue;
        }
        let path = target(root, n);
        let off = dir.join(format!("{n}.off"));
        phase(format!("Проверка · {n}"));
        let live = sum(&path)?;
        let saved = sum(&off)?;
        let installed_crowdin = i == 6 && previous_crowdin.as_ref() == Some(&live);
        ensure(
            (live == "-" || installed_crowdin || variant(i, &live))
                && (saved == "-" || variant(i, &saved))
                && (live == "-" || saved == "-"),
            &format!("Проверьте сторонний файл {n}"),
        )?;
        let on = (m == Mode::Font && !o.stock_font) || wanted(i, o);
        if !on {
            record(n, "-".into(), None, &mut batch)?;
            if live != "-" {
                if !installed_crowdin {
                    batch.file(&off, Some(&path))?;
                }
                batch.file(&path, None)?
            }
            continue;
        }
        let (source, h) = if live != "-" {
            (&path, &live)
        } else {
            (&off, &saved)
        };
        if i == 6 && o.translation == Translation::Crowdin {
            let path_ru = crate::crowdin::source(root).ok_or_else(|| {
                io::Error::other("Нужен файл Crowdin/KM_ScriptsRU.mod рядом с лаунчером или пакет Crowdin в Steam")
            })?;
            let base = if TEXT.contains(&h.as_str()) {
                source.clone()
            } else {
                obtain(root, i, zip)?
            };
            let mut bytes = read(&base)?;
            transform(i, &mut bytes, o)?;
            let merged = crate::crowdin::merge(&bytes, &path_ru)?;
            let index = usize::from(o.wide) + 2 * usize::from(o.mana);
            record(n, hash(&merged), Some(COMMUNITY[index]), &mut batch)?;
            batch.put(&path, &merged)?;
            if saved != "-" {
                batch.file(&off, None)?
            }
            continue;
        }
        let desired = match i {
            6 => TEXT[usize::from(o.wide) + 2 * usize::from(o.mana)],
            8 if o.compact => COMPACTFONT,
            _ => digest,
        };
        record(
            n,
            desired.into(),
            ((i == 6 && !o.wide) || (i == 8 && !o.compact)).then_some("original"),
            &mut batch,
        )?;
        if live == desired {
            continue;
        }
        if i == 7 {
            ensure(hash(MAP) == digest, "Повреждены карты")?;
            batch.put(&path, MAP)?
        } else {
            let file = if h == digest
                || i == 6 && TEXT.contains(&h.as_str())
                || i == 8 && h == COMPACTFONT
            {
                source.clone()
            } else {
                obtain(root, i, zip)?
            };
            if i == 6 || i == 8 {
                let mut b = read(&file)?;
                transform(i, &mut b, o)?;
                batch.put(&path, &b)?
            } else {
                ensure(sum(&file)? == desired, "Проверьте архив")?;
                batch.file(&path, Some(&file))?
            }
        }
        if saved != "-" {
            batch.file(&off, None)?
        }
    }
    if matches!(m, Mode::Text) {
        let native = steam_text || crate::crowdin::native(&root.join("Data"))?;
        for n in LEGACY {
            if steam_text
                || native
                    && matches!(
                        n,
                        "KM_ScriptsRU.mod" | "KM_FontsRU.mod" | "KM_LocalizationRU.mod"
                    )
            {
                continue;
            }
            let path = target(root, n);
            if path.exists() {
                ensure(
                    !dir.join(format!("{n}.old")).exists(),
                    "Повторная установка старого перевода",
                )?;
                record(n, "-".into(), None, &mut batch)?;
                batch.file(&path, None)?
            }
        }
        let keys = target(root, KEYS);
        let h = sum(&keys)?;
        ensure(
            h == "-" || h == hash(LABELS),
            "Сторонний ArcholosKeys.patch",
        )?;
        if (!steam_text || (ru && o.fixes))
            && o.translation != Translation::Original
            && o.wide
            && root.join("Data/Union.vdf").is_file()
            && root.join("System/Union.patch").is_file()
            && sum(&root.join("System/Gothic2.exe"))? == KEYENGINE
        {
            record(KEYS, hash(LABELS), None, &mut batch)?;
            batch.put(&keys, LABELS)?
        } else if h != "-" {
            record(KEYS, "-".into(), None, &mut batch)?;
            batch.file(&keys, None)?
        }
        for (k, n) in SETTINGS.iter().enumerate() {
            let path = target(root, n);
            let mut raw = ini(&path)?;
            for (a, b, v) in settings(k, o, lang) {
                let Some(old) = get(&raw, a, b) else {
                    if b == BODY && !o.bodies {
                        continue;
                    }
                    return Err(io::Error::other(format!("Нет {b} в {n}")));
                };
                if b.ends_with("Volume") && old.replace(',', ".").parse::<f32>() != Ok(0.) {
                    continue;
                }
                set(&mut raw, a, b, Some(v))
            }
            if k == 0 && mana_option {
                set(
                    &mut raw,
                    "GAME",
                    official::MANA,
                    Some(if o.mana { "1" } else { "0" }),
                );
            }
            let data = bytes(&raw);
            record(
                n,
                hash(&data),
                Some(if k == 1 {
                    FPS[o.fps]
                } else if mana_option {
                    match (o.bodies, o.mana) {
                        (true, true) => "11",
                        (true, false) => "10",
                        (false, true) => "01",
                        (false, false) => "00",
                    }
                } else if o.bodies {
                    "1"
                } else {
                    "0"
                }),
                &mut batch,
            )?;
            batch.put(&path, &data)?
        }
    }
    if m == Mode::Text {
        official::stage(
            root,
            &mut plan,
            &mut batch,
            (ru && o.fixes).then_some(o.wide),
        )?;
    }
    write_plan(&dir, &plan, &mut batch)?;
    validate(root, steam_text, m)?;
    batch.commit()
}
pub(crate) fn write_plan(dir: &Path, plan: &Plan, batch: &mut Batch) -> Result {
    let mut lines = String::from("\u{feff}");
    for row in plan.values() {
        lines += &row.join("\t");
        lines += "\r\n"
    }
    batch.put(&dir.join("plan.txt"), lines.as_bytes())
}
pub fn restore(root: &Path) -> Result {
    let (dir, plan) = load(root)?;
    if plan.is_empty() {
        return Ok(());
    }
    let mut batch = Batch::new(root)?;
    for (n, row) in plan {
        let path = target(root, &n);
        let old = dir.join(format!("{n}.old"));
        let off = dir.join(format!("{n}.off"));
        let now = sum(&path)?;
        if let Some(k) = SETTINGS.iter().position(|s| *s == n)
            && now != row[2]
        {
            ensure(old.is_file() && path.is_file(), "Проверьте конфигурацию")?;
            let mut raw = ini(&path)?;
            let prior = ini(&old)?;
            for (a, b, v) in settings(k, Options::default(), "RUS") {
                let expected = if b == "FPS_Limit" {
                    row.get(3).map_or(v, String::as_str)
                } else if b == BODY {
                    row.get(3).map_or(v, |flag| flag.get(..1).unwrap_or(v))
                } else {
                    v
                };
                if let Some(value) = get(&raw, a, b)
                    && (value == expected || b == "Language" && matches!(value, "ENG" | "POL"))
                {
                    set(&mut raw, a, b, get(&prior, a, b))
                }
            }
            if k == 0
                && let Some(flag) = row.get(3).and_then(|s| s.get(1..2))
                && get(&raw, "GAME", official::MANA) == Some(flag)
            {
                set(
                    &mut raw,
                    "GAME",
                    official::MANA,
                    get(&prior, "GAME", official::MANA),
                );
            }
            batch.put(&path, &bytes(&raw))?
        } else {
            ensure(
                now == row[2] || now == "-" || now == row[1],
                "Файл изменён после установки",
            )?;
            if let Some(i) = ASSETS.iter().position(|a| a.0 == n) {
                ensure(
                    now == "-"
                        || variant(i, &now)
                        || (i == 6 && crowdin_index(&row).is_some() && now == row[2]),
                    "Неизвестный архив",
                )?;
                if off.exists() {
                    ensure(variant(i, &sum(&off)?), "Изменён отключённый архив")?;
                    batch.file(&off, None)?
                }
            }
            batch.file(&path, (row[1] != "-").then_some(old.as_path()))?
        }
        batch.file(&old, None)?
    }
    batch.file(&dir.join("plan.txt"), None)?;
    batch.commit()?;
    fs::remove_dir(dir)
}
#[cfg(test)]
mod tests {
    use super::*;
    #[test]
    #[ignore = "uses ARU_FIXTURES"]
    fn compatibility() -> Result {
        let source = PathBuf::from(std::env::var_os("ARU_FIXTURES").unwrap());
        let tmp = tempfile::tempdir()?;
        let root = tmp.path();
        let cache = root.join("ARU-27583160-A-download");
        for d in [root.join("System"), root.join("Data"), cache.clone()] {
            mkdir(&d)?
        }
        for name in [
            "System/Gothic.ini",
            "System/SystemPack.ini",
            "Data/KM_Scripts.mod",
            "Data/KM_ScriptsEN.mod",
            "vdfs.cfg",
        ] {
            fs::copy(source.join(name), root.join(name))?;
        }
        for i in 1..=6 {
            fs::write(root.join(format!("Data/KM_Speech{i}PL.mod")), b"fixture")?
        }
        fs::write(root.join("System/Gothic2.exe"), [])?;
        fs::write(root.join("System/TheChroniclesOfMyrtana.ini"), [])?;
        let archive = root.join("local.zip");
        let mut zip = zip::ZipWriter::new(fs::File::create(&archive)?);
        for i in [6, 8] {
            let name = ASSETS[i].0;
            zip.start_file(
                format!("Data/{name}"),
                zip::write::SimpleFileOptions::default()
                    .compression_method(zip::CompressionMethod::Stored),
            )?;
            io::copy(&mut fs::File::open(source.join(name))?, &mut zip)?;
        }
        zip.finish()?;
        install(root, Options::default(), Mode::Font, Some(&archive))?;
        assert!(!target(root, ASSETS[6].0).exists());
        assert_eq!(sum(&target(root, ASSETS[8].0))?, COMPACTFONT);
        restore(root)?;
        let legacy = root.join("Data/KM_ScriptsRU.mod");
        fs::write(&legacy, b"legacy")?;
        let mut o = Options {
            voice: 0,
            ..Default::default()
        };
        for (wide, mana) in [(true, false), (true, true), (false, true), (false, false)] {
            o.wide = wide;
            o.mana = mana;
            o.bodies = mana;
            o.fps = usize::from(wide);
            install(root, o, Mode::Text, Some(&archive))?;
            assert_eq!(detect(root), o);
            assert!(!legacy.exists());
        }
        let script = target(root, ASSETS[6].0);
        let before = sum(&script)?;
        let folder = root.join("Crowdin");
        mkdir(&folder)?;
        let pack = folder.join("KM_ScriptsRU.mod");
        o.translation = Translation::Crowdin;
        fs::write(&pack, b"legacy")?;
        assert!(install(root, o, Mode::Text, Some(&archive)).is_err());
        assert_eq!(sum(&script)?, before);
        if let Some(real) = std::env::var_os("ARU_TEST_CROWDIN") {
            let real = PathBuf::from(real);
            fs::copy(&real, &pack)?;
            install(root, o, Mode::Text, Some(&archive))?;
            assert_ne!(sum(&script)?, before);
            assert_eq!(detect(root), o);
            o.translation = Translation::Astra;
            install(root, o, Mode::Text, Some(&archive))?;
            assert_eq!(sum(&script)?, before);
            o.translation = Translation::Crowdin;
            o.mana = true;
            o.wide = true;
            install(root, o, Mode::Text, Some(&archive))?;
            assert_eq!(detect(root), o);
        }
        o.translation = Translation::Original;
        install(root, o, Mode::Text, Some(&archive))?;
        assert!(!target(root, ASSETS[6].0).exists());
        o.translation = Translation::Astra;
        install(root, o, Mode::Text, Some(&archive))?;
        if let Some(copy) = std::env::var_os("ARU_TEST_VOICE") {
            let voice = PathBuf::from(copy);
            for &(n, digest, _) in &ASSETS[..6] {
                let file = voice.join(n);
                assert_eq!(sum(&file)?, digest);
                fs::copy(file, cache.join(format!("{n}.part")))?;
            }
            for mode in [2, 1, 0, 2] {
                o.voice = mode;
                o.reactions = mode == 2;
                install(root, o, Mode::Voice, Some(&archive))?;
                install(root, o, Mode::Reactions, Some(&archive))?;
                assert_eq!(detect(root), o);
                for (i, &(n, digest, _)) in ASSETS[..6].iter().enumerate() {
                    assert_eq!(
                        sum(&target(root, n))?,
                        if wanted(i, o) { digest } else { "-" }
                    );
                }
            }
        }
        restore(root)?;
        assert_eq!(fs::read(legacy)?, b"legacy");
        for name in ["System/Gothic.ini", "System/SystemPack.ini"] {
            assert_eq!(sum(&source.join(name))?, sum(&root.join(name))?)
        }
        assert!(!root.join(BACK).exists());
        if let Some(real) = std::env::var_os("ARU_TEST_CROWDIN") {
            let real = PathBuf::from(real);
            let d = root.join("Data");
            fs::rename(d.join("KM_ScriptsEN.mod"), root.join("en"))?;
            for n in &LEGACY[..3] {
                fs::copy(real.parent().unwrap().join(n), d.join(n))?;
            }
            for t in [
                Translation::Crowdin,
                Translation::Astra,
                Translation::Original,
                Translation::Crowdin,
            ] {
                o.translation = t;
                install(root, o, Mode::Text, Some(&archive))?;
                assert!(crate::crowdin::native(&d)?);
                assert_eq!(detect(root).translation, t);
            }
            restore(root)?;
            assert!(crate::crowdin::native(&d)?);
            assert!(!script.exists());
        }
        if let Some(real) = std::env::var_os("ARU_PUBLIC_TEST") {
            use crate::game::{Game, Store};
            let real = PathBuf::from(real);
            let stage = root.join("steamapps");
            let test = stage.join("common").join(real.file_name().unwrap());
            fs::create_dir_all(test.join("Data"))?;
            fs::create_dir_all(test.join("System"))?;
            for name in [
                "System/Gothic2.exe",
                "System/TheChroniclesOfMyrtana.ini",
                "System/Gothic.ini",
                "System/SystemPack.ini",
                "vdfs.cfg",
                "Data/KM_Scripts.mod",
            ] {
                fs::copy(real.join(name), test.join(name))?;
            }
            for n in &LEGACY[..3] {
                fs::copy(real.join("Data").join(n), test.join("Data").join(n))?;
            }
            for i in 1..=6 {
                fs::write(test.join(format!("Data/KM_Speech{i}PL.mod")), b"fixture")?
            }
            let name = "appmanifest_1467450.acf";
            let acf = fs::read_to_string(real.ancestors().nth(2).unwrap().join(name))?;
            let complete = acf
                .lines()
                .map(|l| {
                    if l.trim_start().starts_with("\"StateFlags\"") {
                        r#""StateFlags" "4""#
                    } else if l.trim_start().starts_with("\"TargetBuildID\"") {
                        r#""TargetBuildID" "0""#
                    } else {
                        l
                    }
                })
                .collect::<Vec<_>>()
                .join("\n");
            let file = stage.join(name);
            fs::write(
                &file,
                complete.replace("\"StateFlags\" \"4\"", "\"StateFlags\" \"6\""),
            )?;
            assert!(Game::inspect(&test).is_err());
            fs::write(&file, complete.replace("publictesting", "public"))?;
            assert_eq!(Game::inspect(&test).unwrap().store, Store::SteamNative);
            fs::write(&file, &complete)?;
            let store = if complete.contains("publictesting") {
                Store::Testing
            } else {
                Store::SteamNative
            };
            assert_eq!(Game::inspect(&test).unwrap().store, store);
            let mut state = crate::State::init();
            state.choose(&test, false);
            state.full();
            assert_eq!(state.options.translation, Translation::Steam);
            install(&test, state.options, Mode::Text, Some(&archive))?;
            assert!(!target(&test, ASSETS[6].0).exists());
            assert!(!target(&test, ASSETS[7].0).exists());
            for n in &LEGACY[..3] {
                assert_eq!(
                    sum(&real.join("Data").join(n))?,
                    sum(&test.join("Data").join(n))?
                );
            }
            restore(&test)?;
            assert!(!target(&test, ASSETS[7].0).exists());
            if std::env::var_os("ARU_CHECK_OFFICIAL").is_some() {
                let scripts = test.join("Data/KM_ScriptsRU.mod");
                let overlay = test.join("Data").join(official::NAME);
                let mut src = fs::read(&scripts)?;
                let ini_path = test.join("System/Gothic.ini");
                let original = sum(&ini_path)?;
                let mut o = state.options;
                o.stock_font = true;
                o.wide = true;
                o.fixes = true;
                o.mana = true;
                for _ in 0..2 {
                    install(&test, o, Mode::Text, None)?;
                    assert_eq!(sum(&scripts)?, hash(&src));
                    assert_eq!(get(&ini(&ini_path)?, "GAME", official::MANA), Some("1"));
                    assert!(overlay.is_file());
                    assert_eq!(official::refresh(&test, false)?, None);
                }
                let game = Game::inspect(&test).unwrap();
                let active = current(&game);
                assert!(active.fixes && active.wide && active.stock_font && active.mana);
                let overlay_hash = sum(&overlay)?;
                for stock in [false, true] {
                    o.stock_font = stock;
                    install(&test, o, Mode::Font, Some(&archive))?;
                    assert_eq!(current(&game).stock_font, stock);
                    assert_eq!(sum(&overlay)?, overlay_hash);
                }
                src[0] ^= 1;
                fs::write(&scripts, &src)?;
                assert!(official::refresh(&test, false).is_err());
                assert!(official::refresh(&test, true)?.is_some());
                assert_eq!(official::refresh(&test, false)?, None);
                src[296] ^= 1;
                fs::write(&scripts, &src)?;
                assert!(official::refresh(&test, true)?.is_some());
                assert!(!overlay.exists());
                fs::copy(real.join("Data/KM_ScriptsRU.mod"), &scripts)?;
                official::refresh(&test, true)?;
                assert!(overlay.is_file());
                restore(&test)?;
                assert!(!overlay.exists());
                assert_eq!(sum(&ini_path)?, original);
            }
            // Simulate a change in the common scripts and a new Steam manifest.
            let common = test.join("Data/KM_Scripts.mod");
            let mut data = fs::read(&common)?;
            data[0] ^= 1;
            fs::write(&common, &data)?;
            let public = format!(
                r#""appid" "1467450"
"installdir" "{}"
"StateFlags" "4"
"buildid" "27718604"
"language" "russian"
"1467451" {{ "manifest" "7381161278580075561" }}
"1467459" {{ "manifest" "791552080776566272" "size" "58421252" }}"#,
                real.file_name().unwrap().to_string_lossy()
            );
            fs::write(&file, public.replace("58421252", "1"))?;
            assert!(Game::inspect(&test).is_err());
            fs::write(&file, &public)?;
            let scripts = test.join("Data").join(LEGACY[0]);
            // Match the stable depot size on the disposable copy only.
            let other: u64 = LEGACY[1..3]
                .iter()
                .map(|n| test.join("Data").join(n).metadata().unwrap().len())
                .sum();
            fs::OpenOptions::new()
                .write(true)
                .open(&scripts)?
                .set_len(58421252 - other)?;
            let before = sum(&scripts)?;
            assert_eq!(Game::inspect(&test).unwrap().store, Store::SteamNative);
            state.choose(&test, false);
            state.full();
            assert_eq!(state.options.translation, Translation::Steam);
            assert!(!state.options.wide);
            if let Some(copy) = std::env::var_os("ARU_TEST_VOICE") {
                let cache = test.join("ARU-27583160-A-download");
                mkdir(&cache)?;
                for &(n, _, _) in &ASSETS[..6] {
                    fs::copy(Path::new(&copy).join(n), cache.join(format!("{n}.part")))?;
                }
                install(&test, state.options, Mode::Voice, Some(&archive))?;
                for &(n, digest, _) in &ASSETS[..5] {
                    assert_eq!(sum(&target(&test, n))?, digest);
                }
                assert_eq!(sum(&scripts)?, before);
                assert_eq!(fs::read(&common)?, data);
                restore(&test)?;
            }
            fs::write(&file, public.replace("791552080776566272", "123456789"))?;
            assert!(Game::inspect(&test).unwrap().native_scripts());
            fs::copy(source.join(ASSETS[6].0), target(&test, ASSETS[6].0))?;
            install(&test, state.options, Mode::Text, Some(&archive))?;
            assert_eq!(sum(&scripts)?, before);
            assert!(!target(&test, ASSETS[6].0).exists());
            restore(&test)?;
            fs::write(&scripts, b"partial")?;
            assert!(Game::inspect(&test).is_err());
        }
        Ok(())
    }
}
