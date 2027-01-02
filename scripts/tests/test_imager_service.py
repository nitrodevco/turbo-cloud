"""scripts/imager/serve.mjs: the imager's service, with small programs in the place of imagers."""

import json
import os
from pathlib import Path
import shutil
import signal
import socket
import subprocess
import tempfile
import threading
import time
import unittest
from urllib.request import urlopen


SERVE = Path(__file__).resolve().parents[1] / "imager" / "serve.mjs"

# Answers with what it is and what it was told, as the real one draws.
IMAGER = """
import { createServer } from 'node:http';
const { IMAGER_PORT, IMAGER_FIGUREDATA_URL, IMAGER_TEMPLATES_URL, IMAGER_CACHE_MB, IMAGER_BADGE_PARTS } = process.env;
createServer((request, response) => {
    if (request.url === '/crash') process.exit(3);
    const answer = () => response.end(JSON.stringify({ name: 'NAME', pid: process.pid, figures: IMAGER_FIGUREDATA_URL,
        templates: IMAGER_TEMPLATES_URL, cache: IMAGER_CACHE_MB, badges: IMAGER_BADGE_PARTS }));
    request.url === '/slow' ? setTimeout(answer, 1500) : answer();
}).listen(Number(IMAGER_PORT), '127.0.0.1');
setInterval(() => {}, 1000);
"""

BROKEN = "console.error('The imager could not start: Error: it has no figures'); process.exit(1);"


# What the hotel says an imager draws from (ImagerSettings).
SETTINGS = {
    "IMAGER_TEMPLATES_URL": "/srv/assets/bundled/templates/%libname%.nitro",
    "IMAGER_FIGUREDATA_URL": "http://127.0.0.1:8090/gamedata/figuredata_json/0",
    "IMAGER_BADGE_PARTS": "http://127.0.0.1:8090/gamedata/badgeparts_json/0",
    "IMAGER_CACHE_MB": "64",
}


def free_port():
    with socket.socket() as taken:
        taken.bind(("127.0.0.1", 0))
        return taken.getsockname()[1]


@unittest.skipUnless(shutil.which("node"), "needs Node.js")
@unittest.skipIf(os.name == "nt", "stops the service with a signal")
class ImagerServiceTests(unittest.TestCase):
    def setUp(self):
        self.folder = Path(tempfile.mkdtemp(prefix="turbo-imager-"))
        self.addCleanup(shutil.rmtree, self.folder, ignore_errors=True)
        self.port = free_port()
        self.requests = 0
        self.service = None
        self.addCleanup(self.stop)

    def start(self, serve=SERVE):
        environment = {"PATH": os.environ["PATH"], "HOME": str(self.folder), "IMAGER_PORT": str(self.port)}
        self.service = subprocess.Popen(
            ["node", str(serve), str(self.folder)], env=environment, stdout=subprocess.DEVNULL, stderr=subprocess.DEVNULL
        )

    def stop(self):
        if self.service and self.service.poll() is None:
            self.service.send_signal(signal.SIGTERM)
            self.service.wait(15)

    def build(self, name, program=IMAGER):
        dist = self.folder / name / "dist"
        dist.mkdir(parents=True)
        (dist / "main.js").write_text(program.replace("NAME", name))
        (self.folder / name / "package.json").write_text('{"type":"module"}')

    def want(self, name, **more):
        self.requests += 1
        request = f"request-{self.requests}"
        wanted = {"request": request, "build": name, "commit": name, "settings": SETTINGS, **more}
        (self.folder / "wanted.new").write_text(json.dumps(wanted))
        os.replace(self.folder / "wanted.new", self.folder / "wanted.json")
        return request

    def state(self):
        try:
            return json.loads((self.folder / "state.json").read_text())
        except FileNotFoundError:
            return {}

    def until(self, reached, seconds=25):
        end = time.monotonic() + seconds
        while time.monotonic() < end:
            state = self.state()
            if reached(state):
                return state
            time.sleep(0.05)
        self.fail(f"It did not come to that: {json.dumps(self.state(), indent=1)}")

    def dealt_with(self, request):
        return self.until(lambda state: state.get("request") == request)

    def ask(self, path="/"):
        with urlopen(f"http://127.0.0.1:{self.port}{path}", timeout=10) as answer:
            return json.load(answer)

    def test_it_waits_for_the_first_build_and_gives_it_the_hotels_settings(self):
        self.start()
        self.assertIsNone(self.until(lambda state: state.get("seenAt"))["running"])

        self.build("one")
        (self.folder / ".env").write_text("IMAGER_CACHE_MB=8\nIMAGER_PORT=1\n")
        state = self.dealt_with(self.want("one"))

        self.assertIsNone(state["failed"])
        self.assertEqual("one", state["running"]["commit"])
        self.assertEqual(f"127.0.0.1:{self.port}", state["running"]["address"])
        said = self.ask()
        # As the hotel gives them, with what the .env has over them, and this service's own environment over both.
        self.assertEqual(SETTINGS["IMAGER_FIGUREDATA_URL"], said["figures"])
        self.assertEqual(SETTINGS["IMAGER_BADGE_PARTS"], said["badges"])
        self.assertEqual(SETTINGS["IMAGER_TEMPLATES_URL"], said["templates"])
        self.assertEqual("8", said["cache"])

    def test_a_new_build_takes_over_without_a_request_lost(self):
        self.build("one")
        self.build("two")
        self.want("one")
        self.start()
        self.until(lambda state: state.get("running"))
        answers, failures, done = [], [], threading.Event()

        def keep_asking():
            while not done.is_set():
                try:
                    answers.append(self.ask()["name"])
                except OSError as error:
                    failures.append(error)

        slow = []
        asking = [threading.Thread(target=keep_asking) for _ in range(3)]
        asking.append(threading.Thread(target=lambda: slow.append(self.ask("/slow")["name"])))
        for each in asking:
            each.start()
        self.dealt_with(self.want("two"))
        time.sleep(0.5)
        done.set()
        for each in asking:
            each.join()

        self.assertEqual([], failures)
        self.assertEqual(["one"], slow)
        self.assertEqual({"one", "two"}, set(answers))
        self.assertEqual("two", self.ask()["name"])

    def test_a_build_that_does_not_start_leaves_the_one_before_also_after_a_restart(self):
        self.build("one")
        self.build("broken", BROKEN)
        self.want("one")
        self.start()
        self.until(lambda state: state.get("running"))
        before = self.ask()["pid"]

        state = self.dealt_with(self.want("broken"))
        self.assertIn("it has no figures", state["failed"])
        self.assertEqual("one", state["running"]["commit"])
        self.assertEqual(before, self.ask()["pid"])

        self.stop()
        self.assertIsNone(self.state()["seenAt"])
        self.assertIsNone(self.state()["running"])
        self.start()
        state = self.until(lambda state: state.get("running"))
        self.assertEqual("one", state["running"]["commit"])
        self.assertIn("it has no figures", state["failed"])

    def test_asked_again_for_the_same_build_it_starts_it_anew(self):
        self.build("one")
        self.want("one")
        self.start()
        self.until(lambda state: state.get("running"))
        before = self.ask()["pid"]

        self.dealt_with(self.want("one"))
        time.sleep(0.5)

        self.assertNotEqual(before, self.ask()["pid"])

    def test_turned_off_it_draws_no_more_until_it_is_turned_on(self):
        self.build("one")
        self.want("one", run=True)
        self.start()
        self.until(lambda state: state.get("running"))
        slow = []
        asking = threading.Thread(target=lambda: slow.append(self.ask("/slow")["name"]))
        asking.start()
        time.sleep(0.5)

        state = self.dealt_with(self.want("one", run=False))

        self.assertIsNone(state["running"])
        self.assertIsNone(state["failed"])
        asking.join()
        self.assertEqual(["one"], slow)
        with self.assertRaises(OSError):
            self.ask()

        # Also once the service was started again, as it is with the server.
        self.stop()
        self.start()
        self.until(lambda state: state.get("seenAt"))
        time.sleep(2)
        self.assertIsNone(self.state()["running"])

        self.dealt_with(self.want("one", run=True))
        self.assertEqual("one", self.ask()["name"])

    def test_one_that_ends_is_started_again(self):
        self.build("one")
        self.want("one")
        self.start()
        self.until(lambda state: state.get("running"))
        before = self.ask()["pid"]

        with self.assertRaises(OSError):
            self.ask("/crash")

        self.until(lambda state: not state.get("running"))
        self.until(lambda state: state.get("running"))
        self.assertNotEqual(before, self.ask()["pid"])
        self.assertTrue(any("ended by itself (3)" in line for line in self.state()["log"]))

    def test_an_update_of_the_server_brings_another_version_of_it(self):
        installed = self.folder / "server"
        shutil.copytree(SERVE.parent, installed)
        self.start(installed / SERVE.name)
        self.until(lambda state: state.get("seenAt"))

        with (installed / SERVE.name).open("a") as file:
            file.write("// Newer.\n")

        # What keeps it running starts the new one.
        self.assertEqual(0, self.service.wait(20))
        self.assertIsNone(self.state()["seenAt"])

    def test_one_that_could_not_start_yet_is_tried_again(self):
        # As while the hotel is still starting, which the imager reads its figures from.
        self.build("one", BROKEN)
        request = self.want("one")
        self.start()
        self.assertIn("it has no figures", self.dealt_with(request)["failed"])

        (self.folder / "one" / "dist" / "main.js").write_text(IMAGER.replace("NAME", "one"))

        state = self.until(lambda state: state.get("running"))
        self.assertIsNone(state["failed"])

    def test_it_waits_for_the_settings_an_older_server_did_not_give(self):
        self.build("one")
        self.want("one", settings=None, hotel="http://127.0.0.1:8090")
        self.start()
        self.until(lambda state: state.get("seenAt"))
        time.sleep(2)
        self.assertIsNone(self.state()["request"])

        self.assertIsNone(self.dealt_with(self.want("one"))["failed"])
        self.assertEqual("one", self.ask()["name"])


if __name__ == "__main__":
    unittest.main()
