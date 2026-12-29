use std::io::{self, Result};

const HEADER: usize = 296;
const ENTRY: usize = 80;
const PAYLOAD: usize = HEADER + 9 * ENTRY;
const DIR: u32 = 0x8000_0000;
const LAST: u32 = 0x4000_0000;

fn invalid() -> io::Error {
    io::Error::other("Неизвестная структура KM_ScriptsRU.mod")
}

fn number(bytes: &[u8], at: usize) -> u32 {
    u32::from_le_bytes(bytes[at..at + 4].try_into().unwrap())
}

fn entry(name: &str, offset: u32, length: u32, flags: u32) -> [u8; ENTRY] {
    let mut row = [b' '; ENTRY];
    row[..name.len()].copy_from_slice(name.as_bytes());
    let attr = if flags & DIR == 0 { 0x20 } else { 0 };
    for (field, value) in row[64..]
        .chunks_exact_mut(4)
        .zip([offset, length, flags, attr])
    {
        field.copy_from_slice(&value.to_le_bytes());
    }
    row
}

fn parts(source: &[u8]) -> Result<[&[u8]; 3]> {
    // The official pack reports eight files despite having three leaves.
    if source.len() < PAYLOAD
        || source.len() > u32::MAX as usize
        || &source[256..272] != b"PSVDSC_V2.00\n\r\n\r"
        || number(source, 272) != 9
        || !matches!(number(source, 276), 3 | 8)
        || number(source, 284) as usize != source.len() - PAYLOAD
        || number(source, 288) as usize != HEADER
        || number(source, 292) as usize != ENTRY
    {
        return Err(invalid());
    }
    let mut rows = source[HEADER..PAYLOAD].chunks_exact(ENTRY);
    for expected in [
        entry("_WORK", 1, 0, DIR | LAST),
        entry("DATA", 2, 0, DIR | LAST),
        entry("SCRIPTS", 3, 0, DIR | LAST),
        entry("CONTENT", 5, 0, DIR),
        entry("_COMPILED", 7, 0, DIR | LAST),
        entry("CUTSCENE", 6, 0, DIR | LAST),
    ] {
        if rows.next() != Some(expected.as_slice()) {
            return Err(invalid());
        }
    }
    let mut offset = PAYLOAD;
    let mut file = |name, flags| {
        let row = rows.next().ok_or_else(invalid)?;
        let size = number(row, 68);
        if size == 0 || row != entry(name, offset as u32, size, flags) {
            return Err(invalid());
        }
        let end = offset.checked_add(size as usize).ok_or_else(invalid)?;
        let data = source.get(offset..end).ok_or_else(invalid)?;
        offset = end;
        Ok(data)
    };
    let files = [
        file("OU.BIN", LAST)?,
        file("GOTHIC.DAT", 0)?,
        file("MENU.DAT", LAST)?,
    ];
    if offset != source.len() {
        return Err(invalid());
    }
    Ok(files)
}

pub fn supports_mana(source: &[u8]) -> bool {
    let Ok([_, gothic, menu]) = parts(source) else {
        return false;
    };
    let has =
        |data: &[u8], name: &[u8]| data.split(|&v| v == b'\n').any(|line| line.ends_with(name));
    has(menu, b"MENUITEM_GAME_ALWAYSSHOWMANABAR_CHOICE")
        && has(menu, b"AlwaysShowManaBar")
        && has(gothic, b"SHOWMANABAR_APPLYSOMESETTINGS")
        && has(gothic, b"AlwaysShowManaBar")
}

// Advance a DOS timestamp by one two-second tick, including calendar rollover.
fn next_stamp(stamp: u32) -> Result<u32> {
    let (year, month, day) = (1980 + (stamp >> 25), stamp >> 21 & 15, stamp >> 16 & 31);
    let (hour, minute, tick) = (stamp >> 11 & 31, stamp >> 5 & 63, stamp & 31);
    let days = match month {
        2 if year % 4 == 0 && year != 2100 => 29,
        2 => 28,
        4 | 6 | 9 | 11 => 30,
        1..=12 => 31,
        _ => return Err(invalid()),
    };
    if !(1..=days).contains(&day) || hour > 23 || minute > 59 || tick > 29 {
        return Err(invalid());
    }
    Ok(if tick < 29 {
        stamp + 1
    } else if minute < 59 {
        (stamp & !31) + (1 << 5)
    } else if hour < 23 {
        (stamp & !2047) + (1 << 11)
    } else if day < days {
        (stamp & !65535) + (1 << 16)
    } else if month < 12 {
        ((stamp >> 21) + 1) << 21 | 1 << 16
    } else if year < 2107 {
        (year + 1 - 1980) << 25 | 1 << 21 | 1 << 16
    } else {
        return Err(invalid());
    })
}

pub fn build(source: &[u8], wide: bool) -> Result<(Vec<u8>, bool)> {
    let [ou, _, menu] = parts(source)?;
    let mut skipped = false;
    let mut changed = |old: &[u8], patched: Result<Vec<u8>>| match patched {
        Ok(data) if data == old => None,
        Ok(data) if !data.is_empty() => Some(data),
        _ => {
            skipped = true;
            None
        }
    };
    let dialogue = changed(ou, crate::official_text::patch(ou));
    let layout = changed(menu, crate::official_menu::patch(menu, wide));
    let count = u32::from(dialogue.is_some()) + u32::from(layout.is_some());
    if count == 0 {
        return Ok((vec![], skipped));
    }

    let entries = 3 + 3 * usize::from(dialogue.is_some()) + 2 * usize::from(layout.is_some());
    let payload = HEADER + entries * ENTRY;
    let size = dialogue
        .as_ref()
        .map_or(0, Vec::len)
        .checked_add(layout.as_ref().map_or(0, Vec::len))
        .ok_or_else(invalid)?;
    if size > u32::MAX as usize - payload {
        return Err(invalid());
    }
    let mut result = Vec::with_capacity(payload + size);
    result.extend_from_slice(b"Archolos RU local overrides");
    result.resize(256, 0x1a);
    result.extend_from_slice(&source[256..272]);
    for value in [
        entries as u32,
        count,
        next_stamp(number(source, 280))?,
        size as u32,
        HEADER as u32,
        ENTRY as u32,
    ] {
        result.extend_from_slice(&value.to_le_bytes());
    }
    result.extend_from_slice(&source[HEADER..HEADER + 3 * ENTRY]);
    if dialogue.is_some() {
        let (index, flags) = if layout.is_some() {
            (5, DIR)
        } else {
            (4, DIR | LAST)
        };
        result.extend_from_slice(&entry("CONTENT", index, 0, flags));
    }
    if layout.is_some() {
        result.extend_from_slice(&entry("_COMPILED", entries as u32 - 1, 0, DIR | LAST));
    }
    let mut offset = payload as u32;
    if let Some(data) = &dialogue {
        let child = ((result.len() - HEADER) / ENTRY + 1) as u32;
        result.extend_from_slice(&entry("CUTSCENE", child, 0, DIR | LAST));
        result.extend_from_slice(&entry("OU.BIN", offset, data.len() as u32, LAST));
        offset += data.len() as u32;
    }
    if let Some(data) = &layout {
        result.extend_from_slice(&entry("MENU.DAT", offset, data.len() as u32, LAST));
    }
    debug_assert_eq!(result.len(), payload);
    for data in [dialogue, layout].into_iter().flatten() {
        result.extend_from_slice(&data);
    }
    Ok((result, skipped))
}
