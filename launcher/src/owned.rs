use crate::{
    console,
    files::{Batch, sum},
    font::{checked, ensure, hash},
    input, regen,
};
use std::{
    fmt, io,
    path::{Path, PathBuf},
};

#[derive(Clone, Copy, Debug)]
pub enum Kind {
    Console,
    Input,
    Regeneration,
}

#[derive(Debug)]
struct Missing(&'static str);

impl fmt::Display for Missing {
    fn fmt(&self, f: &mut fmt::Formatter<'_>) -> fmt::Result {
        write!(f, "Отсутствует {}.dll. Настройки сохранились.", self.0)
    }
}
impl std::error::Error for Missing {}

pub fn missing(error: &io::Error) -> bool {
    error.get_ref().is_some_and(|e| e.is::<Missing>())
}

#[derive(PartialEq)]
enum Version {
    Absent,
    Current,
    Legacy,
    Unknown,
}

impl Kind {
    fn name(self) -> &'static str {
        match self {
            Self::Console => "ArcholosConsole",
            Self::Input => "ArcholosInput",
            Self::Regeneration => "ArcholosRegeneration",
        }
    }

    fn image(self) -> &'static [u8] {
        match self {
            Self::Console => console::DLL,
            Self::Input => input::DLL,
            Self::Regeneration => regen::DLL,
        }
    }

    pub fn module(self, root: &Path) -> PathBuf {
        root.join("System/Autorun")
            .join(format!("{}.dll", self.name()))
    }

    pub fn settings(self, root: &Path) -> PathBuf {
        root.join("System").join(format!("{}.ini", self.name()))
    }

    fn version(self, root: &Path) -> io::Result<Version> {
        checked(&root.join("System"))?;
        let path = self.module(root);
        for p in [path.parent().unwrap(), &path] {
            match checked(p) {
                Err(e) if e.kind() == io::ErrorKind::NotFound => return Ok(Version::Absent),
                result => result?,
            }
        }
        let digest = sum(&path)?;
        if !self.image().is_empty() && digest == hash(self.image()) {
            return Ok(Version::Current);
        }
        // Exact SHA-256 of embedded DLLs from published Windows launchers.
        let known: &[&str] = match self {
            Self::Console => &[
                "f2486e08dfcb533ebdbb06470fe507c856b07fe55f45da8749153a227cdbe4ed", // 0.2.9–10
                "0e8e3d44a1054bbe844600db2b6e2baa5b0cd6fcb89d4ebcbd5a9c0ad023cf80", // 0.2.11
                "0bb5628302f98d4461b685f9b3d420b419e576ff486ab88d6fa81809ef2b887b", // 0.2.12
            ],
            Self::Input => &["24be75688d973181d7553708b4591b2a087330006364c93192a9c2f219d9feda"],
            Self::Regeneration => {
                &["b57318e741b572e4c6c65551296c1f62961b4335e5f5791954363615a42c5220"]
            }
        };
        Ok(if known.contains(&digest.as_str()) {
            Version::Legacy
        } else {
            Version::Unknown
        })
    }

    pub fn detect<T: Default>(
        self,
        root: &Path,
        parse: fn(&Path) -> io::Result<T>,
    ) -> io::Result<T> {
        let path = self.settings(root);
        match self.version(root)? {
            Version::Unknown => Err(io::Error::other(format!(
                "Неизвестная версия {}.dll",
                self.name()
            ))),
            Version::Absent if !path.try_exists()? => Ok(T::default()),
            Version::Absent => {
                parse(&path)?;
                Err(io::Error::other(Missing(self.name())))
            }
            _ => parse(&path),
        }
    }

    pub fn ready(self, root: &Path) -> io::Result<()> {
        ensure(!self.image().is_empty(), "Плагин доступен в сборке Windows")?;
        ensure(
            root.join("Data/Union.vdf").is_file() && root.join("System/Union.patch").is_file(),
            "Проверьте штатные файлы Union",
        )?;
        match self {
            Self::Console => console::check_conflicts(root),
            Self::Input => input::check_conflicts(root),
            Self::Regeneration => Ok(()),
        }
    }

    pub fn upgrade(self, root: &Path) -> io::Result<bool> {
        if self.version(root)? != Version::Legacy {
            return Ok(false);
        }
        self.replace(root, Version::Legacy)?;
        Ok(true)
    }

    pub fn repair(self, root: &Path) -> io::Result<()> {
        ensure(
            self.version(root)? == Version::Absent,
            "Файл плагина уже существует. Обновите список плагинов.",
        )?;
        self.replace(root, Version::Absent)
    }

    fn replace(self, root: &Path, expected: Version) -> io::Result<()> {
        let mut batch = Batch::new(root)?;
        self.ready(root)?;
        let path = self.settings(root);
        match self {
            Self::Console => {
                console::settings(&path)?;
            }
            Self::Input => {
                input::settings(&path)?;
                input::check_wrapper(root)?;
            }
            Self::Regeneration => {
                regen::settings(&path)?;
            }
        }
        batch.put(&self.module(root), self.image())?;
        ensure(self.version(root)? == expected, "Файл плагина изменился")?;
        batch.commit()
    }
}
