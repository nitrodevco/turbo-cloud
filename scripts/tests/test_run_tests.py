"""run_tests.py runs each test in exactly one of its processes."""

from pathlib import Path
import sys
import tempfile
import unittest

sys.path.insert(0, str(Path(__file__).resolve().parents[1]))
import run_tests


def matches(expression, name):
    """dotnet test's filter for the shapes run_tests uses: a|b of ~, or a&b of !~, over FullyQualifiedName."""
    def term(condition):
        negated = "!~" in condition
        value = condition.split("~", 1)[1]
        return (value not in name) if negated else (value in name)

    if expression.startswith("("):
        any_of, _, none_of = expression[1:].partition(")")
        return matches(any_of, name) and all(term(x) for x in none_of.split("&") if x)
    if "|" in expression or "!~" not in expression:
        return any(term(condition) for condition in expression.split("|"))
    return all(term(condition) for condition in expression.split("&"))


SOURCES = {
    "Plugins/UnloadTests.cs": """
namespace Turbo.Tests.Plugins;

[CollectionDefinition("Plugin unload", DisableParallelization = true)]
public class PluginUnloadCollection { }

[Collection("Plugin unload")]
public sealed class UnloadTests : IDisposable { }
""",
    "Plugins/SourceTests.cs": """
namespace Turbo.Tests.Plugins
{
    [Collection("Plugin unload")]
    [Trait("Kind", "slow")]
    public sealed partial class SourceTests { }
}
""",
    "Rooms/SharedTests.cs": """
namespace Turbo.Tests.Rooms;

[CollectionDefinition("Shared room", DisableParallelization = false)]
public class SharedRoomCollection { }

[Collection("Shared room")]
public class SharedTests { }
""",
    "bin/Debug/Copied.cs": """
namespace Turbo.Tests.Copied;

[Collection("Plugin unload")]
public class CopiedTests { }
""",
}


class SerialClassTests(unittest.TestCase):
    def test_finds_the_classes_of_a_collection_that_disables_parallelization(self):
        with tempfile.TemporaryDirectory() as root:
            for name, text in SOURCES.items():
                path = Path(root, name)
                path.parent.mkdir(parents=True, exist_ok=True)
                path.write_text(text, encoding="utf-8")

            self.assertEqual(
                run_tests.serial_classes(root),
                ["Turbo.Tests.Plugins.SourceTests", "Turbo.Tests.Plugins.UnloadTests"],
            )

    def test_finds_the_real_suites_plugin_unload_collection(self):
        classes = run_tests.serial_classes(run_tests.ROOT / "Turbo.Tests")

        self.assertIn("Turbo.Tests.Plugins.PluginUnloadTests", classes)


class FilterTests(unittest.TestCase):
    CLASSES = ["Turbo.Tests.Plugins.PluginUnloadTests", "Turbo.Tests.Rooms.RoomTelemetryTests"]
    NAMES = (
        "Turbo.Tests.Plugins.PluginUnloadTests.A_plugin_unloads",
        "Turbo.Tests.Rooms.RoomTelemetryTests.A_room_reports",
        "Turbo.Tests.Plugins.PluginUnloadTestsHelpers.A_helper",
        "Turbo.Tests.Rooms.RoomChatTests.A_message_is_heard",
    )

    def test_each_test_runs_in_exactly_one_process(self):
        rest, only = run_tests.filters(self.CLASSES)

        for name in self.NAMES:
            with self.subTest(name=name):
                self.assertNotEqual(matches(rest, name), matches(only, name))

    def test_a_class_whose_name_starts_with_a_serial_ones_stays_parallel(self):
        rest, only = run_tests.filters(self.CLASSES)
        name = "Turbo.Tests.Plugins.PluginUnloadTestsHelpers.A_helper"

        self.assertTrue(matches(rest, name))
        self.assertFalse(matches(only, name))


class JobTests(unittest.TestCase):
    SERIAL = ["Turbo.Tests.Plugins.PluginUnloadTests", "Turbo.Tests.Rooms.RoomTelemetryTests"]
    PLUGINS = [f"Turbo.Tests.Plugins.{name}Tests" for name in ("A", "B", "C", "D", "PluginUnload")]
    NAMES = (
        "Turbo.Tests.Plugins.PluginUnloadTests.A_plugin_unloads",
        "Turbo.Tests.Plugins.ATests.One",
        "Turbo.Tests.Plugins.BTests.One",
        "Turbo.Tests.Plugins.CTests.One",
        "Turbo.Tests.Plugins.DTests.One",
        "Turbo.Tests.Plugins.Scheduling.UnlistedTests.One",
        "Turbo.Tests.Web.RouteTests.One",
        "Turbo.Tests.Rooms.RoomTelemetryTests.A_room_reports",
        "Turbo.Tests.Rooms.RoomChatTests.A_message_is_heard",
        "Turbo.Tests.Database.CoreMigrationsTests.One",
        "Turbo.Tests.ANewNamespace.NewTests.One",
        "Turbo.Tests.TopLevelTests.One",
    )

    def test_each_test_runs_in_exactly_one_process_whatever_the_machine(self):
        for cores in (2, 12, 24):
            jobs = run_tests.jobs(self.SERIAL, self.PLUGINS, cores)
            for name in self.NAMES:
                with self.subTest(cores=cores, name=name):
                    self.assertEqual(sum(matches(job.filter, name) for job in jobs), 1)

    def test_a_small_machine_runs_two_processes(self):
        self.assertEqual(len(run_tests.jobs(self.SERIAL, self.PLUGINS, 4)), 2)

    def test_the_plugin_tests_are_shared_out_on_the_workstation_collector(self):
        jobs = [x for x in run_tests.jobs(self.SERIAL, self.PLUGINS, 24) if x.name.startswith("plugins")]

        self.assertEqual(len(jobs), run_tests.PLUGIN_PROCESSES)
        self.assertFalse(any(job.server_gc for job in jobs))

    def test_finds_the_real_suites_plugin_classes(self):
        classes = run_tests.test_classes(run_tests.ROOT / "Turbo.Tests", run_tests.PLUGIN_PREFIXES)

        self.assertIn("Turbo.Tests.Plugins.PluginTemplateTests", classes)
        self.assertIn("Turbo.Tests.Web.PluginWebRoutesTests", classes)


if __name__ == "__main__":
    unittest.main()
