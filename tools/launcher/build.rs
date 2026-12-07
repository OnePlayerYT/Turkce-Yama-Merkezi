use std::process::Command;
fn main() {
    let out = std::env::var("OUT_DIR").unwrap();
    let rc = r"C:\Program Files (x86)\Windows Kits\10\bin\10.0.26100.0\x64\rc.exe";
    let res = format!("{}\\app.res", out);
    let st = Command::new(rc).args(["/nologo", "/fo", &res, "app.rc"]).status().expect("rc");
    assert!(st.success());
    println!("cargo:rustc-link-arg={}", res);
    println!("cargo:rerun-if-changed=app.rc");
}
