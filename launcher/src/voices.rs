use super::{GOLD, Tx, body, button, c, title};
use rune::{AudioBackend, AudioClip, AudioClipPlayer, El, col, el, row};

#[cfg(voice_demo)]
const SAMPLES: &[&[u8]] = &[
    include_bytes!(concat!(env!("VOICE_DIR"), "/train.wav")),
    include_bytes!(concat!(env!("VOICE_DIR"), "/ai.wav")),
    include_bytes!(concat!(env!("VOICE_DIR"), "/train2.wav")),
    include_bytes!(concat!(env!("VOICE_DIR"), "/ai2.wav")),
    include_bytes!(concat!(env!("VOICE_DIR"), "/train3.wav")),
    include_bytes!(concat!(env!("VOICE_DIR"), "/ai3.wav")),
];
#[cfg(not(voice_demo))]
const SAMPLES: &[&[u8]] = &[];

#[derive(Default)]
pub(super) struct Demo {
    playing: Option<(usize, AudioClipPlayer)>,
    failed: bool,
}

impl Drop for Demo {
    fn drop(&mut self) {
        if let Some((_, player)) = self.playing.take() {
            player.stop();
        }
    }
}

impl Demo {
    fn toggle(&mut self, index: usize) {
        if let Some((old, player)) = self.playing.take() {
            player.stop();
            if old == index {
                return;
            }
        }
        let player = SAMPLES
            .get(index)
            .and_then(|bytes| AudioClip::from_wav_bytes(bytes).ok())
            .and_then(|clip| AudioClipPlayer::open(clip).ok())
            .filter(|player| player.backend() != AudioBackend::Silent);
        self.failed = player.is_none();
        if let Some(player) = player {
            player.play();
            self.playing = Some((index, player));
        }
    }
    pub(super) fn poll(&mut self, tx: &mut Tx) -> bool {
        let Some((_, player)) = &self.playing else {
            return false;
        };
        if player.is_playing() {
            tx.wake_after(std::time::Duration::from_millis(60));
            false
        } else {
            self.playing = None;
            true
        }
    }
    pub(super) fn view(&self, k: f32) -> El {
        let mut panel = col()
            .size(864. * k, 446. * k)
            .center()
            .gap(16. * k)
            .fill(c("#17120f"))
            .border(1., c(GOLD))
            .child(title("Голос Марвина", 30. * k))
            .child(body(
                "Три одинаковые фразы из разных диалогов. Громкость выровнена.",
                17. * k,
            ));
        for (i, line) in [
            "Помнишь, в какую сторону они пошли?",
            "Прости, я не могу тебе помочь.",
            "Что теперь собираешься делать?",
        ]
        .iter()
        .enumerate()
        {
            let mut item = row()
                .size(796. * k, 62. * k)
                .gap(12. * k)
                .center()
                .fill(c("#211b17"))
                .radius(4. * k)
                .child(body(line, 18. * k).w(390. * k));
            for (j, source) in ["Train Studio", "VoXtream3"].iter().enumerate() {
                let index = i * 2 + j;
                let active = self.playing.as_ref().is_some_and(|(n, _)| *n == index);
                let name = if active { "Стоп" } else { source };
                item = item.child(
                    button(name, 171. * k, 36. * k, move |s, tx| {
                        if let Some(demo) = &mut s.demo {
                            demo.toggle(index);
                            tx.wake_after(std::time::Duration::from_millis(60));
                        }
                    })
                    .key(format!("clip-{index}"))
                    .label(format!("{name} · {line}"))
                    .border(1., c(if active { GOLD } else { "#92734e" }))
                    .fill(c(if active { "#69311d" } else { "#31251d" }))
                    .radius(4. * k),
                );
            }
            panel = panel.child(item);
        }
        panel = panel
            .child(body(
                if self.failed {
                    "Не удалось воспроизвести запись. Проверьте устройство вывода звука."
                } else {
                    "Train Studio — актёрская озвучка. VoXtream3 — синтез речи для новых диалогов."
                },
                16. * k,
            ))
            .child(button("Назад", 200. * k, 36. * k, |s, _| {
                s.demo = None
            }));
        el().w_full().h_full().center().child(panel)
    }
}
