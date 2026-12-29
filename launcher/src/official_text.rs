use crate::font::{ensure, hash};
use std::io;

// Match the entire original subtitle, not just a word shared by several speakers.
// Each edit replaces a CP1251 byte sequence within that exact line.
const FIXES: [(&str, &str, &[u8], &[u8]); 3] = [
    (
        "DIA_MARVIN_ENDING_Judge_Roderich_15_02",
        "a009ccfbc5ebf87042167a505ea552911f78ee4d31eeac2617ad70d738712f96",
        b"\xfc,\xee\xed ",
        b"\xfc, \xee\xed ", // Missing space in "предатель,он".
    ),
    (
        "DIA_MARVIN_ENDING_Refugee_Maiwen_15_02",
        "2e4ef5fb623bb01df6b472a519521ad48318623cc07a2f790fcc529e96620c41",
        b"\xcce\xe9",
        b"\xcc\xe5\xe9", // Latin e in "Мейвен".
    ),
    (
        "DIA_Proximo_Q306Apply_15_01",
        "3250bc68cf0cf4a2a7dced5d6b671be24921dea540a69e875b880304aec240d0",
        b" c\xec\xee",
        b" \xf1\xec\xee", // Latin c in "смогу".
    ),
];

const BAD: &str = "Неизвестный формат официальных субтитров";
const HEADER: &[u8] =
    b"ZenGin Archive\nver 1\nzCArchiverBinSafe\nBIN_SAFE\nsaveGame 0\nEND\n\x02\0\0\0";
fn invalid() -> io::Error {
    io::Error::other(BAD)
}

pub fn patch(data: &[u8]) -> io::Result<Vec<u8>> {
    let pointer = HEADER.len() + 4;
    ensure(data.starts_with(HEADER) && data.len() >= pointer + 4, BAD)?;
    let table = u32::from_le_bytes(data[pointer..pointer + 4].try_into().unwrap()) as usize;
    let blocks = data.get(pointer + 4..table).ok_or_else(invalid)?;
    let mut edits = Vec::new();
    for (id, digest, old, new) in FIXES {
        let mut key = b"\x12\x01\0\0\0\x01".to_vec();
        key.extend_from_slice(&(id.len() as u16).to_le_bytes());
        key.extend_from_slice(id.as_bytes());
        let mut hits = blocks
            .windows(key.len())
            .enumerate()
            .filter(|(_, s)| *s == key);
        let Some((start, _)) = hits.next() else {
            continue;
        };
        if hits.next().is_some() {
            continue;
        }
        let block = &blocks[start + key.len()..];
        let marker = b"\x12\x05\0\0\0\x01";
        let Some(offset) = block[..block.len().min(160)]
            .windows(marker.len())
            .position(|s| s == marker)
        else {
            continue;
        };
        let field = offset + marker.len();
        let size = u16::from_le_bytes(
            block
                .get(field..field + 2)
                .ok_or_else(invalid)?
                .try_into()
                .unwrap(),
        ) as usize;
        let end = field + 2 + size;
        let text = block.get(field + 2..end).ok_or_else(invalid)?;
        let wave = format!("{}.WAV", id.to_ascii_uppercase());
        let mut sound = b"\x12\x06\0\0\0\x01".to_vec();
        sound.extend_from_slice(&(wave.len() as u16).to_le_bytes());
        sound.extend_from_slice(wave.as_bytes());
        if !block[end..].starts_with(&sound) || hash(text) != digest {
            continue;
        }
        let pos = text
            .windows(old.len())
            .position(|s| s == old)
            .ok_or_else(invalid)?;
        let at = table - block.len() + field;
        edits.push((at, size + new.len() - old.len(), pos, old.len(), new));
    }
    let mut result = data.to_vec();
    edits.sort_unstable_by_key(|e| e.0);
    for (at, size, pos, len, new) in edits.into_iter().rev() {
        result[at..at + 2].copy_from_slice(&(size as u16).to_le_bytes());
        let start = at + 2 + pos;
        result.splice(start..start + len, new.iter().copied());
    }
    let next = u32::try_from(table + result.len() - data.len()).map_err(|_| invalid())?;
    result[pointer..pointer + 4].copy_from_slice(&next.to_le_bytes());
    Ok(result)
}
