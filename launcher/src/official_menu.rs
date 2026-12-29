// Adapt the installed MENU.DAT. All symbol identities, non-caption data and
// executable instructions must still match the audited Steam menu (27744753).
use crate::font::{ensure, hash};
use std::io::{self, Result};

const STRUCTURE: &str = "9e2488a50181bd82b8874b22fea11e61bb034c9ad5eb2397d32c92195f9837dd";
const BAD: &str = "Неподдерживаемая версия меню Steam";

fn bad() -> io::Error {
    io::Error::other(BAD)
}

fn number(data: &[u8], p: usize) -> Result<usize> {
    Ok(u32::from_le_bytes(data.get(p..p + 4).ok_or_else(bad)?.try_into().unwrap()) as usize)
}

struct Symbol<'a> {
    name: &'a [u8],
    value: usize,
    end: usize,
}

fn symbols(data: &[u8]) -> Result<(Vec<Symbol<'_>>, usize)> {
    let count = number(data, 1)?;
    ensure(count == 2155 && data.len() < 1024 * 1024, BAD)?;
    let mut p = 5 + count * 4;
    let mut table = Vec::with_capacity(count);
    let mut structure = Vec::with_capacity(data.len());
    let mut last = 0;
    let line = |p| -> Result<usize> {
        Ok(p + data
            .get(p..)
            .ok_or_else(bad)?
            .iter()
            .position(|&b| b == 10)
            .ok_or_else(bad)?
            + 1)
    };
    for _ in 0..count {
        ensure(number(data, p)? == 1, BAD)?;
        let end = line(p + 4)?;
        let name = &data[p + 4..end - 1];
        let flags = number(data, end + 4)?;
        let kind = (flags >> 12) & 15;
        let len = flags & 4095;
        let value = end + 28;
        p = value;
        if flags & 0x40000 == 0 {
            match kind {
                1 | 2 => p += len * 4,
                3 => {
                    for _ in 0..len {
                        p = line(p)?;
                    }
                    if name.starts_with(b"MENU_TEXT_") {
                        structure.extend_from_slice(data.get(last..value).ok_or_else(bad)?);
                        last = p;
                    }
                }
                4.. => p += 4,
                _ => {}
            }
        }
        table.push(Symbol {
            name,
            value,
            end: p,
        });
        p += 4;
    }
    ensure(p + 4 + number(data, p)? == data.len(), BAD)?;
    structure.extend_from_slice(&data[last..]);
    ensure(hash(&structure) == STRUCTURE, BAD)?;
    Ok((table, p + 4))
}

// Only for the literals below. Do not recode Steam's own text.
fn ru(text: &str) -> Vec<u8> {
    text.chars()
        .map(|ch| match ch {
            'А'..='я' => (ch as u32 - 0x410) as u8 + 0xc0,
            'ё' => 0xb8,
            '—' => 0x97,
            _ if ch.is_ascii() => ch as u8,
            _ => unreachable!(),
        })
        .collect()
}

fn op(code: u8, arg: usize) -> [u8; 5] {
    let mut b = [code; 5];
    b[1..].copy_from_slice(&(arg as u32).to_le_bytes());
    b
}

pub fn patch(data: &[u8], wide: bool) -> Result<Vec<u8>> {
    let (table, code) = symbols(data)?;
    let id = |name: &str| {
        table
            .iter()
            .position(|s| s.name == name.as_bytes())
            .ok_or_else(bad)
    };
    let symbol = |name: &str| -> Result<&Symbol<'_>> { Ok(&table[id(name)?]) };
    let address = |name: &str| number(data, symbol(name)?.value);
    let mut out = data.to_vec();
    let mut texts = vec![];
    if wide {
        for (key, old, new) in [
            (
                "KEYS_CHANGEINVENTORY",
                "Изменить категорию инвентаря",
                "Вкладка инвентаря",
            ),
            (
                "KEYS_CHANGEINVENTORY_COMMENT",
                "SHIFT + КЛАВИШИ ПОВОРОТА",
                "Shift + поворот",
            ),
            (
                "GAME_STEPBACKFOCUS",
                "Переключать фокус при отскоке",
                "Фокус при отскоке",
            ),
            (
                "GAME_ALWAYSSHOWMANABAR",
                "Всегда отображать шкалу маны",
                "Всегда показывать ману",
            ),
            (
                "GAME_UNREAD_DOCS_INDICATOR",
                "Индикатор непрочтённых предметов",
                "Метка непрочтённых",
            ),
            (
                "GAME_SUMMONUI",
                "Интерфейс призванного существа",
                "Интерфейс призыва",
            ),
        ] {
            let item = symbol(&format!("MENU_TEXT_OPTIONS_{key}"))?;
            if data[item.value..item.end - 1] == ru(old) {
                texts.push((item.value..item.end - 1, ru(new)));
            }
        }
        for (name, value) in [
            ("MENU_OPT_DY", 580u32),
            ("MENU_OPT_START_Y", 2060),
            ("CTRL_SP1_1", 650),
            ("CTRL_SP1_2", 4240),
            ("CTRL_DIMX", 3450),
        ] {
            let item = symbol(name)?;
            out[item.value..item.end].copy_from_slice(&value.to_le_bytes());
        }
        for (name, y) in [("MENUITEM_OPT_BACK", 6700), ("MENUITEM_GRA_BACK", 6857)] {
            let p = code + address(name)? + 38;
            ensure(data[p..p + 5] == op(65, id("MENU_BACK_Y")?), BAD)?;
            out[p..p + 5].copy_from_slice(&op(64, y));
        }
        for key in [
            "GAME_SUB_TITLES",
            "GAME_ANIMATE_WINDOWS",
            "GAME_FIGHTFOCUS",
            "GAME_INTERACTFOCUS",
            "GAME_ITEM_SWELL",
            "GAME_STEPBACKFOCUS",
            "GAME_ALWAYSSHOWMANABAR",
            "GAME_UNREAD_DOCS_INDICATOR",
            "GAME_OLDCONTROLS",
            "GAME_INVENTORY",
            "GAME_SUMMONUI",
            "GAME_DISABLEVOMIT",
            "GAME_FOODBONUS",
            "GAME_LOOKAROUND_INVERSE",
            "GRA_TEXQUAL",
            "GRA_MODEL_DETAIL",
            "GRA_SIGHT",
            "VOB_SIGHT",
            "AUTO_SCALING",
            "GRA_SKY_EFFECTS",
            "GRA_LOD",
            "GRA_BLOOD",
        ] {
            let name = format!("MENUITEM_{key}");
            let label = code + address(&name)?;
            let (suffix, x) = if matches!(key, "GRA_TEXQUAL" | "GRA_MODEL_DETAIL") {
                ("SLIDER", 27)
            } else {
                ("CHOICE", 49)
            };
            let control = code + address(&format!("{name}_{suffix}"))?;
            for (p, field, value) in [
                (label + 39, "POSX", 650),
                (label + 73, "DIMX", 4700),
                (control + x, "POSX", 5600),
            ] {
                ensure(
                    data[p] == 64
                        && data[p + 5..p + 10] == op(65, id(&format!("C_MENU_ITEM.{field}"))?),
                    BAD,
                )?;
                out[p..p + 5].copy_from_slice(&op(64, value));
            }
        }
    }

    // Add slot 0 after the 20 regular slots. Leave the Save menu alone.
    for i in 0..20 {
        let p = code + address(&format!("MENUITEM_LOAD_SLOT{}", i + 1))? + 55;
        ensure(
            data[p..p + 5] == op(65, id("SAVEGAME_DY")?) && data[p + 5..p + 10] == op(64, i),
            BAD,
        )?;
        out[p..p + 5].copy_from_slice(&op(64, 285));
    }
    let count = table.len();
    let old_len = data.len() - code;
    let menu = symbol("MENU_SAVEGAME_LOAD")?;
    let first = symbol("MENUITEM_LOAD_SLOT1")?;
    let mut extra = Vec::new();
    extra.extend(op(61, address("MENU_SAVEGAME_LOAD")?));
    let back = table
        .iter()
        .position(|s| &data[s.value..s.end] == b"MENUITEM_LOAD_BACK\n")
        .ok_or_else(bad)?;
    for (item, index) in [(count + 1, 29), (back, 30)] {
        extra.extend(op(65, item));
        extra.extend(op(245, id("C_MENU.ITEMS")?));
        extra.extend([index, 70]);
    }
    extra.push(60);
    let slot_address = old_len + extra.len();
    extra.extend(op(61, address("MENUITEM_LOAD_SLOT1")?));
    for (value, field) in [
        (count + 2, "TEXT"),
        (count + 3, "TEXT"),
        (6700, "POSY"),
        (id("GAME_STRING")?, "HIDEIFOPTIONSECTIONSET"),
        (count + 4, "HIDEIFOPTIONSET"),
        (0, "HIDEONVALUE"),
    ] {
        let int = matches!(field, "POSY" | "HIDEONVALUE");
        let tooltip = value == count + 3;
        extra.extend(op(if int { 64 } else { 65 }, value));
        extra.extend(op(
            if tooltip { 245 } else { 65 },
            id(&format!("C_MENU_ITEM.{field}"))?,
        ));
        if tooltip {
            extra.push(1);
        }
        extra.push(if int { 9 } else { 70 });
    }
    extra.push(60);

    // Clone only the symbol descriptors. New strings and constructors are local.
    let mut append = vec![];
    let mut define = |template: &Symbol, name: &[u8], value: &[u8]| {
        append.extend(1u32.to_le_bytes());
        append.extend(name);
        append.push(10);
        append.extend(&data[template.value - 28..template.value]);
        append.extend(value);
        append.extend(&data[template.end..template.end + 4]);
    };
    define(
        first,
        b"MENUITEM_LOAD_SLOT0",
        &(slot_address as u32).to_le_bytes(),
    );
    for (j, text) in [
        "MENUITEM_LOAD_SLOT0",
        "Быстрое сохранение",
        "ENTER — загрузить быстрое сохранение.",
        "useQuickSaveKeys",
    ]
    .iter()
    .enumerate()
    {
        let mut name = vec![0xff];
        name.extend((10853 + j).to_string().bytes());
        define(&table[back], &name, &ru(&format!("{text}\n")));
    }
    out[menu.value..menu.end].copy_from_slice(&(old_len as u32).to_le_bytes());
    out[code - 4..code].copy_from_slice(&((old_len + extra.len()) as u32).to_le_bytes());
    out.extend(extra);
    out.splice(code - 4..code - 4, append);
    texts.sort_by_key(|(r, _)| r.start);
    for (range, label) in texts.into_iter().rev() {
        out.splice(range, label);
    }
    // Keep existing indices stable. Only the alphabetic lookup table is reordered.
    let before = |index: usize| -> Result<usize> {
        (5..5 + 4 * count)
            .step_by(4)
            .find(|&p| number(data, p).ok() == Some(index))
            .ok_or_else(bad)
    };
    let end = before(0)?;
    out.splice(
        end..end,
        (1..=4).flat_map(|i| ((count + i) as u32).to_le_bytes()),
    );
    let at = before(id("MENUITEM_LOAD_SLOT1")?)?;
    out.splice(at..at, (count as u32).to_le_bytes());
    out[1..5].copy_from_slice(&((count + 5) as u32).to_le_bytes());
    Ok(out)
}
