#!/bin/bash
# Trial step 6: macOS Mono app export in the container (mac-mono image).
# Mirrors build_linux.py's macos path for a Linux-hosted editor:
#   -buildTarget OSXUniversal before scripts load, Editor.AutomatedLinuxBuild.
#   BuildMac with -buildOutput/-buildReceipt/-settingsState, csc.rsp path-map,
#   receipt + Info.plist validation, private-path scan. The archive is a tar
#   (NOT zip) preserving file modes and symlinks, because the handoff keeps
#   Burst install-name normalization + codesign + packaging on the Mac —
#   this artifact is the raw .app for that finishing pass.
set -euo pipefail

SCRIPT_DIR=$(cd -- "$(dirname -- "${BASH_SOURCE[0]}")" && pwd)
RUNNER_ROOT=${RUNNER_ROOT:-/apps/appdata/yarg-runner}
REPO=${REPO:-$RUNNER_ROOT/repo/YARG}
HOME_DIR=${HOME_DIR:-$RUNNER_ROOT/home}
IMAGE=${IMAGE:-yarg-runner:6000.3.5f2-mac}
OUT_ROOT=${OUT_ROOT:-/tank/media/scratch/yarg/builds/runner-trial}
RUN_ID="macos-$(date +%Y%m%d-%H%M%S)-$(od -An -tx1 -N3 /dev/urandom | tr -d ' \n')"
RUNS=$RUNNER_ROOT/runs/$RUN_ID
DATED=$OUT_ROOT/$RUN_ID
SOURCE_LIBRARY=$REPO/Assets/Plugins/YargAudio/Mac/libyarg_audio.dylib
# Validate the loader-visible ABI before Unity imports or packages this library.
python3 "$SCRIPT_DIR/verify_unix_audio.py" --platform macos --source "$SOURCE_LIBRARY"
mkdir -p "$RUNNER_ROOT/runs"
exec 9>"$RUNNER_ROOT/runs/build-session.lock"
flock -n 9 || { echo "another runner build holds build-session.lock" >&2; exit 1; }
mkdir -p "$RUNS" "$DATED"
if [ -n "${RUN_ID_FILE:-}" ]; then printf '%s\n' "$RUN_ID" > "$RUN_ID_FILE"; fi
validate_audio() {
  python3 "$SCRIPT_DIR/verify_unix_audio.py" --platform macos --source "$SOURCE_LIBRARY" \
    --report "$RUNS/native-audio.json" "$@"
}
validate_audio

ACT_LIC=$HOME_DIR/.local/share/unity3d/Unity/Unity_lic.ulf
[ -f "$ACT_LIC" ] || { echo "no activated license — run bin/activate-license.sh first" >&2; exit 1; }
[ ! -e "$REPO/Temp/UnityLockfile" ] || { echo "Unity project is already locked" >&2; exit 1; }

CSC=$REPO/Assets/csc.rsp
[ ! -e "$CSC" ] && [ ! -e "$CSC.meta" ] || { echo "existing csc.rsp metadata: $CSC.meta" >&2; exit 1; }
cleanup() { rm -f "$CSC" "$CSC.meta"; }
trap cleanup EXIT
printf -- '-pathmap:"/work/YARG"=/_/YARG\n' > "$CSC"

GAME=$(git -C "$REPO" rev-parse HEAD)
CORE=$(git -C "$REPO/YARG.Core" rev-parse HEAD)
IMG_ID=$(docker images --no-trunc --format '{{.ID}}' "$IMAGE")

echo "=== building $RUN_ID -> $DATED ==="
SECONDS=0
docker run --rm \
  --name yarg-build-mac --cpus 10 --memory 14g \
  --user 1001:1001 -e HOME=/work \
  --dns 1.1.1.1 --dns 9.9.9.9 \
  --shm-size 2g --restart no \
  -v "$HOME_DIR":/work \
  -v "$REPO":/work/YARG \
  -v "$RUNS":/work/runs \
  -v "$DATED":/output \
  "$IMAGE" \
  /bin/bash -c '
    set -eu
    cd /work/YARG
    socket=/tmp/Unity-Upm-1.sock
    /opt/unity/Editor/Data/Resources/PackageManager/Server/UnityPackageManager -s $$ -ipc -ipc-path "$socket" -l 2 --log-file /work/runs/upm.log > /work/runs/upm-launch.log 2>&1 &
    upm=$!
    for attempt in $(seq 1 60); do
      test -S "$socket" && break
      kill -0 "$upm" || { cat /work/runs/upm-launch.log; exit 1; }
      sleep 0.25
    done
    test -S "$socket"
    exec /opt/unity/Editor/Unity -upmIpcPath Upm-1 "$@"
  ' player -batchmode -nographics -quit \
    -projectPath /work/YARG -buildTarget OSXUniversal \
    -executeMethod Editor.AutomatedLinuxBuild.BuildMac \
    -buildOutput /output -buildReceipt /work/runs/build-result.json \
    -settingsState /work/runs/editor-settings.json \
    -logFile /work/runs/macos-build.log
ELAPSED=$SECONDS
echo "unity exit 0 after ${ELAPSED}s"

echo '=== receipt ==='
python3 - "$RUNS/build-result.json" <<'PY'
import json, sys
r = json.load(open(sys.argv[1]))
if r.get("status") != "Succeeded" or r.get("target") != "StandaloneOSX":
    raise SystemExit(f"invalid receipt: {r}")
print("receipt ok:", r["status"], r["target"])
PY

echo '=== app bundle ==='
[ -f "$DATED/YARG.app/Contents/Info.plist" ] || { echo "YARG.app/Contents/Info.plist missing" >&2; exit 1; }
ls -l "$DATED"

echo '=== sanitize burst temp paths (same-length /work/ -> /____/) ==='
python3 - "$DATED" <<'PY'
import pathlib, sys
root = pathlib.Path(sys.argv[1])
old, new = b"/work/", b"/____/"
if len(old) != len(new):
    raise SystemExit("Burst path scrub requires an equal-length replacement")
n = 0
for path in root.rglob("*"):
    if path.is_symlink() or not path.is_file():
        continue
    blob = path.read_bytes()
    if old in blob:
        path.write_bytes(blob.replace(old, new))
        n += 1
print(f"sanitized {n} file(s)")
PY

echo '=== native audio in player ==='
validate_audio --player "$DATED"

echo '=== private-path scan ==='
python3 - "$DATED" <<'PY'
import pathlib, sys
root = pathlib.Path(sys.argv[1])
needles = [p.lower().encode(e) for p in ("/work/YARG", "/apps/appdata/yarg-runner/repo/YARG")
           for e in ("utf-8", "utf-16le", "utf-16be")]
for path in root.rglob("*"):
    if path.is_symlink() or not path.is_file():
        continue
    if any(part == ".git" or part.endswith(("_DoNotShip", "_ButDontShipItWithYourGame"))
           for part in path.relative_to(root).parts):
        continue
    blob = path.read_bytes().lower()
    for n in needles:
        if n in blob:
            raise SystemExit(f"app contains a checkout path: {path.relative_to(root)}")
print("private-path scan ok")
PY

echo '=== build-info.json ==='
python3 - "$DATED/build-info.json" "$RUN_ID" "$GAME" "$CORE" "$IMG_ID" "$ELAPSED" "$RUNS/native-audio.json" <<'PY'
import json, os, sys, uuid, datetime
_, out, run_id, game, core, img, elapsed, audio_report = sys.argv
data = {
    "run_id": run_id,
    "runner": "container-trial (Geisha, yarg-runner)",
    "target": "StandaloneOSX",
    "build_succeeded": True,
    "game_commit": game,
    "core_commit": core,
    "image": f"yarg-runner:6000.3.5f2-mac {img}",
    "license": "Unity Personal ULF activated in runner home",
    "artifact": f"{run_id}.tar.gz",
    "native_audio": json.load(open(audio_report)),
    "note": "raw Mono .app export; Burst install-name normalization, codesign and zip packaging stay on the Mac (scripts/build_macos.py)",
    "elapsed_seconds": int(elapsed),
    "date": datetime.datetime.now().astimezone().isoformat(timespec="seconds"),
}
tmp = f".{os.path.basename(out)}-{uuid.uuid4().hex}"
with open(os.path.join(os.path.dirname(out), tmp), "w") as f:
    json.dump(data, f, indent=2); f.write("\n")
os.replace(os.path.join(os.path.dirname(out), tmp), out)
print("build-info written")
PY

echo '=== share archive: tar preserving modes + symlinks (temp -> sha256 -> atomic rename) ==='
python3 - "$DATED" "$SOURCE_LIBRARY" "$SCRIPT_DIR/verify_unix_audio.py" "$RUNS/native-audio.json" <<'PY'
import hashlib, json, os, pathlib, subprocess, sys, tarfile, uuid
build = pathlib.Path(sys.argv[1]); out = build.parent
EXCLUDED = {"nightly-manifest.json", ".keep", ".deck-install.json", "build-info.json"}
def member(m):
    name = m.name.rsplit("/", 1)[-1]
    if (name in EXCLUDED or name in {".DS_Store", "__MACOSX", ".git"}
            or name.startswith("._")
            or name.endswith(("_DoNotShip", "_ButDontShipItWithYourGame"))):
        return None
    if not (m.isfile() or m.isdir() or m.issym()):
        raise SystemExit(f"unsupported archive member: {m.name} ({m.type})")
    # Preserve mode + symlink + mtime exactly; normalize ownership only.
    m.uid = m.gid = 0
    m.uname = m.gname = ""
    return m
archive = out / f"{build.name}.tar.gz"
tmp = out / (".package-" + uuid.uuid4().hex)
try:
    with tarfile.open(tmp, "x:gz", compresslevel=6) as t:
        t.add(build, arcname=build.name, filter=member)
    subprocess.run([sys.executable, sys.argv[3], "--platform", "macos",
                    "--source", sys.argv[2], "--player", str(build), "--archive", str(tmp),
                    "--report", sys.argv[4]], check=True)
    receipt_path = build / "build-info.json"
    receipt = json.loads(receipt_path.read_text())
    receipt["native_audio"] = json.loads(pathlib.Path(sys.argv[4]).read_text())
    receipt_path.write_text(json.dumps(receipt, indent=2) + "\n")
    digest = hashlib.sha256()
    with tmp.open("rb") as f:
        for block in iter(lambda: f.read(1024 * 1024), b""):
            digest.update(block)
    side = out / (".sha256-" + uuid.uuid4().hex)
    side.write_text(f"{digest.hexdigest()}  {archive.name}\n")
    os.replace(side, out / (archive.name + ".sha256"))
    os.replace(tmp, archive)
finally:
    tmp.unlink(missing_ok=True)
print("archive:", archive)
print("sha256 :", digest.hexdigest())
PY

echo "=== done in ${ELAPSED}s ==="
echo "dated:  $DATED"
echo "logs:   $RUNS"
ls "$OUT_ROOT/$RUN_ID"
