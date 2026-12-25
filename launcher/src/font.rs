// Only the two known Train Studio variants in an existing installer journal.
use sha2::{Digest, Sha256};
use std::{
    fs,
    io::{self, Write},
    path::{Path, PathBuf},
};
const NAME: &str = "Archolos_RU_Fonts.vdf";
const NORMAL: &str = "b76f78ce224c946bbe36f4ad8778f8ccb873179a743df0a2be06c384ee669dfb";
const COMPACT: &str = "5a80fab00c535af4331a5f226e75598f451056f605e72c2cd9d246305d193191";
const BACKUP: &str = "Archolos-RU-restore-27583160-A";
const WIDTHS: &[u8; 512] = include_bytes!("../assets/widths.table");
pub(super) fn hash(data: &[u8]) -> String {
    format!("{:x}", Sha256::digest(data))
}
pub(super) fn ensure(ok: bool, msg: &str) -> io::Result<()> {
    if ok {
        Ok(())
    } else {
        Err(io::Error::other(msg.to_owned()))
    }
}
pub(super) fn checked(p: &Path) -> io::Result<()> {
    let meta = fs::symlink_metadata(p)?;
    #[cfg(windows)]
    {
        use std::os::windows::fs::MetadataExt;
        ensure(
            meta.file_attributes() & 0x400 == 0,
            "Обнаружена точка повторной обработки",
        )?;
    }
    ensure(!meta.is_symlink(), "Ссылки не поддерживаются")
}
pub(super) fn stage(path: &Path, data: &[u8]) -> io::Result<()> {
    let mut f = fs::OpenOptions::new()
        .create_new(true)
        .write(true)
        .open(path)?;
    f.write_all(data)?;
    f.sync_all()
}
fn paths(root: &Path) -> (PathBuf, PathBuf) {
    (
        root.join("Data").join(NAME),
        root.join(BACKUP).join("plan.txt"),
    )
}
fn read(root: &Path) -> io::Result<(Vec<u8>, String, bool)> {
    let (file, journal) = paths(root);
    for p in [
        root,
        file.parent().unwrap(),
        journal.parent().unwrap(),
        &file,
        &journal,
    ] {
        checked(p)?
    }
    ensure(
        !root.join("Archolos-RU-restore-27571737-C").exists(),
        "Найдена старая копия восстановления",
    )?;
    ensure(
        fs::metadata(&file)?.len() == 3017037 && fs::metadata(&journal)?.len() < 65536,
        "Неизвестный формат данных",
    )?;
    let data = fs::read(file)?;
    let plan = fs::read_to_string(journal)?;
    let h = hash(&data);
    ensure(h == NORMAL || h == COMPACT, "Неизвестная версия шрифта")?;
    let row = font_row(&plan)?;
    let fields: Vec<_> = row.split('\t').collect();
    ensure(
        fields.get(2) == Some(&h.as_str())
            && (fields.len() == 3 || fields.len() == 4 && fields[3] == "original" && h == NORMAL),
        "Шрифт не совпадает с журналом установки",
    )?;
    Ok((data, plan, h == COMPACT))
}
fn font_row(plan: &str) -> io::Result<&str> {
    let mut rows = plan
        .trim_start_matches('\u{feff}')
        .lines()
        .filter(|l| l.split('\t').next() == Some(NAME));
    let row = rows
        .next()
        .ok_or_else(|| io::Error::other("Шрифт не зарегистрирован"))?;
    ensure(rows.next().is_none(), "Повторная запись шрифта")?;
    Ok(row)
}
pub fn current(root: &Path) -> Option<bool> {
    read(root).ok().map(|(_, _, c)| c)
}
pub(super) fn closed() -> io::Result<()> {
    #[cfg(windows)]
    {
        use std::os::windows::process::CommandExt;
        let output = std::process::Command::new("tasklist.exe")
            .args(["/FI", "IMAGENAME eq Gothic2.exe", "/NH"])
            .creation_flags(0x08000000)
            .output()?;
        ensure(
            output.status.success()
                && !String::from_utf8_lossy(&output.stdout)
                    .to_lowercase()
                    .contains("gothic2.exe"),
            "Закройте игру перед применением изменений",
        )?;
    }
    Ok(())
}
#[cfg(test)]
pub fn switch(root: &Path, from: bool) -> io::Result<()> {
    closed()?;
    let (file, journal) = paths(root);
    let (mut bytes, old, compact) = read(root)?;
    ensure(
        compact == from,
        "Шрифт уже изменён. Выберите папку повторно",
    )?;
    let next = if from { NORMAL } else { COMPACT };
    resize(&mut bytes, from);
    ensure(hash(&bytes) == next, "Не удалось проверить новый шрифт")?;
    let row = font_row(&old)?;
    let entry = format!(
        "{NAME}\t{}\t{next}{}",
        row.split('\t').nth(1).unwrap(),
        if from { "\toriginal" } else { "" }
    );
    let updated = old.replacen(row, &entry, 1);
    let work = root.join(BACKUP).join("launcher-font");
    fs::create_dir(&work).map_err(|e| io::Error::other(format!("{} — {e}", work.display())))?;
    let staged = work.join("new");
    let previous = work.join("before");
    let plan = work.join("journal");
    let result = (|| -> io::Result<()> {
        stage(&staged, &bytes)?;
        stage(&plan, updated.as_bytes())?;
        let (original, actual, mode) = read(root)?;
        ensure(
            actual == old && mode == from,
            "Файлы изменились во время установки",
        )?;
        stage(&previous, &original)?;
        fs::rename(&staged, &file)?;
        if let Err(e) = fs::rename(&plan, &journal) {
            fs::rename(&previous, &file).map_err(|_| {
                io::Error::other(format!("Восстановите шрифт из {}", previous.display()))
            })?;
            return Err(e);
        }
        Ok(())
    })();
    if result.is_ok() || current(root) == Some(from) {
        for path in [previous, staged, plan] {
            if path.is_file() {
                fs::remove_file(path)?
            }
        }
        fs::remove_dir(&work)?;
    }
    result
}
pub fn resize(bytes: &mut [u8], from: bool) {
    for (n, pos) in [2483974, 3012685].into_iter().enumerate() {
        bytes[pos - 8] = if from { 35 } else { 31 };
        for (i, w) in WIDTHS[n * 256..][..256].iter().enumerate() {
            bytes[pos + i] = if from {
                *w
            } else {
                ((*w as u16 * 31 + 17) / 35) as u8
            };
        }
    }
}

#[cfg(test)]
mod tests {
    use super::*;
    #[test]
    #[ignore = "requires local 2.0.1.29 release archive"]
    fn change_and_restore() -> io::Result<()> {
        let dir = tempfile::tempdir()?;
        let root = dir.path();
        let (file, journal) = paths(root);
        fs::create_dir(root.join(BACKUP))?;
        fs::create_dir(root.join("Data"))?;
        let original = fs::read("../build/2.0.1.29/release/Archolos_RU_Fonts.vdf")?;
        let text = format!("\u{feff}{NAME}\t-\t{NORMAL}\toriginal\r\nOther\t-\t-\r\n");
        fs::write(&file, &original)?;
        fs::write(&journal, &text)?;
        switch(root, false)?;
        assert_eq!(current(root), Some(true));
        assert!(switch(root, false).is_err());
        switch(root, true)?;
        assert_eq!(fs::read_to_string(&journal)?, text);
        assert_eq!(fs::read(&file)?, original);
        if let Some(copy) = std::env::var_os("ARCHOLOS_TEST_COPY") {
            let (archive, plan) = paths(Path::new(&copy));
            fs::copy(&archive, &file)?;
            fs::copy(&plan, &journal)?;
            switch(root, true)?;
            switch(root, false)?;
            assert_eq!(fs::read(&journal)?, fs::read(plan)?);
            assert_eq!(fs::read(&file)?, fs::read(archive)?);
        }
        fs::write(&file, b"changed")?;
        assert!(switch(root, false).is_err());
        assert_eq!(fs::read(&file)?, b"changed");
        Ok(())
    }
}
