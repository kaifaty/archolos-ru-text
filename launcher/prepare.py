"""Materialize the pinned Rune workspace without changing Cargo's shared sources."""
from pathlib import Path
import os
import subprocess
import sys
import tarfile
import tempfile

rev = "b8a1011e572cc5a974bc6327de53ef6e90af00bd"
dest = Path(__file__).resolve().parent / ".rune-src"
source = sys.argv[1] if len(sys.argv) > 1 else "https://github.com/anomalyco/rune.git"
if not dest.exists():
    with tempfile.TemporaryDirectory() as work:
        subprocess.run(["git", "init", "-q", work], check=True)
        subprocess.run(["git", "-C", work, "fetch", "--depth=1", source, rev], check=True)
        archive = Path(work) / "source.tar"
        subprocess.run(["git", "-C", work, "archive", "-o", str(archive), rev], check=True)
        with tarfile.open(archive) as tar:
            tar.extractall(dest, filter="data")

# Cargo 2024 rejects disabling default features inherited from a workspace.
manifest = dest / "Cargo.toml"
original = manifest.read_text(encoding="utf-8")
patched = original
for name in "a11y codecs deflate exr jpeg rand sha unicode webp wgsl".split():
    entry = f'rune-{name} = {{ path = "crates/rune-{name}" }}'
    patched = patched.replace(entry, entry.replace("path =", "default-features = false, path ="))
if patched != original:
    manifest.write_text(patched, encoding="utf-8")

# Stable Rust equivalent of the nightly-only map_or_default.
for path in ("rune-render-core/src/upload/chunks/prepare.rs", "rune-runtime/src/runtime/scroll/drag_edge.rs"):
    file = dest / "crates" / path
    data = file.read_bytes()
    if b".map_or_default(" in data:
        file.write_bytes(data.replace(b".map_or_default(", b".map_or_else(Default::default, "))

# Compile the 32-bit Union plugin alongside the 64-bit Windows launcher.
if sys.platform == "win32" and not os.environ.get("UNION_SDK"):
    sdk = dest.parent / ".union-src"
    if not sdk.exists():
        ref = "4ae1fc51bd962e72ed2a0b1d3da92084517db996"
        with tempfile.TemporaryDirectory() as work:
            subprocess.run(["git", "init", "-q", work], check=True)
            subprocess.run(["git", "-C", work, "fetch", "--depth=1", "https://github.com/Gratt-5r2/UnionProject.git", ref], check=True)
            archive = Path(work) / "sdk.tar"
            subprocess.run(["git", "-C", work, "archive", "-o", str(archive), ref,
                            "UnionProject/GothicAPI", "UnionProject/UnionSDK", "UnionProject/Plugin/plugin.h"], check=True)
            with tarfile.open(archive) as tar:
                tar.extractall(sdk, filter="data")
