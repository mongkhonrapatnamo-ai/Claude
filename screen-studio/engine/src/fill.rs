//! The bucket: finds what hangs together in one colour around a point, and turns it into outlines.

use crate::raster::Pic;

/// The dots around (x, y) that hang together and have nearly its colour. `near`: 0 only the very same, 1 anything.
pub fn area(p: &Pic, x: u32, y: u32, near: f32) -> Vec<bool> {
    let (w, h) = (p.w as usize, p.h as usize);
    let mut m = vec![false; w * h];
    if x >= p.w || y >= p.h {
        return m;
    }
    let dots = p.px.as_chunks::<4>().0;
    let c = dots[y as usize * w + x as usize];
    let far = (near.clamp(0.0, 1.0) * 255.0) as i32;
    let like = |i: usize| dots[i].iter().zip(&c).all(|(a, b)| (*a as i32 - *b as i32).abs() <= far);
    let mut next = vec![(x as usize, y as usize)];
    while let Some((x, y)) = next.pop() {
        let row = y * w;
        if m[row + x] || !like(row + x) {
            continue;
        }
        let (mut a, mut b) = (x, x);
        while a > 0 && !m[row + a - 1] && like(row + a - 1) {
            a -= 1;
        }
        while b + 1 < w && !m[row + b + 1] && like(row + b + 1) {
            b += 1;
        }
        m[row + a..=row + b].fill(true);
        for y in [y.wrapping_sub(1), y + 1].into_iter().filter(|y| *y < h) {
            let mut run = false;
            for i in a..=b {
                let ok = !m[y * w + i] && like(y * w + i);
                if ok && !run {
                    next.push((i, y));
                }
                run = ok;
            }
        }
    }
    m
}

/// `n` dots further on all sides, so that it reaches under the soft edge of the lines around it.
pub fn wider(m: &mut [bool], w: usize, n: usize) {
    let h = m.len() / w.max(1);
    let mut line = vec![false; w.max(h)];
    let mut spread = |m: &mut [bool], start: usize, step: usize, len: usize| {
        let mut left = 0;
        let l = &mut line[..len];
        for (i, l) in l.iter_mut().enumerate() {
            left = if m[start + i * step] { n + 1 } else { left - (left > 0) as usize };
            *l = left > 0;
        }
        left = 0;
        for i in (0..len).rev() {
            left = if m[start + i * step] { n + 1 } else { left - (left > 0) as usize };
            l[i] |= left > 0;
        }
        l.iter().enumerate().for_each(|(i, v)| m[start + i * step] = *v);
    };
    (0..h).for_each(|y| spread(m, y * w, 1, w));
    (0..w).for_each(|x| spread(m, x, w, h));
}

/// The outlines around everything that is set, holes included, each as x, y, x, y … in dots. Specks and pinholes are left out.
pub fn rings(m: &[bool], w: usize, fine: f32) -> Vec<Vec<[f32; 2]>> {
    let h = m.len() / w.max(1);
    let set = |x: i32, y: i32| x >= 0 && y >= 0 && (x as usize) < w && (y as usize) < h && m[y as usize * w + x as usize];
    let mut seen = vec![false; m.len()];
    let mut out = vec![];
    for y in 0..h {
        for x in 0..w {
            if !m[y * w + x] || seen[y * w + x] || set(x as i32, y as i32 - 1) {
                continue;
            }
            // along the border with the inside on the right hand
            let start = (x as i32, y as i32);
            let (mut c, mut d) = (start, (1, 0));
            let mut ring: Vec<[f32; 2]> = vec![];
            loop {
                if d == (1, 0) {
                    seen[c.1 as usize * w + c.0 as usize] = true;
                }
                ring.push([c.0 as f32 + d.0 as f32 / 2.0, c.1 as f32 + d.1 as f32 / 2.0]);
                c = (c.0 + d.0, c.1 + d.1);
                // the two cells in front of this corner
                let (right, left) = match d {
                    (1, 0) => ((c.0, c.1), (c.0, c.1 - 1)),
                    (0, 1) => ((c.0 - 1, c.1), (c.0, c.1)),
                    (-1, 0) => ((c.0 - 1, c.1 - 1), (c.0 - 1, c.1)),
                    _ => ((c.0, c.1 - 1), (c.0 - 1, c.1 - 1)),
                };
                if !set(right.0, right.1) {
                    d = (-d.1, d.0);
                } else if set(left.0, left.1) {
                    d = (d.1, -d.0);
                }
                if c == start && d == (1, 0) {
                    break;
                }
            }
            if size(&ring).abs() >= 6.0 {
                out.push(simple(&ring, fine));
            }
        }
    }
    out.retain(|r| r.len() > 2);
    out
}
fn size(r: &[[f32; 2]]) -> f32 {
    r.iter().zip(r.iter().cycle().skip(1)).map(|(a, b)| a[0] * b[1] - b[0] * a[1]).sum::<f32>() / 2.0
}

/// Fewer points, never further than `fine` from the old line.
fn simple(r: &[[f32; 2]], fine: f32) -> Vec<[f32; 2]> {
    let far = |a: [f32; 2], b: [f32; 2]| (a[0] - b[0]).hypot(a[1] - b[1]);
    let half = (0..r.len()).max_by(|a, b| far(r[0], r[*a]).total_cmp(&far(r[0], r[*b]))).unwrap_or(0);
    let mut keep = vec![false; r.len() + 1];
    (keep[0], keep[half]) = (true, true);
    let at = |i: usize| r[i % r.len()];
    let mut todo = vec![(0, half), (half, r.len())];
    while let Some((a, b)) = todo.pop() {
        if b < a + 2 {
            continue;
        }
        let (p, q) = (at(a), at(b));
        let d = [q[0] - p[0], q[1] - p[1]];
        let long = d[0].hypot(d[1]);
        let off = |i: usize| {
            let v = [at(i)[0] - p[0], at(i)[1] - p[1]];
            if long < 1e-3 { v[0].hypot(v[1]) } else { (v[0] * d[1] - v[1] * d[0]).abs() / long }
        };
        let (i, o) = (a + 1..b).map(|i| (i, off(i))).max_by(|a, b| a.1.total_cmp(&b.1)).unwrap();
        if o > fine {
            keep[i] = true;
            todo.extend([(a, i), (i, b)]);
        }
    }
    r.iter().zip(&keep).filter(|k| *k.1).map(|k| *k.0).collect()
}

#[cfg(test)]
mod tests {
    use super::*;

    fn pic(rows: &[&str]) -> Pic {
        let mut p = Pic::new(rows[0].len() as u32, rows.len() as u32);
        for (i, c) in rows.iter().flat_map(|r| r.bytes()).enumerate() {
            if c == b'#' {
                p.px[i * 4..i * 4 + 4].copy_from_slice(&[10, 10, 10, 255]);
            }
        }
        p
    }

    #[test]
    fn fills_what_is_closed() {
        let p = pic(&["...........", ".#########.", ".#.......#.", ".#.####..#.", ".#.####..#.", ".#.......#.", ".#########.", "..........."]);
        let many = |m: &[bool]| m.iter().filter(|v| **v).count();
        let mut m = area(&p, 2, 2, 0.1);
        assert_eq!(many(&m), 28 - 8);
        let r = rings(&m, 11, 0.4);
        // the room, and the block that stands in it; corners are cut by half a dot
        assert_eq!(r.len(), 2);
        assert!((size(&r[0]) - 27.5).abs() < 0.6 && (size(&r[1]) + 7.5).abs() < 0.6, "{} {}", size(&r[0]), size(&r[1]));
        wider(&mut m, 11, 1);
        assert_eq!(many(&m), 9 * 6);
        assert_eq!(rings(&m, 11, 0.4).len(), 1, "the block is gone under it");
        // outside, and anything at all
        assert_eq!(many(&area(&p, 0, 0, 0.1)), 88 - 54);
        assert_eq!(many(&area(&p, 0, 0, 1.0)), 88);
        assert!(area(&p, 99, 0, 1.0).iter().all(|v| !v));
    }

    #[test]
    fn a_disc_stays_round() {
        let n = 200usize;
        let m: Vec<bool> = (0..n * n).map(|i| ((i % n) as f32 - 99.5).hypot((i / n) as f32 - 99.5) < 80.0).collect();
        let r = rings(&m, n, 0.7);
        assert_eq!(r.len(), 1);
        assert!(r[0].len() < 70, "{}", r[0].len());
        assert!((size(&r[0]) / (std::f32::consts::PI * 6400.0) - 1.0).abs() < 0.02);
        assert!(r[0].iter().all(|p| ((p[0] - 100.0).hypot(p[1] - 100.0) - 80.0).abs() < 1.2));
    }
}
