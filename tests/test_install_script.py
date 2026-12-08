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
PAYLOAD = b'''#!/usr/bin/env bash
set -euo pipefail
cd "$(dirname "$0")"
if [[ "$1" == --version ]]; then echo 1.2.3; exit; fi
if [[ -f libtree-sitter.so ]]; then extension=so; else extension=dylib; fi
test -s "libtree-sitter.$extension"
test -s "libtree-sitter-c-sharp.$extension"
cat > /dev/null
echo '{"schemaVersion":2,"results":[]}'
'''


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
    print(url.rsplit('/', 1)[0] + '/tag/v1.2.3', end='')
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

    def make_release(self, rid="linux-x64", version="v1.2.3", payload=PAYLOAD,
                     omit=(), extra=()):
        asset = f"codehealth-{version}-{rid}.tar.gz"
        archive = self.assets / asset
        with tarfile.open(archive, "w:gz") as tar:
            extension = "dylib" if rid.startswith("osx") else "so"
            files = {"codehealth": payload, "LICENSE": b"license\n",
                     f"libtree-sitter.{extension}": b"core\n",
                     f"libtree-sitter-c-sharp.{extension}": b"grammar\n"}
            for name, data in files.items():
                if name not in omit:
                    entry = tarfile.TarInfo(name)
                    entry.size = len(data)
                    tar.addfile(entry, io.BytesIO(data))
            for entry in extra:
                tar.addfile(entry, io.BytesIO(b""))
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
        self.assertTrue(binary.is_symlink())
        self.assertEqual(binary.read_bytes(), PAYLOAD)
        self.assertTrue((binary.resolve().parent / "LICENSE").is_file())
        self.assertTrue(list(binary.resolve().parent.glob("libtree-sitter.*")))
        self.assertEqual(binary.stat().st_mode & 0o777, 0o755)
        self.assertEqual(list(self.destination.glob(".codehealth.*")), [])

    def test_latest_install_and_update_from_github(self):
        del self.env["CODEHEALTH_REPOSITORY_URL"]
        self.make_release()
        self.assert_installed(self.run_installer())
        old_target = (self.destination / "codehealth").resolve()
        self.assert_installed(self.run_installer())
        self.assertEqual(old_target.read_bytes(), PAYLOAD)
        self.assertNotEqual((self.destination / "codehealth").resolve(), old_target)
        releases = "https://github.com/chrisahx/codehealth/releases"
        self.assertEqual(self.log.read_text().splitlines(), [
            f"{releases}/latest",
            f"{releases}/download/v1.2.3/codehealth-v1.2.3-linux-x64.tar.gz",
            f"{releases}/download/v1.2.3/SHA256SUMS",
        ] * 2)

    def test_pinned_prerelease_uses_repository_override(self):
        self.env["CODEHEALTH_REPOSITORY_URL"] += "/"
        self.make_release(version="v2.0.0-rc.1")
        self.assert_installed(self.run_installer("--version", "v2.0.0-rc.1"))
        download = "https://example.invalid/owner/repo/releases/download/v2.0.0-rc.1"
        self.assertEqual(self.log.read_text().splitlines(), [
            f"{download}/codehealth-v2.0.0-rc.1-linux-x64.tar.gz",
            f"{download}/SHA256SUMS",
        ])

    def test_migrates_single_binary(self):
        self.destination.mkdir()
        (self.destination / "codehealth").write_text("old executable")
        self.make_release()
        self.assert_installed(self.run_installer())

    def test_missing_libraries_preserve_installation(self):
        self.make_release()
        self.assert_installed(self.run_installer())
        old_target = (self.destination / "codehealth").resolve()
        for missing in ["libtree-sitter.so", "libtree-sitter-c-sharp.so", "codehealth", "LICENSE"]:
            with self.subTest(missing=missing):
                self.make_release(omit=(missing,))
                self.assertNotEqual(self.run_installer().returncode, 0)
                self.assertEqual((self.destination / "codehealth").resolve(), old_target)

    def test_runtime_failure_preserves_bundle(self):
        self.make_release()
        self.assert_installed(self.run_installer())
        old_target = (self.destination / "codehealth").resolve()
        self.make_release(payload=b'#!/bin/sh\n[ "$1" = --version ]\n')
        self.assertNotEqual(self.run_installer().returncode, 0)
        self.assertEqual((self.destination / "codehealth").resolve(), old_target)
        self.assertEqual(len(list((self.destination / ".codehealth-bundles").iterdir())), 1)

    def test_failed_command_switch_preserves_bundle(self):
        self.make_release()
        self.assert_installed(self.run_installer())
        old_target = (self.destination / "codehealth").resolve()
        self.make_tool("mv", "#!/bin/sh\nexit 1\n")
        self.assertNotEqual(self.run_installer().returncode, 0)
        self.assertEqual((self.destination / "codehealth").resolve(), old_target)
        self.assertEqual(len(list((self.destination / ".codehealth-bundles").iterdir())), 1)
        self.assertEqual(list(self.destination.glob(".codehealth-link.*")), [])

    def test_unsafe_archives_are_rejected(self):
        for name, kind in [("../escaped", tarfile.REGTYPE),
                           ("/absolute", tarfile.REGTYPE),
                           ("codehealth", tarfile.REGTYPE),
                           ("libtree-sitter-extra.so", tarfile.SYMTYPE),
                           ("libtree-sitter-extra.so", tarfile.LNKTYPE),
                           ("directory/", tarfile.DIRTYPE)]:
            with self.subTest(name=name, kind=kind):
                entry = tarfile.TarInfo(name)
                entry.type = kind
                if kind in (tarfile.SYMTYPE, tarfile.LNKTYPE):
                    entry.linkname = "codehealth"
                self.make_release(extra=(entry,))
                self.assertNotEqual(self.run_installer().returncode, 0)
                self.assertFalse(self.destination.exists())
                self.assertFalse((self.root / "escaped").exists())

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
