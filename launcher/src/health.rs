use crate::{
    files::{mkdir, read, sum},
    font::{checked, ensure, hash},
    game, local,
    packages::ASSETS,
};
use std::{
    fs,
    io::{self, Write},
    path::{Path, PathBuf},
};

#[derive(Debug, Default)]
pub struct Report {
    pub changed: Option<(String, String)>,
    pub build: Option<String>,
    pub missing: Vec<usize>,
    pub libraries: Vec<String>,
    pub bytes: u64,
    pub warnings: Vec<String>,
}

// Only remember completed Steam updates. A test copy has its own baseline.
fn track_build(root: &Path, report: &mut Report) -> io::Result<()> {
    let Some(apps) = root.ancestors().nth(2) else {
        return Ok(());
    };
    let path = apps.join(game::ACF);
    if !path.try_exists()? {
        return Ok(());
    }
    checked(&path)?;
    let acf = fs::read_to_string(path)?;
    let id = game::value(&acf, "buildid").unwrap_or_default();
    ensure(
        game::matches_install(root, &acf)
            && game::value(&acf, "StateFlags") == Some("4")
            && id.parse::<u64>().is_ok_and(|v| v > 0)
            && game::value(&acf, "TargetBuildID")
                .is_none_or(|target| matches!(target, "" | "0") || target == id),
        "Дождитесь завершения обновления игры в Steam",
    )?;
    report.build = Some(id.to_owned());
    let dir = std::env::var_os("LOCALAPPDATA")
        .map(PathBuf::from)
        .or_else(|| std::env::var_os("HOME").map(|p| PathBuf::from(p).join(".cache")))
        .ok_or_else(|| io::Error::other("Нет папки кеша"))?
        .join("Archolos-RU/Builds");
    mkdir(&dir)?;
    let key = hash(root.canonicalize()?.as_os_str().as_encoded_bytes());
    let file = dir.join(key);
    let bytes = read(&file)?;
    let old = String::from_utf8_lossy(&bytes);
    if old == id {
        return Ok(());
    }
    if old.parse::<u64>().is_ok_and(|n| n > 0) {
        report.changed = Some((old.into_owned(), id.to_owned()));
    }
    let mut tmp = tempfile::NamedTempFile::new_in(&dir)?;
    tmp.write_all(id.as_bytes())?;
    tmp.persist(file)?;
    Ok(())
}

pub fn inspect(root: &Path) -> io::Result<Report> {
    let mut report = Report::default();
    let data = root.join("Data");
    checked(root)?;
    checked(&data)?;
    match crate::official::refresh(root, true) {
        Ok(Some(note)) => report.warnings.push(note.into()),
        Err(_) => report
            .warnings
            .push("Проверьте исправления в «Локализации»".into()),
        _ => {}
    }
    let (backup, plan) = local::load(root)?;
    let labels: [&str; ASSETS.len()] = [
        "Озвучка 1",
        "Озвучка 2",
        "Озвучка 3",
        "Озвучка 4",
        "Новые реплики",
        "Реакции",
        "Текст",
        "Карты",
        "Шрифт",
    ];
    for (i, &(name, digest, size)) in ASSETS.iter().enumerate() {
        // A cached archive alone is not evidence that the player enabled it.
        let Some(row) = plan.get(name) else {
            continue;
        };
        let label = labels[i];
        let expected = row[2].as_str();
        let actual = match sum(&data.join(name)) {
            Ok(value) => value,
            Err(_) => {
                report.warnings.push(format!("{label} · файл недоступен"));
                continue;
            }
        };
        if actual == expected {
            if i < 6 && actual == digest && !matches!(local::cache_voice(root, i), Ok(true)) {
                report.warnings.push(format!("{label} · кеш недоступен"));
            }
            continue;
        }
        if actual != "-" {
            report
                .warnings
                .push(format!("{label} · файл изменён или повреждён"));
            continue;
        }
        if backup.join(format!("{name}.off")).try_exists()? {
            report
                .warnings
                .push(format!("{label} · есть отключённая копия"));
            continue;
        }
        let cost = if i == 6 && row.get(3).is_some_and(|s| s.starts_with("crowdin")) {
            Ok(None)
        } else if i >= 6 {
            local::repair_cost(root, i, expected)
        } else if expected == digest {
            local::cache_voice(root, i).map(|cached| Some(if cached { 0 } else { size }))
        } else {
            Ok(None)
        };
        match cost {
            Ok(Some(bytes)) => {
                report.missing.push(i);
                report.bytes += bytes;
            }
            Ok(None) => report.warnings.push(format!("{label} · файл отсутствует")),
            Err(_) => report
                .warnings
                .push(format!("{label} · проверьте локализацию")),
        }
    }
    match crate::graphics::missing_libraries(root) {
        Ok(files) => report.libraries = files,
        Err(_) => report.warnings.push("Проверьте файлы графики".into()),
    }
    if track_build(root, &mut report).is_err() {
        report
            .warnings
            .push("Не удалось сверить версию Steam".into());
    }
    Ok(report)
}
