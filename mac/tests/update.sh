#!/bin/bash
# Lets an installed app replace itself, with releases and a key that exist only for this test.
# Usage: update.sh <driver> <output folder>. Builds in out/mac, so keep the finished app before.
set -euo pipefail
cd "$(dirname "$0")/../.."
driver=$PWD/$1 out=$PWD/$2 try=$PWD/out/update
mkdir -p "$out" "$try/my apps"
build/new-key.sh "$try/key" "$try/update.cer"
build/new-key.sh "$try/other-key" "$try/other.cer"
export UPDATE_CERTIFICATE="$try/update.cer" TEST_RELEASES=http://127.0.0.1:8099
TEST_VERSION=0.0.1 mac/build.sh; ditto -x -k out/mac/Lectsave-mac.zip "$try/my apps"
TEST_VERSION=0.0.2 mac/build.sh; cp out/mac/Lectsave-mac.zip "$try/"
tests/update-files.sh "$try" Lectsave-mac.zip
python3 -m http.server 8099 --bind 127.0.0.1 --directory "$try/site" >"$out/server.txt" 2>&1 &
trap "kill $!" EXIT
"$driver" --update "$try/my apps/Lectsave.app/Contents/MacOS/Lectsave" "$out" "$try"
codesign --verify --strict "$try/my apps/Lectsave.app"
