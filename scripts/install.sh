#!/bin/sh
# Installs or updates the FDD Toolkit (fdd and fdd-mcp) on Linux or macOS from a GitHub release. No .NET is needed.
#
#   curl -fsSL https://raw.githubusercontent.com/RomanRumba/fdd-toolkit/main/scripts/install.sh | sh
#   curl -fsSL .../install.sh | sh -s -- 0.16.0          (another version)
#
# It checks the download against the release's SHA256SUMS and puts fdd and fdd-mcp in $FDD_INSTALL_DIR
# (default: ~/.local/bin). After an update or a downgrade, run fdd update in each project.
set -eu

version="${1:-latest}"
repository="${FDD_REPOSITORY:-RomanRumba/fdd-toolkit}"
install_dir="${FDD_INSTALL_DIR:-$HOME/.local/bin}"

case "$(uname -s)" in
  Linux) os=linux ;;
  Darwin) os=osx ;;
  *) echo "FDD Toolkit has no build for $(uname -s). On Windows, use install.ps1." >&2; exit 1 ;;
esac
case "$(uname -m)" in
  x86_64|amd64) arch=x64 ;;
  arm64|aarch64) arch=arm64 ;;
  *) echo "FDD Toolkit has no build for $(uname -m)." >&2; exit 1 ;;
esac
rid="$os-$arch"

if [ "$version" = latest ]; then
  api="https://api.github.com/repos/$repository/releases/latest"
else
  api="https://api.github.com/repos/$repository/releases/tags/v${version#v}"
fi
tag=$(curl -fsSL -H 'User-Agent: fdd-install' "$api" | sed -n 's/.*"tag_name": *"\([^"]*\)".*/\1/p' | head -n 1)
[ -n "$tag" ] || { echo "No release found at $api." >&2; exit 1; }
name="fdd-${tag#v}-$rid.tar.gz"
base="https://github.com/$repository/releases/download/$tag"

temp=$(mktemp -d)
trap 'rm -rf "$temp"' EXIT
echo "Downloading FDD Toolkit $tag ($rid)"
if ! curl -fsSL -o "$temp/$name" "$base/$name"; then
  echo "Could not download $name. Nothing was installed." >&2
  echo "The release may have no build for $rid: see https://github.com/$repository/releases/tag/$tag" >&2
  echo "To install an earlier version, give its number: curl -fsSL https://raw.githubusercontent.com/$repository/main/scripts/install.sh | sh -s -- <version>" >&2
  exit 1
fi

if curl -fsSL -o "$temp/SHA256SUMS" "$base/SHA256SUMS"; then
  expected=$(grep " \*\{0,1\}$name\$" "$temp/SHA256SUMS" | cut -d' ' -f1)
  if command -v sha256sum >/dev/null 2>&1; then actual=$(sha256sum "$temp/$name" | cut -d' ' -f1)
  else actual=$(shasum -a 256 "$temp/$name" | cut -d' ' -f1); fi
  [ -n "$expected" ] && [ "$expected" = "$actual" ] || { echo "The checksum of $name does not agree with SHA256SUMS. Nothing was installed." >&2; exit 1; }
fi

mkdir -p "$temp/files" "$install_dir"
tar -xzf "$temp/$name" -C "$temp/files"
# Copy to a new name, then rename: a running fdd-mcp keeps its old file, and the new one takes its place.
for file in "$temp/files"/*; do
  target="$install_dir/$(basename "$file")"
  cp "$file" "$target.new" && chmod +x "$target.new" 2>/dev/null || true
  mv -f "$target.new" "$target"
done

echo "Installed FDD Toolkit $tag in $install_dir."
case ":$PATH:" in
  *":$install_dir:"*) ;;
  *) echo "Add $install_dir to your PATH, for example in ~/.profile: export PATH=\"$install_dir:\$PATH\"" ;;
esac
echo "New project: fdd init.   Existing project: fdd update (in the project folder)."
