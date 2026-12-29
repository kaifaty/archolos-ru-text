use super::local::Translation;
use super::{GOLD, IVORY, State, c, title};
use rune::{Cursor, El, TextStyle, col, el, row, text};

const MUTED: &str = "#c2b6a5";
const LINE: &str = "#514337";
const WIDTH: f32 = 404.;

fn label(t: &str, size: f32, color: &str) -> El {
    text(t.to_owned())
        .font(TextStyle::new(size, 400.))
        .color(c(color))
}

fn action(item: El, name: &str, f: impl Fn(&mut State) + 'static) -> El {
    item.key(name.to_owned())
        .label(name.to_owned())
        .role("button")
        .focusable(true)
        .cursor(Cursor::Pointer)
        .hover_fill(c("#493529"))
        .hover_border(c(GOLD))
        .on_press(move |s: &mut State, _: &mut rune::Tx| f(s))
}

fn choices(k: f32, names: &[&str], selected: usize, set: fn(&mut State, usize)) -> El {
    let mut bar = row()
        .size(WIDTH * k, 36. * k)
        .center()
        .fill(c("#0e0d0c"))
        .border(1., c(LINE))
        .radius(5. * k);
    for (i, name) in names.iter().enumerate() {
        let active = i == selected;
        let mut cell = el()
            .size((WIDTH - 6.) * k / names.len() as f32, 30. * k)
            .center()
            .radius(3. * k);
        if active {
            cell = cell.fill(c("#583024")).border(1., c("#ba8955"))
        }
        bar = bar.child(action(
            cell.child(label(name, 15. * k, if active { IVORY } else { MUTED })),
            name,
            move |s| set(s, i),
        ));
    }
    bar
}

fn toggle(k: f32, name: &str, enabled: bool, on: bool, change: fn(&mut State)) -> El {
    let active = enabled && on;
    let track = el()
        .size(38. * k, 20. * k)
        .radius(10. * k)
        .fill(c(if active { "#d5a35f" } else { "#403d38" }))
        .child(
            el().size(14. * k, 14. * k)
                .radius(7. * k)
                .absolute(if active { 21. * k } else { 3. * k }, 3. * k)
                .fill(c(if active {
                    "#221911"
                } else if enabled {
                    IVORY
                } else {
                    "#887f72"
                })),
        );
    let item = row()
        .size(WIDTH * k, 32. * k)
        .center()
        .radius(4. * k)
        .child(label(name, 15. * k, if enabled { IVORY } else { "#a0988e" }).w((WIDTH - 42.) * k))
        .child(track);
    if enabled {
        action(item, name, change)
    } else {
        item
    }
}

fn voice(k: f32, selected: usize) -> El {
    let mut list = col().gap(4. * k);
    for (i, name, desc) in [
        (2, "Русская", "Train Studio и новые реплики от VoXtream3"),
        (1, "Гибридная", "Train Studio, новые реплики на польском"),
        (0, "Польская", "Оригинальная озвучка во всех диалогах"),
    ] {
        let active = selected == i;
        let mut radio = el()
            .size(16. * k, 16. * k)
            .radius(8. * k)
            .center()
            .border(1., c(if active { GOLD } else { "#918472" }));
        if active {
            radio = radio.child(el().size(8. * k, 8. * k).radius(4. * k).fill(c(GOLD)))
        }
        let card = row()
            .size(WIDTH * k, 48. * k)
            .center()
            .gap(12. * k)
            .radius(4. * k)
            .fill(c(if active { "#37241d" } else { "#201d1a" }))
            .border(1., c(if active { "#b88b55" } else { "#39332c" }))
            .child(radio)
            .child(
                col()
                    .w(348. * k)
                    .gap(2. * k)
                    .child(label(name, 16. * k, if active { GOLD } else { IVORY }))
                    .child(label(desc, 14. * k, MUTED)),
            );
        list = list.child(action(card, name, move |s| {
            s.options.voice = i;
            s.group(1);
            s.group(2)
        }))
    }
    list
}

pub(super) fn view(s: &State, k: f32) -> El {
    let o = s.options;
    let heading = |name: &str| title(name, 21. * k);
    let native = s.native_scripts();
    let official = native && s.foreign_text().is_none();
    let russian = official || (!native && o.translation != Translation::Original);
    const TRANSLATIONS: [Translation; 3] = [
        Translation::Astra,
        Translation::Crowdin,
        Translation::Original,
    ];
    let left = col()
        .gap(8. * k)
        .child(heading("Текст и карты"))
        .child(if native {
            label(
                s.foreign_text().unwrap_or("Русский текст и карты Steam"),
                17. * k,
                GOLD,
            )
            .w(WIDTH * k)
        } else {
            choices(
                k,
                &["RU · Astra", "RU · Crowdin", "Исходный"],
                TRANSLATIONS
                    .iter()
                    .position(|t| *t == o.translation)
                    .unwrap(),
                |s, i| {
                    s.options.translation = TRANSLATIONS[i];
                    if s.options.translation == Translation::Crowdin {
                        s.crowdin_found = s
                            .game
                            .as_ref()
                            .is_some_and(|game| crate::crowdin::source(&game.root).is_some());
                    }
                    s.group(0)
                },
            )
        })
        .child(label(
            match o.translation {
                Translation::Astra => "Наш перевод с польского на русский",
                Translation::Crowdin if !s.crowdin_found => "Нужен файл Crowdin/KM_ScriptsRU.mod",
                Translation::Crowdin => "Текст Crowdin · меню и карты лаунчера",
                Translation::Steam if s.foreign_text().is_some() => {
                    "Для русского смените язык в свойствах игры в Steam"
                }
                Translation::Steam => "Исправления подключаются отдельным архивом",
                Translation::Original => "Текст из установленной версии игры",
            },
            14. * k,
            MUTED,
        ))
        .child(if cfg!(voice_demo) {
            row()
                .center()
                .gap(10. * k)
                .child(heading("Озвучка").w(202. * k))
                .child(action(
                    el().size(192. * k, 26. * k)
                        .center()
                        .radius(4. * k)
                        .border(1., c("#977648"))
                        .child(label("Сравнить голоса", 15. * k, GOLD)),
                    "Сравнить голоса",
                    |s| s.demo = Some(Default::default()),
                ))
        } else {
            heading("Озвучка")
        })
        .child(voice(k, o.voice))
        .child(toggle(
            k,
            if o.voice == 2 {
                "Синтетические реакции (274)"
            } else {
                "Реакции доступны с русской озвучкой"
            },
            o.voice == 2,
            o.reactions,
            |s| {
                s.options.reactions = !s.options.reactions;
                s.group(2)
            },
        ));
    let left = if official {
        left.child(toggle(
            k,
            "Исправления субтитров и слот F5",
            true,
            o.fixes,
            |s| {
                s.options.fixes = !s.options.fixes;
                if !s.options.fixes {
                    s.options.wide = false;
                }
                s.group(0)
            },
        ))
    } else {
        left
    };
    let right = col()
        .gap(8. * k)
        .child(heading(if native {
            "Шрифт"
        } else {
            "Шрифт Train Studio"
        }))
        .child(choices(
            k,
            if native {
                &["Компактный", "Обычный", "Steam"]
            } else {
                &["Компактный", "Обычный"]
            },
            if o.stock_font {
                2
            } else {
                usize::from(!o.compact)
            },
            |s, i| {
                s.options.stock_font = i == 2;
                s.options.compact = i == 0;
                if !s.todo.groups[0] || s.options.translation == Translation::Original {
                    s.group(3)
                }
            },
        ))
        .child(label(
            match s.compact {
                Some(true) => "Сейчас установлен компактный шрифт",
                Some(false) => "Сейчас установлен обычный шрифт",
                None if native => "Штатный Steam или дополнительный Train Studio",
                None => "Шрифт не найден в журнале установки",
            },
            14. * k,
            MUTED,
        ))
        .child(heading("В игре"))
        .child(toggle(
            k,
            if russian {
                "Расширенное меню"
            } else {
                if native {
                    "Меню из установленной игры"
                } else {
                    "Расширенное меню — для русского текста"
                }
            },
            russian,
            o.wide,
            |s| {
                s.options.wide = !s.options.wide;
                if s.options.wide && s.native_scripts() {
                    s.options.fixes = true;
                }
                s.group(0)
            },
        ))
        .child(toggle(
            k,
            if russian {
                "Всегда показывать ману"
            } else {
                if native {
                    "Полоску маны задаёт игра"
                } else {
                    "Мана всегда видна — для русского текста"
                }
            },
            russian,
            o.mana,
            |s| {
                s.options.mana = !s.options.mana;
                s.group(0)
            },
        ))
        .child(toggle(
            k,
            "Сохранять тела с добычей",
            true,
            o.bodies,
            |s| {
                s.options.bodies = !s.options.bodies;
                s.group(0)
            },
        ))
        .child(label("Лимит FPS", 15. * k, IVORY))
        .child(choices(
            k,
            &["60", "90", "120", "Без лимита"],
            o.fps,
            |s, i| {
                s.options.fps = i;
                s.group(0)
            },
        ));
    let columns = row()
        .gap(30. * k)
        .child(left)
        .child(el().size(1., 322. * k).fill(c(LINE)))
        .child(right);
    let mut page = col().gap(12. * k).child(columns);
    if !s.wizard {
        let scope = match s.todo.groups {
            [false, false, false, false] => "Выберите настройки или комплект",
            [true, true, true, _] => "Выбраны текст, настройки и озвучка",
            [false, false, false, true] => "Из локализации выбран только шрифт",
            [true, false, false, false] => "Выбраны текст и настройки игры",
            [false, true, true, false] => "Выбраны настройки озвучки",
            [false, false, true, false] => "Выбраны настройки реакций",
            [false, true, true, true] => "Выбраны озвучка и шрифт",
            [true, false, true, _] => "Выбраны текст, настройки игры и реакции",
            _ => "Выбраны отдельные компоненты",
        };
        let queue = |name: &str, w: f32, f: fn(&mut State)| {
            action(
                el().size(w * k, 32. * k)
                    .center()
                    .radius(4. * k)
                    .border(1., c("#826546"))
                    .child(label(name, 15. * k, GOLD)),
                name,
                f,
            )
        };
        page = page.child(el().size(869. * k, 1.).fill(c(LINE))).child(
            row()
                .center()
                .gap(12. * k)
                .child(label(scope, 15. * k, MUTED).w(435. * k))
                .child(queue("Выбрать весь комплект", 232., State::full))
                .child(queue("Только шрифт", 178., |s| {
                    if let Some(game) = &s.game {
                        s.options = super::Options {
                            translation: s.options.translation,
                            compact: s.options.compact,
                            stock_font: s.options.stock_font,
                            ..super::local::current(game)
                        };
                    }
                    s.todo.groups = [false; 4];
                    s.group(3)
                })),
        );
    }
    page
}
