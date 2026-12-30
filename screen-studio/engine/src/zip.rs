//! Reads and writes the plain kind of zip file, piece by piece, so that a long clip never has to fit into memory.

use std::{
    fs::File,
    io::{Read, Seek, SeekFrom, Write},
    path::Path,
};

pub struct Entry {
    pub name: String,
    pub size: u64,
    packed: u64,
    method: u16,
    at: u64,
}

fn u16_at(b: &[u8], i: usize) -> u16 {
    b.get(i..i + 2).map_or(0, |v| u16::from_le_bytes(v.try_into().unwrap()))
}
fn u32_at(b: &[u8], i: usize) -> u32 {
    b.get(i..i + 4).map_or(0, |v| u32::from_le_bytes(v.try_into().unwrap()))
}
const BAD: &str = "broken zip";

/// What is in it, as its list at the end says.
pub fn list(f: &mut File) -> Result<Vec<Entry>, String> {
    let e = |_| BAD.to_string();
    let len = f.seek(SeekFrom::End(0)).map_err(e)?;
    let tail = len.min(66_000);
    f.seek(SeekFrom::Start(len - tail)).map_err(e)?;
    let mut b = vec![0; tail as usize];
    f.read_exact(&mut b).map_err(e)?;
    let end = b.windows(4).rposition(|w| w == b"PK\x05\x06").ok_or(BAD)?;
    let (count, size, at) = (u16_at(&b, end + 10) as usize, u32_at(&b, end + 12) as u64, u32_at(&b, end + 16) as u64);
    if at + size > len || size > 16 << 20 {
        return Err(BAD.into());
    }
    f.seek(SeekFrom::Start(at)).map_err(e)?;
    let mut d = vec![0; size as usize];
    f.read_exact(&mut d).map_err(e)?;
    let (mut out, mut i) = (Vec::with_capacity(count), 0);
    while out.len() < count && d.get(i..i + 4) == Some(b"PK\x01\x02") {
        let (n, x, c) = (u16_at(&d, i + 28) as usize, u16_at(&d, i + 30) as usize, u16_at(&d, i + 32) as usize);
        let name = String::from_utf8_lossy(d.get(i + 46..i + 46 + n).ok_or(BAD)?).into_owned();
        out.push(Entry { name, size: u32_at(&d, i + 24) as u64, packed: u32_at(&d, i + 20) as u64, method: u16_at(&d, i + 10), at: u32_at(&d, i + 42) as u64 });
        i += 46 + n + x + c;
    }
    Ok(out)
}

/// Unpacks one of them. `left`: how many bytes may still come out of this file.
pub fn unpack(f: &mut File, e: &Entry, to: &mut impl Write, left: &mut u64) -> Result<(), String> {
    let bad = |_| BAD.to_string();
    let mut h = [0; 30];
    f.seek(SeekFrom::Start(e.at)).map_err(bad)?;
    f.read_exact(&mut h).map_err(bad)?;
    if &h[..4] != b"PK\x03\x04" {
        return Err(BAD.into());
    }
    f.seek(SeekFrom::Current(u16_at(&h, 26) as i64 + u16_at(&h, 28) as i64)).map_err(bad)?;
    let part = f.take(e.packed);
    let mut from: Box<dyn Read + '_> = match e.method {
        0 => Box::new(part),
        8 => Box::new(flate2::read::DeflateDecoder::new(part)),
        _ => return Err(BAD.into()),
    };
    let mut b = vec![0; 1 << 16];
    loop {
        let n = from.read(&mut b).map_err(bad)?;
        if n == 0 {
            return Ok(());
        }
        *left = left.checked_sub(n as u64).ok_or("too big")?;
        to.write_all(&b[..n]).map_err(|e| e.to_string())?;
    }
}

/// Writes files into a new zip: name inside, file on disk.
pub fn write(to: &Path, files: &[(String, std::path::PathBuf)]) -> Result<(), String> {
    let e = |e: std::io::Error| e.to_string();
    let mut f = File::create(to).map_err(e)?;
    let mut dir: Vec<u8> = vec![];
    for (name, path) in files {
        let at = f.stream_position().map_err(e)?;
        // pictures, clips and models are packed already
        let pack = name.ends_with(".json") || name.ends_with(".svg") || name.ends_with(".glb");
        let head = |crc: u32, packed: u32, size: u32, f: &mut File| -> std::io::Result<()> {
            f.write_all(b"PK\x03\x04\x14\x00\x00\x08")?;
            f.write_all(&(if pack { 8u16 } else { 0 }).to_le_bytes())?;
            f.write_all(&[0, 0, 0x21, 0])?;
            for v in [crc, packed, size] {
                f.write_all(&v.to_le_bytes())?;
            }
            f.write_all(&(name.len() as u16).to_le_bytes())?;
            f.write_all(&[0, 0])
        };
        head(0, 0, 0, &mut f).map_err(e)?;
        f.write_all(name.as_bytes()).map_err(e)?;
        let start = f.stream_position().map_err(e)?;
        let mut from = File::open(path).map_err(e)?;
        let (mut crc, mut size, mut b) = (flate2::Crc::new(), 0u64, vec![0; 1 << 16]);
        let mut z = pack.then(|| flate2::write::DeflateEncoder::new(vec![], flate2::Compression::default()));
        loop {
            let n = from.read(&mut b).map_err(e)?;
            if n == 0 {
                break;
            }
            crc.update(&b[..n]);
            size += n as u64;
            match &mut z {
                Some(z) => {
                    z.write_all(&b[..n]).map_err(e)?;
                    f.write_all(&std::mem::take(z.get_mut())).map_err(e)?;
                }
                None => f.write_all(&b[..n]).map_err(e)?,
            }
        }
        if let Some(z) = z {
            f.write_all(&z.finish().map_err(e)?).map_err(e)?;
        }
        let end = f.stream_position().map_err(e)?;
        let packed = end - start;
        if end > u32::MAX as u64 || size > u32::MAX as u64 {
            return Err("too big".into());
        }
        f.seek(SeekFrom::Start(at)).map_err(e)?;
        head(crc.sum(), packed as u32, size as u32, &mut f).map_err(e)?;
        f.seek(SeekFrom::Start(end)).map_err(e)?;
        dir.extend(b"PK\x01\x02\x14\x00\x14\x00\x00\x08");
        dir.extend((if pack { 8u16 } else { 0 }).to_le_bytes());
        dir.extend([0, 0, 0x21, 0]);
        for v in [crc.sum(), packed as u32, size as u32] {
            dir.extend(v.to_le_bytes());
        }
        dir.extend((name.len() as u16).to_le_bytes());
        dir.extend([0; 12]);
        dir.extend((at as u32).to_le_bytes());
        dir.extend(name.as_bytes());
    }
    let at = f.stream_position().map_err(e)?;
    f.write_all(&dir).map_err(e)?;
    let n = (files.len() as u16).to_le_bytes();
    f.write_all(b"PK\x05\x06\0\0\0\0").map_err(e)?;
    f.write_all(&[n, n].concat()).map_err(e)?;
    f.write_all(&(dir.len() as u32).to_le_bytes()).map_err(e)?;
    f.write_all(&(at as u32).to_le_bytes()).map_err(e)?;
    f.write_all(&[0, 0]).map_err(e)
}

#[cfg(test)]
mod tests {
    use super::*;

    #[test]
    fn there_and_back() {
        let d = std::env::temp_dir().join(format!("salt-zip-{}", std::process::id()));
        std::fs::create_dir_all(&d).unwrap();
        let big: Vec<u8> = (0..300_000u32).map(|i| (i.wrapping_mul(i) >> 7) as u8).collect();
        std::fs::write(d.join("a"), b"hello hello hello hello").unwrap();
        std::fs::write(d.join("b"), &big).unwrap();
        let z = d.join("t.zip");
        write(&z, &[("project.json".into(), d.join("a")), ("assets/รูป.png".into(), d.join("b"))]).unwrap();
        // other programs can read it too
        if let Ok(o) = std::process::Command::new("python3").args(["-I", "-c", "import sys,zipfile; z=zipfile.ZipFile(sys.argv[1]); print(z.testzip(), z.namelist())"]).arg(&z).output() {
            assert_eq!(String::from_utf8_lossy(&o.stdout).trim(), "None ['project.json', 'assets/รูป.png']", "{}", String::from_utf8_lossy(&o.stderr));
        }
        let mut f = File::open(&z).unwrap();
        let l = list(&mut f).unwrap();
        assert_eq!(l.iter().map(|e| (e.name.as_str(), e.size)).collect::<Vec<_>>(), [("project.json", 23), ("assets/รูป.png", 300_000)]);
        let mut left = 1 << 20;
        let mut out = vec![];
        unpack(&mut f, &l[1], &mut out, &mut left).unwrap();
        assert!(out == big && left == (1 << 20) - 300_000);
        assert_eq!(unpack(&mut f, &l[1], &mut vec![], &mut 1000).unwrap_err(), "too big");
        std::fs::write(&z, b"PK not really").unwrap();
        assert!(list(&mut File::open(&z).unwrap()).is_err());
        let _ = std::fs::remove_dir_all(&d);
    }
}
