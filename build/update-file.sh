#!/bin/bash
# Prints update.txt, the file in which an installed Lectsave finds a new version: the version, the SHA-256 of each
# program, and a signature of all that. Usage: update-file.sh <private key> <version> <program>...
set -euo pipefail
key=$1 version=$2; shift 2
body=$(echo "Lectsave $version"; for file; do echo "$(openssl dgst -sha256 -r "$file" | cut -c1-64) $(basename "$file")"; done)
echo "$body"
echo "signature $(printf '%s\n' "$body" | openssl dgst -sha256 -sign "$key" | openssl base64 -A)"
