use super::{GOLD, State, body, button, c, input::Config, title};
use rune::{El, col, el, row};

pub(super) const NAME: &str = "Archolos Input";

fn change(s: &mut State, edit: impl FnOnce(&mut Config)) {
    let Ok(installed) = &s.input else { return };
    let mut desired = s.todo.input.unwrap_or(*installed);
    edit(&mut desired);
    s.todo.restore = false;
    s.todo.input = (desired != *installed).then_some(desired);
    s.note.clear();
}

fn axis(k: f32, label: &'static str, value: u16, set: fn(&mut Config, u16)) -> El {
    let step = |glyph: &'static str, next: u16| {
        if !(10..=300).contains(&next) {
            return el()
                .size(34. * k, 30. * k)
                .center()
                .child(body(glyph, 16. * k).color(c("#746858")));
        }
        let name = format!("{label} {glyph}");
        button(glyph, 34. * k, 30. * k, move |s, _| {
            change(s, |cfg| set(cfg, next))
        })
        .key(name.clone())
        .label(name)
        .border(1., c("#826546"))
    };
    row()
        .center()
        .key(label)
        .child(body(label, 16. * k).w(278. * k))
        .child(step("−", value.saturating_sub(10)))
        .child(
            el().size(74. * k, 30. * k)
                .center()
                .child(body(&format!("{value}%"), 16. * k)),
        )
        .child(step("+", value.saturating_add(10)))
}

pub(super) fn view(s: &State, k: f32) -> El {
    let detail = |message: &str| body(message, 16. * k).w(420. * k);
    let status = |message: &str| {
        col()
            .w(420. * k)
            .gap(16. * k)
            .child(title(NAME, 25. * k))
            .child(detail(message))
    };
    if s.game.is_none() {
        return status("Сначала выберите игру");
    }
    let installed = match &s.input {
        Ok(config) => *config,
        Err(error) => {
            return super::plugin_error(
                status(&error.to_string()),
                error,
                super::owned::Kind::Input,
                k,
            );
        }
    };
    let cfg = s.todo.input.unwrap_or(installed);
    let toggle = button(
        if cfg.enabled {
            "Отключить"
        } else {
            "Включить"
        },
        120. * k,
        34. * k,
        move |s, _| {
            change(s, |desired| {
                *desired = if desired.enabled {
                    Config::default()
                } else {
                    Config {
                        enabled: true,
                        ..installed
                    }
                };
            });
        },
    )
    .fill(c("#501d19"))
    .border(1., c(GOLD));
    let mut panel = col()
        .w(420. * k)
        .gap(14. * k)
        .child(
            row()
                .center()
                .child(title(NAME, 23. * k).w(300. * k))
                .child(toggle),
        )
        .child(detail("Камера получает движения мыши напрямую от Windows. Настройте поворот и наклон отдельно."));
    if cfg.enabled {
        panel = panel
            .child(axis(k, "По горизонтали", cfg.x, |c, v| {
                c.x = v
            }))
            .child(axis(k, "По вертикали", cfg.y, |c, v| c.y = v))
            .child(detail(
                "100% — базовая скорость плагина. Диапазон от 10 до 300% с шагом 10%.",
            ));
    }
    panel
        .child(detail("Лаунчер отключит обработку мыши в Union на время работы плагина и вернёт прежнюю настройку при удалении."))
        .child(detail("Изменения вступят в силу при следующем запуске игры."))
}
