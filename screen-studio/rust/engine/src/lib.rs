//! The Rust prototype: everything you see is drawn by this library.
pub mod app;
pub mod doc;
pub mod edit;
#[cfg(target_os = "android")]
mod ffi;
pub mod gpu;
pub mod kit;
pub mod model;
pub mod page;
pub mod raster;
