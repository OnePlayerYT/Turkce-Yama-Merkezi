#![windows_subsystem = "windows"]
use std::{env, path::PathBuf, process::Command};

fn main() {
    let dir: PathBuf = env::current_exe().ok().and_then(|p| p.parent().map(|d| d.to_path_buf())).unwrap_or_default();
    let inner = dir.join("Dosyalar");
    let exe = inner.join("TurkceYamaMerkezi.exe");
    if !exe.exists() {
        msg("Dosyalar klasörü bulunamadı.\r\nLütfen zip dosyasının tamamını bir klasöre çıkarın ve TurkceYamaMerkezi.exe dosyasını klasörün içinden açın.");
        return;
    }
    if Command::new(&exe).args(env::args_os().skip(1)).current_dir(&inner).spawn().is_err() {
        msg("Program başlatılamadı. Zip'in tamamını çıkardığınızdan emin olun.");
    }
}

#[cfg(windows)]
fn msg(text: &str) {
    #[link(name = "user32")]
    extern "system" { fn MessageBoxW(h: isize, t: *const u16, c: *const u16, f: u32) -> i32; }
    let w = |s: &str| s.encode_utf16().chain(std::iter::once(0)).collect::<Vec<u16>>();
    unsafe { MessageBoxW(0, w(text).as_ptr(), w("Türkçe Yama Merkezi").as_ptr(), 0x10); }
}

