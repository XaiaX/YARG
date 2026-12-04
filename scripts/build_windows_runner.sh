#!/bin/bash
# Windows x64 container runner; validates native audio before building and packaging.
# Mirrors scripts/build_windows_nightly.ps1 for a Linux-hosted editor:
#   - uses the checkout's HIDrogen dependency, with a temporary patched
#     override for legacy checkouts that still request stock 0.5.3,
#   - stages the same temporary YoloWindowsNightly.cs entry point the
#     PowerShell wrapper writes, plus the csc.rsp path-map,
#   - -buildTarget Win64 before scripts load, Addressables clean+rebuild with
#     error check, plain-text receipt, private-path scan, zip archive with
#     temp -> sha256 -> atomic rename. Publishes ONLY under runner-trial/.
set -euo pipefail

SCRIPT_DIR=$(cd -- "$(dirname -- "${BASH_SOURCE[0]}")" && pwd)
RUNNER_ROOT=${RUNNER_ROOT:-/apps/appdata/yarg-runner}
REPO=${REPO:-$RUNNER_ROOT/repo/YARG}
HOME_DIR=${HOME_DIR:-$RUNNER_ROOT/home}
IMAGE=${IMAGE:-yarg-runner:6000.3.5f2-windows}
OUT_ROOT=${OUT_ROOT:-/tank/media/scratch/yarg/builds/runner-trial}
RUN_ID="windows-$(date +%Y%m%d-%H%M%S)-$(od -An -tx1 -N3 /dev/urandom | tr -d ' \n')"
RUNS=$RUNNER_ROOT/runs/$RUN_ID
DATED=$OUT_ROOT/$RUN_ID
SOURCE_DLL=$REPO/Assets/Plugins/YargAudio/Windows/x86_64/yarg_audio.dll
# Check before Unity can import or package the obsolete checked-in plugin.
python3 "$SCRIPT_DIR/verify_windows_audio.py" --source "$SOURCE_DLL"
mkdir -p "$RUNNER_ROOT/runs"
exec 9>"$RUNNER_ROOT/runs/build-session.lock"
flock -n 9 || { echo "another runner build holds build-session.lock" >&2; exit 1; }
mkdir -p "$RUNS" "$DATED"
if [ -n "${RUN_ID_FILE:-}" ]; then printf '%s\n' "$RUN_ID" > "$RUN_ID_FILE"; fi
validate_audio() {
  python3 "$SCRIPT_DIR/verify_windows_audio.py" --source "$SOURCE_DLL" \
    --report "$RUNS/native-audio.json" "$@"
}
validate_audio

ACT_LIC=$HOME_DIR/.local/share/unity3d/Unity/Unity_lic.ulf
[ -f "$ACT_LIC" ] || { echo "no activated license — run bin/activate-license.sh first" >&2; exit 1; }
[ ! -e "$REPO/Temp/UnityLockfile" ] || { echo "Unity project is already locked" >&2; exit 1; }

echo '=== HIDrogen ==='
EMB=$REPO/Packages/com.thenathannator.hidrogen
LEGACY_EMB=$RUNNER_ROOT/patches/hidrogen-0.5.3-embedded
PATCH=$RUNNER_ROOT/patches/hidrogen-win64-gameinput-guard.patch
HIDROGEN=$(python3 -c 'import json, sys; print(json.load(open(sys.argv[1]))["dependencies"]["com.thenathannator.hidrogen"])' "$REPO/Packages/manifest.json")
PATCH_SHA=
[ ! -e "$EMB" ] || { echo "embedded HIDrogen overrides the manifest: $EMB" >&2; exit 1; }
if [ "$HIDROGEN" = 0.5.3 ]; then
  # Keep the override out of the persistent project between builds.
  if [ -d "$LEGACY_EMB" ]; then
    cp -a "$LEGACY_EMB" "$RUNS/hidrogen-legacy"
  else
    PKG_SRC=$REPO/Library/PackageCache/com.thenathannator.hidrogen@fdda5cf073c6
    [ -d "$PKG_SRC" ] || { echo "stock HIDrogen 0.5.3 is missing from PackageCache" >&2; exit 1; }
    cp -a "$PKG_SRC" "$RUNS/hidrogen-legacy"
  fi
  cleanup_hidrogen() { mv "$EMB" "$RUNS/hidrogen-legacy"; }
  mv "$RUNS/hidrogen-legacy" "$EMB"
  trap cleanup_hidrogen EXIT
  if git -C "$REPO" apply --reverse --check "$PATCH" 2>/dev/null; then
    echo "legacy override already patched"
  else
    git -C "$REPO" apply "$PATCH"
  fi
  PATCH_SHA=$(sha256sum "$PATCH" | cut -d' ' -f1)
  HIDROGEN='stock 0.5.3 + win64-gameinput-guard patch'
else
  cleanup_hidrogen() { :; }
  echo "using manifest dependency $HIDROGEN"
fi

echo '=== entry point + path-map ==='
ENTRY=$REPO/Assets/Editor/YoloWindowsNightly.cs
CSC=$REPO/Assets/csc.rsp
[ ! -e "$ENTRY" ] && [ ! -e "$ENTRY.meta" ] || { echo "existing entry-point metadata: $ENTRY.meta" >&2; exit 1; }
[ ! -e "$CSC" ] && [ ! -e "$CSC.meta" ] || { echo "existing csc.rsp metadata: $CSC.meta" >&2; exit 1; }
cleanup() { cleanup_hidrogen; rm -f "$ENTRY" "$ENTRY.meta" "$CSC" "$CSC.meta"; }
trap cleanup EXIT
if [ -f "$REPO/scripts/YoloWindowsNightly.cs.txt" ]; then
  cp "$REPO/scripts/YoloWindowsNightly.cs.txt" "$ENTRY"
else
  cp "$RUNNER_ROOT/share/YoloWindowsNightly.cs" "$ENTRY"
fi
printf -- '-pathmap:"/work/YARG"=/_/YARG\n' > "$CSC"

GAME=$(git -C "$REPO" rev-parse HEAD)
CORE=$(git -C "$REPO/YARG.Core" rev-parse HEAD)
IMG_ID=$(docker images --no-trunc --format '{{.ID}}' "$IMAGE")

echo "=== building $RUN_ID -> $DATED ==="
SECONDS=0
docker run --rm \
  --name yarg-build-windows --cpus 10 --memory 14g \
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
  ' windows-player -batchmode -nographics -quit \
    -projectPath /work/YARG -buildTarget Win64 \
    -executeMethod YoloWindowsNightly.Build \
    -yoloBuildOutput /output -yoloBuildReceipt /work/runs/build-result.txt \
    -logFile /work/runs/windows-build.log
ELAPSED=$SECONDS
echo "unity exit 0 after ${ELAPSED}s"

echo '=== receipt ==='
RECEIPT=$(cat "$RUNS/build-result.txt")
[ "$RECEIPT" = "StandaloneWindows64" ] || { echo "invalid receipt: $RECEIPT" >&2; exit 1; }
echo "receipt ok: $RECEIPT"

echo '=== player components ==='
for f in YARG.exe YARG_Data UnityPlayer.dll; do
  [ -e "$DATED/$f" ] || { echo "missing player component: $f" >&2; exit 1; }
done
ls -l "$DATED"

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
            raise SystemExit(f"player contains a checkout path: {path.relative_to(root)}")
print("private-path scan ok")
PY

echo '=== build-info.json ==='
python3 - "$DATED/build-info.json" "$RUN_ID" "$GAME" "$CORE" "$IMG_ID" "$ELAPSED" "$HIDROGEN" "$PATCH_SHA" "$RUNS/native-audio.json" <<'PY'
import json, os, sys, uuid, datetime
_, out, run_id, game, core, img, elapsed, hidrogen, patch_sha, audio_report = sys.argv
data = {
    "run_id": run_id,
    "runner": "container-trial (Geisha, yarg-runner)",
    "target": "StandaloneWindows64",
    "build_succeeded": True,
    "game_commit": game,
    "core_commit": core,
    "image": f"yarg-runner:6000.3.5f2-windows {img}",
    "license": "Unity Personal ULF activated in runner home",
    "hidrogen": hidrogen,
    "hidrogen_patch_sha256": patch_sha or None,
    "artifact": f"{run_id}.zip",
    "native_audio": json.load(open(audio_report)),
    "elapsed_seconds": int(elapsed),
    "date": datetime.datetime.now().astimezone().isoformat(timespec="seconds"),
}
tmp = f".{os.path.basename(out)}-{uuid.uuid4().hex}"
with open(os.path.join(os.path.dirname(out), tmp), "w") as f:
    json.dump(data, f, indent=2); f.write("\n")
os.replace(os.path.join(os.path.dirname(out), tmp), out)
print("build-info written")
PY

echo '=== share archive (temp -> sha256 -> atomic rename) ==='
python3 - "$DATED" "$SOURCE_DLL" "$SCRIPT_DIR/verify_windows_audio.py" "$RUNS/native-audio.json" <<'PY'
import hashlib, json, os, pathlib, subprocess, sys, uuid, zipfile
build = pathlib.Path(sys.argv[1]); out = build.parent
EXCLUDED = {"nightly-manifest.json", ".keep", ".deck-install.json", "build-info.json"}
def keep(rel):
    parts = rel.parts
    name = rel.name
    if (name in EXCLUDED or name in {".DS_Store", "__MACOSX", ".git"}
            or name.startswith("._")
            or name.endswith(("_DoNotShip", "_ButDontShipItWithYourGame"))):
        return False
    if any(p == ".git" or p.endswith(("_DoNotShip", "_ButDontShipItWithYourGame")) for p in parts[:-1]):
        return False
    return True
archive = out / f"{build.name}.zip"
tmp = out / (".package-" + uuid.uuid4().hex)
try:
    with zipfile.ZipFile(tmp, "x", compression=zipfile.ZIP_DEFLATED, compresslevel=6) as z:
        for path in sorted(p for p in build.rglob("*") if p.is_file() and not p.is_symlink()):
            rel = path.relative_to(build)
            if keep(rel):
                z.write(path, arcname=pathlib.PurePosixPath(build.name, *rel.parts).as_posix())
    # Inspect the actual ZIP before it can acquire a published filename.
    subprocess.run([sys.executable, sys.argv[3], "--source", sys.argv[2],
                    "--player", str(build), "--archive", str(tmp),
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
ls -l "$OUT_ROOT/$RUN_ID"
