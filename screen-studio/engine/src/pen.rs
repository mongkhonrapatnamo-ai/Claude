//! Outlines point by point: an outline of a layer as points with handles, and back again.

use crate::{doc::Layer, raster};
use egui::{Pos2, Rect, Vec2, pos2, vec2};
use std::fmt::Write;
use tiny_skia::PathSegment as S;

/// One point of an outline: where it is, and the handles before and behind it as seen from there.
#[derive(Clone, Copy, PartialEq, Debug, Default)]
pub struct Node {
    pub p: Pos2,
    pub a: Vec2,
    pub b: Vec2,
}
#[derive(Clone, PartialEq, Debug, Default)]
pub struct Way {
    pub nodes: Vec<Node>,
    pub closed: bool,
}

/// The outline of a shape in its own units, from the left upper corner of its box.
pub fn read(l: &Layer) -> Vec<Way> {
    let mut all: Vec<Way> = vec![];
    let Some(p) = raster::shape_path(l) else { return all };
    let v = |q: tiny_skia::Point| pos2(q.x, q.y);
    let curve = |w: &mut Way, a: Pos2, b: Pos2, to: Pos2| {
        if let Some(n) = w.nodes.last_mut() {
            n.b = a - n.p;
        }
        w.nodes.push(Node { p: to, a: b - to, b: Vec2::ZERO });
    };
    for s in p.segments() {
        if let S::MoveTo(q) = s {
            all.push(Way { nodes: vec![Node { p: v(q), ..Default::default() }], closed: false });
            continue;
        }
        let Some(w) = all.last_mut() else { continue };
        let from = w.nodes.last().map_or(Pos2::ZERO, |n| n.p);
        match s {
            S::LineTo(q) => curve(w, from, v(q), v(q)),
            S::QuadTo(c, q) => {
                let (c, q) = (v(c), v(q));
                curve(w, from + (c - from) * (2.0 / 3.0), q + (c - q) * (2.0 / 3.0), q)
            }
            S::CubicTo(a, b, q) => curve(w, v(a), v(b), v(q)),
            S::Close => {
                w.closed = true;
                // the way back to the first point is often written down as well
                if let [first, .., last] = w.nodes.as_mut_slice()
                    && first.p.distance(last.p) < 0.01
                {
                    first.a = last.a;
                    w.nodes.pop();
                }
            }
            S::MoveTo(_) => {}
        }
    }
    all
}

/// The parts of the way between two points, the one that closes it too.
fn legs(w: &Way) -> impl Iterator<Item = (Node, Node)> + '_ {
    let n = w.nodes.len();
    (0..if w.closed { n } else { n.saturating_sub(1) }).map(move |i| (w.nodes[i], w.nodes[(i + 1) % n]))
}
fn on(a: &Node, b: &Node, t: f32) -> Pos2 {
    let r = 1.0 - t;
    let (p, q, s, e) = (a.p.to_vec2(), (a.p + a.b).to_vec2(), (b.p + b.a).to_vec2(), b.p.to_vec2());
    (p * r * r * r + q * 3.0 * r * r * t + s * 3.0 * r * t * t + e * t * t * t).to_pos2()
}
/// Points along the way, for drawing it as a thin line.
pub fn line(w: &Way) -> Vec<Pos2> {
    let mut v: Vec<Pos2> = w.nodes.first().map(|n| n.p).into_iter().collect();
    for (a, b) in legs(w) {
        if a.b == Vec2::ZERO && b.a == Vec2::ZERO {
            v.push(b.p);
        } else {
            v.extend((1..=16).map(|i| on(&a, &b, i as f32 / 16.0)));
        }
    }
    v
}

fn bounds(all: &[Way]) -> Rect {
    let mut r = Rect::NOTHING;
    all.iter().flat_map(line).for_each(|p| r.extend_with(p));
    if r.is_finite() { r } else { Rect::from_min_size(Pos2::ZERO, vec2(1.0, 1.0)) }
}

/// The layer gets this outline. Its box closes around it; nothing else moves on the page. Gives where the new box begins in the old one.
pub fn write(l: &mut Layer, all: &[Way]) -> Vec2 {
    let mut r = bounds(all);
    // a straight line has no height: its box gets one
    for (n, e) in [(0, vec2(0.5, 0.0)), (1, vec2(0.0, 0.5))] {
        if r.size()[n] < 1.0 {
            r = r.expand2(e);
        }
    }
    let part = |p: Pos2| ((p.x - r.min.x) / r.width(), (p.y - r.min.y) / r.height());
    let mut d = String::new();
    for w in all {
        let Some(f) = w.nodes.first() else { continue };
        let (x, y) = part(f.p);
        let _ = write!(d, "M{x:.5} {y:.5}");
        for (a, b) in legs(w) {
            let (x, y) = part(b.p);
            if a.b == Vec2::ZERO && b.a == Vec2::ZERO {
                let _ = write!(d, "L{x:.5} {y:.5}");
            } else {
                let ((p, q), (s, t)) = (part(a.p + a.b), part(b.p + b.a));
                let _ = write!(d, "C{p:.5} {q:.5} {s:.5} {t:.5} {x:.5} {y:.5}");
            }
        }
        if w.closed {
            d.push('Z');
        }
    }
    let (w, h) = (l.w, l.h);
    let new = l.piece(l.clone(), [r.min.x / w, r.min.y / h, r.max.x / w, r.max.y / h]);
    // keys of the colours and so on stay as they are, and what it shows is not counted twice
    let (o, keys) = (l.o, std::mem::take(&mut l.keys));
    *l = Layer { shape: "path".into(), d, o, keys, w: r.width(), h: r.height(), ..new };
    r.min.to_vec2()
}

/// Where the way comes nearest to `p`: which outline, behind which point, how far, and at what distance.
pub fn near(all: &[Way], p: Pos2) -> Option<(usize, usize, f32, f32)> {
    let mut best: Option<(usize, usize, f32, f32)> = None;
    for (n, w) in all.iter().enumerate() {
        for (i, (a, b)) in legs(w).enumerate() {
            for k in 1..32 {
                let t = k as f32 / 32.0;
                let d = on(&a, &b, t).distance(p);
                if best.is_none_or(|b| d < b.3) {
                    best = Some((n, i, t, d));
                }
            }
        }
    }
    best
}
/// One more point on the way; its form stays.
pub fn split(w: &mut Way, i: usize, t: f32) {
    let n = w.nodes.len();
    let (a, b) = (w.nodes[i], w.nodes[(i + 1) % n]);
    let mix = |a: Pos2, b: Pos2| a + (b - a) * t;
    let straight = a.b == Vec2::ZERO && b.a == Vec2::ZERO;
    let (p1, p2) = (a.p + a.b, b.p + b.a);
    let (q1, q2, q3) = (mix(a.p, p1), mix(p1, p2), mix(p2, b.p));
    let (r1, r2) = (mix(q1, q2), mix(q2, q3));
    let m = if straight { mix(a.p, b.p) } else { mix(r1, r2) };
    if !straight {
        w.nodes[i].b = q1 - a.p;
        w.nodes[(i + 1) % n].a = q3 - b.p;
    }
    w.nodes.insert(i + 1, if straight { Node { p: m, ..Default::default() } } else { Node { p: m, a: r1 - m, b: r2 - m } });
}
/// Rounds a corner, or makes a corner of a round place.
pub fn turn_round(w: &mut Way, i: usize) {
    let n = w.nodes.len();
    let q = w.nodes[i];
    if q.a != Vec2::ZERO || q.b != Vec2::ZERO {
        (w.nodes[i].a, w.nodes[i].b) = (Vec2::ZERO, Vec2::ZERO);
        return;
    }
    let before = (i > 0 || w.closed).then(|| w.nodes[(i + n - 1) % n].p);
    let behind = (i + 1 < n || w.closed).then(|| w.nodes[(i + 1) % n].p);
    let way = (behind.unwrap_or(q.p) - before.unwrap_or(q.p)).normalized();
    w.nodes[i].a = way * -(before.map_or(0.0, |p| p.distance(q.p)) / 3.0);
    w.nodes[i].b = way * (behind.map_or(0.0, |p| p.distance(q.p)) / 3.0);
}

#[cfg(test)]
mod tests {
    use super::*;

    fn shape(kind: &str) -> Layer {
        Layer { shape: kind.into(), fill: crate::doc::Ink::rgb(0), ..Layer::new(1, "shape", "", 100.0, 80.0, 60.0, 40.0) }
    }
    fn same(a: &Layer, b: &Layer) {
        let (a, b) = (raster::layer(a, "", 2.0, &[], &Default::default()).unwrap(), raster::layer(b, "", 2.0, &[], &Default::default()).unwrap());
        assert_eq!((a.0.w, a.0.h, a.1), (b.0.w, b.0.h, b.1));
        let d: u64 = a.0.px.iter().zip(&b.0.px).map(|(a, b)| a.abs_diff(*b) as u64).sum();
        assert!(d / (a.0.px.len() as u64) < 2, "{d}");
    }

    #[test]
    fn there_and_back() {
        for k in ["rect", "oval", "star", "heart", "moon", "cloud", "tri"] {
            let mut l = shape(k);
            let old = l.clone();
            l.round = if k == "rect" { 8.0 } else { 0.0 };
            let old = Layer { round: l.round, ..old };
            let w = read(&l);
            assert!(w.len() == 1 && w[0].closed && w[0].nodes.len() > 2, "{k} {w:?}");
            write(&mut l, &w);
            // a star does not fill its box: then the box becomes smaller
            if (l.w, l.h) == (60.0, 40.0) {
                same(&old, &l);
            }
            let (a, b) = (read(&l), w);
            let (p, q) = (l.place(0), old.place(0));
            for (m, n) in a[0].nodes.iter().zip(&b[0].nodes) {
                let on = |l: &Layer, p: &crate::doc::Place, v: Pos2| pos2(p.x + v.x - p.ax * l.w, p.y + v.y - p.ay * l.h);
                assert!(on(&l, &p, m.p).distance(on(&old, &q, n.p)) < 0.02, "{k}");
            }
        }
    }

    #[test]
    fn points_come_and_go() {
        let mut l = shape("oval");
        l.keys.insert("o".into(), vec![crate::doc::Key(0, 0.5, Default::default())]);
        let mut w = read(&l);
        let many = w[0].nodes.len();
        let (n, i, t, far) = near(&w, pos2(51.0, 34.5)).unwrap();
        assert!(far < 1.2, "{far}");
        split(&mut w[n], i, t);
        assert_eq!(w[0].nodes.len(), many + 1);
        let mut one = l.clone();
        write(&mut one, &w);
        same(&Layer { keys: Default::default(), ..l.clone() }, &Layer { keys: Default::default(), ..one.clone() });
        assert_eq!(one.keys, l.keys);
        turn_round(&mut w[0], i + 1);
        assert_eq!(w[0].nodes[i + 1].a, Vec2::ZERO);
        turn_round(&mut w[0], i + 1);
        assert!(w[0].nodes[i + 1].a.length() > 2.0);
        // two points make a line, and a line has a box
        let mut l = shape("path");
        write(&mut l, &[Way { nodes: vec![Node { p: pos2(10.0, 20.0), ..Default::default() }, Node { p: pos2(50.0, 20.0), ..Default::default() }], closed: false }]);
        assert_eq!((l.w, l.h, l.d.as_str()), (40.0, 1.0, "M0.00000 0.50000L1.00000 0.50000"));
        assert_eq!((l.place(0).x, l.place(0).y), (100.0, 80.0));
    }
}
