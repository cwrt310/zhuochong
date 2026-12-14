"""Build production and a private, noninteractive Windows review harness."""
from pathlib import Path
import os
import ctypes
import shutil
import subprocess
import sys
import tempfile
import time
import unittest
import uuid

ROOT = Path(__file__).resolve().parents[1]
SHELL = ["powershell.exe", "-NoProfile", "-NonInteractive", "-ExecutionPolicy", "Bypass", "-File"]


@unittest.skipUnless(sys.platform == "win32", "Requires Windows WPF")
class RuntimeTests(unittest.TestCase):
    @classmethod
    def setUpClass(cls):
        # WPF's pack URIs are sensitive to '#' in redirected Windows temp paths.
        temp = tempfile.TemporaryDirectory(prefix="xiaoba-runtime-", dir=ROOT)
        def cleanup():
            for _ in range(20):
                try:
                    temp.cleanup()
                    return
                except PermissionError:
                    time.sleep(.25)
            temp.cleanup()
        cls.addClassCleanup(cleanup)
        root = Path(temp.name) / "pet[1]"
        src = root / "desktop"
        shutil.copytree(ROOT / "desktop", src)
        cls.home = root / "profile"
        cls.exe = root / "outputs/xiaoba/desktop/XiaobaDesktop.exe"
        cls.src = src
        result = subprocess.run(SHELL+[str(src/"build.ps1")], capture_output=True, timeout=40)
        if result.returncode or cls.exe.stat().st_size < 1000000:
            raise RuntimeError(f"Bracketed path build failed: {result.stdout} {result.stderr}")
        (src/"Profile.cs").write_text(
            'namespace XiaobaDesktop { internal static class Profile { '
            f'internal static readonly string Home = @"{cls.home}"; '
            fr'internal static readonly string Channel = @"Local\XiaobaTest-{uuid.uuid4().hex}"; '
            '}}', encoding="utf-8")
        program = src / "Program.cs"
        code = program.read_text(encoding="utf-8-sig")
        assert code.count("int Main(") == 1
        program.write_text(code.replace("int Main(", "int RunCli("), encoding="utf-8")
        shutil.copy2(ROOT / "tests/RuntimeChecks.cs", src)
        result = subprocess.run(SHELL+[str(src/"build.ps1")], capture_output=True, timeout=40)
        if result.returncode:
            raise RuntimeError(f"Harness build failed: {result.stdout} {result.stderr}")

    def check_runtime(self, name):
        args = [str(self.exe), name]
        if os.getenv("XIAOBA_RENDER_DIR"):
            dest = Path(os.environ["XIAOBA_RENDER_DIR"]).resolve()
            dest.mkdir(exist_ok=True, parents=True)
            args.append(str(dest))
        run = subprocess.run(args, capture_output=True, timeout=100)
        self.assertEqual(run.returncode, 0, (run.stdout,run.stderr))
        print(run.stdout.decode(errors="replace"))

    def test_messages(self):
        self.check_runtime("mail")

    def test_geometry_and_mood(self):
        self.check_runtime("motion")

    def test_long_messages(self):
        self.check_runtime("layout")

    def test_pipes(self):
        for args in [["--play", "nap"], ["--codex-stop"]]:
            stamp = self.home/"child.ready"
            release = self.home/"child.ready.release"
            done = self.home/"child.ready.done"
            kernel = ctypes.WinDLL("kernel32", use_last_error=True)
            kernel.OpenProcess.restype = ctypes.c_void_p
            child = None
            try:
                result = subprocess.run([str(self.exe)]+args, input=b'{"hook_event_name":"Stop"}',
                                        capture_output=True, timeout=5)
                self.assertEqual(result.returncode, 0)
                for _ in range(80):
                    if stamp.exists():
                        break
                    time.sleep(.03)
                self.assertTrue(stamp.exists() and not done.exists(), "sender pipes must close before the GUI")
                child = kernel.OpenProcess(0x100000, False, int(stamp.read_text()))
                self.assertTrue(child)
            finally:
                release.touch()
                if child:
                    try:
                        self.assertEqual(kernel.WaitForSingleObject(ctypes.c_void_p(child), 5000), 0)
                    finally:
                        kernel.CloseHandle(ctypes.c_void_p(child))
                for _ in range(100):
                    if done.exists():
                        break
                    time.sleep(.04)
                time.sleep(.15)
                for path in (stamp, release, done):
                    path.unlink(missing_ok=True)


if __name__ == "__main__":
    unittest.main()
