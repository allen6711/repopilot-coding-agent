"""Replay retrieval on a disposable pgvector instance using committed inputs."""

import argparse
import hashlib
import io
import json
import os
from pathlib import Path
import platform
import subprocess
import tempfile
import zipfile


ROOT = Path(__file__).resolve().parents[1]
PROJECT = "tests/integration/RepoPilot.IntegrationTests/RepoPilot.IntegrationTests.csproj"
INPUTS = ["evals/tasks", "evals/fixtures/sample-dotnet-api", "evals/fixtures/sample-dotnet-billing"]
IMAGE = "pgvector/pgvector:pg17"


def command(*args):
    return subprocess.check_output(args, cwd=ROOT, text=True).strip()


def digest(files):
    sha = hashlib.sha256()
    for name, data in sorted(files):
        sha.update(name.encode() + b"\0" + hashlib.sha256(data).digest())
    return sha.hexdigest()


def snapshot(revision, folder):
    data = subprocess.check_output(
        ["git", "archive", "--format=zip", revision, "--", *INPUTS], cwd=ROOT
    )
    with zipfile.ZipFile(io.BytesIO(data)) as archive:
        archive.extractall(folder)
        return {
            path: digest((name, archive.read(name)) for name in archive.namelist()
                         if name.startswith(path + "/") and not name.endswith("/"))
            for path in INPUTS
        }


def clean_revision():
    edits = command("git", "status", "--porcelain", "--", "src", "tests/integration",
                    "scripts", "specs", "*.props", "*.targets", *INPUTS)
    if edits:
        raise SystemExit("Commit the benchmark inputs and implementation before measuring.")
    return command("git", "rev-parse", "HEAD")


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("directory", type=Path, help="New results directory")
    parser.add_argument("--no-restore", action="store_true", help="Use previously restored packages")
    args = parser.parse_args()
    out = args.directory.resolve()
    revision = clean_revision()
    out.mkdir(parents=True, exist_ok=False)
    with tempfile.TemporaryDirectory(prefix="repopilot-inputs-") as folder:
        inputs = snapshot(revision, folder)
        env = dict(os.environ, REPOPILOT_REQUIRE_DOCKER="1", REPOPILOT_REPLAY_OUTPUT=str(out),
                   REPOPILOT_REPLAY_INPUTS=str(Path(folder) / "evals"))
        subprocess.run(["dotnet", "test", PROJECT, "--nologo", "--filter",
                        "FullyQualifiedName~RetrievalReplayTests", "-p:UseSharedCompilation=false",
                        *(["--no-restore"] if args.no_restore else [])], cwd=ROOT, check=True, env=env)

    if revision != clean_revision():
        raise SystemExit("The checkout changed during collection. Discard this pass.")
    image = json.loads(command("docker", "image", "inspect", IMAGE))[0]
    manifest = {
        "format": 1,
        "source": revision,
        "inputsSha256": inputs,
        "dotnetSdk": command("dotnet", "--version"),
        "platform": [platform.system(), platform.machine()],
        "docker": command("docker", "version", "--format", "{{.Server.Version}}"),
        "databaseImage": IMAGE,
        "databaseDigests": image["RepoDigests"],
        "databaseArchitecture": image["Architecture"],
        "concurrency": 1,
        "sha256": {name: hashlib.sha256((out / name).read_bytes()).hexdigest()
                   for name in ["retrieval.json", "replay.json"]},
    }
    (out / "manifest.json").write_text(json.dumps(manifest, indent=2) + "\n", encoding="utf-8")
    report = json.loads((out / "retrieval.json").read_bytes())
    print(f"Hit@5: {report['relevantFileInTopFive']}/{report['taskSetSize']}  {out}")


if __name__ == "__main__":
    main()
