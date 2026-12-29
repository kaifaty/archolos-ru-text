use crate::{
    files::sum,
    game::{ACF, value},
    health::inspect,
    local::{self, Mode, Options, Translation},
    packages::{ASSETS, LEGACY},
};
use std::{env, fs, io, path::PathBuf, process::Command};

#[test]
#[ignore = "uses ARU_PUBLIC_TEST and ARU_TEST_VOICE"]
fn voice_after_steam_update() -> io::Result<()> {
    let (Some(game), Some(voice)) = (
        env::var_os("ARU_PUBLIC_TEST"),
        env::var_os("ARU_TEST_VOICE"),
    ) else {
        eprintln!("Skipping offline recovery without Steam and voice fixtures");
        return Ok(());
    };
    let tmp = tempfile::tempdir()?;
    // Only the child uses a fresh profile and rejects all download requests.
    if env::var_os("ARU_OFFLINE_TEST").is_none() {
        let status = Command::new(env::current_exe()?)
            .args([
                "--exact",
                std::thread::current().name().unwrap(),
                "--ignored",
                "--nocapture",
            ])
            .env("LOCALAPPDATA", tmp.path())
            .env("ARU_OFFLINE_TEST", "1")
            .status()?;
        assert!(status.success());
        return Ok(());
    }

    let game = PathBuf::from(game);
    let voice = PathBuf::from(voice);
    let apps = tmp.path().join("steamapps");
    let root = apps.join("common").join(game.file_name().unwrap());
    let data = root.join("Data");
    fs::create_dir_all(&data)?;
    fs::create_dir(root.join("System"))?;
    for name in [
        "System/Gothic2.exe",
        "System/TheChroniclesOfMyrtana.ini",
        "Data/KM_Scripts.mod",
        "vdfs.cfg",
    ] {
        fs::copy(game.join(name), root.join(name))?;
    }
    for name in &LEGACY[..3] {
        fs::copy(game.join("Data").join(name), data.join(name))?;
    }
    for i in 1..=6 {
        fs::write(data.join(format!("KM_Speech{i}PL.mod")), b"fixture")?;
    }
    let acf = fs::read_to_string(game.ancestors().nth(2).unwrap().join(ACF))?;
    let old = value(&acf, "buildid").unwrap();
    let next = (old.parse::<u64>().unwrap() + 1).to_string();
    fs::write(apps.join(ACF), &acf)?;

    let legacy = root.join("ARU-27583160-A-download");
    fs::create_dir(&legacy)?;
    for &(name, _, _) in &ASSETS[..6] {
        fs::copy(voice.join(name), legacy.join(format!("{name}.part")))?;
    }
    let options = Options {
        translation: Translation::Steam,
        voice: 2,
        reactions: true,
        ..Default::default()
    };
    for mode in [Mode::Voice, Mode::Reactions] {
        local::install(&root, options, mode, None)?;
    }
    let first = inspect(&root)?;
    assert_eq!(first.build.as_deref(), Some(old));
    assert!(first.changed.is_none() && first.missing.is_empty());
    let journal = root.join(local::BACK).join("plan.txt");
    let before = sum(&journal)?;
    let cache = PathBuf::from(env::var_os("LOCALAPPDATA").unwrap()).join("Archolos-RU/Speech");
    if legacy.exists() {
        fs::rename(legacy, tmp.path().join("unused"))?;
    }
    // Simulate a patch on the disposable copy, including TargetBuildID if present.
    fs::write(
        apps.join(ACF),
        acf.replace(&format!("\"{old}\""), &format!("\"{next}\"")),
    )?;
    for &(name, digest, _) in &ASSETS[..6] {
        assert_eq!(sum(&cache.join(format!("{name}.part")))?, digest);
        assert_eq!(sum(&data.join(name))?, digest);
        fs::remove_file(data.join(name))?;
    }
    assert_eq!(local::detect(&root).voice, 2);
    assert!(local::detect(&root).reactions);
    let missing = inspect(&root)?;
    assert_eq!(missing.changed, Some((old.into(), next.clone())));
    assert_eq!(missing.missing, [0, 1, 2, 3, 4, 5]);
    assert_eq!(missing.bytes, 0);
    let (reaction, _, size) = ASSETS[5];
    let cached = cache.join(format!("{reaction}.part"));
    let saved = tmp.path().join("saved");
    fs::rename(&cached, &saved)?;
    assert_eq!(inspect(&root)?.bytes, size);
    fs::rename(saved, cached)?;
    let foreign = data.join(reaction);
    fs::write(&foreign, b"external")?;
    assert!(local::repair_components(&root, &[5]).is_err());
    assert_eq!(fs::read(&foreign)?, b"external");
    fs::remove_file(foreign)?;
    local::repair_components(&root, &missing.missing)?;
    local::repair_components(&root, &missing.missing)?;
    let repaired = inspect(&root)?;
    assert!(repaired.missing.is_empty() && repaired.warnings.is_empty());
    assert_eq!(sum(&journal)?, before);
    for &(name, digest, _) in &ASSETS[..6] {
        assert_eq!(sum(&data.join(name))?, digest);
        println!("{name} SHA-256 {digest}");
    }
    local::restore(&root)?;
    assert!(!journal.exists());
    for &(name, _, _) in &ASSETS[..6] {
        assert!(!data.join(name).exists());
        assert!(cache.join(format!("{name}.part")).is_file());
    }
    println!(
        "Build {old} -> {next} (simulated), 6 archives restored, 0 HTTP requests, rollback OK"
    );
    Ok(())
}
