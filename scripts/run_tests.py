"""Run Turbo.Tests the quick way: the serial collections in a process of their own beside the rest.

One dotnet test is one test process, and xUnit starts the collections marked DisableParallelization
(they watch a plugin's code unload, which other tests' garbage would disturb) only once every
parallel test has finished, then runs them alone: 40 s at the end of every run. Here they run in a
second process from the start, so the run ends with the longer of the two (176 s to 120 s on 24
cores).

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
import re
import subprocess
import sys
import threading
from pathlib import Path

ROOT = Path(__file__).resolve().parents[1]
PROJECT = "Turbo.Tests/Turbo.Tests.csproj"
NO_ANALYZERS = ("-p:RunAnalyzers=false", "-p:EnforceCodeStyleInBuild=false")

_DEFINITION = re.compile(r'\[CollectionDefinition\(\s*"([^"]+)"\s*,\s*DisableParallelization\s*=\s*true\s*\)\]')
_MEMBER = re.compile(r'\[Collection\(\s*"([^"]+)"\s*\)\]\s*(?:\[[^\]]*\]\s*)*(?:\w+\s+)*?class\s+(\w+)')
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


def _test(filter_expression, extra):
    command = ["dotnet", "test", PROJECT, "--no-build"]
    if filter_expression:
        command += ["--filter", filter_expression]
    return command + list(extra)


def _run_pair(rest, only, extra):
    """The parallel run streamed, the serial one beside it, its output shown when it ends."""
    serial = subprocess.Popen(_test(only, extra), cwd=ROOT, stdout=subprocess.PIPE,
                              stderr=subprocess.STDOUT, text=True, encoding="utf-8", errors="replace")
    serial_output = []
    reader = threading.Thread(target=lambda: serial_output.extend(serial.stdout), daemon=True)
    reader.start()

    parallel_code = subprocess.run(_test(rest, extra), cwd=ROOT, check=False).returncode
    serial_code = serial.wait()
    reader.join()

    print("\n--- The serial collections, in their own process ---", flush=True)
    sys.stdout.write("".join(serial_output))
    return parallel_code or serial_code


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

    return _run_pair(*filters(classes), extra)


if __name__ == "__main__":
    sys.exit(main())
