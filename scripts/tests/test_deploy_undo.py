"""scripts/ploi/deploy.sh: what a deploy that fails leaves behind, with a small program in the place of the server."""

import os
from pathlib import Path
import shutil
import signal
import socket
import subprocess
import tempfile
import time
import unittest


PLOI = Path(__file__).resolve().parents[1] / "ploi"

# In the place of `dotnet Turbo.Main.dll ...`, run in a release's folder. Its database is the file `database`, and the
# file `starts` in a release is what that version does to the artwork as it starts, and whether it gets there.
DOTNET = """#!/usr/bin/env bash
set -eu
if [ "$1" = --version ]; then echo 11.0.100; exit; fi
shift
case "${1:-}" in
  backup) [ "${3:-}" = --check ] || cp "$HOME/database" "$2" ;;
  restore) cp "$2" "$HOME/database" ;;
  migrate) [ "${2:-}" = --status ] || basename "$PWD" >"$HOME/database" ;;
  check-plugins) ;;
  *)
    . ./starts
    exec python3 -c '
import socket, sys, time
server = socket.create_server(("127.0.0.1", int(sys.argv[1])))
while True: server.accept()[0].close()
' "$TURBO_WS_PORT" Turbo.Main
    ;;
esac
"""

# What ImageLibraryMove does, with a new picture and another version of one.
MOVES = """
cd "$TURBO_ASSETS_PATH"
if [ -d images/catalog ]; then
  mkdir -p c_images/catalogue
  mv images/catalog/* c_images/catalogue/
  rmdir images/catalog
  echo new >bundled/furniture/new.nitro
  echo newer >bundled/furniture/chair.nitro.part
  mv bundled/furniture/chair.nitro.part bundled/furniture/chair.nitro
fi
"""


@unittest.skipIf(os.name == "nt", "the scripts are for Linux")
@unittest.skipUnless(shutil.which("flock"), "needs flock")
class DeployUndoTests(unittest.TestCase):
    def setUp(self):
        self.site = Path(tempfile.mkdtemp(prefix="turbo-deploy-"))
        self.addCleanup(shutil.rmtree, self.site, ignore_errors=True)
        shutil.copytree(PLOI, self.site / "scripts" / "ploi")

        dotnet = self.site / ".dotnet" / "dotnet"
        dotnet.parent.mkdir()
        dotnet.write_text(DOTNET)
        dotnet.chmod(0o755)
        (self.site / "database").write_text("old\n")
        (self.site / ".env").write_text("TURBO_DB_DATABASE=test\n")

        self.deploys = self.site / ".deploy"
        self.assets = self.deploys / "shared" / "assets"
        self.write("images/catalog/header.gif", "header")
        self.write("bundled/furniture/chair.nitro", "chair")
        self.write(".media/tags.json", "{}")
        self.before = self.artwork()

        with socket.socket() as taken:
            taken.bind(("127.0.0.1", 0))
            port = taken.getsockname()[1]
        self.environment = {
            "PATH": os.environ["PATH"],
            "HOME": str(self.site),
            "DOTNET_ROOT": str(dotnet.parent),
            "TURBO_WS_PORT": str(port),
            "TURBO_ASSETS_PATH": str(self.assets),
        }
        self.release("old", "")
        (self.deploys / "current").symlink_to(self.deploys / "releases" / "old")

    def write(self, path, text):
        file = self.assets / path
        file.parent.mkdir(parents=True, exist_ok=True)
        file.write_text(text)

    def artwork(self):
        """What the server finds in the folder: each file, and each folder as None."""
        return {
            str(path.relative_to(self.assets)): path.read_text() if path.is_file() else None
            for path in self.assets.rglob("*")
            if path.relative_to(self.assets).parts[0] != ".before-updates"
        }

    def release(self, name, starts):
        folder = self.deploys / "releases" / name
        folder.mkdir(parents=True)
        (folder / "Turbo.Main.dll").touch()
        (folder / "starts").write_text(starts)
        (self.deploys / "built").write_text(name + "\n")

    def run_script(self, script, *arguments):
        return subprocess.run(
            ["bash", *([str(self.site / "scripts" / "ploi" / script)] if script else []), *arguments],
            cwd=self.site,
            env=self.environment,
            stdout=subprocess.PIPE,
            stderr=subprocess.STDOUT,
            text=True,
            timeout=60,
        )

    def start_daemon(self):
        """Starts the server again whenever it ends, as systemd and Ploi do."""
        start = self.site / "scripts" / "ploi" / "start.sh"
        daemon = subprocess.Popen(
            ["bash", "-c", f'while :; do bash "{start}"; sleep 0.2; done'],
            env=self.environment,
            stdout=subprocess.DEVNULL,
            stderr=subprocess.DEVNULL,
            start_new_session=True,
        )

        def stop():
            os.killpg(daemon.pid, signal.SIGKILL)
            daemon.wait(10)

        self.addCleanup(stop)
        until = time.monotonic() + 15
        while time.monotonic() < until:
            with socket.socket() as probe:
                if probe.connect_ex(("127.0.0.1", int(self.environment["TURBO_WS_PORT"]))) == 0:
                    return
            time.sleep(0.1)
        self.fail("The old version did not start.")

    def live(self):
        return (self.deploys / "current").resolve().name

    def test_a_version_that_does_not_come_up_leaves_the_artwork_as_it_was(self):
        self.start_daemon()
        self.release("new", MOVES + "exit 1\n")

        said = self.run_script("deploy.sh", "--live", "--now")

        self.assertEqual(said.returncode, 1, said.stdout)
        self.assertIn("The version before it is live again", said.stdout)
        self.assertEqual(self.live(), "old")
        self.assertEqual((self.site / "database").read_text(), "old\n")
        self.assertEqual(self.artwork(), self.before)

    def test_a_deploy_that_was_cut_off_is_undone_with_the_artwork_before_the_next_start(self):
        self.release("new", MOVES)
        self.start_daemon()
        self.assertEqual(self.run_script("deploy.sh", "--live", "--now").returncode, 0)
        self.assertNotEqual(self.artwork(), self.before)
        backup = next((self.deploys / "backups").iterdir())

        # As the note is while the new version isn't up yet, and a power cut ends all of it.
        (self.deploys / "undo").write_text(
            f"backup {backup}\nwith {self.deploys}/releases/new\n"
            f"link {self.deploys}/current {self.deploys}/releases/old\n"
        )
        pid = (self.deploys / "turbo.pid").read_text()
        os.kill(int(pid), signal.SIGKILL)
        until = time.monotonic() + 15
        while (self.deploys / "undo").exists() and time.monotonic() < until:
            time.sleep(0.1)

        self.assertEqual(self.live(), "old")
        self.assertEqual(self.artwork(), self.before)

    def test_going_back_by_hand_brings_the_artwork_of_that_backup(self):
        self.release("new", MOVES)
        self.run_script("deploy.sh", "--live", "--now")
        # It wasn't running, so nothing started the new one: what it would do.
        subprocess.run(["bash", "-c", "set -eu\n" + MOVES], env=self.environment, check=True)
        backup = next((self.deploys / "backups").iterdir())

        said = self.run_script(
            "", "-ec", f'. scripts/ploi/lib.sh; turbo_load_env; turbo_put_back_assets "{backup}"'
        )

        self.assertEqual(said.returncode, 0, said.stdout)
        self.assertEqual(self.artwork(), self.before)

    def test_the_artwork_is_kept_as_long_as_the_backups(self):
        self.environment["TURBO_KEEP_BACKUPS"] = "2"

        for name in ("1", "2", "3"):
            self.release(name, "")
            self.assertEqual(self.run_script("deploy.sh", "--live", "--now").returncode, 0)

        backups = sorted(x.name.removesuffix(".sql.gz") for x in (self.deploys / "backups").iterdir())
        kept = sorted(x.name for x in (self.assets / ".before-updates").iterdir())

        self.assertEqual([x.split("-before-")[1] for x in backups], ["2", "3"])
        self.assertEqual(kept, backups)

    def test_a_disk_without_hard_links_does_not_stop_an_update(self):
        tools = self.site / "tools"
        tools.mkdir()
        (tools / "cp").write_text(
            f'#!/bin/sh\ncase "$1" in -al) echo "cp: no hard links here" >&2; exit 1 ;; esac\nexec {shutil.which("cp")} "$@"\n'
        )
        (tools / "cp").chmod(0o755)
        self.environment["PATH"] = f"{tools}:{self.environment['PATH']}"
        self.release("new", "")

        said = self.run_script("deploy.sh", "--live", "--now")

        self.assertEqual(said.returncode, 0, said.stdout)
        self.assertIn("The artwork can't be kept as it is now", said.stdout)
        self.assertEqual(self.live(), "new")
        self.assertEqual(list((self.assets / ".before-updates").iterdir()), [])


if __name__ == "__main__":
    unittest.main()
