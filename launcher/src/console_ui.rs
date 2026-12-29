use super::{GOLD, State, body, button, c, console::Config, title};
use rune::{El, col, row};

pub(super) const NAME: &str = "Archolos Console";

fn change(s: &mut State, edit: impl FnOnce(&mut Config)) {
    let Ok(installed) = &s.console else { return };
    let mut desired = s.todo.console.unwrap_or(*installed);
    edit(&mut desired);
    s.todo.restore = false;
    s.todo.console = (desired != *installed).then_some(desired);
    s.note.clear();
}

fn setting(k: f32, label: &'static str, text: &str, edit: fn(&mut Config)) -> El {
    row()
        .center()
        .key(label)
        .child(body(label, 17. * k).w(278. * k))
        .child(
            button(text, 142. * k, 33. * k, move |s, _| change(s, edit))
                .label(format!("{label} · {text}"))
                .border(1., c("#826546")),
        )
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
    let installed = match &s.console {
        Ok(config) => *config,
        Err(error) => {
            return super::plugin_error(
                status(&error.to_string()),
                error,
                super::owned::Kind::Console,
                k,
            );
        }
    };
    let cfg = s.todo.console.unwrap_or(installed);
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
    let mut panel = col().w(420. * k).gap(14. * k)
        .child(row().center().child(title(NAME, 23. * k).w(300. * k)).child(toggle))
        .child(detail("Ищите предметы по названию или коду и смотрите сведения о цели. Панель не включает режим Марвина."));
    if cfg.enabled {
        let state = |enabled| if enabled { "Вкл." } else { "Выкл." };
        panel = panel
            .child(setting(k, "Открыть панель", cfg.key(), |c| c.grave = !c.grave))
            .child(setting(k, "Подсказки", state(cfg.hints), |c| c.hints = !c.hints))
            .child(setting(k, "Игровые команды", state(cfg.commands), |c| c.commands = !c.commands))
            .child(if cfg.commands {
                detail("Можно создавать предметы после подтверждения. Сделайте отдельное сохранение. Удаление плагина не отменит команды.").color(c(GOLD))
            } else {
                detail("Только просмотр. Включите игровые команды, чтобы создавать предметы.")
            });
    }
    panel.child(detail("Настройки применятся при следующем запуске игры."))
}
