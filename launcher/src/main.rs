#![cfg_attr(windows, windows_subsystem = "windows")]
#[cfg(windows)]
mod bink;
mod console;
mod console_ui;
mod crowdin;
mod delivery;
mod files;
mod font;
mod gallery;
mod game;
mod graphics;
mod health;
#[cfg(test)]
mod health_tests;
mod health_ui;
mod input;
mod input_ui;
mod language;
mod local;
mod official;
mod official_menu;
mod official_text;
mod official_volume;
mod owned;
mod packages;
mod plugins;
mod regen;
mod regen_ui;
mod voices;
use graphics::Graphics;
use local::{Mode, Options};
#[derive(Clone, Copy, Default)]
struct Pending {
    groups: [bool; 4],
    graphics: bool,
    regen: Option<regen::Config>,
    console: Option<console::Config>,
    input: Option<input::Config>,
    restore: bool,
    shortcut: bool,
}
impl Pending {
    fn count(&self) -> usize {
        self.groups.iter().filter(|x| **x).count()
            + usize::from(self.graphics)
            + usize::from(self.regen.is_some())
            + usize::from(self.console.is_some())
            + usize::from(self.input.is_some())
            + usize::from(self.restore)
            + usize::from(self.shortcut)
    }
}
const GROUPS: [Mode; 4] = [Mode::Text, Mode::Voice, Mode::Reactions, Mode::Font];
use plugins::Status;
use std::sync::{Arc, mpsc};
struct Outcome {
    offer: Option<delivery::Asset>,
    update: bool,
    failed: bool,
    todo: Pending,
    choices: [bool; plugins::COUNT],
    note: String,
}
use game::{Game, GameError};
use rune::{AppSpec, Color, Cursor, Cx, El, Pixels, TextStyle, Tx, col, el, row, text};
use std::path::{Path, PathBuf};
const NAV: [&str; 4] = ["Локализация", "Графика", "Плагины", "Настройки"];
const PLUGS: [(&str, &str); plugins::COUNT] = [
    (
        "QuickLoot",
        "Уберите оружие и наведитесь на предмет или доступный ящик. Нажмите V или правую кнопку мыши, чтобы собрать добычу.",
    ),
    (
        "Hedin Screen Info",
        "Показывает время и здоровье. Z ускоряет мир в три раза, включая противников и игровые часы. Нажмите Z снова для обычной скорости.",
    ),
    (
        "Hedin XP Bar",
        "Показывает внизу экрана, сколько опыта уже накоплено и сколько осталось до следующего уровня.",
    ),
    (
        "zSavesBackuper",
        "Хранит до десяти резервных копий сохранений в папке Archolos-RU-Backups рядом с игрой. Потребуется место на диске.",
    ),
    (
        "Advanced Inventory",
        "Нажмите Tab, чтобы открыть инвентарь с категориями, поиском по названию и избранными предметами.",
    ),
    (
        "Thief Helper",
        "Даёт подсказки при взломе и карманных кражах. Нужны навыки героя. Метки у персонажей зависят от сценария.",
    ),
    (
        "HP Monitor",
        "Показывает в цифрах, сколько здоровья потеряли или восстановили герой и ближайшие существа.",
    ),
    (
        "zNoFriendlyFire",
        "Помогает избежать случайных ударов по союзникам и нейтральным персонажам во время боя с врагом.",
    ),
    (
        "Vob Locator",
        "Нажмите минус, чтобы подсветить предметы, сундуки и существ. Повторное нажатие отключает подсветку.",
    ),
    (
        "Геймпад · zGamePad",
        "Управление героем, камерой и меню с геймпада. Есть подсказки кнопок и вибрация. Поддерживаются Xbox, DualShock 4 и DualSense. В Steam отключите Steam Input для игры. Если меняли enableJoystick в Gothic.ini, верните значение 0.",
    ),
    (
        "Hedin AutoQuickLoot",
        "Быстрый сбор с цветной историей добычи. Правый Shift + Ж (;) открывает историю, правый Shift + Э (') включает и выключает автосбор. Используйте автосбор на открытой местности. Несовместим с обычным QuickLoot.",
    ),
];
#[derive(Default)]
struct Activity {
    events: Option<mpsc::Receiver<files::Progress>>,
    name: String,
    stage: String,
    bytes: Option<(u64, u64)>,
    changed: Option<std::time::Instant>,
    seconds: u64,
}
impl Activity {
    fn start(&mut self, name: &str) -> mpsc::Sender<files::Progress> {
        let (send, events) = mpsc::channel();
        *self = Self {
            events: Some(events),
            name: name.into(),
            changed: Some(std::time::Instant::now()),
            ..Default::default()
        };
        send
    }
    fn poll(&mut self, tx: &mut Tx) -> bool {
        tx.wake_after(std::time::Duration::from_millis(200));
        let mut dirty = false;
        for event in self.events.iter().flat_map(|rx| rx.try_iter()) {
            match event {
                files::Progress::Component(name) => {
                    self.name = name;
                    self.stage.clear();
                    self.bytes = None;
                }
                files::Progress::Stage(stage) => {
                    self.stage = stage;
                    self.bytes = None;
                }
                files::Progress::Bytes(done, total) => self.bytes = Some((done, total)),
            }
            dirty = true;
        }
        if dirty {
            self.changed = Some(std::time::Instant::now());
        }
        let seconds = self.changed.map_or(0, |time| time.elapsed().as_secs());
        let update = dirty || seconds != self.seconds;
        self.seconds = seconds;
        update
    }
}
struct State {
    demo: Option<voices::Demo>,
    activity: Activity,
    scan: Option<mpsc::Receiver<std::io::Result<health::Report>>>,
    health: Option<health::Report>,
    checking: bool,
    postponed: bool,
    external_renderer: bool,
    offer: Option<delivery::Asset>,
    bg: Pixels,
    game: Option<Game>,
    page: usize,
    note: String,
    plugin: usize,
    regen: std::io::Result<regen::Config>,
    console: std::io::Result<console::Config>,
    input: std::io::Result<input::Config>,
    hedin: Option<Pixels>,
    media: Option<PathBuf>,
    clip: Option<rune::Player>,
    gallery: gallery::Gallery,
    split: f32,
    compact: Option<bool>,
    crowdin_found: bool,
    todo: Pending,
    options: Options,
    gfx: Graphics,
    bundle: Option<PathBuf>,
    wizard: bool,
    inspected: Option<PathBuf>,
    last_error: String,
    copied: Option<bool>,
    steam_help: Option<(&'static str, &'static str)>,
    errors: Vec<String>,
    error_index: usize,
    states: [Status; plugins::COUNT],
    choices: [bool; plugins::COUNT],
    costs: [u64; plugins::COUNT],
    worker: Option<mpsc::Receiver<Outcome>>,
    wake: Option<Arc<dyn Fn() + Send + Sync>>,
    #[cfg(windows)]
    bink: bink::Trace,
    started: Option<std::time::Instant>,
}
fn pixels(bytes: &[u8]) -> Option<Pixels> {
    let img = image::load_from_memory(bytes).ok()?.into_rgba8();
    Some(Pixels::from_rgba(img.width(), img.height(), img.into_raw()))
}
fn prefs() -> Option<PathBuf> {
    std::env::var_os("LOCALAPPDATA").map(|p| PathBuf::from(p).join("Archolos-RU/launcher-path.txt"))
}
impl Drop for State {
    fn drop(&mut self) {
        if let Some(worker) = self.worker.take() {
            files::CANCEL.store(true, std::sync::atomic::Ordering::Relaxed);
            let _ = worker.recv();
        }
    }
}
impl State {
    fn plugin(&mut self, i: usize) {
        self.plugin = i;
        if matches!(i, 1 | 2) && self.hedin.is_none() {
            self.hedin = self
                .media
                .as_ref()
                .and_then(|d| std::fs::read(d.join("hedin.png")).ok())
                .and_then(|data| pixels(&data))
        }
    }
    fn native_scripts(&self) -> bool {
        self.game.as_ref().is_some_and(|g| g.native_scripts())
    }
    fn reset(&mut self) {
        self.todo = Pending::default();
        self.choices = [false; plugins::COUNT];
        self.errors.clear();
        self.note.clear();
        self.regen = self.game.as_ref().map_or_else(
            || Ok(regen::Config::default()),
            |game| regen::detect(&game.root),
        );
        self.console = self.game.as_ref().map_or_else(
            || Ok(console::Config::default()),
            |game| console::detect(&game.root),
        );
        self.input = self.game.as_ref().map_or_else(
            || Ok(input::Config::default()),
            |game| input::detect(&game.root),
        );
        if let Some(game) = &self.game {
            self.options = local::current(game);
            self.gfx = graphics::detect(&game.root);
            self.external_renderer =
                game.root.join("System/ddraw.dll").is_file() && self.gfx.renderer == 0;
        }
    }
    fn group(&mut self, i: usize) {
        self.todo.restore = false;
        self.todo.groups[i] = true;
        if i == 0 {
            self.todo.groups[3] = false
        }
        self.note.clear();
    }
    fn full(&mut self) {
        if self.native_scripts() {
            self.options.translation = local::Translation::Steam;
            if self.foreign_text().is_some() {
                self.options.fixes = false;
                self.options.wide = false;
                self.options.mana = false;
            }
        }
        self.group(0);
        self.group(1);
        self.group(2)
    }
    fn apply(&mut self, repair: bool) {
        if self.scan.is_some() {
            self.note = "Дождитесь проверки компонентов".into();
            return;
        }
        if repair && (self.pending() || self.health.is_none()) {
            return;
        }
        let Some(game) = &self.game else {
            self.note = "Сначала выберите папку игры".into();
            return;
        };
        if self.worker.is_some() {
            return;
        }
        if !self.todo.restore {
            match Game::inspect(&game.root) {
                Ok(now) if now.root == game.root && now.store == game.store => {}
                Err(GameError::Steam(title, steps)) => {
                    self.steam_error(title, steps);
                    return;
                }
                _ => {
                    self.last_error = "Установка изменилась. Выберите папку повторно.".into();
                    self.errors = vec![self.last_error.clone()];
                    self.error_index = 0;
                    return;
                }
            }
        }
        let root = game.root.clone();
        let states = self.states;
        let installed_regen = self.regen.as_ref().ok().copied();
        let installed_console = self.console.as_ref().ok().copied();
        let installed_input = self.input.as_ref().ok().copied();
        let mut todo = self.todo;
        let options = self.options;
        let gfx = self.gfx;
        let bundle = self.bundle.clone();
        let mut choices = self.choices;
        let repair_plan = if repair {
            choices = states.map(|status| status == Status::Repair);
            self.health.take()
        } else {
            None
        };
        let wake = self.wake.clone();
        let (send, recv) = mpsc::channel();
        files::CANCEL.store(false, std::sync::atomic::Ordering::Relaxed);
        self.worker = Some(recv);
        self.wizard = false;
        let progress = self.activity.start(if repair {
            "Восстановление компонентов"
        } else {
            "Подготовка изменений"
        });
        std::thread::spawn(move || {
            files::listen(progress);
            let mut errors = vec![];
            if let Some(plan) = repair_plan {
                if !plan.missing.is_empty() {
                    files::component("Локализация");
                    if let Err(e) = local::repair_components(&root, &plan.missing) {
                        errors.push(format!("Локализация · {e}"));
                    }
                }
                if !plan.libraries.is_empty() && files::checkpoint().is_ok() {
                    files::component("Графика");
                    if let Err(e) = graphics::repair_libraries(&root, &plan.libraries) {
                        errors.push(format!("Графика · {e}"));
                    }
                }
            }
            if todo.restore {
                files::component("Откат изменений");
                let undo = (|| -> std::io::Result<()> {
                    graphics::change(&root, Graphics::default())?;
                    for (i, state) in states.iter().enumerate() {
                        if *state == Status::On {
                            plugins::change(&root, i, *state)?
                        }
                    }
                    if let Some(config) = installed_regen.filter(|c| c.enabled) {
                        regen::apply(&root, config, regen::Config::default())?;
                    }
                    if let Some(config) = installed_console.filter(|c| c.enabled) {
                        console::apply(&root, config, console::Config::default())?;
                    }
                    if let Some(config) = installed_input.filter(|c| c.enabled) {
                        input::apply(&root, config, input::Config::default())?;
                    }
                    local::restore(&root)
                })();
                match undo {
                    Ok(()) => todo.restore = false,
                    Err(e) => errors.push(format!("Откат · {e}")),
                }
            }
            for (i, &mode) in GROUPS.iter().enumerate() {
                if todo.groups[i] && files::checkpoint().is_ok() {
                    files::component(["Текст и настройки", "Озвучка", "Реакции", "Шрифт"][i]);
                    match local::install(&root, options, mode, bundle.as_deref()) {
                        Ok(()) => todo.groups[i] = false,
                        Err(e) => errors.push(format!(
                            "{} · {e}",
                            ["Текст и настройки", "Озвучка", "Реакции", "Шрифт"][i]
                        )),
                    }
                }
            }
            if todo.graphics && files::checkpoint().is_ok() {
                files::component("Графика");
                match graphics::change(&root, gfx) {
                    Ok(()) => todo.graphics = false,
                    Err(e) => errors.push(format!("Графика · {e}")),
                }
            }
            if todo.shortcut && files::checkpoint().is_ok() {
                files::component("Ярлык");
                match delivery::shortcut() {
                    Ok(()) => todo.shortcut = false,
                    Err(e) => errors.push(format!("Ярлык · {e}")),
                }
            }
            if let Some(config) = todo.regen
                && files::checkpoint().is_ok()
            {
                files::component(regen_ui::NAME);
                let result = installed_regen
                    .ok_or_else(|| std::io::Error::other("Проверьте файлы регенерации"))
                    .and_then(|expected| regen::apply(&root, expected, config));
                match result {
                    Ok(()) => todo.regen = None,
                    Err(e) => errors.push(format!("{} · {e}", regen_ui::NAME)),
                }
            }
            if let Some(config) = todo.console
                && files::checkpoint().is_ok()
            {
                files::component(console_ui::NAME);
                let result = installed_console
                    .ok_or_else(|| std::io::Error::other("Проверьте файлы консоли"))
                    .and_then(|expected| console::apply(&root, expected, config));
                match result {
                    Ok(()) => todo.console = None,
                    Err(e) => errors.push(format!("{} · {e}", console_ui::NAME)),
                }
            }
            if let Some(config) = todo.input
                && files::checkpoint().is_ok()
            {
                files::component(input_ui::NAME);
                let result = installed_input
                    .ok_or_else(|| std::io::Error::other("Проверьте файлы Archolos Input"))
                    .and_then(|expected| input::apply(&root, expected, config));
                match result {
                    Ok(()) => todo.input = None,
                    Err(e) => errors.push(format!("{} · {e}", input_ui::NAME)),
                }
            }
            for (i, pending) in choices.iter_mut().enumerate() {
                if *pending && files::checkpoint().is_ok() {
                    files::component(PLUGS[i].0);
                    match plugins::change(&root, i, states[i]) {
                        Ok(()) => *pending = false,
                        Err(e) => errors.push(format!("{} · {e}", PLUGS[i].0)),
                    }
                }
            }
            if files::checkpoint().is_err() && (todo.count() > 0 || choices.contains(&true)) {
                errors.retain(|message| !message.ends_with("Операция отменена"));
                errors.push(
                    "Операция отменена. Оставшиеся изменения можно применить повторно.".into(),
                );
            }
            let note = if errors.is_empty() {
                if repair {
                    "Восстановление завершено".into()
                } else {
                    "Изменения применены".into()
                }
            } else {
                errors.join("\n")
            };
            let _ = send.send(Outcome {
                offer: None,
                update: false,
                failed: !errors.is_empty(),
                todo,
                choices,
                note,
            });
            if let Some(w) = wake {
                w()
            }
        });
    }
    fn poll(&mut self, tx: &mut Tx) -> bool {
        let Some(rx) = &self.worker else { return false };
        let result = match rx.try_recv() {
            Err(mpsc::TryRecvError::Empty) => return self.activity.poll(tx),
            r => r,
        };
        self.worker = None;
        self.activity = Activity::default();
        files::CANCEL.store(false, std::sync::atomic::Ordering::Relaxed);
        self.copied = None;
        match &result {
            Ok(o) if o.failed => self.last_error = o.note.clone(),
            Err(_) => self.last_error = "Операция прервана".into(),
            _ => {}
        }
        if let Ok(o) = &result
            && o.update
        {
            if o.failed {
                self.errors = vec![o.note.clone()];
                self.error_index = 0;
                self.note.clear();
            } else {
                self.note = o.note.clone();
            }
            self.offer = o.offer.clone();
            return true;
        }
        if let Some(game) = &self.game {
            let current = font::current(&game.root);
            let states = plugins::states(&game.root);
            let saved = (self.options, self.gfx);
            let regen = self.regen.as_ref().ok().copied();
            let console = self.console.as_ref().ok().copied();
            let input = self.input.as_ref().ok().copied();
            self.reset();
            self.choices = [false; plugins::COUNT];
            if let Ok(o) = result {
                self.note = o.note;
                self.todo = o.todo;
                if self.todo.groups.iter().any(|v| *v) {
                    self.options = saved.0
                }
                if self.todo.graphics {
                    self.gfx = saved.1
                }
                if o.failed || self.todo.count() > 0 || o.choices.iter().any(|x| *x) {
                    self.errors = self.note.lines().map(String::from).collect();
                    self.error_index = 0;
                    self.note.clear()
                }
                if self.todo.count() == 0 && !o.choices.iter().any(|x| *x) {
                    self.page = 0
                }
                if regen != self.regen.as_ref().ok().copied() {
                    self.todo.regen = None;
                }
                if console != self.console.as_ref().ok().copied() {
                    self.todo.console = None;
                }
                if input != self.input.as_ref().ok().copied() {
                    self.todo.input = None;
                }
                self.choices = std::array::from_fn(|i| o.choices[i] && states[i] == self.states[i]);
            } else {
                self.note = "Операция прервана. Проверьте файлы игры.".into()
            }
            self.compact = current;
            self.states = states;
            self.start_scan();
        }
        true
    }
    fn pending(&self) -> bool {
        self.todo.count() != 0 || self.choices.iter().any(|&v| v)
    }
    fn update(&mut self) {
        if self.checking || self.worker.is_some() {
            return;
        }
        if self.offer.is_some() && self.pending() {
            self.note = "Сначала примените или отмените изменения".into();
            return;
        }
        let (tx, rx) = mpsc::channel();
        files::CANCEL.store(false, std::sync::atomic::Ordering::Relaxed);
        self.worker = Some(rx);
        let wake = self.wake.clone();
        let todo = self.todo;
        let choices = self.choices;
        let accept = self.offer.take();
        let progress = self.activity.start(if accept.is_some() {
            "Обновление лаунчера"
        } else {
            "Проверка обновлений"
        });
        std::thread::spawn(move || {
            files::listen(progress);
            let mut offer = None;
            let result = delivery::update(accept);
            let failed = result.is_err();
            let note = match result {
                Ok(Some(item)) => {
                    offer = Some(item);
                    "Новая версия доступна".into()
                }
                Ok(None) => "Проверка обновлений завершена".into(),
                Err(e) => e.to_string(),
            };
            let _ = tx.send(Outcome {
                note,
                choices,
                todo,
                offer,
                update: true,
                failed,
            });
            if let Some(w) = wake {
                w()
            }
        });
    }
    fn init() -> Self {
        let args: Vec<_> = std::env::args_os().collect();
        let option = |key: &str| {
            args.iter()
                .skip_while(|a| *a != key)
                .nth(1)
                .map(PathBuf::from)
        };
        let mut s = State {
            checking: false,
            postponed: false,
            external_renderer: false,
            offer: None,
            bg: pixels(include_bytes!("../assets/harbor.png")).unwrap(),
            game: None,
            page: 0,
            note: String::new(),
            plugin: 0,
            regen: Ok(regen::Config::default()),
            console: Ok(console::Config::default()),
            input: Ok(input::Config::default()),
            hedin: None,
            media: None,
            clip: None,
            demo: None,
            gallery: Default::default(),
            split: 0.5,
            #[cfg(windows)]
            bink: Default::default(),
            started: None,
            states: [Status::Off; plugins::COUNT],
            choices: [false; plugins::COUNT],
            costs: [0; plugins::COUNT],
            worker: None,
            activity: Activity::default(),
            scan: None,
            health: None,
            wake: None,
            compact: None,
            crowdin_found: false,
            todo: Pending::default(),
            options: Options::default(),
            gfx: Graphics::default(),
            bundle: None,
            wizard: false,
            inspected: None,
            last_error: String::new(),
            copied: None,
            steam_help: None,
            errors: vec![],
            error_index: 0,
        };
        if cfg!(test) {
            return s;
        }
        if let Some(path) = option("--game") {
            s.choose(&path, false);
        } else {
            let saved = prefs()
                .and_then(|p| std::fs::read_to_string(p).ok())
                .map(PathBuf::from);
            if let Some(path) = &saved {
                s.choose(path, false);
            }
            if s.game.is_none()
                && let Some(path) = game::detect()
            {
                if saved.is_none() {
                    s.choose(&path, false);
                } else if Game::inspect(&path).is_ok() {
                    s.choose(&path, true);
                }
            }
        }
        if let Some(p) = option("--media").or_else(|| {
            std::env::current_exe()
                .ok()
                .and_then(|e| e.parent().map(|d| d.join("media")))
        }) {
            s.media = Some(p)
        }
        s.gallery.video = s
            .media
            .as_ref()
            .is_some_and(|p| p.join("Archolos-60-vs-120.mp4").is_file());
        s
    }
    fn steam_error(&mut self, title: &'static str, steps: &'static str) {
        self.last_error = title.into();
        self.steam_help = Some((title, steps));
        self.copied = None;
    }

    fn diagnostics(&self) -> String {
        let version = self
            .inspected
            .as_deref()
            .map(game::diagnostic_version)
            .unwrap_or_else(|| "не определена".into());
        let mut report = format!(
            "Архолос · Лаунчер {} ({}/{})\nВерсия игры: {version}\n",
            env!("CARGO_PKG_VERSION"),
            std::env::consts::OS,
            std::env::consts::ARCH
        );
        if let Some(game) = &self.game {
            let g = graphics::detect(&game.root);
            let renderer = if g.renderer == 0 && game.root.join("System/ddraw.dll").is_file() {
                "Сторонний ddraw.dll"
            } else {
                graphics::NAMES[g.renderer]
            };
            let mut active = Vec::new();
            match &self.regen {
                Ok(config) if config.enabled => active.push(regen_ui::NAME.to_owned()),
                Err(_) => active.push(format!("{} (сторонний или недоступен)", regen_ui::NAME)),
                _ => {}
            }
            match &self.console {
                Ok(config) if config.enabled => active.push(format!(
                    "{} ({} · подсказки {} · команды {})",
                    console_ui::NAME,
                    config.key(),
                    config.hints,
                    config.commands
                )),
                Err(_) => active.push(format!("{} (сторонний или недоступен)", console_ui::NAME)),
                _ => {}
            }
            match &self.input {
                Ok(config) if config.enabled => active.push(format!(
                    "{} (X {}% · Y {}%)",
                    input_ui::NAME,
                    config.x,
                    config.y
                )),
                Err(_) => active.push(format!("{} (сторонний или недоступен)", input_ui::NAME)),
                _ => {}
            }
            for ((name, _), status) in PLUGS.iter().zip(self.states) {
                match status {
                    Status::Off => (),
                    Status::On => active.push(name.to_string()),
                    Status::External => active.push(format!("{name} (сторонний или недоступен)")),
                    Status::Repair => active.push(format!("{name} (требует восстановления)")),
                }
            }
            report.push_str(&format!(
                "Установка: {}\nГрафика: {renderer}{}\nПлагины Union: {}\n",
                game.status(),
                if g.dxvk { " + DXVK" } else { "" },
                if active.is_empty() {
                    "не обнаружены".into()
                } else {
                    active.join(", ")
                }
            ));
        } else {
            report.push_str("Игра не выбрана. Графика и плагины не проверены.\n");
        }
        if let Some(check) = &self.health {
            report.push_str(&format!(
                "Не хватает архивов: {} · DLL графики: {} · загрузка компонентов: {} Б\n",
                check.missing.len(),
                check.libraries.len(),
                check.bytes
            ));
            for warning in &check.warnings {
                report.push_str(&format!("{warning}\n"));
            }
        }
        if let Some(root) = &self.inspected {
            let windows = std::env::var_os("SystemRoot").map(std::path::PathBuf::from);
            report.push_str(&game::diagnostic_bink(root, windows.as_deref()));
            #[cfg(windows)]
            report.push_str(&self.bink.report(root));
            report.push_str(&game::diagnostic_archives(root));
        }
        // Never copy raw paths, download URLs or multiline system error details.
        let error = self.last_error.lines().next().unwrap_or("нет");
        let safe = if error.contains(['/', '\\', '@', '?', '=']) {
            error
                .split_once(" · ")
                .map(|(component, _)| component)
                .filter(|c| !c.contains(['/', '\\', '@', '?', '=']))
                .unwrap_or("подробности скрыты")
        } else {
            error
        };
        report.push_str(&format!(
            "Последняя ошибка лаунчера: {}",
            safe.chars().take(250).collect::<String>()
        ));
        report
    }
    fn choose(&mut self, path: &Path, save: bool) {
        self.copied = None;
        self.steam_help = None;
        self.scan = None;
        self.health = None;
        self.inspected = Some(game::locate(path).unwrap_or_else(|| path.to_owned()));
        self.last_error.clear();
        match Game::inspect(path) {
            Ok(game) => {
                self.note.clear();
                if save
                    && let Some(file) = prefs()
                    && let Err(e) = std::fs::create_dir_all(file.parent().unwrap())
                        .and_then(|_| std::fs::write(file, game.root.to_string_lossy().as_bytes()))
                {
                    self.note = format!("Не удалось запомнить папку: {e}")
                }
                self.crowdin_found =
                    !game.native_scripts() && crowdin::source(&game.root).is_some();
                self.compact = font::current(&game.root);
                let migration = plugins::migrate(&game.root);
                let upgrades = upgrade_plugins(&game.root);
                self.states = plugins::states(&game.root);
                self.choices = [false; plugins::COUNT];
                let fresh = !game.root.join(local::BACK).exists()
                    && !game.root.join("Archolos-RU-restore-27571737-C").exists()
                    && !game.root.join("Data/Archolos_RU_Text.mod").exists();
                self.game = Some(game);
                self.reset();
                self.start_scan();
                match migration {
                    Ok(0) => {}
                    Ok(n) => self.note = format!("Перенесено в Data/Plugins: {n}"),
                    Err(e) => self.note = format!("Перенос плагинов отложен. {e}"),
                }
                if let Err(e) = upgrades {
                    self.note = format!("Обновление DLL отложено. {e}");
                }
                if fresh && (save || prefs().is_none_or(|p| !p.is_file())) {
                    self.page = 5;
                    self.wizard = true
                } else {
                    self.page = 0;
                    self.wizard = false
                }
            }
            Err(msg) => {
                self.external_renderer = false;
                self.game = None;
                self.compact = None;
                self.crowdin_found = false;
                self.reset();
                self.states = [Status::Off; plugins::COUNT];
                self.wizard = false;
                if path.is_absolute()
                    && path.join("System/Gothic2.exe").is_file()
                    && [local::BACK, "Archolos-RU-restore-27571737-C"]
                        .iter()
                        .any(|d| path.join(d).join("plan.txt").is_file())
                {
                    self.states = plugins::states(path);
                    self.game = Some(Game {
                        root: path.to_owned(),
                        store: game::Store::Recovery,
                    });
                    self.regen = regen::detect(path);
                    self.console = console::detect(path);
                    self.input = input::detect(path);
                    self.page = 7;
                } else {
                    self.page = 4
                }
                match msg {
                    GameError::Steam(title, steps) => self.steam_error(title, steps),
                    GameError::Other(message) => {
                        self.last_error = message.clone();
                        self.note = message;
                    }
                }
            }
        }
    }
}
fn upgrade_plugins(root: &std::path::Path) -> std::io::Result<()> {
    use owned::Kind::*;
    let mut result = Ok(());
    for kind in [Console, Input, Regeneration] {
        if let Err(e) = kind.upgrade(root) {
            result = result.and(Err(e));
        }
    }
    result
}

fn plugin_error(panel: El, error: &std::io::Error, kind: owned::Kind, k: f32) -> El {
    if !owned::missing(error) {
        return panel.child(body("Файлы останутся без изменений.", 16. * k));
    }
    panel
        .child(body("Вернуть DLL из лаунчера?", 16. * k).w(420. * k))
        .child(
            button(
                "Восстановить",
                190. * k,
                36. * k,
                move |s, _| {
                    let Some(game) = &s.game else { return };
                    let root = &game.root;
                    let result = kind.repair(root);
                    match kind {
                        owned::Kind::Console => s.console = console::detect(root),
                        owned::Kind::Input => s.input = input::detect(root),
                        owned::Kind::Regeneration => s.regen = regen::detect(root),
                    }
                    s.note = match result {
                        Ok(()) => "Плагин восстановлен".into(),
                        Err(e) => e.to_string(),
                    };
                    s.start_scan();
                },
            )
            .fill(c("#501d19"))
            .border(1., c(GOLD)),
        )
}

fn browse(_: &mut State, tx: &mut Tx) {
    tx.open_folder(
        Default::default(),
        |s: &mut State, result, _| match result {
            Ok(Some(path)) => s.choose(&path, true),
            Err(_) => s.note = "Не удалось открыть выбор папки".into(),
            _ => {}
        },
    )
}
fn c(code: &str) -> Color {
    rune::hex(code).unwrap()
}
const GOLD: &str = "#edc681";
const IVORY: &str = "#fff1d9";
fn title(t: &str, size: f32) -> El {
    text(t.to_owned())
        .font(
            TextStyle::new(size, 500.).family(rune::tok::Family::Named("Georgia, Times New Roman")),
        )
        .color(c(GOLD))
}
fn body(t: &str, size: f32) -> El {
    text(t.to_owned())
        .font(TextStyle::new(size, 450.))
        .color(c(IVORY))
        .wrap()
}
fn button(t: &str, w: f32, h: f32, f: impl Fn(&mut State, &mut Tx) + 'static) -> El {
    el().size(w, h)
        .center()
        .key(t.to_owned())
        .role("button")
        .label(t.to_owned())
        .focusable(true)
        .cursor(Cursor::Pointer)
        .hover_fill(c("#562820"))
        .hover_border(c(GOLD))
        .on_press(f)
        .child(title(t, h * 0.52))
}
fn diagnostic_button(s: &State, k: f32) -> El {
    let label = match s.copied {
        None => "Скопировать диагностику",
        Some(true) => "Диагностика скопирована",
        Some(false) => "Ошибка копирования · Повторить",
    };
    button(label, 390. * k, 36. * k, |s, tx| {
        tx.copy_then(s.diagnostics(), |s: &mut State, result, _| {
            s.copied = Some(result.is_ok())
        });
    })
}
fn home(s: &State, w: f32, h: f32, k: f32) -> El {
    let status = s
        .game
        .as_ref()
        .map(Game::status)
        .unwrap_or_else(|| "Укажите папку с игрой".into());
    let mut list = col()
        .size(w * 0.52, h)
        .absolute(w * 0.45, 0.)
        .center()
        .gap(7. * k)
        .child(title("The Chronicles of Myrtana", 18. * k).color(c(IVORY)))
        .child(el().size(180. * k, k).fill(c(GOLD)))
        .child(title("Archolos", 72. * k).color(c(IVORY)))
        .child(
            el().size(335. * k, 27. * k)
                .center()
                .fill(c("#4b1314"))
                .border(1., c("#ab805d"))
                .child(title("Н Е О Ф И Ц И А Л Ь Н Ы Й   Л А У Н Ч Е Р", 13. * k).color(c(IVORY))),
        )
        .child(el().h(17. * k))
        .child(
            button(
                if s.game
                    .as_ref()
                    .is_some_and(|g| g.store == game::Store::Recovery)
                {
                    "ОТКАТ"
                } else if s.game.is_some() {
                    "ИГРАТЬ"
                } else {
                    "ВЫБРАТЬ ИГРУ"
                },
                355. * k,
                60. * k,
                |s, tx| {
                    if let Some(game) = &s.game {
                        if game.store == game::Store::Recovery {
                            s.page = 7;
                            return;
                        }
                        if s.started.is_some_and(|t| t.elapsed().as_secs() < 10) {
                            return;
                        }
                        s.note = match game.launch() {
                            Ok(()) => {
                                #[cfg(windows)]
                                {
                                    s.bink = bink::Trace::start(&game.root);
                                }
                                s.started = Some(std::time::Instant::now());
                                "Запрос на запуск отправлен".into()
                            }
                            Err(GameError::Steam(title, steps)) => {
                                s.steam_error(title, steps);
                                return;
                            }
                            Err(GameError::Other(e)) => {
                                s.last_error = format!("Запуск · {e}");
                                e
                            }
                        }
                    } else {
                        browse(s, tx)
                    }
                },
            )
            .fill(c("#4c1011"))
            .border(1.6, c(GOLD)),
        )
        .child(body(&status, 15. * k))
        .child(el().h(12. * k));
    for (i, name) in NAV.iter().enumerate() {
        list = list.child(button(name, 314. * k, 37. * k, move |s, _| {
            s.page = i + 1;
            s.note.clear()
        }))
    }
    list
}
fn view(s: &State, cx: &mut Cx<State>) -> El {
    let (w, h) = cx.window_size();
    let k = (w / 1120.).min(h / 630.).clamp(0.45, 1.5);
    let screen = if s.demo.is_some() {
        "voice-demo".to_string()
    } else if s.steam_help.is_some() || !s.errors.is_empty() {
        "errors".to_string()
    } else if s.worker.is_some() {
        "progress".to_string()
    } else {
        format!("page-{}", s.page)
    };
    // Keep the motion boundary mounted while replacing the entire keyed page.
    el().w_full()
        .h_full()
        .pixels_fit(&s.bg, rune::SurfaceFit::Fill)
        .instant_changes()
        .child(content(s, w, h, k).key(screen))
}
fn content(s: &State, w: f32, h: f32, k: f32) -> El {
    if let Some(demo) = &s.demo {
        return demo.view(k);
    }
    if s.page == 6 {
        return gallery::compare(s, w, h, k);
    }
    let mut root = el().w_full().h_full().center();
    if let Some((reason, steps)) = s.steam_help {
        return root.child(
            col().size(860. * k, 380. * k).center().gap(24. * k)
                .fill(c("#17120f")).border(1., c(GOLD))
                .child(title(reason, 25. * k))
                .child(body(steps, 19. * k).w(750. * k))
                .child(button("Открыть свойства игры в Steam", 440. * k, 39. * k, |s, _| {
                    if game::steam_properties().is_err() {
                        s.steam_help = Some(("Не удалось открыть Steam", "Запустите Steam. В библиотеке нажмите правой кнопкой на Архолос и выберите «Свойства»."));
                    }
                }).fill(c("#531714")).border(1., c(GOLD)))
                .child(row().center().gap(12.*k).child(diagnostic_button(s,k)).child(button("Назад", 180. * k, 38. * k, |s,_| {s.steam_help = None; s.copied=None;})))
        );
    }
    if !s.errors.is_empty() {
        return root.child(
            col()
                .size(790. * k, 370. * k)
                .center()
                .gap(20. * k)
                .fill(c("#17120f"))
                .border(1., c(GOLD))
                .child(title(
                    &format!(
                        "Не удалось применить · {} из {}",
                        s.error_index + 1,
                        s.errors.len()
                    ),
                    27. * k,
                ))
                .child(body(&s.errors[s.error_index], 17. * k).w(720. * k))
                .child(button(
                    "Следующее сообщение",
                    340. * k,
                    38. * k,
                    |s, _| s.error_index = (s.error_index + 1) % s.errors.len(),
                ))
                .child(
                    row()
                        .center()
                        .gap(12. * k)
                        .child(diagnostic_button(s, k))
                        .child(button(
                            "Вернуться к выбору",
                            310. * k,
                            38. * k,
                            |s, _| {
                                s.errors.clear();
                                s.copied = None;
                            },
                        )),
                ),
        );
    }
    if s.worker.is_some() {
        let activity = &s.activity;
        let mut panel = col()
            .gap(16. * k)
            .fill(c("#17120f"))
            .border(1., c(GOLD))
            .size(760. * k, 320. * k)
            .center()
            .child(title(&activity.name, 22. * k))
            .child(body(&activity.stage, 18. * k));
        if let Some((done, total)) = activity.bytes {
            let ratio = (done as f64 / total.max(1) as f64).min(1.);
            let (unit, scale) = if total < 1024 * 1024 {
                ("КиБ", 1024.)
            } else {
                ("МиБ", 1048576.)
            };
            let text = format!(
                "{}%   ·   {:.1} из {:.1} {unit}",
                (ratio * 100.) as u32,
                done as f64 / scale,
                total as f64 / scale
            );
            panel = panel
                .child(
                    el().size(580. * k, 6. * k)
                        .fill(c("#41362b"))
                        .child(el().size(580. * k * ratio as f32, 6. * k).fill(c(GOLD))),
                )
                .child(body(&text, 17. * k));
        }
        let time = match activity.bytes {
            Some(_) if activity.seconds >= 3 => {
                format!("Нет новых данных уже {} с", activity.seconds)
            }
            Some(_) => String::new(),
            None => format!("На этом этапе · {} с", activity.seconds),
        };
        return root.child(panel.child(body(&time, 15. * k)).child(button(
            if files::CANCEL.load(std::sync::atomic::Ordering::Relaxed) {
                "Отмена…"
            } else {
                "Отменить"
            },
            330. * k,
            40. * k,
            |_, _| files::CANCEL.store(true, std::sync::atomic::Ordering::Relaxed),
        )));
    }
    let mut pane = col()
        .size(962. * k, 548. * k)
        .center()
        .gap(12. * k)
        .fill(c("#141211").alpha(0.97))
        .border(1., c("#a38756"));
    if s.page == 0 {
        root = root.child(home(s, w, h, k));
        if let Some(panel) = health_ui::panel(s, w, h, k) {
            root = root.child(panel);
        }
    } else {
        pane = pane.child(title(
            match s.page {
                5 => "Первый запуск",
                7 => "Откат установки",
                8 => "Проверьте выбор",
                _ => NAV[s.page - 1],
            },
            32. * k,
        ));
        let section = match s.page {
            1=>language::view(s,k),
            8=>review(s,k),
            2=>gallery::renderer(s,k),
            5=>col().gap(15.*k).center()
                .child(body(&s.game.as_ref().map(|g|g.root.display().to_string()).unwrap_or_default(),16.*k).w(720.*k))
                .child(button("Выбрать папку игры",330.*k,34.*k,browse))
                .child(body("Рекомендуем для новой игры",22.*k))
                .child(body(if s.foreign_text().is_some() { "Внимание! В Steam выбран нерусский текст. Для русского выберите его в свойствах игры. Русская озвучка устанавливается отдельно." } else if s.native_scripts() { "Сохраним русский перевод и карты Steam. Добавим исправления, расширенное меню, русскую озвучку, компактный шрифт и DX11 с автоподбором и лимитом 60 FPS. Плагины выбираются отдельно." } else { "Русский текст и озвучка, обе карты, компактный шрифт и расширенное меню. DX11 с подбором профиля и лимитом 60 FPS. Плагины выбираются отдельно." },19.*k).w(640.*k))
                .child(button("Выбрать рекомендованные",470.*k,44.*k,|s,_|{
                    s.wizard=true;s.options=Options::default();s.options.fixes=s.native_scripts() && s.foreign_text().is_none();s.full();
                    s.gfx=Graphics{renderer:1,profile:5,..Default::default()};s.todo.graphics=true;
                    s.page=1
                }))
                .child(button("Настроить вручную",370.*k,40.*k,|s,_|{s.wizard=true;s.full();s.page=1})),
            7=>col().center().gap(18.*k)
                .child(body("Будут отключены установленные плагины и графика, восстановлены исходные файлы и настройки игры из резервных копий. Сохранения останутся на месте.",18.*k).w(640.*k))
                .child(button("Подготовить откат",410.*k,44.*k,|s,_|{s.reset();s.todo.restore=true;s.page=0})),
            3 => {
                const REGEN: usize = PLUGS.len();
                const CONSOLE: usize = REGEN + 1;
                const INPUT: usize = CONSOLE + 1;
                let mut menu = col().gap(1. * k);
                for i in [0, plugins::AUTO_LOOT].into_iter().chain((1..=INPUT).filter(|&i| i != plugins::AUTO_LOOT)) {
                    let (name, pending, installed) = if i == INPUT {
                        (input_ui::NAME, s.todo.input.is_some(), s.input.as_ref().is_ok_and(|config| config.enabled))
                    } else if i == CONSOLE {
                        (console_ui::NAME, s.todo.console.is_some(), s.console.as_ref().is_ok_and(|config| config.enabled))
                    } else if i == REGEN {
                        (regen_ui::NAME, s.todo.regen.is_some(), s.regen.as_ref().is_ok_and(|config| config.enabled))
                    } else {
                        (PLUGS[i].0, s.choices[i], s.states[i] == Status::On)
                    };
                    let label = format!(
                        "{}{}",
                        if pending {
                            "◆  "
                        } else if installed {
                            "✓  "
                        } else {
                            ""
                        },
                        name
                    );
                    let item = button(&label, 300. * k, 26. * k, move |s, _| s.plugin(i));
                    menu = menu.child(if i == s.plugin {
                        item.fill(c("#501d19")).border(1., c("#b7874e"))
                    } else {
                        item
                    })
                }
                let columns = row().center().gap(44. * k).child(menu);
                if s.plugin == INPUT {
                    columns.child(input_ui::view(s, k))
                } else if s.plugin == CONSOLE {
                    columns.child(console_ui::view(s, k))
                } else if s.plugin == REGEN {
                    columns.child(regen_ui::view(s, k))
                } else {
                    let (name, desc) = PLUGS[s.plugin];
                    let i = s.plugin;
                    let action = if s.game.is_none() {
                        body("Сначала выберите игру", 16. * k)
                    } else if s.states[i] == Status::External {
                        body("Сторонний файл. Оставим без изменений.", 16. * k)
                    } else if !s.choices[i] && s.states[i] != Status::On
                        && let Some(other) = plugins::other_loot(i)
                        && (matches!(s.states[other], Status::On | Status::External) || s.choices[other]) {
                        let hint = match s.states[other] {
                            Status::External => "Сначала отключите вручную сторонний плагин",
                            Status::On => "Сначала отключите плагин и примените изменения",
                            _ => "Сначала отмените выбор плагина",
                        };
                        body(&format!("{hint} · {}",PLUGS[other].0),16.*k).w(420.*k)
                    } else {
                        let label = if s.choices[i] {
                            "Отменить выбор"
                        } else {
                            match s.states[i] {
                                Status::On => "Отключить",
                                Status::Repair => "Восстановить",
                                _ => "Установить",
                            }
                        };
                        button(label, 265. * k, 40. * k, move |s, _| {
                            s.todo.restore=false;s.choices[i] = !s.choices[i];
                            s.costs[i] = if s.choices[i] && s.states[i] != Status::On {
                                plugins::needed(i)
                            } else {
                                0
                            };
                            s.note.clear()
                        })
                    };
                    let example=if matches!(i,1|2)&&let Some(img)=&s.hedin{
                        el().size(360.*k,202.5*k).pixels(img)
                    }else{el().h(0.)};
                    columns.child(
                        col()
                            .w(420. * k)
                            .gap(16. * k)
                            .child(title(name, 28. * k))
                            .child(body(desc, 17. * k).w(420. * k)).child(example)
                            .child(action),
                    )
                }
            }
            _ => col()
                .gap(11. * k)
                .center()
                .child(
                    body(
                        &s.game
                            .as_ref()
                            .map(|g| g.root.display().to_string())
                            .unwrap_or_else(|| "Игра не выбрана".into()),
                        18. * k,
                    )
                    .w(680. * k),
                )
                .child(button("Выбрать папку",310.*k,40.*k,browse))
                .child(button(if s.bundle.is_some(){"Источник · выбран ZIP"}else{"Выбрать ZIP перевода"},380.*k,37.*k,|_,tx|{
                    tx.open_file(Default::default(),|s:&mut State,result,_|if let Ok(Some(path))=result{s.bundle=Some(path)})
                }))
                .child(button("Загрузка с GitHub",330.*k,35.*k,|s,_|s.bundle=None))
                .child(button(if s.todo.shortcut{"Создать ярлык · выбрано"}else{"Ярлык на рабочем столе"},415.*k,36.*k,|s,_|{s.todo.restore=false;s.todo.shortcut = !s.todo.shortcut}))
                .child(button(if s.checking{"Ищем обновления…"}else if s.offer.is_some(){"Установить обновление"}else{"Проверить обновления"},380.*k,36.*k,|s,_|s.update()))
                .child(diagnostic_button(s,k))
                .child(button("Откатить установку",350.*k,36.*k,|s,_|s.page=7)),
        };
        pane = pane.child(section);
        let mut nav = row().gap(18. * k).center();
        if s.wizard {
            if s.page != 5 {
                nav = nav.child(button("Назад", 180. * k, 37. * k, |s, _| {
                    s.page = match s.page {
                        1 => 5,
                        8 => 3,
                        n => n - 1,
                    }
                }));
            }
            nav = nav.child(button("Пропустить", 200. * k, 37. * k, |s, _| {
                s.reset();
                s.page = 0;
                s.wizard = false
            }));
            if (1..=3).contains(&s.page) {
                nav = nav.child(
                    button("Далее", 190. * k, 37. * k, |s, _| {
                        s.page = if s.page == 3 { 8 } else { s.page + 1 }
                    })
                    .fill(c("#501d19"))
                    .border(1., c(GOLD)),
                );
            }
        } else {
            nav = nav.child(button("Назад", 245. * k, 40. * k, |s, _| {
                s.page = 0;
                s.copied = None;
                s.note.clear()
            }));
        }
        root = root.child(pane.child(nav))
    }
    let count = s.choices.iter().filter(|x| **x).count() + s.todo.count();
    if count > 0 && (!s.wizard || s.page == 8) {
        let bytes: u64 = s
            .costs
            .iter()
            .zip(s.choices)
            .filter(|(_, on)| *on)
            .map(|(n, _)| n)
            .sum::<u64>()
            + s.game.as_ref().map_or(0, |game| {
                let mut n = if s.todo.graphics {
                    graphics::cost(&game.root, s.gfx)
                } else {
                    0
                };
                if s.bundle.is_none() {
                    for (i, m) in GROUPS.iter().enumerate() {
                        if s.todo.groups[i] {
                            n += local::cost(&game.root, s.options, *m)
                        }
                    }
                }
                n
            });
        let summary = if s.game.is_none() {
            "Сначала выберите игру".into()
        } else if s.todo.restore {
            "Откат установки".into()
        } else if s.note.is_empty() {
            format!(
                "Изменений · {count}     Загрузка · {:.2} МБ",
                bytes as f64 / 1000000.
            )
        } else {
            s.note.chars().take(54).collect()
        };
        root = root.child(
            row()
                .size(w, 54. * k)
                .absolute(0., h - 54. * k)
                .center()
                .gap(22. * k)
                .fill(c("#1d1413"))
                .border(1., c("#795943"))
                .child(body(&summary, 15. * k).w(440. * k))
                .child(button("Отменить", 150. * k, 34. * k, |s, _| {
                    s.reset();
                    s.choices = [false; plugins::COUNT];
                    s.note.clear()
                }))
                .child(
                    button(
                        "Применить изменения",
                        300. * k,
                        36. * k,
                        |s, _| s.apply(false),
                    )
                    .fill(c("#531714"))
                    .border(1., c(GOLD)),
                ),
        );
        return root;
    }
    if matches!(s.page, 0 | 5) && !s.postponed && s.offer.is_some() && !s.pending() {
        return root.child(
            row()
                .key("update-offer")
                .size(w, 46. * k)
                .absolute(0., h - 46. * k)
                .center()
                .gap(18. * k)
                .fill(c("#1d1413"))
                .border(1., c("#795943"))
                .child(body("Доступна новая версия лаунчера", 17. * k))
                .child(
                    button(
                        "Обновить и перезапустить",
                        310. * k,
                        34. * k,
                        |s, _| s.update(),
                    )
                    .fill(c("#531714"))
                    .border(1., c(GOLD)),
                )
                .child(button("Позже", 110. * k, 34. * k, |s, _| {
                    s.postponed = true
                })),
        );
    }
    root.child(
        body(
            if s.note.is_empty() {
                concat!("Архолос   /   Лаунчер ", env!("CARGO_PKG_VERSION"))
            } else {
                &s.note
            },
            14. * k,
        )
        .absolute(20. * k, h - 30. * k),
    )
}
fn main() {
    #[cfg(windows)]
    rune::set_app_icon_resource(1); // Archolos.ico in build.rs
    let app = rune::App::new(AppSpec::<State> {
        setup: Some(|s, w| {
            s.wake = Some(w);
            delivery::ready();
            s.start_scan()
        }),
        poll: Some(|s, _, tx| {
            s.poll_scan()
                | s.poll(tx)
                | s.gallery_poll()
                | s.demo.as_mut().is_some_and(|demo| demo.poll(tx))
        }),
        on_key: Some(|s, ev, tx| {
            if ev.key == rune::Key::Escape && s.demo.take().is_some() {
                true
            } else if s.page == 6 && ev.key == rune::Key::Escape {
                s.close_comparison(tx);
                true
            } else {
                false
            }
        }),
        min_size: Some((760., 480.)),
        scenes: &[
            ("home", |s| s.page = 0),
            #[cfg(voice_demo)]
            ("voices", |s| {
                s.page = 1;
                s.demo = Some(Default::default());
            }),
            ("font", |s| {
                s.page = 1;
                s.compact = Some(true);
                s.group(0)
            }),
            ("crowdin", |s| {
                s.page = 1;
                s.options.translation = local::Translation::Crowdin;
                s.group(0)
            }),
            ("hybrid", |s| {
                s.page = 1;
                s.options.voice = 1;
                s.options.translation = local::Translation::Original;
                s.wizard = true;
            }),
            ("plugins", |s| s.page = 3),
            ("hedin", |s| {
                s.page = 3;
                s.plugin(1)
            }),
            ("graphics", |s| s.gallery_scene(true)),
            ("renderer", |s| s.gallery_scene(false)),
            ("settings", |s| s.page = 4),
            ("wizard", |s| {
                s.page = 5;
                s.wizard = true
            }),
            ("summary", |s| {
                s.wizard = true;
                s.full();
                s.page = 8
            }),
        ],
        ..AppSpec::new("Архолос — Лаунчер", (1120., 630.), State::init, view)
    });
    let handle = app.handle();
    app.on_ready(move |_| {
        let handle = handle.clone();
        handle.update_if(|s, _| {
            s.checking = true;
            s.page == 4
        });
        std::thread::spawn(move || {
            let offer = delivery::update(None).ok().flatten();
            handle.update_if(move |s, _| {
                s.checking = false;
                s.offer = offer;
                s.page == 4 || s.offer.is_some()
            });
        });
    })
    .run();
}

fn review(s: &State, k: f32) -> El {
    let mut panel = col().center().gap(18. * k);
    let plugins = PLUGS
        .iter()
        .enumerate()
        .filter(|(i, _)| (s.states[*i] == Status::On) ^ s.choices[*i])
        .map(|(_, x)| x.0)
        .chain(
            s.todo
                .regen
                .or_else(|| s.regen.as_ref().ok().copied())
                .filter(|config| config.enabled)
                .map(|_| regen_ui::NAME),
        )
        .chain(
            s.todo
                .console
                .or_else(|| s.console.as_ref().ok().copied())
                .filter(|config| config.enabled)
                .map(|_| console_ui::NAME),
        )
        .chain(
            s.todo
                .input
                .or_else(|| s.input.as_ref().ok().copied())
                .filter(|config| config.enabled)
                .map(|_| input_ui::NAME),
        )
        .collect::<Vec<_>>()
        .join(", ");
    let o = s.options;
    for text in [
        format!(
            "Текст · {}     Озвучка · {}",
            o.translation.label(),
            ["Польская", "Гибридная", "Русская"][o.voice]
        ),
        format!(
            "Шрифт · {}     Лимит кадров · {}",
            if o.stock_font || o.translation == local::Translation::Original {
                "Штатный"
            } else if o.compact {
                "Компактный"
            } else {
                "Обычный"
            },
            local::FPS[o.fps]
        ),
        format!(
            "Графика · {}     Профиль · {}",
            graphics::NAMES[s.gfx.renderer],
            graphics::PROFILES[s.gfx.profile]
        ),
        format!(
            "Плагины · {}",
            if plugins.is_empty() {
                "Нет"
            } else {
                &plugins
            }
        ),
    ] {
        panel = panel.child(body(&text, 19. * k).w(720. * k))
    }
    panel.child(body(
        "Проверьте выбор и нажмите «Применить изменения» внизу окна.",
        16. * k,
    ))
}
