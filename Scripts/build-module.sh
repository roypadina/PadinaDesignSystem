#!/bin/bash
# For an app built with plain `swiftc`, which cannot use a Swift package: compiles PadinaDesignSystem into a static library and its module.
#   Scripts/build-module.sh <out folder> [target, default arm64-apple-macos14] [more swiftc flags…]
# Then add to the app's own swiftc line:  -I <out folder> -L <out folder> -lPadinaDesignSystem
set -euo pipefail
[ $# -ge 1 ] || { sed -n '2,4p' "$0" >&2; exit 2; }
mkdir -p "$1"; OUT="$(cd "$1" && pwd)"; TARGET="${2:-arm64-apple-macos14}"; shift; [ $# -eq 0 ] || shift
cd "$(dirname "$0")/.."
FILES=(); while IFS= read -r file; do FILES+=("$file"); done < <(find Sources/PadinaDesignSystem -name '*.swift' | sort)
# -file-prefix-map: no path of this Mac in the binary.
swiftc -O -swift-version 5 -parse-as-library -module-name PadinaDesignSystem -target "$TARGET" -file-prefix-map "$PWD=." "$@" \
  -emit-library -static -o "$OUT/libPadinaDesignSystem.a" -emit-module -emit-module-path "$OUT/PadinaDesignSystem.swiftmodule" "${FILES[@]}"
echo "$OUT/libPadinaDesignSystem.a ($TARGET)"
