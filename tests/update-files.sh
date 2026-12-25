#!/bin/bash
# Writes what the update test offers to the installed program: update.txt with a good signature and with a wrong one,
# and a damaged program. Usage: update-files.sh <folder with key, other-key and the new program> <program>
set -euo pipefail
here=$(cd "$(dirname "$0")/.." && pwd)
cd "$1"
"$here/build/update-file.sh" key 0.0.2 "$2" > good.txt
"$here/build/update-file.sh" other-key 0.0.2 "$2" > wrong.txt
cp "$2" damaged; echo x >> damaged
mkdir -p site/latest/download site/download/v0.0.2
