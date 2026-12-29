// The overlay contains only resources rebuilt from the player's own Steam depot.
use crate::{
    files::{Batch, Result, read, sum},
    font::{ensure, hash},
    game::Game,
    local::{self, Plan},
    official_volume,
};
use std::{io, path::Path};

pub const NAME: &str = "Archolos_RU_Overrides.mod";
const SOURCE: &str = "Data/KM_ScriptsRU.mod";
pub const MANA: &str = "AlwaysShowManaBar";

fn source(root: &Path) -> Result<Vec<u8>> {
    let path = root.join(SOURCE);
    ensure(
        crate::game::archive_size(&path).is_some_and(|n| n <= 128 * 1024 * 1024),
        "Проверьте русский пакет Steam",
    )?;
    read(&path)
}

fn settings(row: &[String]) -> Result<(&str, bool, bool)> {
    let (version, flags) = row
        .get(3)
        .and_then(|v| v.split_once(':'))
        .ok_or_else(|| io::Error::other("Нет версии русских скриптов"))?;
    ensure(
        row[1] == "-" && matches!(flags, "0" | "1" | "2" | "3"),
        "Проверьте журнал исправлений",
    )?;
    Ok((
        version,
        matches!(flags, "1" | "3"),
        matches!(flags, "2" | "3"),
    ))
}

pub fn selected(root: &Path) -> Option<bool> {
    let (_, plan) = local::load(root).ok()?;
    settings(plan.get(NAME)?).ok().map(|(_, wide, _)| wide)
}

fn owned(root: &Path, plan: &Plan) -> Result<String> {
    let live = sum(&root.join("Data").join(NAME))?;
    ensure(
        live == "-" || plan.get(NAME).is_some_and(|r| r[1] == "-" && r[2] == live),
        "Изменён Archolos_RU_Overrides.mod. Сохраните сторонний архив отдельно",
    )?;
    Ok(live)
}

pub fn stage(root: &Path, plan: &mut Plan, batch: &mut Batch, wide: Option<bool>) -> Result<bool> {
    let path = root.join("Data").join(NAME);
    let live = owned(root, plan)?;
    let Some(wide) = wide else {
        if plan.remove(NAME).is_some() {
            batch.file(&path, None)?;
        }
        return Ok(false);
    };
    let src = source(root)?;
    let version = hash(&src);
    let (data, skipped) = official_volume::build(&src, wide).unwrap_or_else(|_| (vec![], true));
    let digest = if data.is_empty() {
        batch.file(&path, None)?;
        "-".into()
    } else {
        batch.put(&path, &data)?;
        hash(&data)
    };
    ensure(
        sum(&path)? == live && sum(&root.join(SOURCE))? == version,
        "Пакет Steam изменился во время сборки",
    )?;
    let flags = u8::from(wide) + 2 * u8::from(skipped);
    plan.insert(
        NAME.into(),
        vec![
            NAME.into(),
            "-".into(),
            digest,
            format!("{version}:{flags}"),
        ],
    );
    Ok(skipped)
}

pub fn supports_mana(root: &Path) -> bool {
    source(root).is_ok_and(|s| official_volume::supports_mana(&s))
}

// Called by the background scan, and checked again before launching the game.
pub fn refresh(root: &Path, allow_write: bool) -> Result<Option<&'static str>> {
    // A broken legacy backup should not prevent launching without an overlay.
    if !allow_write && !root.join("Data").join(NAME).try_exists()? {
        return Ok(None);
    }
    let (dir, mut plan) = local::load(root)?;
    let live = owned(root, &plan)?;
    let Some(row) = plan.get(NAME) else {
        return Ok(None);
    };
    let (old, wide, skipped) = settings(row)?;
    let native = Game::inspect_root(root)
        .map_err(|_| io::Error::other("Проверьте установку Steam"))?
        .native_scripts()
        && root.join(SOURCE).is_file()
        && !root.join("Data/KM_ScriptsEN.mod").is_file()
        && !root.join("Data/KM_ScriptsPL.mod").is_file();
    let warning = "Часть исправлений несовместима с патчем";
    if native && old == sum(&root.join(SOURCE))? && live == row[2] {
        return Ok(skipped.then_some(warning));
    }
    ensure(allow_write, "Пакет изменился. Откройте папку игры заново")?;
    let before = plan.clone();
    let mut batch = Batch::new(root)?;
    let partial = stage(root, &mut plan, &mut batch, native.then_some(wide))?;
    ensure(
        local::load(root)?.1 == before,
        "Журнал изменился во время проверки",
    )?;
    local::write_plan(&dir, &plan, &mut batch)?;
    batch.commit()?;
    Ok(Some(if partial {
        warning
    } else if native {
        "Исправления пересобраны для новой версии"
    } else {
        "Исправления русского текста отключены"
    }))
}
