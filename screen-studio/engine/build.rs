//! Packs the fonts, so that they take half the room in the app.
use std::io::Write;

fn main() {
    let out = std::path::PathBuf::from(std::env::var("OUT_DIR").unwrap());
    println!("cargo:rerun-if-changed=fonts");
    for f in std::fs::read_dir("fonts").unwrap().flatten() {
        let p = f.path();
        if p.extension().is_some_and(|e| e == "ttf") {
            let mut z = flate2::write::ZlibEncoder::new(vec![], flate2::Compression::best());
            z.write_all(&std::fs::read(&p).unwrap()).unwrap();
            std::fs::write(out.join(p.with_extension("z").file_name().unwrap()), z.finish().unwrap()).unwrap();
        }
    }
}
