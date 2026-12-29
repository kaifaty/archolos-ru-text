mod windows;

use std::{
    path::{Path, PathBuf},
    sync::{Arc, Mutex},
    time::{Duration, Instant},
};

// Keep private directory names out of the clipboard report.
fn location(root: &Path, path: &Path) -> String {
    let Some(dir) = path.parent() else {
        return "путь неизвестен".into();
    };
    let same = |other: &Path| {
        dir.as_os_str().eq_ignore_ascii_case(other.as_os_str())
            || matches!((dir.canonicalize(), other.canonicalize()), (Ok(a), Ok(b)) if a == b)
    };
    if same(&root.join("System")) {
        return r"<игра>\System\BinkW32.dll".into();
    }
    if same(root) {
        return r"<игра>\BinkW32.dll".into();
    }
    if let Some(win) = std::env::var_os("SystemRoot").map(PathBuf::from) {
        for sub in ["SysWOW64", "System32", ""] {
            if same(&win.join(sub)) {
                return format!(
                    r"%SystemRoot%\{}",
                    Path::new(sub).join("BinkW32.dll").display()
                );
            }
        }
    }
    "другая папка (путь скрыт)".into()
}

#[derive(Default)]
pub struct Trace {
    root: PathBuf,
    log: Arc<Mutex<String>>,
}

impl Trace {
    pub fn start(root: &Path) -> Self {
        let trace = Self {
            root: root.into(),
            ..Self::default()
        };
        let log = Arc::downgrade(&trace.log);
        let root = root.to_owned();
        let start = Instant::now();
        if std::thread::Builder::new()
            .spawn(move || {
                let mut previous = Vec::<String>::new();
                while let Some(log) = log.upgrade() {
                    let elapsed = start.elapsed();
                    if elapsed.as_secs() >= 90 {
                        log.lock().unwrap().push_str("Наблюдение завершено.\n");
                        break;
                    }
                    let current = windows::sample(&root);
                    if current != previous {
                        let mut out = log.lock().unwrap();
                        for line in current.iter().filter(|s| !previous.contains(s)) {
                            out.push_str(&format!("+{:.1} с · {line}\n", elapsed.as_secs_f32()));
                        }
                        for line in previous.iter().filter(|s| !current.contains(s)) {
                            out.push_str(&format!(
                                "+{:.1} с · больше не наблюдается · {line}\n",
                                elapsed.as_secs_f32()
                            ));
                        }
                        previous = current;
                    }
                    std::thread::sleep(Duration::from_millis(500));
                }
            })
            .is_err()
        {
            trace
                .log
                .lock()
                .unwrap()
                .push_str("Не удалось запустить наблюдение.\n");
        }
        trace
    }

    pub fn report(&self, root: &Path) -> String {
        if self.root != root {
            return String::new();
        }
        let log = self.log.lock().unwrap();
        format!(
            "Последний запуск · наблюдение до 90 с\n{}",
            if log.is_empty() {
                "Пока нет данных.\n"
            } else {
                &log
            }
        )
    }
}
