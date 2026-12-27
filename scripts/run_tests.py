"""Run Turbo.Tests the quick way: split over several test processes that run side by side.

One dotnet test is one process, and in it the plugin tests hold up every other test: waiting for a
plugin's code to unload forces full garbage collections (AssemblyMemoryLoader.WaitForUnloadAsync),
1,700 of them a run, and each stops the whole process. Here the plugin tests have processes of
their own, on the workstation collector, whose collections of a small heap cost a quarter of the
CPU time; the rest is split by namespace and stays on the server's. The collections marked
DisableParallelization, which xUnit would run alone at the very end, run beside them all. A machine
with fewer than 12 cores runs two processes, those collections and everything else.

--no-analyzers builds as CI's test shards do (a rebuild after a change to Turbo.Primitives' API:
76 s to 26 s). It pays only while nothing else builds: the next build with them (the IDE, the
debugger's, the quality gate) recompiles every project, about 35 s, even with no change.

    python scripts/run_tests.py                         # the whole suite
    python scripts/run_tests.py --filter RoomChatTests  # one process, as dotnet test --filter
    python scripts/run_tests.py --no-analyzers          # built without the analyzers
    python scripts/run_tests.py -- --logger trx         # what follows -- goes to each dotnet test

Exits non-zero when the build or either process fails.
"""

import argparse
import os
import re
import subprocess
import sys
import threading
import time
from pathlib import Path
from typing import NamedTuple

ROOT = Path(__file__).resolve().parents[1]
PROJECT = "Turbo.Tests/Turbo.Tests.csproj"
NO_ANALYZERS = ("-p:RunAnalyzers=false", "-p:EnforceCodeStyleInBuild=false")

_DEFINITION = re.compile(r'\[CollectionDefinition\(\s*"([^"]+)"\s*,\s*DisableParallelization\s*=\s*true\s*\)\]')
_MEMBER = re.compile(r'\[Collection\(\s*"([^"]+)"\s*\)\]\s*(?:\[[^\]]*\]\s*)*(?:\w+\s+)*?class\s+(\w+)')
_TEST = re.compile(r"^\s*\[(?:Fact|Theory)\b", re.MULTILINE)
_CLASS = re.compile(r"^(?: {4})?public (?:\w+ )*class (\w+)", re.MULTILINE)
_COUNTS = re.compile(r"Failed: +(\d+), Passed: +(\d+), Skipped: +(\d+)")
_NAMESPACE = re.compile(r"^\s*namespace\s+([\w.]+)\s*[;{]", re.MULTILINE)


def serial_classes(tests_dir):
    """The full names of the test classes in a collection that disables parallelization, sorted."""
    sources = {path: path.read_text(encoding="utf-8") for path in Path(tests_dir).rglob("*.cs")
               if not {"bin", "obj"} & set(path.parts)}
    serial = {name for text in sources.values() for name in _DEFINITION.findall(text)}
    classes = set()

    for text in sources.values():
        namespace = _NAMESPACE.search(text)
        for collection, name in _MEMBER.findall(text):
            if collection in serial:
                classes.add(f"{namespace.group(1)}.{name}" if namespace else name)

    return sorted(classes)


def filters(classes):
    """The dotnet test filters of the parallel run (every other test) and the serial one (these)."""
    # The trailing dot: a class's tests, not another class whose name begins with this one's.
    rest = "&".join(f"FullyQualifiedName!~{name}." for name in classes)
    only = "|".join(f"FullyQualifiedName~{name}." for name in classes)
    return rest, only


class Job(NamedTuple):
    """One test process: what it runs, how many tests at once, and on which collector."""

    name: str
    filter: str
    threads: int | None = None
    server_gc: bool = True


# Whose tests load and unload plugins, and how many processes share them.
PLUGIN_PREFIXES = ("Turbo.Tests.Plugins.", "Turbo.Tests.Web.")
PLUGIN_PROCESSES = 3
# The other processes by name prefix; what no prefix here or above matches runs in one more.
GROUPS = {
    "rooms": ("Turbo.Tests.Rooms.",),
    "data": ("Turbo.Tests.Admin.", "Turbo.Tests.Catalog.", "Turbo.Tests.Achievements.",
             "Turbo.Tests.Database.", "Turbo.Tests.Gamedata."),
}
# How many tests each runs at once, as a share of the cores. They add up to more than all of them:
# a plugin test mostly waits, and the processes do not end together.
SHARES = {"plugins": 1 / 6, "rooms": 5 / 12, "data": 1 / 4, "rest": 1 / 4}
CORES_TO_SPLIT = 12


def test_classes(tests_dir, prefixes):
    """The full names of the top-level classes with tests in the namespaces of prefixes, sorted."""
    classes = set()
    for path in Path(tests_dir).rglob("*.cs"):
        if {"bin", "obj"} & set(path.parts):
            continue
        text = path.read_text(encoding="utf-8")
        namespace = _NAMESPACE.search(text)
        if namespace and f"{namespace.group(1)}.".startswith(prefixes) and _TEST.search(text):
            classes.update(f"{namespace.group(1)}.{name}" for name in _CLASS.findall(text))

    return sorted(classes)


def _any_of(names):
    return "(" + "|".join(f"FullyQualifiedName~{name}" for name in names) + ")"


def _none_of(names):
    return "".join(f"&FullyQualifiedName!~{name}" for name in names)


def jobs(serial, plugin_classes, cores):
    """The test processes. Each test is in exactly one: the last plugin process and the one for the
    rest take what the others leave, so a class or namespace nobody listed still runs."""
    rest, only = filters(serial)
    if cores < CORES_TO_SPLIT:
        return [Job("parallel", rest), Job("serial", only, server_gc=False)]

    # The trailing dot, as in filters.
    serial = [f"{name}." for name in serial]
    shared = [name for name in (f"{x}." for x in plugin_classes) if name not in serial]
    parts = [part for part in (shared[i::PLUGIN_PROCESSES] for i in range(PLUGIN_PROCESSES - 1)) if part]
    plugins = [_any_of(part) + _none_of(serial) for part in parts]
    plugins.append(_any_of(PLUGIN_PREFIXES) + _none_of([x for part in parts for x in part] + serial))
    listed = [*PLUGIN_PREFIXES, *(prefix for group in GROUPS.values() for prefix in group)]
    threads = {name: max(2, round(cores * share)) for name, share in SHARES.items()}

    return [
        *(Job(f"plugins {i}", expression, threads["plugins"], server_gc=False)
          for i, expression in enumerate(plugins, 1)),
        *(Job(name, _any_of(prefixes) + _none_of(serial), threads[name])
          for name, prefixes in GROUPS.items()),
        Job("rest", _none_of(listed + serial)[1:], threads["rest"]),
        Job("serial", only, server_gc=False),
    ]


def _test(filter_expression, extra, threads=None):
    command = ["dotnet", "test", PROJECT, "--no-build"]
    if filter_expression:
        command += ["--filter", filter_expression]
    command += extra
    if threads:
        command += ([] if "--" in extra else ["--"]) + [f"xUnit.MaxParallelThreads={threads}"]
    return command


def _run(all_jobs, extra):
    """Every job at once, each one's output printed whole when it ends, and a line for them all."""
    started = time.monotonic()
    printing = threading.Lock()
    results = {}

    def run(job):
        env = os.environ | {"DOTNET_gcServer": "1" if job.server_gc else "0"}
        done = subprocess.run(_test(job.filter, extra, job.threads), cwd=ROOT, env=env, check=False,
                              stdout=subprocess.PIPE, stderr=subprocess.STDOUT, text=True,
                              encoding="utf-8", errors="replace")
        with printing:
            results[job.name] = (done.returncode, _COUNTS.search(done.stdout))
            print(f"\n--- {job.name} ({time.monotonic() - started:.0f} s) ---", flush=True)
            sys.stdout.write(done.stdout)

    threads = [threading.Thread(target=run, args=(job,)) for job in all_jobs]
    for thread in threads:
        thread.start()
    for thread in threads:
        thread.join()

    failed, passed, skipped = (sum(int(counts.group(i)) for _, counts in results.values() if counts)
                               for i in (1, 2, 3))
    print(f"\nThe whole suite: failed {failed}, passed {passed}, skipped {skipped}, "
          f"in {time.monotonic() - started:.0f} s", flush=True)

    # A process that never said what it ran is a failure too: nothing checked its tests.
    broken = [job.name for job in all_jobs if results.get(job.name, (1, None))[0] or not results[job.name][1]]
    if broken:
        print(f"Failed: {', '.join(broken)}", flush=True)
    return 1 if broken else 0


def main(argv=None):
    args = sys.argv[1:] if argv is None else argv
    extra = args[args.index("--") + 1:] if "--" in args else []
    parser = argparse.ArgumentParser(description=__doc__.split("\n", 1)[0])
    parser.add_argument("--filter", help="run these tests only, in one process")
    parser.add_argument("--no-analyzers", action="store_true",
                        help="build without the analyzers (the next build with them recompiles all)")
    parser.add_argument("--no-build", action="store_true", help="run what was built last")
    options = parser.parse_args(args[:args.index("--")] if "--" in args else args)

    if not options.no_build:
        build = ["dotnet", "build", PROJECT] + (list(NO_ANALYZERS) if options.no_analyzers else [])
        if code := subprocess.run(build, cwd=ROOT, check=False).returncode:
            return code

    if options.filter:
        return subprocess.run(_test(options.filter, extra), cwd=ROOT, check=False).returncode

    classes = serial_classes(ROOT / "Turbo.Tests")
    if not classes:
        return subprocess.run(_test(None, extra), cwd=ROOT, check=False).returncode

    plugin_classes = test_classes(ROOT / "Turbo.Tests", PLUGIN_PREFIXES)
    return _run(jobs(classes, plugin_classes, os.cpu_count() or 1), extra)


if __name__ == "__main__":
    sys.exit(main())
