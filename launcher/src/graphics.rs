use crate::{
    files::*,
    font::{ensure, hash},
    packages::*,
};
use std::{
    collections::BTreeMap,
    fs,
    io::{Cursor, Read, Write},
    path::{Path, PathBuf},
};
const API: &str = "System/GD3D11/UserSettings.ini";
const WORLD: &str = "System/GD3D11/ZENResources/TheChroniclesOfMyrtana/ARCHOLOS_MAINLAND.INI";
const EXT: &str = "Archolos-RU-restore-External.zip";
const LIGHT: [(&str, &str); 5] = [
    ("HDRToneMap", "5"),
    ("Exposure", "0.75"),
    ("AutoExposureMax", "2.00"),
    ("EnableBloom", "0"),
    ("EnableGodRays", "0"),
];
pub const NAMES: [&str; 6] = [
    "Без GD3D11",
    "DX11 · SK9",
    "DX11 · Kirides 17.9.7",
    "DX11 · Kirides nightly",
    "DX12 · Kirides",
    "DX12 · ACES Fitted",
];
pub const PROFILES: [&str; 6] = [
    "Текущий",
    "Производительность",
    "Баланс",
    "Качество",
    "Ультра",
    "Автоподбор",
];
#[derive(Default, Clone, Copy, Debug, PartialEq)]
pub struct Graphics {
    pub renderer: usize,
    pub profile: usize,
    pub dxvk: bool,
    pub replace: bool,
}
fn name(i: usize) -> &'static str {
    PACKS[i].0.rsplit('/').next().unwrap()
}
fn receipt(root: &Path, i: usize) -> PathBuf {
    root.join(format!("Archolos-RU-restore-{}", name(i)))
}
fn backup(root: &Path, n: &str) -> PathBuf {
    root.join(format!("Archolos-RU-restore-{n}.ini"))
}
pub fn detect(root: &Path) -> Graphics {
    let mut renderer = (0..3)
        .find(|i| receipt(root, *i).exists())
        .map_or(0, |i| i + 1);
    if renderer == 3
        && let Ok(s) = ini(&root.join(API))
        && get(&s, "Display", "GraphicsAPI") == Some("D3D12")
    {
        renderer = if backup(root, "DX12-Light").exists()
            && get(&s, "General", "HDRToneMap") == Some("5")
        {
            5
        } else {
            4
        }
    }
    Graphics {
        renderer,
        dxvk: receipt(root, 3).exists(),
        ..Default::default()
    }
}
pub fn cost(root: &Path, g: Graphics) -> u64 {
    (0..4)
        .filter(|i| desired(g, *i) && !receipt(root, *i).exists())
        .map(|i| PACKS[i].1)
        .sum()
}
fn desired(g: Graphics, i: usize) -> bool {
    if i == 3 {
        g.dxvk
    } else {
        g.renderer.min(3) == i + 1
    }
}
type Pack = BTreeMap<String, Vec<u8>>;
fn unpack(path: &Path, i: usize, libraries_only: bool) -> Result<Pack> {
    ensure(sum(path)? == PACKS[i].2, "Повреждён пакет графики")?;
    let mut pack = Pack::new();
    if i == 3 {
        let mut data = vec![];
        flate2::read::GzDecoder::new(fs::File::open(path)?).read_to_end(&mut data)?;
        for (start, len, n, h) in [
            (
                4495872,
                4890638,
                "d3d11.dll",
                "7406e13d2694244499783d2e9fb1be285b6324890a348137fe5b5042c64b5913",
            ),
            (
                11236864,
                3194894,
                "dxgi.dll",
                "53defc65dd2e53d05924a960c0891e15692ca8780ed0509a1a7efda71f4d631e",
            ),
        ] {
            let b = &data[start..start + len];
            ensure(hash(b) == h, "Проверьте DXVK")?;
            pack.insert(format!("System/{n}"), b.to_vec());
        }
    } else {
        let mut zip = zip::ZipArchive::new(fs::File::open(path)?)?;
        for j in 0..zip.len() {
            let mut item = zip.by_index(j)?;
            if item.is_dir()
                || libraries_only && !item.name().to_ascii_lowercase().ends_with(".dll")
            {
                continue;
            }
            ensure(item.enclosed_name().is_some(), "Некорректный путь в архиве")?;
            let n = if i == 2 {
                item.name().to_owned()
            } else {
                format!("System/{}", item.name())
            };
            ensure(
                n.starts_with("System/") || n == "Data/GD3D11_Snow.vdf",
                "Проверьте архив GD3D11",
            )?;
            item.read_to_end(pack.entry(n).or_default())?;
        }
    }
    Ok(pack)
}

fn missing_library_files(root: &Path) -> Result<Pack> {
    let mut missing = Pack::new();
    let mut renderer = false;
    for i in 0..PACKS.len() {
        let archive = receipt(root, i);
        if !archive.try_exists()? {
            continue;
        }
        if i < 3 {
            ensure(!renderer, "Несколько активных рендереров")?;
            renderer = true;
        } else {
            ensure(renderer, "Не найден пакет рендерера для DXVK")?;
        }
        for (path, data) in unpack(&archive, i, true)? {
            let actual = sum(&root.join(&path))?;
            if actual == "-" {
                missing.insert(path, data);
            } else {
                ensure(actual == hash(&data), &format!("Изменён {path}"))?;
            }
        }
    }
    Ok(missing)
}

pub fn missing_libraries(root: &Path) -> Result<Vec<String>> {
    Ok(missing_library_files(root)?.into_keys().collect())
}

pub fn repair_libraries(root: &Path, missing: &[String]) -> Result {
    let mut batch = Batch::new(root)?;
    for (name, data) in missing_library_files(root)? {
        if missing.contains(&name) {
            let path = root.join(name);
            batch.put(&path, &data)?;
            ensure(!path.try_exists()?, "Файлы игры изменились")?;
        }
    }
    batch.commit()
}

pub fn recommend(model: &str, mb: u64, pixels: u64) -> usize {
    let m = model.to_uppercase().replace(' ', "");
    let mut n = if [
        "RTX308", "RTX309", "RTX407", "RTX408", "RTX409", "RTX507", "RTX508", "RTX509", "RX68",
        "RX69", "RX79", "RX90",
    ]
    .iter()
    .any(|x| m.contains(x))
    {
        4
    } else if [
        "RTX207", "RTX208", "RTX306", "RTX307", "RTX405", "RTX406", "RTX505", "RTX506", "RX57",
        "RX66", "RX67", "RX76", "RX77", "RX78", "ARCA5", "ARCA7", "ARCB5", "ARCB7",
    ]
    .iter()
    .any(|x| m.contains(x))
    {
        3
    } else if [
        "RTX2060", "RTX3050", "GTX1660", "GTX1070", "GTX1080", "RX580", "RX590", "RX5500",
        "RX5600", "RX6500", "ARCA3",
    ]
    .iter()
    .any(|x| m.contains(x))
        || mb >= 4096
    {
        2
    } else {
        1
    };
    if mb > 0 {
        n = n.min(match mb {
            0..3072 => 1,
            3072..6144 => 2,
            6144..8192 => 3,
            _ => 4,
        })
    }
    if (pixels > 4000000 || m.contains("LAPTOP")) && n > 1 {
        n -= 1
    }
    n
}
pub fn auto() -> usize {
    #[cfg(windows)]
    {
        use std::os::windows::process::CommandExt;
        let output=std::process::Command::new("powershell.exe").creation_flags(0x08000000).args(["-NoProfile","-Command","Get-CimInstance Win32_VideoController | ForEach-Object { Write-Output ($_.Name+'|'+[long]$_.AdapterRAM+'|'+([long]$_.CurrentHorizontalResolution*$_.CurrentVerticalResolution)) }"]).output();
        if let Ok(o) = output {
            return String::from_utf8_lossy(&o.stdout)
                .lines()
                .filter_map(|s| {
                    let mut f = s.split('|');
                    let model = f.next()?;
                    let mb = f.next()?.parse::<u64>().ok()? / 1048576;
                    Some(recommend(
                        model,
                        if mb >= 4095 { 0 } else { mb },
                        f.next()?.parse().ok()?,
                    ))
                })
                .max()
                .unwrap_or(1);
        }
    }
    recommend("", 0, 0)
}
fn config(b: &mut Batch, root: &Path, g: Graphics) -> Result {
    for (world, path, rows, tag) in [
        (false, API, EFFECTS, "DX11"),
        (true, WORLD, DISTANCE, "DX11-Mainland"),
    ] {
        let file = root.join(path);
        let raw = ini(&file)?;
        let mut s = raw.clone();
        let preset = backup(root, tag);
        let undo = |s: &mut String, old: &str, items: Vec<(&str, &str, &str)>| {
            let mut applied = old.to_owned();
            for &(a, k, v) in &items {
                set(&mut applied, a, k, Some(v))
            }
            if *s == applied {
                *s = old.into();
                return;
            }
            for (a, k, v) in items {
                if get(s, a, k).is_some_and(|x| {
                    x == v || x.parse::<f64>().is_ok() && x.parse::<f64>() == v.parse::<f64>()
                }) {
                    set(s, a, k, get(old, a, k))
                }
            }
        };
        if preset.exists() && (g.profile != 0 || !(1..=3).contains(&g.renderer)) {
            let old = ini(&preset)?;
            let p = old.as_bytes().get(1).copied().unwrap_or(0);
            ensure(
                old.starts_with(';')
                    && (b'1'..=b'4').contains(&p)
                    && old.as_bytes().get(2) == Some(&10),
                "Проверьте копию профиля",
            )?;
            let n = (p - b'0') as usize;
            let values: Vec<_> = rows
                .iter()
                .map(|r| {
                    if r[1].starts_with("Outdoor") {
                        format!("{}.000000", r[n + 1])
                    } else {
                        r[n + 1].to_owned()
                    }
                })
                .collect();
            undo(
                &mut s,
                &old[3..],
                rows.iter()
                    .zip(&values)
                    .map(|(r, v)| (r[0], r[1], v.as_str()))
                    .collect(),
            );
            if g.profile == 0 {
                b.file(&preset, None)?
            }
        }
        if !world {
            let light = backup(root, "DX12-Light");
            if light.exists() {
                undo(
                    &mut s,
                    &ini(&light)?,
                    LIGHT.iter().map(|&(k, v)| ("General", k, v)).collect(),
                );
                if g.renderer != 5 {
                    b.file(&light, None)?
                }
            }
            let api = backup(root, "GraphicsAPI");
            if g.renderer >= 3 {
                if !api.exists() {
                    b.put(&api, &bytes(&s))?
                }
                set(
                    &mut s,
                    "Display",
                    "GraphicsAPI",
                    Some(if g.renderer == 3 { "D3D11" } else { "D3D12" }),
                );
                if g.renderer == 5 {
                    b.put(&light, &bytes(&s))?;
                    for (k, v) in LIGHT {
                        set(&mut s, "General", k, Some(v))
                    }
                }
            } else if api.exists() {
                let value = get(&s, "Display", "GraphicsAPI").unwrap_or("").to_string();
                if matches!(value.as_str(), "D3D11" | "D3D12") {
                    undo(
                        &mut s,
                        &ini(&api)?,
                        vec![("Display", "GraphicsAPI", &value)],
                    )
                }
                b.file(&api, None)?
            }
        }
        if g.profile > 0 {
            b.put(&preset, &bytes(&format!(";{}\n{s}", g.profile)))?;
            for r in rows {
                let v = r[g.profile + 1];
                let value = if r[1].starts_with("Outdoor") {
                    format!("{v}.000000")
                } else {
                    v.to_owned()
                };
                set(&mut s, r[0], r[1], Some(&value))
            }
        }
        if s != raw {
            if s.is_empty() {
                b.file(&file, None)?
            } else {
                b.put(&file, &bytes(&s))?
            }
        }
    }
    Ok(())
}
pub fn change(root: &Path, mut g: Graphics) -> Result {
    if !(1..=3).contains(&g.renderer) {
        g.profile = 0;
        g.dxvk = false
    }
    if g.profile == 5 {
        g.profile = auto()
    }
    let mut b = Batch::new(root)?;
    let mut outgoing = Pack::new();
    let mut incoming = Pack::new();
    let mut count = 0;
    for (i, pack) in PACKS.iter().enumerate() {
        let p = receipt(root, i);
        if p.exists() {
            if i < 3 {
                count += 1;
            }
            if !desired(g, i) {
                outgoing.extend(unpack(&p, i, false)?);
                b.file(&p, None)?
            } else {
                ensure(sum(&p)? == pack.2, "Повреждён архив рендерера")?
            }
        } else if desired(g, i) {
            let file = root
                .join("ARU-27583160-A-download")
                .join(format!("{}.part", name(i)));
            let (url, len, digest) = *pack;
            download(&file, &format!("https://github.com/{url}"), len, digest)?;
            phase("Распаковка графического пакета");
            incoming.extend(unpack(&file, i, false)?);
            b.file(&p, Some(&file))?
        }
    }
    ensure(count <= 1, "Несколько активных рендереров")?;
    let proxy = "System/ddraw.dll";
    let external = count == 0 && root.join(proxy).exists();
    if g.renderer > 0 && external {
        ensure(g.replace, "Подтвердите резервирование ddraw.dll")?
    }
    let zip = root.join(EXT);
    let stamp = root.join(format!("{EXT}.sha256"));
    let mut originals = Pack::new();
    if outgoing.contains_key(proxy) && (zip.exists() || stamp.exists()) {
        ensure(
            hash(&read(&zip)?) == fs::read_to_string(&stamp)?,
            "Повреждена копия внешней графики",
        )?;
        let mut z = zip::ZipArchive::new(fs::File::open(&zip)?)?;
        for i in 0..z.len() {
            let mut item = z.by_index(i)?;
            let n = item.name().to_owned();
            ensure(
                outgoing.contains_key(&n)
                    && !matches!(n.as_str(), "System/d3d11.dll" | "System/dxgi.dll")
                    && item.size() < 256 * 1024 * 1024,
                "Неизвестный файл в резервной копии",
            )?;
            item.read_to_end(originals.entry(n).or_default())?;
        }
        ensure(originals.contains_key(proxy), "Нет копии ddraw.dll")?;
    }
    for (n, data) in outgoing {
        let p = root.join(&n);
        if p.exists() {
            ensure(sum(&p)? == hash(&data), &format!("Изменён {n}"))?
        }
        if !incoming.contains_key(&n) {
            if let Some(old) = originals.remove(&n) {
                b.put(&p, &old)?
            } else {
                b.file(&p, None)?
            }
        } else if let Some(data) = incoming.remove(&n) {
            b.put(&p, &data)?
        }
    }
    if incoming.contains_key(proxy) && count == 0 {
        ensure(
            !zip.exists() && !stamp.exists(),
            "Уже есть копия внешней графики",
        )?
    }
    for (n, data) in incoming {
        let p = root.join(&n);
        if p.try_exists()? {
            let saved = originals.contains_key(proxy);
            let dxvk = matches!(n.as_str(), "System/d3d11.dll" | "System/dxgi.dll");
            // A previous switch can leave original files that only the next pack uses.
            // Keep identical files in the backup so uninstall never removes them.
            if saved && !dxvk && sum(&p)? == hash(&data) {
                originals.insert(n, data);
                continue;
            }
            ensure(
                g.replace && (external || saved) && !dxvk,
                &format!("Сторонний файл {n}"),
            )?;
            originals.insert(n, read(&p)?);
        }
        b.put(&p, &data)?
    }
    if !originals.is_empty() {
        let mut z = zip::ZipWriter::new(Cursor::new(vec![]));
        for (n, data) in originals {
            z.start_file(
                n,
                zip::write::SimpleFileOptions::default()
                    .compression_method(zip::CompressionMethod::Stored),
            )?;
            z.write_all(&data)?
        }
        let data = z.finish()?.into_inner();
        b.put(&zip, &data)?;
        b.put(&stamp, hash(&data).as_bytes())?
    } else if count == 1 && g.renderer == 0 {
        b.file(&zip, None)?;
        b.file(&stamp, None)?
    }
    config(&mut b, root, g)?;
    b.commit()
}
#[cfg(test)]
mod tests {
    use super::*;
    #[test]
    #[ignore = "uses ARU_FIXTURES"]
    fn renderer_roundtrip() -> Result {
        let dir = tempfile::tempdir()?;
        let root = dir.path();
        let cache = root.join("ARU-27583160-A-download");
        mkdir(&cache)?;
        mkdir(&root.join("System"))?;
        mkdir(&root.join("Data"))?;
        let proxy = root.join("System/ddraw.dll");
        fs::write(&proxy, b"third-party")?;
        let source = PathBuf::from(std::env::var_os("ARU_FIXTURES").unwrap());
        fs::copy(receipt(&source, 2), cache.join(format!("{}.part", name(2))))?;
        let mut g = Graphics {
            renderer: 3,
            profile: 4,
            ..Default::default()
        };
        assert!(change(root, g).is_err());
        g.replace = true;
        change(root, g)?;
        assert_eq!(
            get(&ini(&root.join(WORLD))?, "General", "SectionDrawRadius"),
            Some("7")
        );
        g.renderer = 5;
        g.profile = 0;
        change(root, g)?;
        assert_eq!(detect(root).renderer, 5);
        assert_eq!(
            get(&ini(&root.join(API))?, "General", "Exposure"),
            Some("0.75")
        );
        let settings = sum(&root.join(API))?;
        let expected = sum(&proxy)?;
        fs::remove_file(&proxy)?;
        let missing = missing_libraries(root)?;
        assert_eq!(missing, ["System/ddraw.dll"]);
        fs::write(&proxy, b"manual replacement")?;
        assert!(repair_libraries(root, &missing).is_err());
        assert_eq!(fs::read(&proxy)?, b"manual replacement");
        fs::remove_file(&proxy)?;
        repair_libraries(root, &missing)?;
        repair_libraries(root, &missing)?;
        assert!(missing_libraries(root)?.is_empty());
        assert_eq!(sum(&proxy)?, expected);
        assert_eq!(sum(&root.join(API))?, settings);
        if std::env::var_os("ARU_CHECK_SOURCES").is_some() {
            for (renderer, profile, dxvk) in
                [(1, 1, false), (2, 2, true), (3, 3, false), (4, 0, false)]
            {
                let next = Graphics {
                    renderer,
                    profile,
                    dxvk,
                    replace: true,
                };
                change(root, next)?;
                assert_eq!(detect(root).renderer, renderer);
                assert_eq!(detect(root).dxvk, dxvk);
                println!("verified {} DXVK={dxvk}", NAMES[renderer]);
            }
        }
        change(root, Graphics::default())?;
        assert_eq!(fs::read(proxy)?, b"third-party");
        assert!(!root.join(EXT).exists());
        assert!(!receipt(root, 2).exists());
        Ok(())
    }
}
