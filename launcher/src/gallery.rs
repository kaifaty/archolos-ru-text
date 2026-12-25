use super::{GOLD, IVORY, State, Tx, c, delivery, graphics, pixels, title};
use rune::{Cursor, El, Pixels, TextStyle, col, el, row, text};
use std::{
    path::{Path, PathBuf},
    sync::mpsc,
};

const SCENES: [&str; 3] = ["Зильбах днём", "Ночью", "В доме"];
const FILES: [&str; 6] = ["original", "sk9", "stable", "nightly", "dx12", "aces"];
use super::graphics::NAMES;
const HINTS: [&str; 6] = [
    "Возвращает прежние файлы графики. Подходит для классического вида игры и отката при сбоях.",
    "Динамические тени и дальняя прорисовка. Для первого запуска выберите «Автоподбор».",
    "Выпуск Kirides для DX11. Попробуйте его, если на SK9 игра вылетает или показывает чёрный экран.",
    "Тестовая сборка Kirides с более свежими изменениями. Возможны ошибки. Для обычной игры начните с SK9.",
    "Версия Kirides nightly с DX12. Если небо и стены выглядят слишком яркими, попробуйте ACES Fitted.",
    "Тот же DX12 с приглушёнными светлыми участками. Экспозиция 0,75. Свечение и солнечные лучи отключены.",
];
const PRESETS: [&str; 6] = [
    "Сохранить текущие настройки графики.",
    "Без HBAO, проще тени и меньше деталей вдали.",
    "Мягкие тени и затенение углов (HBAO).",
    "Чёткие тени и больше деталей вдали.",
    "Самая дальняя прорисовка. Выше нагрузка.",
    "По видеокарте и разрешению экрана.",
];
const MUTED: &str = "#c9bbab";
const LINE: &str = "#594537";
const VIDEO: &str = "Archolos-60-vs-120.mp4";
type Loaded = (usize, Option<Pixels>, Option<PathBuf>);

#[derive(Default)]
pub(super) struct Gallery {
    scene: usize,
    pair: [usize; 2],
    full: bool,
    frames: [Option<Pixels>; 18],
    missing: [bool; 18],
    pending: Option<mpsc::Receiver<Loaded>>,
    requested: bool,
    pub(super) video: bool,
}

fn load(folder: &Path, idx: usize) -> Option<Pixels> {
    let name = format!(
        "{}-{}.jpg",
        FILES[idx / 3],
        ["day", "night", "room"][idx % 3]
    );
    let read = |file: &str| pixels(&std::fs::read(folder.join(file)).ok()?);
    read(&name).or_else(|| match idx {
        9 => read("ref-day-6.png"),
        12 => read("ctrl-day-6.png"),
        _ => None,
    })
}

impl State {
    fn targets(&self) -> [usize; 2] {
        let g = &self.gallery;
        let renderers = if self.page == 6 {
            g.pair
        } else {
            [self.gfx.renderer; 2]
        };
        renderers.map(|i| 3 * i + g.scene)
    }
    pub(super) fn gallery_scene(&mut self, compare: bool) {
        self.page = 2;
        self.gfx.renderer = if compare { 4 } else { 1 };
        self.gfx.profile = if compare { 0 } else { 5 };
        if compare {
            self.graphics()
        }
        if let Some(dir) = &self.media {
            self.gallery.video = dir.join(VIDEO).is_file();
            for idx in self.targets() {
                if self.gallery.frames[idx].is_none() {
                    self.gallery.frames[idx] = load(dir, idx)
                }
            }
        }
    }
    fn graphics(&mut self) {
        self.page = 6;
        let i = self.gfx.renderer;
        let reference = match i {
            1 => 0,
            4 => 3,
            5 => 4,
            _ => 1,
        };
        self.gallery.pair = [reference, i];
        self.split = 0.5;
    }
    pub(super) fn gallery_poll(&mut self) -> bool {
        let mut changed = false;
        if let Some(rx) = &self.gallery.pending {
            match rx.try_recv() {
                Ok((idx, frame, dir)) => {
                    if let Some(path) = dir {
                        self.gallery.video = path.join(VIDEO).is_file();
                        self.media = Some(path);
                    }
                    if idx == self.gallery.frames.len() {
                        self.hedin = frame;
                    } else {
                        self.gallery.missing[idx] = frame.is_none();
                        self.gallery.frames[idx] = frame;
                    }
                    changed = true;
                }
                Err(mpsc::TryRecvError::Empty) => return false,
                Err(_) => return self.gallery.pending.take().is_some(),
            }
            self.gallery.pending = None;
        }
        let fetch = cfg!(windows) && !self.gallery.requested;
        let hedin = self.page == 3 && matches!(self.plugin, 1 | 2);
        let idx = if hedin && fetch && self.hedin.is_none() {
            self.gallery.frames.len()
        } else if matches!(self.page, 2 | 6) && self.clip.is_none() {
            let Some(idx) = self
                .targets()
                .into_iter()
                .find(|&n| self.gallery.frames[n].is_none() && !self.gallery.missing[n])
            else {
                return changed;
            };
            idx
        } else {
            return changed;
        };
        let (send, recv) = mpsc::channel();
        self.gallery.pending = Some(recv);
        let folder = self.media.clone();
        let wake = self.wake.clone();
        self.gallery.requested |= fetch;
        std::thread::spawn(move || {
            let read = |p: &Path| {
                if hedin {
                    pixels(&std::fs::read(p.join("hedin.png")).ok()?)
                } else {
                    load(p, idx)
                }
            };
            let mut image = folder.as_deref().and_then(read);
            let mut cached = None;
            if image.is_none()
                && fetch
                && let Ok(p) = delivery::media()
            {
                image = read(&p);
                cached = Some(p);
            }
            let _ = send.send((idx, image, cached));
            if let Some(w) = wake {
                w()
            }
        });
        changed
    }
    pub(super) fn close_comparison(&mut self, tx: &mut Tx) {
        if let Some(player) = self.clip.take() {
            player.pause()
        }
        if self.gallery.full {
            tx.set_full_screen(false);
            self.gallery.full = false;
        }
        self.page = 2;
    }
}

fn label(t: &str, size: f32, color: &str) -> El {
    text(t.to_owned())
        .font(TextStyle::new(size, 400.))
        .color(c(color))
}
fn control(
    name: &str,
    w: f32,
    h: f32,
    k: f32,
    on: bool,
    f: impl Fn(&mut State, &mut Tx) + 'static,
) -> El {
    el().size(w * k, h * k)
        .radius(4. * k)
        .center()
        .key(name.to_owned())
        .role("button")
        .label(name.to_owned())
        .focusable(true)
        .cursor(Cursor::Pointer)
        .fill(c(if on { "#523022" } else { "#211d19" }))
        .border(1., c(if on { "#c79558" } else { LINE }))
        .hover_fill(c("#493529"))
        .hover_border(c(GOLD))
        .on_press(f)
}
fn chip(name: &str, w: f32, k: f32, on: bool, f: impl Fn(&mut State, &mut Tx) + 'static) -> El {
    control(name, w, 31., k, on, f).child(label(name, 14. * k, if on { IVORY } else { MUTED }))
}
fn scenes(s: &State, k: f32) -> El {
    let mut bar = row().gap(5. * k);
    for (i, t) in SCENES.iter().enumerate() {
        bar = bar.child(chip(
            t,
            [132., 78., 85.][i],
            k,
            s.clip.is_none() && i == s.gallery.scene,
            move |s, _| {
                if let Some(v) = s.clip.take() {
                    v.pause()
                }
                s.gallery.scene = i;
            },
        ))
    }
    bar
}
fn missing(s: &State, idx: usize, k: f32) -> El {
    label(
        if s.gallery.missing[idx] {
            "Снимок недоступен"
        } else {
            "Загрузка снимка…"
        },
        16. * k,
        MUTED,
    )
}
pub(super) fn renderer(s: &State, k: f32) -> El {
    let g = s.gfx;
    let i = g.renderer;
    let mut left = col().gap(6. * k).child(title("Режим графики", 21. * k));
    for (j, name) in NAMES.iter().enumerate() {
        let select = control(name, 345., 36., k, i == j, move |s, _| {
            s.todo.restore = false;
            s.todo.graphics = true;
            s.gfx.renderer = j;
            if !(1..=3).contains(&j) {
                s.gfx.dxvk = false;
                s.gfx.profile = 0
            }
        });
        left = left.child(
            select.child(
                row()
                    .center()
                    .child(label(name, 16. * k, if i == j { IVORY } else { MUTED }).w(211. * k))
                    .child(
                        label(
                            if j == 1 {
                                "Рекомендуем"
                            } else if j == 3 || j == 4 {
                                "Тестовая"
                            } else if j == 5 {
                                "Без свечения"
                            } else {
                                ""
                            },
                            13. * k,
                            GOLD,
                        )
                        .w(103. * k),
                    ),
            ),
        )
    }
    if (1..=3).contains(&i) {
        left = left
            .child(chip(
                if g.dxvk {
                    "DXVK · включён"
                } else {
                    "DXVK · выключен"
                },
                345.,
                k,
                g.dxvk,
                |s, _| {
                    s.gfx.dxvk = !s.gfx.dxvk;
                    s.todo.graphics = true;
                    s.todo.restore = false
                },
            ))
            .child(label(
                "При сбоях DX11 попробуйте Vulkan через DXVK.",
                14. * k,
                MUTED,
            ));
    }
    if s.external_renderer {
        left = left.child(chip(
            "Сохранить и заменить ddraw.dll",
            345.,
            k,
            g.replace,
            |s, _| {
                s.gfx.replace = !s.gfx.replace;
                s.todo.graphics = true;
                s.todo.restore = false
            },
        ));
    }
    let idx = s.targets()[0];
    let preview_h = if (1..=3).contains(&i) { 201. } else { 270. };
    let mut preview = control(
        "Увеличить снимок",
        480.,
        preview_h,
        k,
        false,
        |s, _| s.graphics(),
    );
    preview = preview.child(match &s.gallery.frames[idx] {
        Some(p) => el()
            .size(478. * k, (preview_h - 2.) * k)
            .pixels_fit(p, rune::SurfaceFit::Fit),
        None => missing(s, idx, k),
    });
    let mut right = col()
        .w(480. * k)
        .gap(6. * k)
        .child(row().gap(9. * k).child(scenes(s, k)).child(chip(
            "Сравнить режимы ›",
            166.,
            k,
            true,
            |s, _| s.graphics(),
        )))
        .child(preview)
        .child(label(HINTS[i], 15. * k, IVORY).w(480. * k).wrap());
    if (1..=3).contains(&i) {
        right = right.child(
            row()
                .center()
                .child(title("Профиль", 18. * k).w(107. * k))
                .child(label(PRESETS[g.profile], 14. * k, MUTED).w(373. * k)),
        );
        for group in [[5, 1, 2], [3, 4, 0]] {
            let mut line = row().gap(4. * k);
            for (j, width) in group.into_iter().zip([123., 181., 168.]) {
                line = line.child(chip(
                    graphics::PROFILES[j],
                    width,
                    k,
                    g.profile == j,
                    move |s, _| {
                        s.gfx.profile = j;
                        s.todo.graphics = true;
                        s.todo.restore = false
                    },
                ));
            }
            right = right.child(line)
        }
    }
    row()
        .gap(24. * k)
        .child(left)
        .child(el().size(1., 380. * k).fill(c(LINE)))
        .child(right)
}

pub(super) fn compare(s: &State, w: f32, h: f32, k: f32) -> El {
    let g = &s.gallery;
    let [l, r] = s.targets();
    let width = (w - 20. * k).min((h - 144. * k) * 16. / 9.);
    let height = width * 9. / 16.;
    let mut bar = row().gap(10. * k).center().child(scenes(s, k));
    if g.video {
        bar = bar.child(chip(
            "Видео · 60 и 120 FPS",
            178.,
            k,
            s.clip.is_some(),
            |s, _| {
                if s.clip.is_none()
                    && let Some(p) = &s.media
                {
                    let v = rune::Player::file(p.join(VIDEO));
                    v.set_looping(true);
                    v.play();
                    s.clip = Some(v)
                }
            },
        ));
    }
    bar = bar
        .child(chip(
            if g.full {
                "В окне"
            } else {
                "На весь экран"
            },
            156.,
            k,
            false,
            |s, tx| {
                s.gallery.full = !s.gallery.full;
                tx.set_full_screen(s.gallery.full)
            },
        ))
        .child(chip("Назад", 111., k, false, State::close_comparison));
    let pane = col()
        .size(w, h)
        .center()
        .gap(8. * k)
        .fill(c("#100f0e"))
        .child(bar);
    if let Some(player) = &s.clip {
        return pane
            .child(
                el().size(width, height)
                    .video(player, rune::SurfaceFit::Fit),
            )
            .child(label(
                "Сравнение плавности движения. Результат зависит от частоты вашего экрана.",
                15. * k,
                MUTED,
            ));
    }
    let mut selectors = row().center().gap(16. * k);
    for side in 0..2 {
        let mut group = row().center().gap(6. * k);
        for direction in [5, 1] {
            let key = format!(
                "{} {}",
                if direction == 1 {
                    "Далее"
                } else {
                    "Ранее"
                },
                if side == 0 {
                    "слева"
                } else {
                    "справа"
                }
            );
            group = group.child(
                control(&key, 42., 29., k, false, move |s, _| {
                    let pair = &mut s.gallery.pair;
                    loop {
                        pair[side] = (pair[side] + direction) % 6;
                        if pair[0] != pair[1] {
                            break;
                        }
                    }
                })
                .child(title(if direction == 1 { "›" } else { "‹" }, 22. * k)),
            );
            if direction == 5 {
                group = group.child(el().size(252. * k, 27. * k).center().child(label(
                    NAMES[g.pair[side]],
                    16. * k,
                    IVORY,
                )));
            }
        }
        selectors = selectors.child(group)
    }
    let mut frame = el().size(width, height).center();
    if let (Some(a), Some(b)) = (&g.frames[l], &g.frames[r]) {
        let x = width * s.split;
        frame = frame
            .pixels(b)
            .child(
                el().absolute(0., 0.)
                    .size(x, height)
                    .clip_x()
                    .child(el().size(width, height).absolute(0., 0.).pixels(a)),
            )
            .child(el().size(2. * k, height).fill(c(GOLD)).absolute(x, 0.))
            .child(
                el().size(43. * k, 30. * k)
                    .radius(15. * k)
                    .absolute(
                        (x - 21. * k).clamp(0., width - 43. * k),
                        (height - 30. * k) * 0.5,
                    )
                    .center()
                    .border(1., c(GOLD))
                    .fill(c("#241b17"))
                    .child(title("‹  ›", 19. * k)),
            )
            .on_drag(|s: &mut State, d, _| s.split = (d.x / d.w).clamp(0., 1.))
    } else {
        frame = frame.child(missing(
            s,
            if g.missing[l] || g.frames[l].is_none() && !g.missing[r] {
                l
            } else {
                r
            },
            k,
        ))
    }
    pane.child(selectors).child(frame).child(label("Потяните разделитель. Снимки из одного сохранения, погода и положение камеры могут отличаться.",14.*k,MUTED))
}
