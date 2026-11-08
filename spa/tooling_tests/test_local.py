"""Test portable command construction and cleanup without starting a real server."""

from contextlib import redirect_stdout
import importlib.util
import io
from pathlib import Path
import subprocess
import sys
import tempfile
import unittest
from unittest.mock import Mock, patch


# Import by filename: spa/ does not need to become an installable Python package.
spec = importlib.util.spec_from_file_location("spa_local", Path(__file__).resolve().parents[1] / "local.py")
local = importlib.util.module_from_spec(spec)
spec.loader.exec_module(local)


class LocalCommandsTests(unittest.TestCase):
    def test_environment_keeps_existing_settings_and_coordinates_ports(self):
        with patch.dict(local.os.environ, {"EXISTING_SETTING": "keep", "Frontend__Origin": "old"}):
            values = local.environment(5081, 5174)
        self.assertEqual(values["EXISTING_SETTING"], "keep")
        self.assertEqual(values["API_PROXY_TARGET"], "http://127.0.0.1:5081")
        self.assertEqual(values["Frontend__Origin"], "http://localhost:5174")

    def test_backend_uses_current_python_and_the_existing_helper(self):
        command = local.backend_command(5081, setup=True)
        self.assertEqual(command, [sys.executable, str(local.BACKEND_HELPER), "--port", "5081", "--setup"])

    def test_node_versions_match_the_frontend_engine_requirement(self):
        with patch.object(local, "executable", return_value="node"):
            for version in ("20.19.0", "22.12.0", "24.0.0"):
                with self.subTest(version=version), patch.object(local.subprocess, "check_output", return_value=version):
                    self.assertEqual(local.node_command(), ["node"])
            for version in ("18.20.0", "20.18.0", "21.7.0", "22.11.0"):
                with self.subTest(version=version), patch.object(local.subprocess, "check_output", return_value=version):
                    with self.assertRaisesRegex(RuntimeError, "Node.js"):
                        local.node_command()

    def test_windows_npm_uses_node_and_js_not_cmd_or_a_shell(self):
        with tempfile.TemporaryDirectory(prefix="npm path with spaces ") as folder:
            base = Path(folder)
            wrapper = base / "npm.cmd"
            wrapper.touch()
            cli = base / "node_modules/npm/bin/npm-cli.js"
            cli.parent.mkdir(parents=True)
            cli.touch()
            node = [str(base / "node.exe")]
            with patch.object(local, "WINDOWS", True), patch.object(local, "executable", return_value=str(wrapper)):
                self.assertEqual(local.npm_command(node), [*node, str(cli)])

    def test_posix_npm_follows_the_cli_symlink(self):
        with tempfile.TemporaryDirectory() as folder:
            base = Path(folder)
            cli = base / "npm-cli.js"
            cli.touch()
            wrapper = base / "npm"
            try:
                wrapper.symlink_to(cli)
            except OSError:
                self.skipTest("Creating symlinks is not permitted on this machine.")
            with patch.object(local, "WINDOWS", False), patch.object(local, "executable", return_value=str(wrapper)):
                self.assertEqual(local.npm_command(["node"]), ["node", str(cli)])

    def test_missing_dependencies_produce_setup_guidance(self):
        with tempfile.TemporaryDirectory() as folder, patch.object(local, "FRONTEND", Path(folder)):
            with self.assertRaisesRegex(RuntimeError, "make setup-frontend"):
                local.vite_command(["node"], "build")

    def test_clean_removes_generated_files_but_keeps_source_lock_settings_and_database(self):
        with tempfile.TemporaryDirectory(prefix="frontend path with spaces ") as folder:
            frontend = Path(folder)
            keep = [frontend / "src/App.jsx", frontend / "package-lock.json", frontend / ".env.local", frontend / "test.db"]
            for path in keep:
                path.parent.mkdir(parents=True, exist_ok=True)
                path.write_text("preserve this\n")
            for name in local.GENERATED:
                path = frontend / name
                path.mkdir()
                (path / "generated.txt").write_text("remove this\n")
            with patch.object(local, "FRONTEND", frontend), redirect_stdout(io.StringIO()):
                local.clean()
                local.clean()  # Repeated clean must also succeed.
            self.assertTrue(all(not (frontend / name).exists() for name in local.GENERATED))
            self.assertTrue(all(path.read_text() == "preserve this\n" for path in keep))

    def test_clean_does_not_follow_a_generated_directory_symlink(self):
        with tempfile.TemporaryDirectory() as folder:
            base = Path(folder)
            frontend = base / "frontend"
            frontend.mkdir()
            outside = base / "outside"
            outside.mkdir()
            sentinel = outside / "keep.txt"
            sentinel.write_text("keep")
            try:
                (frontend / "node_modules").symlink_to(outside, target_is_directory=True)
            except OSError:
                self.skipTest("Creating symlinks is not permitted on this machine.")
            with patch.object(local, "FRONTEND", frontend), redirect_stdout(io.StringIO()):
                local.clean()
            self.assertEqual(sentinel.read_text(), "keep")
            self.assertFalse((frontend / "node_modules").is_symlink())

    def test_failure_to_start_second_server_stops_the_first(self):
        process = Mock()
        with patch.object(local.subprocess, "Popen", side_effect=[process, OSError("cannot start")]), patch.object(local, "stop_process") as stop:
            with self.assertRaises(OSError):
                local.run_servers([["backend"], ["frontend"]], {})
            stop.assert_called_once_with(process)

    def test_a_server_exiting_stops_both_servers(self):
        first, second = Mock(), Mock()
        first.poll.return_value = 1
        with patch.object(local.subprocess, "Popen", side_effect=[first, second]), patch.object(local, "stop_process") as stop, redirect_stdout(io.StringIO()):
            with self.assertRaisesRegex(RuntimeError, "server stopped"):
                local.run_servers([["backend"], ["frontend"]], {})
            self.assertEqual(stop.call_count, 2)

    def test_interrupt_stops_both_servers(self):
        first, second = Mock(), Mock()
        first.poll.return_value = None
        second.poll.return_value = None
        with patch.object(local.subprocess, "Popen", side_effect=[first, second]), patch.object(local.time, "sleep", side_effect=KeyboardInterrupt), patch.object(local, "stop_process") as stop, redirect_stdout(io.StringIO()):
            with self.assertRaises(KeyboardInterrupt):
                local.run_servers([["backend"], ["frontend"]], {})
            self.assertEqual(stop.call_count, 2)

    def test_windows_shutdown_falls_back_to_killing_the_process_tree(self):
        process = Mock(pid=123)
        process.poll.return_value = None
        process.wait.side_effect = [subprocess.TimeoutExpired("server", 5), 0]
        with patch.object(local, "WINDOWS", True), patch.object(local.signal, "CTRL_BREAK_EVENT", 1, create=True), patch.object(local.subprocess, "run") as run:
            local.stop_process(process)
        self.assertEqual(run.call_args.args[0], ["taskkill", "/PID", "123", "/T", "/F"])

    def test_windows_shutdown_has_a_deadline_even_if_taskkill_fails(self):
        process = Mock(pid=123)
        process.poll.return_value = None
        process.wait.side_effect = subprocess.TimeoutExpired("server", 5)
        with patch.object(local, "WINDOWS", True), patch.object(local.signal, "CTRL_BREAK_EVENT", 1, create=True), patch.object(local.subprocess, "run"):
            with self.assertRaisesRegex(RuntimeError, "Could not stop server"):
                local.stop_process(process)

    def test_cleanup_still_attempts_both_servers_if_stopping_one_fails(self):
        first, second = Mock(), Mock()
        first.poll.return_value = 1
        with patch.object(local.subprocess, "Popen", side_effect=[first, second]), patch.object(local, "stop_process", side_effect=[RuntimeError("stop failed"), None]) as stop, redirect_stdout(io.StringIO()):
            with self.assertRaisesRegex(RuntimeError, "Server cleanup failed"):
                local.run_servers([["backend"], ["frontend"]], {})
            self.assertEqual(stop.call_count, 2)

    @unittest.skipIf(local.WINDOWS, "POSIX process groups are not available on Windows.")
    def test_posix_shutdown_signals_the_entire_group_and_escalates_on_timeout(self):
        process = Mock(pid=123)
        process.wait.side_effect = [subprocess.TimeoutExpired("server", 5), 0]
        with patch.object(local, "WINDOWS", False), patch.object(local.os, "killpg") as kill:
            local.stop_process(process)
        self.assertEqual(kill.call_args_list[0].args, (123, local.signal.SIGTERM))
        self.assertEqual(kill.call_args_list[1].args, (123, local.signal.SIGKILL))


if __name__ == "__main__":
    unittest.main()
