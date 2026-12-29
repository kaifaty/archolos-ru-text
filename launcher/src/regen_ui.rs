use super::{GOLD, State, body, button, c, regen::Config, title};
use rune::{El, col, el, row};
use std::ops::RangeInclusive;

pub(super) const NAME: &str = "Archolos Regeneration";

fn change(s: &mut State, edit: impl FnOnce(&mut Config)) {
    let Ok(installed) = &s.regen else { return };
    let mut desired = s.todo.regen.unwrap_or(*installed);
    edit(&mut desired);
    s.todo.restore = false;
    s.todo.regen = (desired != *installed).then_some(desired);
    s.note.clear();
}

fn number(
    k: f32,
    label: &'static str,
    value: u32,
    unit: &'static str,
    range: RangeInclusive<u32>,
    set: fn(&mut Config, u32),
) -> El {
    let step = |glyph: &'static str, next: u32| {
        if next == value || !range.contains(&next) {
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
        .child(step("−", value.saturating_sub(1)))
        .child(
            el().size(74. * k, 30. * k)
                .center()
                .child(body(&format!("{value}{unit}"), 16. * k)),
        )
        .child(step("+", value + 1))
}

pub(super) fn view(s: &State, k: f32) -> El {
    let mut panel = col().w(420. * k).gap(8. * k);
    let status = |message: &str| {
        col()
            .w(420. * k)
            .gap(16. * k)
            .child(title(NAME, 25. * k))
            .child(body(message, 16. * k).w(420. * k))
    };
    if s.game.is_none() {
        return status("Сначала выберите игру");
    }
    let installed = match &s.regen {
        Ok(config) => *config,
        Err(error) => {
            return super::plugin_error(
                status(&error.to_string()),
                error,
                super::owned::Kind::Regeneration,
                k,
            );
        }
    };
    let cfg = s.todo.regen.unwrap_or(installed);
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
                if desired.enabled {
                    *desired = Config::default();
                } else {
                    *desired = installed;
                    desired.enabled = true;
                }
            });
        },
    )
    .fill(c("#501d19"))
    .border(1., c(GOLD));
    panel = panel.child(
        row()
            .center()
            .child(title(NAME, 23. * k).w(300. * k))
            .child(toggle),
    );
    if !cfg.enabled {
        return panel.child(body("Постепенно восстанавливает здоровье и ману героя. Включите плагин, чтобы настроить скорость, задержки и работу в бою.", 17. * k).w(420. * k))
            .child(body("Изменения вступят в силу при следующем запуске игры.", 15. * k).w(420. * k));
    }
    panel
        .child(body("За раз восстанавливается доля от максимума. Значение 0% отключает восстановление этого ресурса.", 15. * k).w(420. * k))
        .child(number(k, "Здоровье", cfg.hp, "%", u32::from(cfg.mana == 0)..=10, |c, v| c.hp = v))
        .child(number(k, "Интервал для здоровья", cfg.hp_interval, " с", 1..=30, |c, v| c.hp_interval = v))
        .child(number(k, "Мана", cfg.mana, "%", u32::from(cfg.hp == 0)..=10, |c, v| c.mana = v))
        .child(number(k, "Интервал для маны", cfg.mana_interval, " с", 1..=30, |c, v| c.mana_interval = v))
        .child(number(k, "Пауза после урона", cfg.damage_delay, " с", 0..=60, |c, v| c.damage_delay = v))
        .child(number(k, "Пауза после траты маны", cfg.magic_delay, " с", 0..=60, |c, v| c.magic_delay = v))
        .child(row().center()
            .child(body("Восстановление в бою", 16. * k).w(278. * k))
            .child(button(if cfg.combat { "Вкл." } else { "Выкл." }, 142. * k, 30. * k,
                |s, _| change(s, |c| c.combat = !c.combat))
                .fill(c(if cfg.combat { "#583024" } else { "#201d1a" }))
                .border(1., c("#826546"))))
        .child(body("Настройки применятся при следующем запуске игры.", 15. * k).w(420. * k))
}
