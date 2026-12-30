//! Saltpaper: everything you see is made and drawn by this library. The Android shell around it only talks to the phone.
pub mod app;
pub mod clip;
pub mod doc;
pub mod edit;
#[cfg(target_os = "android")]
mod ffi;
pub mod fonts;
pub mod gpu;
pub mod kit;
pub mod live;
pub mod model;
pub mod page;
pub mod raster;
pub mod state;
pub mod store;
pub mod zip;
