"""Exercise the real Windows CLI in an isolated profile, without opening a pet."""
import ctypes
from ctypes import wintypes
import json
from pathlib import Path
import shutil
import subprocess
import sys
import tempfile
import unittest
import uuid

ROOT = Path(__file__).resolve().parents[1]


@unittest.skipUnless(sys.platform == "win32", "Requires Windows .NET Framework")
class DesktopTests(unittest.TestCase):
    @classmethod
    def setUpClass(cls):
        tmp = tempfile.TemporaryDirectory(prefix="xiaoba-test-")
        cls.addClassCleanup(tmp.cleanup)
        root = Path(tmp.name)
        src = root / "desktop"
        shutil.copytree(ROOT / "desktop", src)
        cls.channel = "Local\\XiaobaTest-" + uuid.uuid4().hex
        cls.home = root / "profile"
        (src / "Profile.cs").write_text(
            'namespace XiaobaDesktop { internal static class Profile { '
            f'internal const string Home = @"{cls.home}"; '
            f'internal const string Channel = @"{cls.channel}"; '
            '}}', encoding="utf-8")
        subprocess.run(["powershell.exe", "-NoProfile", "-NonInteractive", "-ExecutionPolicy",
                        "Bypass", "-File", str(src / "build.ps1")], check=True, capture_output=True, timeout=45)
        cls.exe = root / "outputs/xiaoba/desktop/XiaobaDesktop.exe"
        cls.kernel = ctypes.WinDLL("kernel32", use_last_error=True)
        cls.kernel.CreateMutexW.argtypes = (ctypes.c_void_p, wintypes.BOOL, wintypes.LPCWSTR)
        cls.kernel.CreateEventW.argtypes = (ctypes.c_void_p, wintypes.BOOL, wintypes.BOOL, wintypes.LPCWSTR)
        cls.kernel.CreateMutexW.restype = cls.kernel.CreateEventW.restype = wintypes.HANDLE
        cls.kernel.ReleaseMutex.argtypes = cls.kernel.CloseHandle.argtypes = (wintypes.HANDLE,)
        cls.kernel.WaitForSingleObject.argtypes = (wintypes.HANDLE, wintypes.DWORD)
        # Stand in for a running GUI. No production mutex, messages or configuration are touched.
        mutex = cls.kernel.CreateMutexW(None, True, cls.channel)
        if not mutex:
            raise ctypes.WinError(ctypes.get_last_error())
        cls.addClassCleanup(cls.kernel.CloseHandle, mutex)
        cls.addClassCleanup(cls.kernel.ReleaseMutex, mutex)

    def invoke(self, *args, data=b"", code=0):
        inbox = self.home / "inbox"
        before = set(inbox.glob("*.json"))
        result = subprocess.run([str(self.exe), *args], input=data, capture_output=True, timeout=8)
        self.assertEqual(result.returncode, code, result.stderr)
        after = set(inbox.glob("*.json")) - before
        self.assertFalse(list(inbox.glob("*.tmp")))
        self.assertEqual(len(after), int(code == 0 and args[0] != "--play"))
        if after:
            return json.loads(after.pop().read_text(encoding="utf-8"))

    def test_completion_minimal_data(self):
        session = str(uuid.uuid4())
        payload = dict(session_id=session, hook_event_name="Stop", last_assistant_message="PRIVATE", cwd="PRIVATE")
        notice = self.invoke("--codex-stop", data=json.dumps(payload).encode())
        self.assertEqual(notice["threadId"], session)
        self.assertNotIn("PRIVATE", str(notice))
        self.assertIsNone(self.invoke("--codex-stop", data=b'{"session_id":"../../bad"}')["threadId"])
        self.invoke("--codex-stop", data=b'{"hook_event_name":"Start"}', code=2)

    def test_utf8_and_legacy(self):
        payload = {"source": "构建", "title": "完成", "text": "第一行\n第二行"}
        notice = self.invoke("--notify-json", data=json.dumps(payload, ensure_ascii=False).encode())
        self.assertEqual(notice["text"], "第一行\n第二行")
        self.assertEqual(notice["state"], "review")
        normal = self.invoke("--notify", "构建", "完成", "内容", "waiting", "--url", "https://example.com/")
        self.assertEqual(normal["url"], "https://example.com/")
        self.assertEqual(normal["state"], "waiting")

    def test_reject_invalid(self):
        for body in [b"[]", b"{", b" " * 32769, b"\xff",
                     b'{"source":"a","title":"b","state":"bogus"}',
                     b'{"source":"a","title":"b","url":"file:///c:/test"}',
                     b'{"source":"Codex","title":"b","threadId":"fake"}']:
            self.invoke("--notify-json", data=body, code=2)
        self.invoke("--notify", "a", "b", "c", "--url", "codex://threads/id", code=2)
        self.invoke("--play", "unknown", code=2)

    def test_action_signal(self):
        event = self.kernel.CreateEventW(None, False, False, self.channel + "-Play-nap")
        self.assertTrue(event)
        self.addCleanup(self.kernel.CloseHandle, event)
        self.invoke("--play", "nap")
        self.assertEqual(self.kernel.WaitForSingleObject(event, 100), 0)


if __name__ == "__main__":
    unittest.main()
