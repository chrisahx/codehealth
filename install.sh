#!/usr/bin/env bash
set -euo pipefail

repository_url="${CODEHEALTH_REPOSITORY_URL:-https://git.hoejsager.com/chrisahx/code-health-analyzer}"
install_dir="${CODEHEALTH_INSTALL_DIR:-${HOME:?HOME must be set}/.local/bin}"
version=latest
work_dir=
staged_link=
staged_bundle=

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
  if [[ -n "$staged_link" ]]; then rm -rf -- "${staged_link%/*}"; fi
  # A signal can arrive just after the command switch; never remove its live bundle.
  if [[ -n "$staged_bundle" && ! "$install_dir/codehealth" -ef "$staged_bundle/codehealth" ]]; then
    rm -rf -- "$staged_bundle"
  fi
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

for tool in curl tar mktemp uname chmod mv mkdir ln rm rmdir; do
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

# Validate the flat bundle before extracting: no traversal, duplicate names,
# directories, symlinks, hard links, or unexpected files are allowed.
tar -tzf "$work_dir/$asset" > "$work_dir/members"
tar -tvzf "$work_dir/$asset" > "$work_dir/details"
seen=$'\n'
while IFS= read -r member; do
  case "$member" in
    codehealth|LICENSE) ;;
    *)
      if [[ "$os" == linux ]]; then
        [[ "$member" =~ ^libtree-sitter(-[a-z0-9-]+)?\.so$ ]] || fail "Unexpected archive entry: $member"
      else
        [[ "$member" =~ ^libtree-sitter(-[a-z0-9-]+)?\.dylib$ ]] || fail "Unexpected archive entry: $member"
      fi
      ;;
  esac
  [[ "$seen" != *$'\n'"$member"$'\n'* ]] || fail "Duplicate archive entry: $member"
  seen+="$member"$'\n'
done < "$work_dir/members"
while IFS= read -r detail; do
  [[ "$detail" == -* ]] || fail 'Archive must contain regular files only.'
done < "$work_dir/details"
extension=so
if [[ "$os" == osx ]]; then extension=dylib; fi
for required in codehealth LICENSE "libtree-sitter.$extension" "libtree-sitter-c-sharp.$extension"; do
  [[ "$seen" == *$'\n'"$required"$'\n'* ]] || fail "Archive is missing $required."
done

mkdir -p -- "$install_dir"
install_dir="$(cd -- "$install_dir" && pwd -P)"
[[ ! -d "$install_dir/codehealth" ]] || fail "$install_dir/codehealth is a directory."
bundle_root="$install_dir/.codehealth-bundles"
[[ ! -L "$bundle_root" ]] || fail "$bundle_root must not be a symlink."
mkdir -p -- "$bundle_root"
staged_bundle="$(mktemp -d "$bundle_root/$version-$os-$arch.XXXXXX")"
tar -xzf "$work_dir/$asset" -C "$staged_bundle" --no-same-owner --no-same-permissions
chmod 755 "$staged_bundle/codehealth"
# Validate native loading before changing the existing command.
"$staged_bundle/codehealth" --version > /dev/null
printf 'class Example { int Answer() => 42; }' | \
  "$staged_bundle/codehealth" analyze --language csharp --format json > /dev/null

# Replace either an old single binary or an earlier bundle link atomically.
# Keep prior bundles intact so running processes and failed updates remain safe.
link_dir="$(mktemp -d "$install_dir/.codehealth-link.XXXXXX")"
staged_link="$link_dir/codehealth"
ln -s "$staged_bundle/codehealth" "$staged_link"
mv -f -- "$staged_link" "$install_dir/codehealth"
staged_bundle=
rmdir "$link_dir"
staged_link=
printf 'Installed CodeHealth %s to %s/codehealth\n' "$version" "$install_dir"
case ":${PATH:-}:" in
  *":$install_dir:"*) ;;
  *) printf 'Add this directory to your PATH: %s\n' "$install_dir" ;;
esac
