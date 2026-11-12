#!/usr/bin/env bash
set -euo pipefail

repository_url="${CODEHEALTH_REPOSITORY_URL:-https://git.hoejsager.com/chrisahx/code-health-analyzer}"
install_dir="${CODEHEALTH_INSTALL_DIR:-${HOME:?HOME must be set}/.local/bin}"
version=latest
work_dir=
staged_binary=

usage() {
  printf '%s\n' \
    'Install or update CodeHealth on Linux or macOS.' \
    '' \
    'Usage: bash install.sh [--version vMAJOR.MINOR.PATCH] [--install-dir PATH]' \
    '' \
    'Defaults: latest stable release, installed to ~/.local/bin/codehealth.' \
    'Rerun to update. No sudo is invoked.' \
    'Environment: CODEHEALTH_INSTALL_DIR, CODEHEALTH_REPOSITORY_URL'
}

fail() {
  printf 'Error: %s\n' "$*" >&2
  exit 1
}

cleanup() {
  if [[ -n "$staged_binary" ]]; then rm -f -- "$staged_binary"; fi
  if [[ -n "$work_dir" ]]; then rm -rf -- "$work_dir"; fi
}
trap cleanup EXIT
trap 'exit 130' INT
trap 'exit 143' TERM

while (($#)); do
  case "$1" in
    --version|--install-dir)
      option="$1"
      (($# >= 2)) && [[ -n "$2" ]] || fail "$option requires a value."
      if [[ "$option" == --version ]]; then version="$2"; else install_dir="$2"; fi
      shift 2
      ;;
    -h|--help) usage; exit 0 ;;
    *) fail "Unknown argument: $1 (use --help)." ;;
  esac
done

for tool in curl tar mktemp uname chmod mv mkdir cp; do
  command -v "$tool" >/dev/null 2>&1 || fail "Required command not found: $tool"
done
if command -v sha256sum >/dev/null 2>&1; then
  checksum_tool=sha256sum
elif command -v shasum >/dev/null 2>&1; then
  checksum_tool=shasum
else
  fail 'Checksum verification requires sha256sum or shasum.'
fi

case "$(uname -s)" in
  Linux) os=linux ;;
  Darwin) os=osx ;;
  *) fail 'Only Linux and macOS are supported.' ;;
esac
case "$(uname -m)" in
  x86_64|amd64) arch=x64 ;;
  aarch64|arm64) arch=arm64 ;;
  *) fail 'Only x64 and ARM64 are supported.' ;;
esac

repository_url="${repository_url%/}"
if [[ "$version" == latest ]]; then
  # Forgejo redirects this route to the latest stable release's tagged page.
  release_url="$(curl --fail --silent --show-error --location \
    --output /dev/null --write-out '%{url_effective}' "$repository_url/releases/latest")"
  version="${release_url##*/}"
fi
[[ "$version" =~ ^v(0|[1-9][0-9]*)\.(0|[1-9][0-9]*)\.(0|[1-9][0-9]*)(-[0-9A-Za-z]+([.-][0-9A-Za-z]+)*)?$ ]] || \
  fail 'Could not determine a valid release tag; use --version vMAJOR.MINOR.PATCH.'

asset="codehealth-$version-$os-$arch.tar.gz"
work_dir="$(mktemp -d)"
base_url="$repository_url/releases/download/$version"
printf 'Downloading CodeHealth %s (%s-%s)...\n' "$version" "$os" "$arch"
curl --fail --silent --show-error --location "$base_url/$asset" --output "$work_dir/$asset"
curl --fail --silent --show-error --location "$base_url/SHA256SUMS" --output "$work_dir/SHA256SUMS"

expected=
while read -r digest filename; do
  if [[ "$filename" == "$asset" ]]; then
    [[ -z "$expected" ]] || fail 'Duplicate checksum entry.'
    expected="$digest"
  fi
done < "$work_dir/SHA256SUMS"
[[ "$expected" =~ ^[0-9a-fA-F]{64}$ ]] || fail "Missing or invalid checksum for $asset."
if [[ "$checksum_tool" == sha256sum ]]; then
  actual="$(sha256sum "$work_dir/$asset")"
else
  actual="$(shasum -a 256 "$work_dir/$asset")"
fi
actual="${actual%% *}"
[[ "$actual" == "$expected" ]] || fail 'Checksum mismatch; the existing installation has not been changed.'

tar -xzf "$work_dir/$asset" -C "$work_dir" codehealth
[[ -f "$work_dir/codehealth" && ! -L "$work_dir/codehealth" ]] || fail 'Archive does not contain a regular codehealth executable.'
mkdir -p -- "$install_dir"
[[ ! -d "$install_dir/codehealth" ]] || fail "$install_dir/codehealth is a directory."
# Stage on the destination filesystem, then atomically replace the old binary.
staged_binary="$(mktemp "$install_dir/.codehealth.XXXXXX")"
cp "$work_dir/codehealth" "$staged_binary"
chmod 755 "$staged_binary"
mv -f -- "$staged_binary" "$install_dir/codehealth"
staged_binary=
printf 'Installed CodeHealth %s to %s/codehealth\n' "$version" "$install_dir"
case ":${PATH:-}:" in
  *":$install_dir:"*) ;;
  *) printf 'Add this directory to your PATH: %s\n' "$install_dir" ;;
esac
