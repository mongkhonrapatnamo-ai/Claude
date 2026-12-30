//! Draws the shark, the flat scene and Thai letters here, without a phone. Pictures go to $SALT_OUT.
use salt::{doc::*, gpu::Gpu, live::Facts, page};
use std::path::PathBuf;

fn save(p: &salt::raster::Pic, name: &str) {
    if let Ok(d) = std::env::var("SALT_OUT") {
        image::RgbaImage::from_raw(p.w, p.h, p.px.clone()).unwrap().save(PathBuf::from(d).join(name)).unwrap();
    }
}
fn gpu() -> Gpu {
    let g = Gpu::open(Gpu::instance(std::env::var("SALT_GL").is_ok()), None).expect("graphics");
    println!("{}", g.name());
    g
}
fn dir() -> PathBuf {
    let d = std::env::temp_dir().join("salt-look");
    std::fs::create_dir_all(d.join("assets")).unwrap();
    for m in ["models/shark.glb", "../shell/src/main/assets/models/ribbon.glb"] {
        std::fs::copy(format!("{}/{m}", env!("CARGO_MANIFEST_DIR")), d.join("assets").join(m.rsplit('/').next().unwrap())).unwrap();
    }
    d
}

#[test]
fn draws_the_models() {
    let (g, dir) = (gpu(), dir());
    let mut d = Doc::new("3D", "paper", 1080.0, 1080.0);
    d.bg = vec![Ink::rgb(0xeef1f4)];
    let mut l = Layer::new(1, "model", "Shark", 540.0, 540.0, 1080.0, 1080.0);
    l.model = Some(Model { src: "shark.glb".into(), ..Default::default() });
    d.layers.push(l);
    let p = page::picture(&g, &dir, &d, 900, 900, 400, &Facts::still()).unwrap();
    save(&p, "shark.png");
    let mid = p.px[(450 * 900 + 450) * 4..][..4].to_vec();
    assert!(mid[2] > mid[0] + 30, "the middle should be shark blue, got {mid:?}");
    assert_eq!(&p.px[..4], &[238, 241, 244, 255]);
    let m = d.layers[0].model.as_mut().unwrap();
    m.yaw = 40.0;
    m.mats.insert("Skin".into(), Paint { c: Some(Ink::rgb(0xff7657)), m: Some(0.0), r: Some(0.3), ..Default::default() });
    m.parts.insert("Tail fin".into(), Part { on: false, ..Default::default() });
    save(&page::picture(&g, &dir, &d, 900, 900, 1100, &Facts::still()).unwrap(), "shark2.png");
    d.layers[0].model = Some(Model { src: "ribbon.glb".into(), yaw: -25.0, pitch: 30.0, ..Default::default() });
    save(&page::picture(&g, &dir, &d, 900, 900, 700, &Facts::still()).unwrap(), "ribbon.png");
}

#[test]
fn draws_flat_layers() {
    let (g, dir) = (gpu(), dir());
    let mut d = Doc::new("flat", "paper", 1080.0, 1080.0);
    d.bg = vec![Ink::rgb(0x3fa9dc), Ink::rgb(0xcfeefb)];
    let mut s = Layer::new(1, "shape", "Sun", 800.0, 260.0, 260.0, 260.0);
    s.shape = "oval".into();
    s.fill = Ink::rgb(0xff7657);
    s.line = Ink::rgb(0xffffff);
    s.lw = 14.0;
    d.layers.push(s);
    let mut s = Layer::new(2, "shape", "Card", 540.0, 560.0, 700.0, 260.0);
    s.shape = "rect".into();
    s.round = 60.0;
    s.fill = Ink(255, 255, 255, 230);
    s.r = -6.0;
    d.layers.push(s);
    let mut t = Layer::new(3, "text", "Thai", 540.0, 560.0, 0.0, 0.0);
    t.text = "ปิ่นน้ำที่นี่ ผู้ใหญ่กู้\nHello 17:36 ฟ้าใสๆ".into();
    t.size = 84.0;
    t.weight = 700;
    t.fill = Ink::rgb(0x10151c);
    t.r = -6.0;
    (t.w, t.h) = salt::raster::text_size(&t, &t.text);
    d.layers.push(t);
    let mut s = Layer::new(4, "shape", "Star", 200.0, 240.0, 240.0, 240.0);
    s.shape = "star".into();
    s.fill = Ink::rgb(0xffd24a);
    s.set("r", 1000, 180.0, true);
    d.layers.push(s);
    let mut b = Layer::new(5, "draw", "Lines", 540.0, 540.0, 1080.0, 1080.0);
    b.strokes.push(Stroke {
        c: Ink::rgb(0x0068b0),
        w: 40.0,
        e: false,
        p: (0..60)
            .flat_map(|i| {
                let x = 100.0 + i as f32 * 15.0;
                [x, 880.0 + (x / 60.0).sin() * 60.0]
            })
            .collect(),
        ..Default::default()
    });
    b.strokes.push(Stroke { c: Ink::rgb(0), w: 30.0, e: true, p: vec![500.0, 780.0, 560.0, 980.0], ..Default::default() });
    d.layers.push(b);
    let p = page::picture(&g, &dir, &d, 1080, 1080, 500, &Facts::still()).unwrap();
    save(&p, "flat.png");
    let at = |x: usize, y: usize| p.px[(y * 1080 + x) * 4..][..3].to_vec();
    assert_eq!(at(800, 260), [255, 118, 87]);
    assert_eq!(at(5, 1075)[2] > 240, true);
    assert_eq!(at(200, 240), [255, 210, 74]);
}

#[test]
fn draws_the_samples() {
    let g = gpu();
    let root = PathBuf::from(env!("CARGO_MANIFEST_DIR"));
    let mut n = 0;
    for f in std::fs::read_dir(root.join("samples")).unwrap() {
        let f = f.unwrap().path();
        let name = f.file_stem().unwrap().to_str().unwrap().to_string();
        let d = Doc::parse(&std::fs::read_to_string(&f).unwrap()).unwrap();
        let dir = std::env::temp_dir().join("salt-look").join(&name);
        std::fs::create_dir_all(dir.join("assets")).unwrap();
        std::fs::copy(root.join("models/shark.glb"), dir.join("assets/shark.glb")).unwrap();
        let k = (720.0 / d.h).min(500.0 / d.w);
        let p = page::picture(&g, &dir, &d, (d.w * k) as u32, (d.h * k) as u32, 1600, &Facts::still()).unwrap();
        assert!(p.px.iter().skip(3).step_by(4).any(|a| *a > 0), "{name} is empty");
        save(&p, &format!("s-{name}.png"));
        n += 1;
    }
    assert!(n >= 8);
}

/// Every ready-made widget in every size, side by side on a wallpaper: ready-<look>.png
#[test]
fn draws_the_ready_widgets() {
    use salt::{ready, raster::Pic};
    let (g, dir) = (gpu(), dir());
    let only: Option<usize> = std::env::var("LOOK").ok().and_then(|v| v.parse().ok());
    let thai = std::env::var("THAI").is_ok();
    for (n, s) in ready::STYLES.iter().enumerate().filter(|(n, _)| only.is_none_or(|o| o == *n)) {
        let look = ready::Look { style: n, thai, ..Default::default() };
        // rows of the same height, as many as fit beside each other
        let (wide, k, gap) = (2060u32, 0.4f32, 20u32);
        let mut all: Vec<(u32, u32, Pic)> = vec![];
        let (mut x, mut y, mut row) = (gap, gap, 0);
        let mut jobs: Vec<(&ready::Ready, &str)> = ready::ALL.iter().flat_map(|r| r.sizes.iter().map(move |s| (r, *s))).collect();
        jobs.sort_by_key(|j| ["bar", "half", "wide", "small", "icon", "big", "tall"].iter().position(|q| *q == j.1));
        for (r, size) in jobs {
            let d = r.make(size, &look, &Default::default());
            let (w, h) = ((d.w * k) as u32, (d.h * k) as u32);
            if x + w + gap > wide {
                (x, y, row) = (gap, y + row + gap, 0);
            }
            let p = page::picture(&g, &dir, &d, w, h, 900, &Facts { thai, ..Facts::still() }).unwrap();
            assert!(p.px.iter().skip(3).step_by(4).any(|a| *a > 60), "{} {size} is empty", r.key);
            all.push((x, y, p));
            x += w + gap;
            row = row.max(h);
        }
        let mut sheet = Pic::new(wide, y + row + gap);
        for (i, q) in sheet.px.chunks_exact_mut(4).enumerate() {
            let f = (i as u32 / wide) as f32 / (y + row) as f32;
            q.copy_from_slice(&[(120.0 + 60.0 * f) as u8, (165.0 + 30.0 * f) as u8, (200.0 + 10.0 * f) as u8, 255]);
        }
        for (x, y, p) in all {
            for j in 0..p.h {
                for i in 0..p.w {
                    let a = &p.px[((j * p.w + i) * 4) as usize..][..4];
                    let b = &mut sheet.px[(((y + j) * wide + x + i) * 4) as usize..][..4];
                    for c in 0..3 {
                        b[c] = (a[c] as u32 + b[c] as u32 * (255 - a[3] as u32) / 255).min(255) as u8;
                    }
                }
            }
        }
        save(&sheet, &format!("ready-{}{}.png", s.key, if thai { "-th" } else { "" }));
    }
}
