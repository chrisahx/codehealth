"""Offline checks: python3 -B -m unittest discover -s tests -p test_install_script.py."""

import hashlib
import io
import os
from pathlib import Path
import subprocess
import tarfile
import tempfile
import unittest


INSTALLER = Path(__file__).resolve().parents[1] / "install.sh"


class InstallScriptTests(unittest.TestCase):
    def setUp(self):
        self.temp = tempfile.TemporaryDirectory()
        self.addCleanup(self.temp.cleanup)
        self.root = Path(self.temp.name)
        self.tools = self.root / "tools"
        self.tools.mkdir()
        self.assets = self.root / "assets"
        self.assets.mkdir()
        self.destination = self.root / "install with spaces"
        self.log = self.root / "requests"
        self.env = dict(
            os.environ,
            PATH=f"{self.tools}:{os.environ['PATH']}",
            CODEHEALTH_INSTALL_DIR=str(self.destination),
            CODEHEALTH_REPOSITORY_URL="https://example.invalid/owner/repo",
            TEST_ASSETS=str(self.assets),
            TEST_REQUESTS=str(self.log),
            TEST_OS="Linux",
            TEST_ARCH="x86_64",
        )
        self.make_tool("uname", """#!/usr/bin/env bash
if [[ "$1" == -s ]]; then printf '%s' "$TEST_OS"; else printf '%s' "$TEST_ARCH"; fi
""")
        self.make_tool("curl", """#!/usr/bin/env python3
import os, pathlib, shutil, sys
args = sys.argv[1:]
url = next(arg for arg in args if arg.startswith('https://'))
with open(os.environ['TEST_REQUESTS'], 'a') as log:
    log.write(url + '\\n')
if url.endswith('/releases/latest'):
    print('https://example.invalid/owner/repo/releases/tag/v1.2.3', end='')
else:
    source = pathlib.Path(os.environ['TEST_ASSETS']) / url.rsplit('/', 1)[1]
    if not source.exists():
        sys.exit(22)
    shutil.copyfile(source, args[args.index('--output') + 1])
""")

    def make_tool(self, name, content):
        tool = self.tools / name
        tool.write_text(content)
        tool.chmod(0o755)

    def make_release(self, rid="linux-x64", version="v1.2.3", payload=b"new executable\n"):
        asset = f"codehealth-{version}-{rid}.tar.gz"
        archive = self.assets / asset
        with tarfile.open(archive, "w:gz") as tar:
            entry = tarfile.TarInfo("codehealth")
            entry.size = len(payload)
            tar.addfile(entry, io.BytesIO(payload))
        digest = hashlib.sha256(archive.read_bytes()).hexdigest()
        (self.assets / "SHA256SUMS").write_text(f"{digest}  {asset}\n")

    def run_installer(self, *args):
        return subprocess.run(
            ["bash", str(INSTALLER), *args],
            env=self.env,
            capture_output=True,
            text=True,
            timeout=10,
        )

    def assert_installed(self, result):
        self.assertEqual(result.returncode, 0, result.stderr)
        binary = self.destination / "codehealth"
        self.assertEqual(binary.read_bytes(), b"new executable\n")
        self.assertEqual(binary.stat().st_mode & 0o777, 0o755)
        self.assertEqual(list(self.destination.glob(".codehealth.*")), [])

    def test_latest_install_and_update(self):
        self.make_release()
        self.assert_installed(self.run_installer())
        (self.destination / "codehealth").write_text("old executable")
        self.assert_installed(self.run_installer())
        self.assertIn("/releases/latest", self.log.read_text())

    def test_supported_platforms(self):
        for system, architecture, rid in [
            ("Linux", "x86_64", "linux-x64"),
            ("Linux", "aarch64", "linux-arm64"),
            ("Darwin", "x86_64", "osx-x64"),
            ("Darwin", "arm64", "osx-arm64"),
        ]:
            with self.subTest(rid=rid):
                self.env.update(TEST_OS=system, TEST_ARCH=architecture)
                self.make_release(rid, "v2.0.0-rc.1")
                self.assert_installed(self.run_installer("--version", "v2.0.0-rc.1"))
        self.assertNotIn("/releases/latest", self.log.read_text())

    def test_install_directory_option(self):
        self.make_release()
        self.destination = self.root / "custom bin"
        self.assert_installed(self.run_installer("--install-dir", str(self.destination)))

    def test_checksum_failures_preserve_existing_installation(self):
        for checksum in ["0" * 64 + "  codehealth-v1.2.3-linux-x64.tar.gz\n", "", "invalid\n"]:
            with self.subTest(checksum=checksum):
                self.make_release()
                (self.assets / "SHA256SUMS").write_text(checksum)
                self.destination.mkdir(exist_ok=True)
                binary = self.destination / "codehealth"
                binary.write_text("old executable")
                result = self.run_installer()
                self.assertNotEqual(result.returncode, 0)
                self.assertEqual(binary.read_text(), "old executable")

    def test_duplicate_checksums_are_rejected(self):
        self.make_release()
        checksums = self.assets / "SHA256SUMS"
        checksums.write_text(checksums.read_text() * 2)
        self.assertNotEqual(self.run_installer().returncode, 0)
        self.assertFalse(self.destination.exists())

    def test_corrupt_archive_preserves_existing_installation(self):
        self.make_release()
        archive = self.assets / "codehealth-v1.2.3-linux-x64.tar.gz"
        archive.write_bytes(b"not an archive")
        digest = hashlib.sha256(archive.read_bytes()).hexdigest()
        (self.assets / "SHA256SUMS").write_text(f"{digest}  {archive.name}\n")
        self.destination.mkdir()
        binary = self.destination / "codehealth"
        binary.write_text("old executable")
        self.assertNotEqual(self.run_installer().returncode, 0)
        self.assertEqual(binary.read_text(), "old executable")

    def test_download_failure_preserves_existing_installation(self):
        self.destination.mkdir()
        binary = self.destination / "codehealth"
        binary.write_text("old executable")
        self.assertNotEqual(self.run_installer().returncode, 0)
        self.assertEqual(binary.read_text(), "old executable")

    def test_unsupported_platforms_fail_before_downloading(self):
        for system, architecture in [("FreeBSD", "x86_64"), ("Linux", "riscv64")]:
            with self.subTest(system=system, architecture=architecture):
                self.env.update(TEST_OS=system, TEST_ARCH=architecture)
                self.assertNotEqual(self.run_installer().returncode, 0)
                self.assertFalse(self.log.exists())

    def test_bad_arguments_fail_before_downloading(self):
        for args in [("--unknown",), ("--version",), ("--install-dir",), ("--version", "../../bad")]:
            with self.subTest(args=args):
                self.assertNotEqual(self.run_installer(*args).returncode, 0)
                self.assertFalse(self.log.exists())

    def test_help_does_not_download(self):
        result = self.run_installer("--help")
        self.assertEqual(result.returncode, 0)
        self.assertIn("Usage:", result.stdout)
        self.assertFalse(self.log.exists())


if __name__ == "__main__":
    unittest.main()
