"""scripts/ploi/update.sh: a hotel the installer didn't set up, updated as one version and from the panel's files, with
repositories of its own and small programs in the place of .NET and Node.js."""

import json
import os
from pathlib import Path
import shutil
import signal
import subprocess
import tempfile
import time
import unittest


SCRIPTS = Path(__file__).resolve().parents[1]

DOTNET = """#!/usr/bin/env bash
set -eu
case "$1" in
  --version) echo 11.0.100 ;;
  publish) while [ "$1" != --output ]; do shift; done; mkdir -p "$2"; touch "$2/Turbo.Main.dll" ;;
  *) [ "$2" != backup ] || [ "${4:-}" = --check ] || touch "$3" ;;
esac
"""

# What the panel's and the site's own scripts/ploi/deploy.sh leave behind.
BUILD = """
set -eu
cd "$(dirname "$0")/../.."
mkdir -p dist/assets
cp version dist/index.html
"""


@unittest.skipIf(os.name == "nt", "the scripts are for Linux")
@unittest.skipUnless(all(map(shutil.which, ("flock", "jq", "xz"))), "needs flock, jq and xz")
class PloiUpdateTests(unittest.TestCase):
    def setUp(self):
        self.root = Path(tempfile.mkdtemp(prefix="turbo-ploi-"))
        self.addCleanup(shutil.rmtree, self.root, ignore_errors=True)
        self.program("home/.dotnet/dotnet", DOTNET)
        self.program("home/.node/bin/node", "#!/bin/sh\necho 24\n")
        self.program("bin/getent", f"#!/bin/sh\necho hotel:x:1:1::{self.root}/home:/bin/bash\n")
        self.environment = {
            "PATH": f"{self.root}/bin:{os.environ['PATH']}",
            "HOME": str(self.root / "home"),
            "GIT_CONFIG_GLOBAL": str(self.root / "gitconfig"),
        }
        (self.root / "gitconfig").write_text("[user]\nname = Test\nemail = test@example.com\n[init]\ndefaultBranch = main\n")

        for part in ("turbo-admin", "turbo-web"):
            self.git(None, "init", "--quiet", str(self.root / part))
            self.program(f"{part}/scripts/ploi/deploy.sh", BUILD)
        self.server = self.root / "turbo-cloud"
        self.git(None, "init", "--quiet", str(self.server))
        shutil.copytree(SCRIPTS / "ploi", self.server / "scripts" / "ploi")
        (self.server / "scripts" / "linux").mkdir()
        shutil.copy(SCRIPTS / "linux" / "deploy.sh", self.server / "scripts" / "linux")
        (self.server / ".gitignore").write_text(".env\n.deploy/\n")
        (self.server / ".gitmodules").write_text(
            "".join(
                f'[submodule "{part}"]\npath = {part}\nurl = {self.root / part}\n'
                for part in ("turbo-admin", "turbo-web")
            )
        )

        self.first = self.version("one")
        self.site = self.root / "ws.example.com"
        self.git(None, "clone", "--quiet", str(self.server), str(self.site))
        (self.site / ".env").write_text(
            "TURBO_DB_DATABASE=test\nTURBO_ADMIN_ENABLED=true\nTURBO_WEB_ENABLED=true\n"
        )
        self.deploys = self.site / ".deploy"

    def program(self, path, text):
        file = self.root / path
        file.parent.mkdir(parents=True, exist_ok=True)
        file.write_text(text)
        file.chmod(0o755)

    def git(self, tree, *arguments):
        where = ["-C", str(tree)] if tree else []
        return subprocess.run(
            ["git", *where, *arguments],
            env=self.environment,
            check=True,
            capture_output=True,
            text=True,
        ).stdout.strip()

    def commit(self, tree, text):
        (tree / "version").write_text(text)
        # Without what would take the panel and the site out again, whose folders are empty here.
        self.git(tree, "add", ".", ":!turbo-admin", ":!turbo-web")
        self.git(tree, "commit", "--quiet", "-m", text)
        return self.git(tree, "rev-parse", "HEAD")

    def version(self, text):
        """A version of the hotel: the server's commit, with the panel and the site that it goes with."""
        for part in ("turbo-admin", "turbo-web"):
            commit = self.commit(self.root / part, text)
            self.git(self.server, "update-index", "--add", "--cacheinfo", f"160000,{commit},{part}")
        return self.commit(self.server, text)

    def update(self, *options):
        return subprocess.run(
            ["bash", str(self.site / "scripts" / "ploi" / "update.sh"), *options],
            env=self.environment,
            stdin=subprocess.DEVNULL,
            stdout=subprocess.PIPE,
            stderr=subprocess.STDOUT,
            text=True,
            timeout=60,
        )

    def deploy_server(self):
        """Ploi's own deploy of the server alone, as every hotel there had before."""
        self.git(self.site, "pull", "--quiet", "origin", "main")
        subprocess.run(
            ["bash", str(self.site / "scripts" / "ploi" / "deploy.sh")],
            env=self.environment,
            check=True,
            capture_output=True,
            timeout=60,
        )

    def listen(self):
        with (self.root / "daemon.log").open("w") as log:
            daemon = subprocess.Popen(
                ["bash", str(self.site / "scripts" / "ploi" / "update.sh"), "--listen"],
                env=self.environment,
                stdin=subprocess.DEVNULL,
                stdout=log,
                stderr=subprocess.STDOUT,
                start_new_session=True,
            )

        def stop():
            try:
                os.killpg(daemon.pid, signal.SIGKILL)
            except ProcessLookupError:
                pass
            daemon.wait(10)

        self.addCleanup(stop)
        return daemon

    def status(self):
        try:
            return json.loads((self.deploys / "updates" / "status.json").read_text())
        except FileNotFoundError:
            return None

    def wait_for(self, what, condition):
        until = time.monotonic() + 30
        while time.monotonic() < until:
            if (status := self.status()) and condition(status):
                return status
            time.sleep(0.1)
        self.fail(f"{what}: {self.status()}\n{(self.root / 'daemon.log').read_text()}")

    def ask(self, kind):
        request = self.deploys / "updates" / "request.json"
        request.with_suffix(".new").write_text(json.dumps({"kind": kind, "anyway": False, "by": "Ada"}))
        request.with_suffix(".new").rename(request)

    def live(self):
        """The version of the server's release, and of the pages nginx serves."""
        release = (self.deploys / "current").resolve().name.split("-")[1]
        pages = (self.deploys / "www" / part / "current" / "index.html" for part in ("panel", "site"))
        return [
            self.git(self.site, "log", "-1", "--format=%s", release),
            *(page.read_text() if page.exists() else None for page in pages),
        ]

    def test_a_deploy_puts_the_server_the_panel_and_the_site_live_as_one_version(self):
        self.commit(self.root / "turbo-admin", "a panel no server goes with yet")

        first = self.update()

        self.assertEqual(0, first.returncode, first.stdout)
        self.assertEqual(["one", "one", "one"], self.live())
        self.assertFalse(self.status()["listens"], "nothing is there to do what the panel asks for")

        self.version("two")
        second = self.update()

        self.assertEqual(0, second.returncode, second.stdout)
        self.assertEqual(["two", "two", "two"], self.live())

    def test_the_daemon_takes_over_a_hotel_that_ploi_deployed_and_updates_it_when_the_panel_asks(self):
        self.deploy_server()
        second = self.version("two")

        daemon = self.listen()
        # Its first build says it has the newest: what the repositories have comes after it.
        status = self.wait_for("the first round", lambda it: it["last"] and it["version"]["state"] == "available")

        self.assertTrue(status["listens"])
        self.assertEqual((self.first, second), (status["version"]["live"], status["version"]["newest"]))
        self.assertEqual(["one", "one", "one"], self.live(), "the panel and the site that go with the server that is live")

        self.ask("update")
        status = self.wait_for("the update", lambda it: it["last"]["by"] == "Ada")

        self.assertEqual("updated", status["last"]["outcome"])
        self.assertEqual("current", status["version"]["state"])
        self.assertEqual(["two", "two", "two"], self.live())

        daemon.send_signal(signal.SIGTERM)
        daemon.wait(10)
        self.assertFalse(self.status()["listens"], "the panel asks nothing of a daemon that is gone")

    def test_a_hotel_that_updates_by_itself_does_so_without_being_asked(self):
        self.assertEqual(0, self.update().returncode)
        (self.deploys / "updates" / "settings.json").write_text('{"automatic":true,"at":null}')
        self.version("two")

        self.listen()
        self.wait_for("the update", lambda it: it["listens"] and it["version"]["commitCount"] == 0 and not it["running"])

        self.assertEqual(["two", "two", "two"], self.live())

    def test_only_one_daemon_listens(self):
        self.assertEqual(0, self.update().returncode)
        self.listen()
        self.wait_for("the daemon", lambda it: it["listens"])

        second = self.update("--listen")

        self.assertEqual(1, second.returncode, second.stdout)
        self.assertTrue(self.status()["listens"], "the first one still does")

    def test_a_release_that_something_else_put_live_is_what_the_panel_shows(self):
        self.assertEqual(0, self.update().returncode)
        second = self.version("two")
        self.deploy_server()

        self.listen()
        status = self.wait_for("the round", lambda it: it["listens"])

        self.assertEqual(second, status["version"]["live"])
        self.assertFalse(status["version"]["restarts"], "only the panel and the site are behind")

    def test_a_hotel_of_the_installers_has_its_folders_beside_each_other(self):
        hotel = self.root / "srv"
        for name, part in (("turbo-cloud", "server"), ("turbo-admin", "panel"), ("turbo-web", "site")):
            self.git(None, "clone", "--quiet", str(self.root / name), str(hotel / part))
        (hotel / "server" / "appsettings.Production.json").write_text('{"ConnectionString":"test"}')
        (self.root / "turbo.conf").write_text(
            f'TURBO_DIR="{hotel}"\nTURBO_USER="$(id -un)"\nPARTS="server panel site"\n'
            + "".join(
                f'{part}_REPO="{self.root / name}"\n{part}_BRANCH={branch}\n'
                for name, part, branch in (
                    ("turbo-cloud", "SERVER", "stable"),
                    ("turbo-admin", "PANEL", "main"),
                    ("turbo-web", "SITE", "main"),
                )
            )
        )
        self.environment["TURBO_CONF"] = str(self.root / "turbo.conf")
        self.version("two")

        deploy = subprocess.run(
            ["bash", str(hotel / "server" / "scripts" / "linux" / "deploy.sh")],
            env=self.environment,
            capture_output=True,
            text=True,
            timeout=60,
        )

        self.assertEqual(0, deploy.returncode, deploy.stdout + deploy.stderr)
        self.site, self.deploys = hotel / "server", hotel / "server" / ".deploy"
        self.assertEqual("current", self.status()["version"]["state"])
        self.assertTrue((self.deploys / "current" / "Turbo.Main.dll").exists())
        for part in ("panel", "site"):
            self.assertEqual("two", (hotel / "www" / part / "current" / "index.html").read_text())

    def test_only_the_parts_that_the_environment_turns_on_are_there(self):
        (self.site / ".env").write_text("TURBO_DB_DATABASE=test\nTURBO_ADMIN_ENABLED=true\n")

        self.assertEqual(0, self.update().returncode)

        self.assertEqual(["one", "one", None], self.live())
        self.assertNotIn("TURBO_DB", (self.deploys / "state" / "hotel.conf").read_text())


if __name__ == "__main__":
    unittest.main()
