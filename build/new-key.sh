#!/bin/bash
# Makes the key that signs updates, and its certificate, which goes into the programs.
# Usage: new-key.sh <new private key> <new certificate>
#
# The Mac app is signed with the same certificate. macOS then sees every version as the same app, so the permissions
# for the screen and the microphone survive an update.
set -euo pipefail
[ ! -e "$1" ] && [ ! -e "$2" ] || { echo "$1 or $2 exists already" >&2; exit 1; }
umask 077
settings=$(mktemp)
trap 'rm -f "$settings"' EXIT
cat > "$settings" <<'S'
[req]
distinguished_name = name
x509_extensions = use
prompt = no
[name]
CN = Lectsave
[use]
basicConstraints = critical, CA:false
keyUsage = critical, digitalSignature
extendedKeyUsage = critical, codeSigning
S
openssl req -x509 -newkey rsa:3072 -nodes -sha256 -days 14600 -config "$settings" -keyout "$1" -outform DER -out "$2" 2>/dev/null
chmod 644 "$2"
