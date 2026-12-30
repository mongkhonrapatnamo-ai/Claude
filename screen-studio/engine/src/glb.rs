//! A 3D file that can be changed: its JSON and its bytes, written again as one `.glb` that Blender and everything else can open.

use crate::model::{self, Piece};
use serde_json::{Map, Value, json};
use std::collections::BTreeSet;

#[derive(Clone)]
pub struct Glb {
    pub json: Value,
    pub bin: Vec<u8>,
}

/// The lists of the format whose entries are named by their number in other places.
#[derive(Clone, Copy, PartialEq, Debug)]
enum Kind {
    View,
    Accessor,
    Image,
    Sampler,
    Texture,
    Material,
    Mesh,
    Skin,
    Camera,
    Light,
    Node,
}
use Kind::*;
const ALL: [(Kind, &str); 11] = [
    (View, "bufferViews"),
    (Accessor, "accessors"),
    (Image, "images"),
    (Sampler, "samplers"),
    (Texture, "textures"),
    (Material, "materials"),
    (Mesh, "meshes"),
    (Skin, "skins"),
    (Camera, "cameras"),
    (Light, "lights"),
    (Node, "nodes"),
];
const LIGHTS: &str = "KHR_lights_punctual";

const POINTS: u32 = 34962;
const CORNERS: u32 = 34963;

fn items(v: Option<&mut Value>) -> impl Iterator<Item = &mut Value> {
    v.and_then(|v| v.as_array_mut()).into_iter().flatten()
}
fn values(v: Option<&mut Value>) -> impl Iterator<Item = &mut Value> {
    v.and_then(|v| v.as_object_mut()).into_iter().flat_map(|m| m.values_mut())
}
/// Hands every number that names an entry of this kind to `f`.
fn refs(j: &mut Value, kind: Kind, f: &mut dyn FnMut(&mut Value)) {
    let mut at = |v: Option<&mut Value>| {
        if let Some(v) = v.filter(|v| v.is_u64()) {
            f(v)
        }
    };
    match kind {
        View => {
            for a in items(j.get_mut("accessors")) {
                at(a.get_mut("bufferView"));
                for s in ["indices", "values"] {
                    at(a.get_mut("sparse").and_then(|v| v.get_mut(s)).and_then(|v| v.get_mut("bufferView")));
                }
            }
            items(j.get_mut("images")).for_each(|i| at(i.get_mut("bufferView")));
        }
        Accessor => {
            for p in items(j.get_mut("meshes")).flat_map(|m| items(m.get_mut("primitives"))) {
                values(p.get_mut("attributes")).for_each(|v| at(Some(v)));
                at(p.get_mut("indices"));
                items(p.get_mut("targets")).for_each(|t| values(Some(t)).for_each(|v| at(Some(v))));
            }
            items(j.get_mut("skins")).for_each(|s| at(s.get_mut("inverseBindMatrices")));
            for s in items(j.get_mut("animations")).flat_map(|a| items(a.get_mut("samplers"))) {
                at(s.get_mut("input"));
                at(s.get_mut("output"));
            }
            for n in items(j.get_mut("nodes")) {
                values(n.get_mut("extensions").and_then(|e| e.get_mut("EXT_mesh_gpu_instancing")).and_then(|e| e.get_mut("attributes"))).for_each(|v| at(Some(v)));
            }
        }
        Image => {
            for t in items(j.get_mut("textures")) {
                at(t.get_mut("source"));
                values(t.get_mut("extensions")).for_each(|e| at(e.get_mut("source")));
            }
        }
        Sampler => items(j.get_mut("textures")).for_each(|t| at(t.get_mut("sampler"))),
        Texture => {
            // baseColorTexture, normalTexture, and those of every extension
            fn walk(v: &mut Value, at: &mut dyn FnMut(Option<&mut Value>)) {
                for (k, v) in v.as_object_mut().into_iter().flatten() {
                    if k.ends_with("Texture") {
                        at(v.get_mut("index"));
                    } else {
                        walk(v, at);
                    }
                }
            }
            items(j.get_mut("materials")).for_each(|m| walk(m, &mut at));
        }
        Material => {
            for p in items(j.get_mut("meshes")).flat_map(|m| items(m.get_mut("primitives"))) {
                at(p.get_mut("material"));
                items(p.get_mut("extensions").and_then(|e| e.get_mut("KHR_materials_variants")).and_then(|e| e.get_mut("mappings"))).for_each(|m| at(m.get_mut("material")));
            }
        }
        Mesh => items(j.get_mut("nodes")).for_each(|n| at(n.get_mut("mesh"))),
        Skin => items(j.get_mut("nodes")).for_each(|n| at(n.get_mut("skin"))),
        Camera => items(j.get_mut("nodes")).for_each(|n| at(n.get_mut("camera"))),
        Light => items(j.get_mut("nodes")).for_each(|n| at(n.get_mut("extensions").and_then(|e| e.get_mut(LIGHTS)).and_then(|e| e.get_mut("light")))),
        Node => {
            items(j.get_mut("scenes")).flat_map(|s| items(s.get_mut("nodes"))).for_each(|v| at(Some(v)));
            items(j.get_mut("nodes")).flat_map(|n| items(n.get_mut("children"))).for_each(|v| at(Some(v)));
            for s in items(j.get_mut("skins")) {
                at(s.get_mut("skeleton"));
                items(s.get_mut("joints")).for_each(|v| at(Some(v)));
            }
            for c in items(j.get_mut("animations")).flat_map(|a| items(a.get_mut("channels"))) {
                at(c.get_mut("target").and_then(|t| t.get_mut("node")));
            }
        }
    }
}
/// A list of the file; it is made when it is not there yet.
fn list(j: &mut Value, kind: Kind) -> &mut Vec<Value> {
    let name = ALL.iter().find(|a| a.0 == kind).unwrap().1;
    let at = if kind == Light { &mut j["extensions"][LIGHTS] } else { j };
    let v = &mut at[name];
    if !v.is_array() {
        *v = json!([]);
    }
    v.as_array_mut().unwrap()
}
fn count(j: &Value, kind: Kind) -> usize {
    let name = ALL.iter().find(|a| a.0 == kind).unwrap().1;
    let at = if kind == Light { j.get("extensions").and_then(|e| e.get(LIGHTS)) } else { Some(j) };
    at.and_then(|v| v.get(name)).and_then(|v| v.as_array()).map_or(0, |v| v.len())
}

impl Default for Glb {
    fn default() -> Self {
        Glb { json: json!({"asset": {"version": "2.0", "generator": "Saltpaper"}, "scene": 0, "scenes": [{"nodes": []}]}), bin: vec![] }
    }
}

impl Glb {
    pub fn read(bytes: &[u8]) -> Result<Glb, String> {
        let word = |i: usize| bytes.get(i..i + 4).map_or(0, |b| u32::from_le_bytes(b.try_into().unwrap()) as usize);
        let bad = || "The file is cut off.".to_string();
        let (text, mut own) = if bytes.starts_with(b"glTF") {
            let n = word(12);
            let t = bytes.get(20..20 + n).ok_or_else(bad)?;
            let b = 20 + n;
            (t, (word(b + 4) == 0x004e4942).then(|| bytes.get(b + 8..b + 8 + word(b))).flatten())
        } else {
            (bytes, None)
        };
        let mut json: Value = serde_json::from_slice(text).map_err(|e| e.to_string())?;
        // every buffer goes into the one at the end of the file
        let (mut bin, mut starts) = (Vec::new(), vec![]);
        for b in json.get("buffers").and_then(|b| b.as_array()).into_iter().flatten() {
            let n = b["byteLength"].as_u64().unwrap_or(0) as usize;
            starts.push(bin.len());
            match b["uri"].as_str() {
                Some(u) => bin.extend_from_slice(model::uri(u)?.get(..n).ok_or_else(bad)?),
                None => bin.extend_from_slice(own.take().and_then(|o| o.get(..n)).ok_or_else(bad)?),
            }
            bin.resize(bin.len().next_multiple_of(4), 0);
        }
        for v in items(json.get_mut("bufferViews")) {
            let at = starts.get(v["buffer"].as_u64().unwrap_or(0) as usize).copied().ok_or_else(bad)?;
            v["byteOffset"] = json!(v["byteOffset"].as_u64().unwrap_or(0) as usize + at);
            v["buffer"] = json!(0);
        }
        json.as_object_mut().ok_or_else(bad)?.shift_remove("buffers");
        Ok(Glb { json, bin })
    }

    /// The whole file.
    pub fn write(&self) -> Vec<u8> {
        let mut j = self.json.clone();
        if !self.bin.is_empty() {
            j["buffers"] = json!([{"byteLength": self.bin.len()}]);
        }
        let mut text = serde_json::to_vec(&j).unwrap_or_default();
        text.resize(text.len().next_multiple_of(4), b' ');
        let bin = self.bin.len().next_multiple_of(4);
        let all = 20 + text.len() + if bin > 0 { 8 + bin } else { 0 };
        let mut out = Vec::with_capacity(all);
        out.extend_from_slice(b"glTF");
        for n in [2, all as u32, text.len() as u32, 0x4e4f534a] {
            out.extend_from_slice(&n.to_le_bytes());
        }
        out.extend_from_slice(&text);
        if bin > 0 {
            out.extend_from_slice(&(bin as u32).to_le_bytes());
            out.extend_from_slice(&0x004e4942u32.to_le_bytes());
            out.extend_from_slice(&self.bin);
            out.resize(all, 0);
        }
        out
    }

    fn push(&mut self, kind: Kind, v: Value) -> usize {
        let l = list(&mut self.json, kind);
        l.push(v);
        l.len() - 1
    }
    fn view(&mut self, data: &[u8], target: Option<u32>) -> usize {
        self.bin.resize(self.bin.len().next_multiple_of(4), 0);
        let mut v = json!({"buffer": 0, "byteOffset": self.bin.len(), "byteLength": data.len()});
        if let Some(t) = target {
            v["target"] = json!(t);
        }
        self.bin.extend_from_slice(data);
        self.push(View, v)
    }
    fn accessor(&mut self, data: &[u8], n: usize, kind: &str, comp: u32, target: Option<u32>) -> usize {
        let v = self.view(data, target);
        self.push(Accessor, json!({"bufferView": v, "componentType": comp, "count": n, "type": kind}))
    }
    /// Places or directions; with the box around them, which the format asks for with places.
    fn spots(&mut self, v: &[[f32; 3]], target: Option<u32>, bounds: bool) -> usize {
        let a = self.accessor(bytemuck::cast_slice(v), v.len(), "VEC3", 5126, target);
        if bounds {
            let (mut lo, mut hi) = ([f32::MAX; 3], [f32::MIN; 3]);
            for p in v {
                for i in 0..3 {
                    (lo[i], hi[i]) = (lo[i].min(p[i]), hi[i].max(p[i]));
                }
            }
            let l = &mut list(&mut self.json, Accessor)[a];
            (l["min"], l["max"]) = (json!(lo), json!(hi));
        }
        a
    }
    /// Numbers of an animation: `wide` of them belong together.
    pub fn numbers(&mut self, v: &[f32], wide: usize) -> usize {
        let kind = ["SCALAR", "SCALAR", "VEC2", "VEC3", "VEC4"][wide];
        let a = self.accessor(bytemuck::cast_slice(v), v.len() / wide, kind, 5126, None);
        if wide == 1 {
            let l = &mut list(&mut self.json, Accessor)[a];
            l["min"] = json!([v.iter().copied().fold(f32::MAX, f32::min)]);
            l["max"] = json!([v.iter().copied().fold(f32::MIN, f32::max)]);
        }
        a
    }

    /// Everything of a piece, as a primitive of a mesh.
    pub fn primitive(&mut self, p: &Piece, mat: Option<usize>) -> Value {
        let spots: Vec<[f32; 3]> = p.verts.iter().map(|v| v.p).collect();
        let ways: Vec<[f32; 3]> = p.verts.iter().map(|v| v.n).collect();
        let mut a = Map::new();
        a.insert("POSITION".into(), json!(self.spots(&spots, Some(POINTS), true)));
        a.insert("NORMAL".into(), json!(self.spots(&ways, Some(POINTS), false)));
        if p.verts.iter().any(|v| v.uv != [0.0; 2]) {
            let uv: Vec<[f32; 2]> = p.verts.iter().map(|v| v.uv).collect();
            a.insert("TEXCOORD_0".into(), json!(self.accessor(bytemuck::cast_slice(&uv), uv.len(), "VEC2", 5126, Some(POINTS))));
        }
        if p.verts.iter().any(|v| v.c != [255; 4]) {
            let c: Vec<[u8; 4]> = p.verts.iter().map(|v| v.c).collect();
            let i = self.accessor(bytemuck::cast_slice(&c), c.len(), "VEC4", 5121, Some(POINTS));
            list(&mut self.json, Accessor)[i]["normalized"] = json!(true);
            a.insert("COLOR_0".into(), json!(i));
        }
        if p.skin {
            let j: Vec<[u16; 4]> = p.verts.iter().map(|v| v.j).collect();
            let w: Vec<[f32; 4]> = p.verts.iter().map(|v| v.w.map(|x| x as f32 / 65535.0)).collect();
            a.insert("JOINTS_0".into(), json!(self.accessor(bytemuck::cast_slice(&j), j.len(), "VEC4", 5123, Some(POINTS))));
            a.insert("WEIGHTS_0".into(), json!(self.accessor(bytemuck::cast_slice(&w), w.len(), "VEC4", 5126, Some(POINTS))));
        }
        let i = if p.verts.len() < 65535 {
            let v: Vec<u16> = p.idx.iter().map(|i| *i as u16).collect();
            self.accessor(bytemuck::cast_slice(&v), v.len(), "SCALAR", 5123, Some(CORNERS))
        } else {
            self.accessor(bytemuck::cast_slice(&p.idx), p.idx.len(), "SCALAR", 5125, Some(CORNERS))
        };
        let mut out = json!({"attributes": a, "indices": i});
        if !p.moves.is_empty() {
            out["targets"] = p.moves.iter().map(|m| self.target(m, p.verts.len())).collect();
        }
        if let Some(m) = mat {
            out["material"] = json!(m);
        }
        out
    }
    fn target(&mut self, m: &model::Move, n: usize) -> Value {
        let full = |v: &[glam::Vec3]| (0..n).map(|i| v.get(i).copied().unwrap_or_default().to_array()).collect::<Vec<_>>();
        let mut t = json!({"POSITION": self.spots(&full(&m.0), Some(POINTS), true)});
        if !m.1.is_empty() {
            t["NORMAL"] = json!(self.spots(&full(&m.1), Some(POINTS), false));
        }
        t
    }

    /// The points of a piece have moved. What the file knows about them beside their places stays, unless the piece had to be taken apart.
    pub fn reshape(&mut self, node: usize, p: &Piece) {
        let mesh = self.alone(node);
        let old = self.json["meshes"][mesh]["primitives"][p.prim].clone();
        let new = if p.exploded {
            let mut n = self.primitive(p, old["material"].as_u64().map(|m| m as usize));
            if let Some(e) = old.get("extensions") {
                n["extensions"] = e.clone();
            }
            n
        } else {
            let spots: Vec<[f32; 3]> = p.verts.iter().map(|v| v.p).collect();
            let ways: Vec<[f32; 3]> = p.verts.iter().map(|v| v.n).collect();
            let mut n = old;
            n["attributes"]["POSITION"] = json!(self.spots(&spots, Some(POINTS), true));
            n["attributes"]["NORMAL"] = json!(self.spots(&ways, Some(POINTS), false));
            if let Some(a) = n["attributes"].as_object_mut() {
                // it belonged to the old surface; everyone can work it out anew
                a.shift_remove("TANGENT");
            }
            if p.moves.len() > n["targets"].as_array().map_or(0, |t| t.len()) {
                n["targets"] = p.moves.iter().map(|m| self.target(m, p.verts.len())).collect();
            }
            n
        };
        self.json["meshes"][mesh]["primitives"][p.prim] = new;
    }
    /// The number of a node's mesh; a mesh that other nodes show as well is doubled first.
    pub fn alone(&mut self, node: usize) -> usize {
        let m = self.json["nodes"][node]["mesh"].as_u64().unwrap_or(0) as usize;
        if self.json["nodes"].as_array().is_some_and(|n| n.iter().filter(|n| n["mesh"].as_u64() == Some(m as u64)).count() < 2) {
            return m;
        }
        let copy = self.json["meshes"][m].clone();
        let n = self.push(Mesh, copy);
        self.json["nodes"][node]["mesh"] = json!(n);
        n
    }

    /// A new part with one mesh, at the top of the scene.
    pub fn part(&mut self, name: &str, pieces: &[(&Piece, Option<usize>)]) -> usize {
        let v: Vec<Value> = pieces.iter().map(|(p, m)| self.primitive(p, *m)).collect();
        let mesh = self.push(Mesh, json!({"name": name, "primitives": v}));
        let n = self.push(Node, json!({"name": name, "mesh": mesh}));
        self.root(n);
        n
    }
    fn root(&mut self, node: usize) {
        let s = self.json["scene"].as_u64().unwrap_or(0) as usize;
        if !self.json["scenes"].is_array() {
            self.json["scenes"] = json!([{"nodes": []}]);
            self.json["scene"] = json!(0);
        }
        let s = &mut self.json["scenes"][s]["nodes"];
        if !s.is_array() {
            *s = json!([]);
        }
        s.as_array_mut().unwrap().push(json!(node));
    }
    pub fn material(&mut self, name: &str, colour: [f32; 4], metal: f32, rough: f32) -> usize {
        self.push(Material, json!({"name": name, "pbrMetallicRoughness": {"baseColorFactor": colour, "metallicFactor": metal, "roughnessFactor": rough}}))
    }
    /// A picture in the file, ready to be used by a material.
    pub fn picture(&mut self, bytes: &[u8]) -> usize {
        let mime = if bytes.starts_with(&[0xff, 0xd8]) { "image/jpeg" } else { "image/png" };
        let view = self.view(bytes, None);
        let image = self.push(Image, json!({"bufferView": view, "mimeType": mime}));
        let sampler = self.push(Sampler, json!({"magFilter": 9729, "minFilter": 9987, "wrapS": 10497, "wrapT": 10497}));
        self.push(Texture, json!({"source": image, "sampler": sampler}))
    }

    /// Everything of the other file joins this one. Gives its nodes that lay at the top.
    pub fn merge(&mut self, mut o: Glb) -> Vec<usize> {
        self.bin.resize(self.bin.len().next_multiple_of(4), 0);
        let at = self.bin.len();
        for v in items(o.json.get_mut("bufferViews")) {
            v["byteOffset"] = json!(v["byteOffset"].as_u64().unwrap_or(0) as usize + at);
        }
        self.bin.append(&mut o.bin);
        for (kind, _) in ALL {
            let n = count(&self.json, kind) as u64;
            refs(&mut o.json, kind, &mut |v| *v = json!(v.as_u64().unwrap_or(0) + n));
        }
        for (kind, _) in ALL {
            if count(&o.json, kind) > 0 {
                let mut more = std::mem::take(list(&mut o.json, kind));
                list(&mut self.json, kind).append(&mut more);
            }
        }
        if let Some(a) = o.json.get_mut("animations").and_then(|a| a.as_array_mut()) {
            let all = &mut self.json["animations"];
            if !all.is_array() {
                *all = json!([]);
            }
            all.as_array_mut().unwrap().append(a);
        }
        for k in ["extensionsUsed", "extensionsRequired"] {
            for e in o.json.get(k).and_then(|v| v.as_array()).cloned().unwrap_or_default() {
                let all = &mut self.json[k];
                if !all.is_array() {
                    *all = json!([]);
                }
                if !all.as_array().unwrap().contains(&e) {
                    all.as_array_mut().unwrap().push(e);
                }
            }
        }
        let s = o.json["scene"].as_u64().unwrap_or(0) as usize;
        o.json["scenes"][s]["nodes"].as_array().into_iter().flatten().filter_map(|v| v.as_u64()).map(|v| v as usize).collect()
    }
    /// A node that holds others, so that they can be placed together.
    pub fn group(&mut self, name: &str, inside: &[usize], at: [f32; 3], size: f32) -> usize {
        let n = self.push(Node, json!({"name": name, "children": inside, "translation": at, "scale": [size; 3]}));
        self.root(n);
        n
    }

    /// Takes a part's shape away. What hangs on it stays.
    pub fn without(&mut self, node: usize) {
        if let Some(n) = self.json["nodes"][node].as_object_mut() {
            for k in ["mesh", "skin", "weights"] {
                n.shift_remove(k);
            }
        }
    }
    /// Throws away what nobody uses any more, and its bytes.
    pub fn tidy(&mut self) {
        for kind in [Mesh, Skin, Material, Texture, Sampler, Image, Accessor, View] {
            let n = count(&self.json, kind);
            if n == 0 {
                continue;
            }
            let mut used = BTreeSet::new();
            refs(&mut self.json, kind, &mut |v| {
                used.insert(v.as_u64().unwrap_or(0) as usize);
            });
            if used.len() == n {
                continue;
            }
            let to: Vec<usize> = (0..n).map(|i| used.range(..i).count()).collect();
            refs(&mut self.json, kind, &mut |v| {
                let i = v.as_u64().unwrap_or(0) as usize;
                *v = json!(to.get(i).copied().unwrap_or(0));
            });
            let mut i = 0;
            let l = list(&mut self.json, kind);
            l.retain(|_| {
                i += 1;
                used.contains(&(i - 1))
            });
            if l.is_empty() {
                let name = ALL.iter().find(|a| a.0 == kind).unwrap().1;
                self.json.as_object_mut().map(|o| o.shift_remove(name));
            }
        }
        let old = std::mem::take(&mut self.bin);
        for v in items(self.json.get_mut("bufferViews")) {
            let (at, n) = (v["byteOffset"].as_u64().unwrap_or(0) as usize, v["byteLength"].as_u64().unwrap_or(0) as usize);
            self.bin.resize(self.bin.len().next_multiple_of(4), 0);
            v["byteOffset"] = json!(self.bin.len());
            self.bin.extend_from_slice(old.get(at..at + n).unwrap_or(&[]));
        }
    }
}

#[cfg(test)]
mod tests {
    use super::*;
    use crate::model::Solid;

    const SHARK: &[u8] = include_bytes!("../models/shark.glb");

    #[test]
    fn a_file_stays_what_it_is() {
        let g = Glb::read(SHARK).unwrap();
        let back = g.write();
        let (a, b) = (Solid::read(SHARK).unwrap(), Solid::read(&back).unwrap());
        assert_eq!(a.pieces.len(), b.pieces.len());
        for (a, b) in a.pieces.iter().zip(&b.pieces) {
            assert!(a.idx == b.idx && a.verts.iter().zip(&b.verts).all(|(a, b)| a.p == b.p && a.n == b.n && a.uv == b.uv && a.c == b.c));
        }
        // the same as text with its bytes inside
        let mut j = g.json.clone();
        j["buffers"] = json!([{"byteLength": g.bin.len(), "uri": format!("data:application/octet-stream;base64,{}", base64(&g.bin))}]);
        let c = Glb::read(&serde_json::to_vec(&j).unwrap()).unwrap();
        assert!(c.bin == g.bin && c.json.get("buffers").is_none());
        assert!(Glb::read(&SHARK[..SHARK.len() / 2]).is_err() && Glb::read(b"glTF").is_err() && Glb::read(b"").is_err());
    }
    fn base64(b: &[u8]) -> String {
        let t = b"ABCDEFGHIJKLMNOPQRSTUVWXYZabcdefghijklmnopqrstuvwxyz0123456789+/";
        b.chunks(3)
            .map(|c| {
                let v = (c[0] as usize) << 16 | (*c.get(1).unwrap_or(&0) as usize) << 8 | *c.get(2).unwrap_or(&0) as usize;
                (0..4).map(|i| if i <= c.len() { t[v >> (18 - i * 6) & 63] as char } else { '=' }).collect::<String>()
            })
            .collect()
    }

    #[test]
    fn two_files_become_one() {
        let mut g = Glb::read(SHARK).unwrap();
        let (n, tris) = (count(&g.json, Node), Solid::read(SHARK).unwrap().tris());
        let top = g.merge(Glb::read(SHARK).unwrap());
        let group = g.group("Second", &top, [3.0, 0.0, 0.0], 0.5);
        assert_eq!((top[0] >= n, count(&g.json, Node), group), (true, n * 2 + 1, n * 2));
        let s = Solid::read(&g.write()).unwrap();
        assert_eq!(s.tris(), tris * 2);
        // names stay apart, and the first ones stay as they were
        let (one, two) = (Solid::read(SHARK).unwrap(), s);
        for (a, b) in one.pieces.iter().zip(&two.pieces) {
            assert_eq!(a.name, b.name);
        }
        let mut names: Vec<_> = two.pieces.iter().map(|p| (p.name.clone(), p.prim)).collect();
        names.sort();
        names.dedup();
        assert_eq!(names.len(), two.pieces.len());
        // the first one is taken out again: the file is as small as it was
        let size = Glb::read(SHARK).unwrap().bin.len();
        assert!(g.bin.len() >= size * 2);
        (0..n).for_each(|i| g.without(i));
        g.tidy();
        assert!(g.bin.len() <= size + 64, "{} {size}", g.bin.len());
        assert_eq!(Solid::read(&g.write()).unwrap().tris(), tris);
    }

    #[test]
    fn points_can_move() {
        let mut g = Glb::read(SHARK).unwrap();
        let mut s = Solid::read(SHARK).unwrap();
        let p = std::sync::Arc::make_mut(&mut s.pieces[0]);
        p.verts[0].p = [9.0, 8.0, 7.0];
        g.reshape(p.node, p);
        g.tidy();
        let b = Solid::read(&g.write()).unwrap();
        assert_eq!(b.pieces[0].verts[0].p, [9.0, 8.0, 7.0]);
        assert_eq!(b.pieces[0].verts.len(), s.pieces[0].verts.len());
        assert!(g.bin.len() < SHARK.len() + 256);
    }
}
