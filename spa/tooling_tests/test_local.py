"""Test portable command construction and cleanup without starting a real server."""

from contextlib import redirect_stdout
import importlib.util
import io
import json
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
        command = local.backend_command(5081)
        self.assertEqual(command, [sys.executable, str(local.BACKEND_HELPER), "--port", "5081"])

    def test_backend_preparation_preserves_the_setup_key_and_creates_no_admin(self):
        backend = Mock(PROJECT=Path("backend/ITPE3200.Api/ITPE3200.Api.csproj"))
        result = subprocess.CompletedProcess([], 0, stdout='//BEGIN\n{"InitialSetup:Key":"operator-key","Jwt:Key":"private-signing-key-//END-suffix"}\n//END\n')
        output = io.StringIO()
        with patch.dict(local.os.environ, {}, clear=True), patch.object(local, "executable", return_value="dotnet"), patch.object(local, "load_backend_helper", return_value=backend), patch.object(local.subprocess, "run", side_effect=[result, subprocess.CompletedProcess([], 0)]) as run, redirect_stdout(output):
            local.setup_backend()
        backend.configure_secrets.assert_called_once()
        backend.setup.assert_not_called()
        self.assertEqual(run.call_count, 2)  # Read configuration, then build; no account-creation HTTP call.
        self.assertIn("operator-key", output.getvalue())
        self.assertNotIn("private-signing-key", output.getvalue())

    def test_backend_preparation_generates_only_a_missing_private_setup_key(self):
        backend = Mock(PROJECT=Path("backend/ITPE3200.Api/ITPE3200.Api.csproj"))
        result = subprocess.CompletedProcess([], 0, stdout='//BEGIN\n{}\n//END\n')
        with patch.dict(local.os.environ, {}, clear=True), patch.object(local, "executable", return_value="dotnet"), patch.object(local, "load_backend_helper", return_value=backend), patch.object(local.secrets, "token_urlsafe", return_value="fresh-setup-key"), patch.object(local.subprocess, "run", side_effect=[result, subprocess.CompletedProcess([], 0), subprocess.CompletedProcess([], 0)]) as run, redirect_stdout(io.StringIO()):
            local.setup_backend()
        self.assertEqual(json.loads(run.call_args_list[1].kwargs["input"]), {"InitialSetup:Key": "fresh-setup-key"})
        backend.setup.assert_not_called()

    def test_setup_prints_the_environment_override_that_the_api_will_actually_use(self):
        backend = Mock(PROJECT=Path("backend/ITPE3200.Api/ITPE3200.Api.csproj"))
        result = subprocess.CompletedProcess([], 0, stdout='//BEGIN\n{"InitialSetup:Key":"stored-key"}\n//END\n')
        output = io.StringIO()
        with (
            patch.dict(local.os.environ, {"INITIALSETUP__KEY": "environment-key"}, clear=True),
            patch.object(local, "executable", return_value="dotnet"),
            patch.object(local, "load_backend_helper", return_value=backend),
            patch.object(local.subprocess, "run", side_effect=[result, subprocess.CompletedProcess([], 0)]) as run,
            redirect_stdout(output),
        ):
            local.setup_backend()
        self.assertIn("environment-key", output.getvalue())
        self.assertNotIn("stored-key", output.getvalue())
        self.assertEqual(run.call_count, 2)

    def test_reset_deletes_only_the_named_local_database_and_sqlite_sidecars(self):
        with tempfile.TemporaryDirectory() as folder:
            database = Path(folder) / "subapp2-automated.db"
            removed = [Path(str(database) + suffix) for suffix in ("", "-wal", "-shm", "-journal")]
            kept = [Path(folder) / "other.db", Path(folder) / "subapp2-automated.db.bak"]
            for path in [*removed, *kept]:
                path.write_text("fixture")
            with patch.object(local, "LOCAL_DATABASE", database), redirect_stdout(io.StringIO()):
                local.reset_database()
                local.reset_database()
            self.assertTrue(all(not path.exists() for path in removed))
            self.assertTrue(all(path.read_text() == "fixture" for path in kept))

    def test_reset_refuses_an_unexpected_directory_before_deleting_any_file(self):
        with tempfile.TemporaryDirectory() as folder:
            database = Path(folder) / "subapp2-automated.db"
            database.write_text("keep if reset cannot complete")
            Path(str(database) + "-wal").mkdir()
            with patch.object(local, "LOCAL_DATABASE", database):
                with self.assertRaisesRegex(RuntimeError, "found a directory"):
                    local.reset_database()
            self.assertTrue(database.is_file())

    def test_reset_requires_stopping_the_running_app_before_deletion(self):
        with patch.object(local.sys, "argv", ["local.py", "reset"]), patch.object(local, "check_port", side_effect=RuntimeError("Port is already in use")), patch.object(local, "reset_database") as reset:
            with self.assertRaisesRegex(RuntimeError, "Port is already in use"):
                local.main()
            reset.assert_not_called()

    def test_clean_backend_build_keeps_source_database_and_other_projects(self):
        with tempfile.TemporaryDirectory() as folder:
            backend = Path(folder)
            for project in local.BACKEND_PROJECTS:
                for name in ("bin", "obj"):
                    path = backend / project / name
                    path.mkdir(parents=True)
                    (path / "generated").touch()
                (backend / project / "keep.csproj").touch()
            other = backend / "OtherProject/bin"
            other.mkdir(parents=True)
            database = backend / "ITPE3200.Api/subapp2-automated.db"
            database.touch()
            with patch.object(local, "BACKEND_HELPER", backend / "local.py"), redirect_stdout(io.StringIO()):
                local.clean_backend_build()
            for project in local.BACKEND_PROJECTS:
                self.assertFalse((backend / project / "bin").exists())
                self.assertFalse((backend / project / "obj").exists())
                self.assertTrue((backend / project / "keep.csproj").exists())
            self.assertTrue(database.exists())
            self.assertTrue(other.exists())

    def test_clean_run_orders_reset_cleanup_manual_setup_and_startup(self):
        actions = []
        with (
            patch.object(local.sys, "argv", ["local.py", "clean-run"]),
            patch.object(local, "check_port"),
            patch.object(local, "node_command", return_value=["node"]),
            patch.object(local, "npm_command", return_value=["npm"]),
            patch.object(local, "executable", return_value="dotnet"),
            patch.object(local, "reset_database", side_effect=lambda: actions.append("reset")),
            patch.object(local, "clean", side_effect=lambda: actions.append("clean frontend")),
            patch.object(local, "clean_backend_build", side_effect=lambda: actions.append("clean backend")),
            patch.object(local.subprocess, "run", side_effect=lambda *a, **kw: actions.append("install frontend")),
            patch.object(local, "setup_backend", side_effect=lambda: actions.append("prepare manual setup")),
            patch.object(local, "vite_command", return_value=["node", "vite"]),
            patch.object(local, "run_servers", side_effect=lambda *a: actions.append("run")),
            redirect_stdout(io.StringIO()),
        ):
            local.main()
        self.assertEqual(actions, ["reset", "clean frontend", "clean backend", "install frontend", "prepare manual setup", "run"])

    def test_clean_run_checks_prerequisites_before_deleting_local_data(self):
        with patch.object(local.sys, "argv", ["local.py", "clean-run"]), patch.object(local, "check_port"), patch.object(local, "node_command", return_value=["node"]), patch.object(local, "executable", side_effect=RuntimeError("Cannot find dotnet")), patch.object(local, "reset_database") as reset:
            with self.assertRaisesRegex(RuntimeError, "Cannot find dotnet"):
                local.main()
            reset.assert_not_called()

    def test_clean_run_does_not_start_servers_if_dependency_installation_fails(self):
        with patch.object(local.sys, "argv", ["local.py", "clean-run"]), patch.object(local, "check_port"), patch.object(local, "node_command", return_value=["node"]), patch.object(local, "npm_command", return_value=["npm"]), patch.object(local, "executable", return_value="dotnet"), patch.object(local, "reset_database"), patch.object(local, "clean"), patch.object(local, "clean_backend_build"), patch.object(local.subprocess, "run", side_effect=subprocess.CalledProcessError(1, "npm")), patch.object(local, "run_servers") as run:
            with self.assertRaises(subprocess.CalledProcessError):
                local.main()
            run.assert_not_called()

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


class MvcCommandsTests(unittest.TestCase):
    def setUp(self):
        folder = tempfile.TemporaryDirectory()
        self.addCleanup(folder.cleanup)
        self.web = Path(folder.name) / "mvc"
        (self.web / "Properties").mkdir(parents=True)
        (self.web / "Properties/launchSettings.json").write_text(json.dumps({
            "profiles": {"https": {"applicationUrl": "https://localhost:7207;http://localhost:5175"}},
        }), encoding="utf-8")
        (self.web / "appsettings.Development.json").write_text(json.dumps({
            "ConnectionStrings": {"DefaultConnection": f"Data Source={local.MVC_DATABASE_NAME}"},
        }), encoding="utf-8")
        self.database = self.web / local.MVC_DATABASE_NAME
        self.database.write_text("development data")

    def test_mvc_reset_only_deletes_its_development_database_and_sidecars(self):
        sidecar = self.database.with_name(f"{self.database.name}-wal")
        sidecar.touch()
        spa_database = self.web.parent / "subapp2-automated.db"
        other_mvc_database = self.web / "itpe3200-assessment.db"
        for path in (spa_database, other_mvc_database):
            path.write_text("keep")
        with (
            patch.dict(local.os.environ, {}, clear=True), patch.object(local, "MVC_WEB", self.web),
            patch.object(local, "check_port") as check_port, redirect_stdout(io.StringIO()),
        ):
            local.mvc_action("reset-mvc", "dotnet")
        self.assertEqual([call.args[0] for call in check_port.call_args_list], [7207, 5175])
        self.assertFalse(self.database.exists())
        self.assertFalse(sidecar.exists())
        self.assertEqual([path.read_text() for path in (spa_database, other_mvc_database)], ["keep", "keep"])

    def test_mvc_reset_rejects_database_override(self):
        with (
            patch.dict(local.os.environ, {"ConnectionStrings__DefaultConnection": "Data Source=other.db"}, clear=True),
            patch.object(local, "MVC_WEB", self.web),
        ):
            with self.assertRaisesRegex(RuntimeError, "database override"):
                local.mvc_action("reset-mvc", "dotnet")
        self.assertEqual(self.database.read_text(), "development data")

    def test_mvc_clean_run_preserves_database_when_build_fails(self):
        with (
            patch.dict(local.os.environ, {}, clear=True), patch.object(local, "MVC_WEB", self.web),
            patch.object(local, "check_port"),
            patch.object(local.subprocess, "run", side_effect=[None, subprocess.CalledProcessError(1, "build")]) as run,
        ):
            with self.assertRaises(subprocess.CalledProcessError):
                local.mvc_action("clean-run-mvc", "dotnet")
        self.assertEqual([call.args[0][1] for call in run.call_args_list], ["clean", "build"])
        self.assertEqual(self.database.read_text(), "development data")


if __name__ == "__main__":
    unittest.main()
