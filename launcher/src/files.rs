use crate::font::{checked, closed, ensure, hash};
use sha2::{Digest, Sha256};
use std::{
    fs,
    io::{self, Read, Write},
    path::{Path, PathBuf},
};
pub type Result<T = ()> = io::Result<T>;
pub fn sum(p: &Path) -> Result<String> {
    if !p.try_exists()? {
        return Ok("-".into());
    }
    checked(p)?;
    let mut h = Sha256::new();
    io::copy(&mut fs::File::open(p)?, &mut h)?;
    Ok(format!("{:x}", h.finalize()))
}
pub fn mkdir(p: &Path) -> Result {
    if !p.try_exists()? {
        mkdir(p.parent().ok_or_else(|| io::Error::other("Нет папки"))?)?;
        fs::create_dir(p)?;
    }
    checked(p)
}
pub fn read(p: &Path) -> Result<Vec<u8>> {
    if !p.try_exists()? {
        return Ok(vec![]);
    }
    checked(p)?;
    fs::read(p)
}
use std::sync::atomic::{AtomicBool, Ordering};
pub static CANCEL: AtomicBool = AtomicBool::new(false);
pub fn checkpoint() -> Result {
    ensure(!CANCEL.load(Ordering::Relaxed), "Операция отменена")
}
pub fn transfer(input: &mut impl Read, output: &mut impl Write) -> Result {
    let mut buf = vec![0; 128 * 1024];
    loop {
        checkpoint()?;
        let n = input.read(&mut buf)?;
        if n == 0 {
            break;
        }
        output.write_all(&buf[..n])?;
    }
    Ok(())
}
pub fn download(path: &Path, url: &str, len: u64, digest: &str) -> Result {
    checkpoint()?;
    if sum(path)? == digest {
        return Ok(());
    }
    ensure(!path.try_exists()?, "Повреждён файл в кеше")?;
    mkdir(path.parent().unwrap())?;
    let part = path.with_file_name(format!(
        "{}.partial",
        path.file_name().unwrap().to_string_lossy()
    ));
    if part.try_exists()? {
        checked(&part)?;
    }
    let offset = fs::metadata(&part).map(|m| m.len()).unwrap_or_default();
    let mut req = ureq::get(url).header("User-Agent", "ArcholosLauncher");
    if offset > 0 && offset < len {
        req = req.header("Range", format!("bytes={offset}-"))
    }
    let mut response = req
        .config()
        .timeout_recv_response(Some(std::time::Duration::from_secs(60)))
        .build()
        .call()
        .map_err(io::Error::other)?;
    let append = response.status() == 206 && offset < len;
    let mut out = fs::OpenOptions::new()
        .create(true)
        .write(true)
        .truncate(!append)
        .append(append)
        .open(&part)?;
    transfer(&mut response.body_mut().as_reader().take(len + 1), &mut out)?;
    out.sync_all()?;
    drop(out);
    if fs::metadata(&part)?.len() != len || sum(&part)? != digest {
        fs::remove_file(part)?;
        return Err(io::Error::other("Загрузка не прошла проверку SHA-256"));
    }
    fs::rename(part, path)
}
struct Edit {
    path: PathBuf,
    old: String,
    new: Option<PathBuf>,
}
pub struct Batch {
    work: tempfile::TempDir,
    edits: Vec<Edit>,
}
impl Batch {
    pub fn new(root: &Path) -> Result<Self> {
        checked(root)?;
        closed()?;
        Ok(Self {
            work: tempfile::Builder::new().prefix("ARU-").tempdir_in(root)?,
            edits: vec![],
        })
    }
    pub fn stage(&self) -> &Path {
        self.work.path()
    }
    pub fn file(&mut self, path: &Path, source: Option<&Path>) -> Result {
        let old = sum(path)?;
        let new = if let Some(source) = source {
            checked(source)?;
            if sum(source)? == old {
                return Ok(());
            }
            let tmp = self.stage().join(format!("{}.new", self.edits.len()));
            fs::copy(source, &tmp)?;
            Some(tmp)
        } else if old == "-" {
            return Ok(());
        } else {
            None
        };
        self.add(path, old, new)
    }
    fn add(&mut self, path: &Path, old: String, new: Option<PathBuf>) -> Result {
        ensure(
            !self.edits.iter().any(|e| e.path == path),
            "Повторная запись файла",
        )?;
        self.edits.push(Edit {
            path: path.to_owned(),
            old,
            new,
        });
        Ok(())
    }
    pub fn put(&mut self, path: &Path, bytes: &[u8]) -> Result {
        let old = sum(path)?;
        if old == hash(bytes) {
            return Ok(());
        }
        let tmp = self.stage().join(format!("{}.new", self.edits.len()));
        crate::font::stage(&tmp, bytes)?;
        self.add(path, old, Some(tmp))
    }
    pub fn commit(self) -> Result {
        closed()?;
        let mut log = fs::File::create(self.stage().join("changes.txt"))?;
        for e in &self.edits {
            let mut parent = e.path.parent();
            while let Some(p) = parent {
                if p.try_exists()? {
                    checked(p)?
                }
                if Some(p) == self.stage().parent() {
                    break;
                }
                parent = p.parent()
            }
            ensure(sum(&e.path)? == e.old, "Файлы игры изменились")?;
            writeln!(log, "{}\t{}", e.old, e.path.display())?;
        }
        checkpoint()?;
        closed()?;
        log.sync_all()?;
        drop(log);
        let mut undo = vec![];
        let result = (|| -> Result {
            for (i, e) in self.edits.iter().enumerate() {
                let path = &e.path;
                mkdir(path.parent().unwrap())?;
                let before = self.stage().join(format!("{i}.before"));
                if e.old != "-" {
                    fs::rename(path, &before)?;
                }
                undo.push((path, before, false));
                if let Some(new) = &e.new {
                    fs::rename(new, path)?;
                    undo.last_mut().unwrap().2 = true;
                }
            }
            Ok(())
        })();
        if result.is_err() {
            for (path, before, written) in undo.into_iter().rev() {
                if written && fs::remove_file(path).is_err()
                    || before.exists() && fs::rename(before, path).is_err()
                {
                    return Err(io::Error::other(format!(
                        "Копия для восстановления: {}",
                        self.work.keep().display()
                    )));
                }
            }
        }
        result
    }
}
pub fn ini(path: &Path) -> Result<String> {
    Ok(read(path)?.into_iter().map(char::from).collect())
}
pub fn bytes(s: &str) -> Vec<u8> {
    s.chars().map(|c| c as u8).collect()
}
fn field(s: &str, section: &str, key: &str) -> (Option<std::ops::Range<usize>>, Option<usize>) {
    let (mut inside, mut pos, mut insert) = (false, 0, None);
    for line in s.split_inclusive('\n') {
        let t = line.trim();
        if t.starts_with('[') {
            inside = t.eq_ignore_ascii_case(&format!("[{section}]"))
        }
        if inside {
            insert = Some(pos + line.len());
            if let Some((name, v)) = line.split_once('=')
                && name.trim().eq_ignore_ascii_case(key)
            {
                let value = v.split(';').next().unwrap().trim();
                let start = pos + name.len() + 1 + v.find(value).unwrap();
                return (Some(start..start + value.len()), insert);
            }
        }
        pos += line.len();
    }
    (None, insert)
}
pub fn get<'a>(s: &'a str, a: &str, b: &str) -> Option<&'a str> {
    field(s, a, b).0.map(|r| &s[r])
}
pub fn set(s: &mut String, a: &str, b: &str, v: Option<&str>) {
    let (r, i) = field(s, a, b);
    if let Some(r) = r {
        if let Some(v) = v {
            s.replace_range(r, v)
        } else {
            let start = s[..r.start].rfind('\n').map_or(0, |i| i + 1);
            let end = s[r.end..].find('\n').map_or(s.len(), |i| r.end + i + 1);
            s.replace_range(start..end, "")
        }
    } else if let Some(v) = v {
        let idx = i.unwrap_or(s.len());
        let mut line = String::new();
        if idx > 0 && !s[..idx].ends_with('\n') {
            line.push_str("\r\n")
        }
        if i.is_none() {
            line.push_str(&format!("[{a}]\r\n"))
        }
        line.push_str(&format!("{b}={v}\r\n"));
        s.insert_str(idx, &line)
    }
}
