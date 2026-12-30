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
    let root = PathBuf::from(concat!(env!("CARGO_MANIFEST_DIR"), "/../app/src/main/assets"));
    let mut n = 0;
    for f in std::fs::read_dir(root.join("samples")).unwrap() {
        let f = f.unwrap();
        let name = f.file_name().into_string().unwrap();
        let d = Doc::parse(&std::fs::read_to_string(f.path().join("project.json")).unwrap()).unwrap();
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
