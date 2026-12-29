use std::{env, fs, path::PathBuf, process::Command};

fn main() {
    println!("cargo:rustc-check-cfg=cfg(voice_demo)");
    println!("cargo:rerun-if-env-changed=ARU_VOICE_DEMO");
    let samples = env::var_os("ARU_VOICE_DEMO").map(PathBuf::from);
    let path = samples
        .clone()
        .unwrap_or_else(|| PathBuf::from("../build/marvin"));
    println!("cargo:rerun-if-changed={}", path.display());
    if samples.is_some() || path.join("train.wav").exists() {
        println!("cargo:rustc-cfg=voice_demo");
        println!(
            "cargo:rustc-env=VOICE_DIR={}",
            path.canonicalize()
                .expect("Missing voice samples")
                .display()
        );
    }
    println!("cargo:rerun-if-changed=../installer/Archolos.ico");
    if env::var("CARGO_CFG_TARGET_OS").as_deref() != Ok("windows") {
        return;
    }
    let out = PathBuf::from(env::var_os("OUT_DIR").unwrap());
    println!("cargo:rerun-if-env-changed=UNION_SDK");
    let sdk = env::var_os("UNION_SDK")
        .map(PathBuf::from)
        .unwrap_or_else(|| env::current_dir().unwrap().join(".union-src/UnionProject"));
    assert!(
        sdk.join("GothicAPI/zGothicAPI.h").is_file(),
        "Run prepare.py to install the Union SDK"
    );
    for plugin in ["regeneration", "console", "input"] {
        println!("cargo:rerun-if-changed={plugin}");
        assert!(
            Command::new("cmd.exe")
                .env("UNION_SDK", &sdk)
                .args(["/d", "/c"])
                .arg(format!(r"{plugin}\build.cmd"))
                .arg(&out)
                .status()
                .unwrap()
                .success(),
            "Failed to build {plugin}"
        );
    }
    let icon = PathBuf::from("../installer/Archolos.ico");
    fs::copy(
        if icon.is_file() {
            icon
        } else {
            PathBuf::from("Archolos.ico")
        },
        out.join("Archolos.ico"),
    )
    .unwrap();
    fs::write(out.join("launcher.rc"), "1 ICON \"Archolos.ico\"\r\n").unwrap();
    let kits =
        PathBuf::from(env::var_os("ProgramFiles(x86)").unwrap()).join(r"Windows Kits\10\bin");
    let rc = fs::read_dir(kits)
        .expect("Windows SDK required")
        .flatten()
        .map(|d| d.path().join("x64/rc.exe"))
        .filter(|p| p.is_file())
        .max()
        .expect("Windows SDK rc.exe required");
    assert!(
        Command::new(rc)
            .current_dir(&out)
            .args(["/nologo", "/fo", "launcher.res", "launcher.rc"])
            .status()
            .unwrap()
            .success()
    );
    println!(
        "cargo:rustc-link-arg-bin=archolos-launcher={}",
        out.join("launcher.res").display()
    );
}
