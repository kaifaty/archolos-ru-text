use crate::{
    files::{Result, read},
    font::ensure,
};
use std::{
    io,
    path::{Path, PathBuf},
};

const SCRIPTS: &str = "e2f4763c102a209a34670bfbeb5f9c39a5733cd1fc5ad654174f7f2fbab7f6be";
pub fn native(data: &Path) -> Result<bool> {
    let file = data.join("KM_ScriptsRU.mod");
    if !candidate(&file) {
        return Ok(false);
    }
    for (name, digest) in [
        ("KM_ScriptsRU.mod", SCRIPTS),
        (
            "KM_FontsRU.mod",
            "cc52e35fc6642ee0503c5b77ed330e1a507f86dfec186cb64d3993ef908dba09",
        ),
        (
            "KM_LocalizationRU.mod",
            "18416dc4ebbaf72e745ac14ffc8b7659c83322522d7f7968ef55fbd4b52373b5",
        ),
    ] {
        ensure(
            crate::files::sum(&data.join(name))? == digest,
            "Проверьте файлы русской ветки Crowdin в Steam",
        )?;
    }
    Ok(true)
}

const BAD: &str = "Пакет Crowdin несовместим с Архолосом 2.0.1";
fn bad() -> io::Error {
    io::Error::other(BAD)
}
fn candidate(path: &Path) -> bool {
    path.metadata()
        .is_ok_and(|m| m.is_file() && (40_000_000..60_000_000).contains(&m.len()))
}

pub fn source(root: &Path) -> Option<PathBuf> {
    let file = "KM_ScriptsRU.mod";
    let native = root.join("Data").join(file);
    if candidate(&native) {
        return Some(native);
    }
    let game = root.join("Crowdin").join(file);
    if candidate(&game) {
        return Some(game);
    }
    let local = std::env::current_exe()
        .ok()?
        .parent()?
        .join("Crowdin")
        .join(file);
    if candidate(&local) {
        return Some(local);
    }
    let depot = "content/app_1467450/depot_1467459/Data/KM_ScriptsRU.mod";
    #[cfg(windows)]
    {
        use winreg::{RegKey, enums::HKEY_CURRENT_USER};
        if let Ok(steam) = RegKey::predef(HKEY_CURRENT_USER)
            .open_subkey(r"Software\Valve\Steam")
            .and_then(|k| k.get_value::<String, _>("SteamPath"))
        {
            let pack = Path::new(&steam).join("steamapps").join(depot);
            if candidate(&pack) {
                return Some(pack);
            }
        }
    }
    let pack = root.ancestors().nth(2)?.join(depot);
    candidate(&pack).then_some(pack)
}

fn number(b: &[u8], p: usize) -> Result<usize> {
    Ok(u32::from_le_bytes(b.get(p..p + 4).ok_or_else(bad)?.try_into().unwrap()) as usize)
}
fn put(b: &mut [u8], p: usize, n: usize) {
    b[p..p + 4].copy_from_slice(&(n as u32).to_le_bytes())
}
fn part(b: &[u8], pos: usize) -> Result<&[u8]> {
    let start = number(b, pos)?;
    b.get(start..start + number(b, pos + 4)?).ok_or_else(bad)
}

// Compare each block, including its recorded voice ID, outside the subtitle bytes.
fn dialogue(a: &[u8], b: &[u8]) -> Result<()> {
    let marker = b"\x12\x05\0\0\0\x01";
    let mut x = 75;
    let mut y = 75;
    ensure(a.get(..71) == b.get(..71), BAD)?;
    let mut russian = 0;
    for _ in 0..62150 {
        let n = a
            .get(x..)
            .ok_or_else(bad)?
            .windows(6)
            .position(|w| w == marker)
            .ok_or_else(bad)?
            + 6;
        ensure(a.get(x..x + n) == b.get(y..y + n), BAD)?;
        x += n;
        y += n;
        let size = |data: &[u8], i| -> Result<usize> { Ok(number(data, i)? & 65535) };
        x += 2 + size(a, x)?;
        let end = y + 2 + size(b, y)?;
        let line = b.get(y + 2..end).ok_or_else(bad)?;
        if line.iter().any(|&v| v >= 192) {
            russian += 1;
        }
        y = end;
    }
    ensure(
        russian > 31075
            && a.get(x..) == b.get(y..)
            && number(b, 71)? + a.len() == number(a, 71)? + b.len(),
        BAD,
    )
}

fn line(b: &[u8], p: &mut usize) -> Result<std::ops::Range<usize>> {
    let start = *p;
    let n = b
        .get(start..)
        .ok_or_else(bad)?
        .iter()
        .position(|v| *v == 10)
        .ok_or_else(bad)?;
    *p += n + 1;
    Ok(start..start + n)
}

// Keep the stable build's instructions, symbol metadata, identifiers and control strings.
fn content(a: &[u8], b: &[u8]) -> Result<Vec<u8>> {
    let count = number(a, 1)?;
    ensure(number(b, 1)? == count, BAD)?;
    let mut x = 5 + 4 * count;
    let mut y = x;
    let mut out = Vec::with_capacity(a.len());
    let mut last = 0;
    for _ in 0..count {
        let named = number(a, x)?;
        ensure(named == number(b, y)?, BAD)?;
        x += 4;
        y += 4;
        if named != 0 {
            ensure(a[line(a, &mut x)?] == b[line(b, &mut y)?], BAD)?;
        }
        let props = number(a, x + 4)?;
        ensure(props == number(b, y + 4)?, BAD)?;
        x += 28;
        y += 28;
        if props & 0x40000 == 0 {
            let len = props & 4095;
            let skip = match (props >> 12) & 15 {
                0 => 0,
                1 | 2 => len * 4,
                3 => {
                    for _ in 0..len {
                        let old = line(a, &mut x)?;
                        let new = &b[line(b, &mut y)?];
                        if a[old.clone()].iter().any(|&v| v >= 192)
                            && !new.is_empty()
                            && new != &a[old.clone()]
                        {
                            ensure(!new.contains(&0) && !new.contains(&13), BAD)?;
                            out.extend_from_slice(&a[last..old.start]);
                            out.extend_from_slice(new);
                            last = old.end;
                        }
                    }
                    0
                }
                _ => 4,
            };
            x += skip;
            y += skip;
        }
        x += 4;
        y += 4;
    }
    ensure(y + 4 + number(b, y)? == b.len(), BAD)?;
    out.extend_from_slice(&a[last..]);
    Ok(out)
}

pub fn merge(base: &[u8], path: &Path) -> Result<Vec<u8>> {
    ensure(candidate(path), BAD)?;
    let ru = read(path)?;
    ensure(crate::font::hash(&ru) == SCRIPTS, BAD)?;
    ensure(
        ru.get(256..280) == base.get(256..280) && ru.get(296..840) == base.get(296..840),
        BAD,
    )?;
    let ou = part(&ru, 840)?;
    dialogue(part(base, 840)?, ou)?;
    let gothic = content(part(base, 920)?, part(&ru, 920)?)?;
    let mut result = base[..1016].to_vec();
    for (pos, data) in [
        (840, ou),
        (920, gothic.as_slice()),
        (1000, part(base, 1000)?),
    ] {
        let start = result.len();
        put(&mut result, pos, start);
        put(&mut result, pos + 4, data.len());
        result.extend_from_slice(data);
    }
    let size = result.len() - 1016;
    put(&mut result, 284, size);
    Ok(result)
}
