use super::{GOLD, State, Status, body, button, c, col, game, health, mpsc, plugins, title};
use rune::El;

impl State {
    pub(super) fn foreign_text(&self) -> Option<&'static str> {
        let game = self.game.as_ref().filter(|g| g.native_scripts())?;
        let data = game.root.join("Data");
        if data.join("KM_ScriptsEN.mod").is_file() {
            Some("В Steam выбран английский текст")
        } else if data.join("KM_ScriptsPL.mod").is_file() {
            Some("В Steam выбран польский текст")
        } else {
            None
        }
    }

    pub(super) fn start_scan(&mut self) {
        let Some(game) = self
            .game
            .as_ref()
            .filter(|g| g.store != game::Store::Recovery)
        else {
            return;
        };
        let Some(wake) = self.wake.clone() else {
            return;
        };
        let root = game.root.clone();
        let (send, recv) = mpsc::channel();
        self.health = None;
        self.scan = Some(recv);
        std::thread::spawn(move || {
            let result = health::inspect(&root);
            if send.send(result).is_ok() {
                wake()
            }
        });
    }

    pub(super) fn poll_scan(&mut self) -> bool {
        let Some(rx) = &self.scan else { return false };
        let mut report = match rx.try_recv() {
            Err(mpsc::TryRecvError::Empty) => return false,
            Ok(Ok(report)) => report,
            _ => health::Report {
                warnings: vec!["Не удалось проверить журнал установки".into()],
                ..Default::default()
            },
        };
        self.scan = None;
        if self.note == "Дождитесь проверки компонентов" {
            self.note.clear();
        }
        for (invalid, name) in [
            (self.regen.is_err(), "Archolos Regeneration"),
            (self.console.is_err(), "Archolos Console"),
            (self.input.is_err(), "Archolos Input"),
        ] {
            if invalid {
                report.warnings.push(format!("Проверьте {name}"));
            }
        }
        for (i, status) in self.states.iter().enumerate() {
            if *status == Status::Repair {
                self.costs[i] = plugins::needed(i);
                report.bytes += self.costs[i];
            }
        }
        self.health = Some(report);
        true
    }
}

pub(super) fn panel(s: &State, w: f32, h: f32, k: f32) -> Option<El> {
    let foreign = s.foreign_text();
    let check = s.health.as_ref();
    let plugins = s.states.iter().filter(|&&v| v == Status::Repair).count();
    let count = check.map_or(0, |r| r.missing.len() + r.libraries.len() + plugins);
    let change = check.and_then(|r| r.changed.as_ref());
    let warnings = check.map_or(&[][..], |r| r.warnings.as_slice());
    if change.is_none() && foreign.is_none() && warnings.is_empty() && count == 0 {
        return s
            .scan
            .as_ref()
            .map(|_| body("Проверяем компоненты…", 15. * k).absolute(20. * k, h - 85. * k));
    }
    let mut card = col()
        .size(428. * k, 346. * k)
        .center()
        .gap(12. * k)
        .absolute((w * 0.45 - 428. * k) / 2., (h - 346. * k) / 2.)
        .fill(c("#17120f").alpha(0.96))
        .border(1., c("#a38756"))
        .child(title(
            if change.is_some() {
                "Игра обновилась"
            } else {
                "Проверка установки"
            },
            23. * k,
        ));
    if let Some((old, new)) = change {
        card = card.child(body(&format!("Steam  ·  {old} → {new}"), 16. * k));
    }
    if let Some(warning) = foreign {
        let hint = "Для русского текста смените язык в свойствах игры в Steam. Озвучка выбирается отдельно.";
        card = card
            .child(body(warning, 17. * k).color(c(GOLD)))
            .child(body(hint, 15. * k).w(370. * k));
    }
    if let Some(first) = warnings.first() {
        let more = if warnings.len() > 1 {
            format!(" (+{})", warnings.len() - 1)
        } else {
            String::new()
        };
        card = card.child(body(&format!("{first}{more}"), 15. * k).w(372. * k));
    }
    if let Some(report) = check
        && count > 0
    {
        let cost = if report.bytes == 0 {
            "Без скачивания".to_string()
        } else {
            format!("Скачать до {:.2} МБ", report.bytes as f64 / 1e6)
        };
        card = card.child(body(
            &format!("Не хватает файлов: {count}  ·  {cost}"),
            16. * k,
        ));
        card = if s.pending() {
            card.child(body("Сначала примените или отмените изменения", 15. * k))
        } else {
            card.child(
                button(
                    "Восстановить компоненты",
                    348. * k,
                    39. * k,
                    |s, _| s.apply(true),
                )
                .fill(c("#531714"))
                .border(1., c(GOLD)),
            )
        };
    } else if change.is_some() && warnings.is_empty() {
        card = card.child(body("Все проверенные файлы на месте", 16. * k));
    }
    Some(card)
}
