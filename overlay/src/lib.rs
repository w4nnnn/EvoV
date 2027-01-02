#![cfg_attr(not(windows), allow(dead_code))]

mod bridge_client;
#[cfg(windows)]
mod ultralight;
#[cfg(windows)]
mod visor_renderer;
#[cfg(windows)]
mod win_host;
#[cfg(windows)]
pub use win_host::DllMain;
