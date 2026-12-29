"""Build the launcher's optional offline voice samples from verified VDF slices."""
import hashlib
from pathlib import Path
import subprocess
import sys
import wave

# Offsets and fixed gains apply only to these six original Ogg payloads.
SAMPLES = [
    # DIA_VIKTOR_Q205_LONG_15_03.WAV
    ("train.wav", "Archolos_RU_Speech_3.vdf", 320637258, 21379, -3.06,
     "68b7097292fafb68b7e472c937d2abe9e671c6c896f28dd9f39d6a5b5875261b"),
    # DIA_TERRY_WHEREISJORN_WHERE_15_01.WAV
    ("ai.wav", "Archolos_RU_VoXtream3_Speech_27571737.vdf", 245758217, 26890, -2.19,
     "4915ae46b8e396d8a5eb94aaaed7aa83c95a3c39dad300daa987b13acd582f7b"),
    # DIA_NADINE_SQ316_NAH_15_01.WAV
    ("train2.wav", "Archolos_RU_Speech_2.vdf", 402831323, 20196, -1.75,
     "df406d7eb754a50175160c0e0d4057c9a361f19fa8240e86e45bcf16f40c8e4e"),
    # DIA_WOUNDEDHOMELESS_HELLO_NO_15_01.WAV
    ("ai2.wav", "Archolos_RU_VoXtream3_Speech_27571737.vdf", 264952108, 23901, -2.99,
     "d078a6e8e59b2ecd20f51ab7dcace997349757c9014b0a4705ecaadef12ac8ac"),
    # DIA_NEK_SQ120_NORUNNINGQUEST_15_01.WAV
    ("train3.wav", "Archolos_RU_Speech_2.vdf", 405774972, 18867, -3.47,
     "7ff43bec808379c4d90a859776ffda226beb627cc5088aaa183cd8ca7a943fd0"),
    # DIA_BRENDA_SQ512_FINISH_15_01.WAV
    ("ai3.wav", "Archolos_RU_VoXtream3_Speech_27571737.vdf", 41657183, 23947, -2.56,
     "6def0c9ae561c08bdf1bc6d92a7b2a890e981378c44f21ef8f4cf228a37e6592"),
]


def main():
    if len(sys.argv) != 2:
        raise SystemExit("Usage: python voice_samples.py <game Data directory>")
    output = Path(__file__).resolve().parents[1] / "build" / "marvin"
    output.mkdir(parents=True, exist_ok=True)
    for name, archive, offset, size, gain, digest in SAMPLES:
        with (Path(sys.argv[1]) / archive).open("rb") as source:
            source.seek(offset)
            data = source.read(size)
        if len(data) != size or hashlib.sha256(data).hexdigest() != digest:
            raise ValueError(f"Unexpected voice sample in {archive} at {offset}")
        pcm = subprocess.run(
            ["ffmpeg", "-v", "error", "-i", "pipe:0", "-af", f"volume={gain:.2f}dB",
             "-bitexact", "-ac", "1", "-ar", "22050", "-c:a", "pcm_s16le", "-f", "s16le", "pipe:1"],
            input=data, stdout=subprocess.PIPE, check=True,
        ).stdout
        if not pcm:
            raise ValueError(f"Empty sample for {name}")
        with wave.open(str(output / name), "wb") as target:
            target.setparams((1, 2, 22050, 0, "NONE", "not compressed"))
            target.writeframes(pcm)


if __name__ == "__main__":
    main()
