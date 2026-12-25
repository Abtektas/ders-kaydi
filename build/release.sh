#!/bin/bash
# Publishes a version, so that installed copies of Lectsave offer it as an update.
# Usage, on the maker's Mac with the finished commit checked out: build/release.sh 1.2.3 <file with the notes>
#
# It takes the programs that GitHub built from exactly this commit and that passed the tests, signs the Mac app and
# writes the signed update.txt. Look at the commit first: what it holds is what gets signed.
#
# This does not run on GitHub, because the private key must not be there: someone who takes over the account could
# otherwise send a program to everyone who uses Lectsave. If the key is lost, installed copies accept no more updates
# and need a new download by hand. So keep a copy in a safe place.
set -euo pipefail
version=$1 notes=$(cat "$2")
key=${LECTSAVE_KEY:-$HOME/.ssh/lectsave_update}
repo=Abtektas/lectsave
cd "$(dirname "$0")/.."
fail() { echo "$1" >&2; exit 1; }

[ -z "$(git status --porcelain)" ] || fail "There are changes that are not committed"
commit=$(git rev-parse HEAD)
[ "$commit" = "$(git ls-remote origin refs/heads/main | cut -f1)" ] || fail "This is not the main branch on GitHub"
grep -q ">$version</Version>" src/Lectsave.csproj || fail "The Windows program has another version"
[ "$(plutil -extract CFBundleShortVersionString raw mac/Info.plist)" = "$version" ] || fail "The Mac app has another version"
[ "$(openssl pkey -in "$key" -pubout)" = "$(openssl x509 -inform DER -in build/update.cer -noout -pubkey)" ] || fail "$key does not fit build/update.cer"

work=$(mktemp -d)
keychain="$work/sign.keychain-db"
trap 'security delete-keychain "$keychain" 2>/dev/null || true; rm -rf "$work"' EXIT
download() { # <workflow> <artifact>
    run=$(gh run list -R $repo -w "$1" -c "$commit" -s success -L 1 --json databaseId -q '.[0].databaseId')
    [ -n "$run" ] || fail "$1 has not passed for this commit"
    gh run download "$run" -R $repo -n "$2" -D "$work"
}
download build.yml Lectsave
download mac.yml Lectsave-mac-macos-15

# The Mac app gets the certificate that the updates have, from a keychain that exists only for this moment.
ditto -x -k "$work/Lectsave-mac.zip" "$work/app"
app="$work/app/Lectsave.app"
password=$(openssl rand -hex 16)
openssl x509 -inform DER -in build/update.cer -out "$work/update.pem"
(umask 077; openssl pkcs12 -export -legacy -inkey "$key" -in "$work/update.pem" -out "$work/sign.p12" -passout "pass:$password")
security create-keychain -p "$password" "$keychain"
security unlock-keychain -p "$password" "$keychain"
security import "$work/sign.p12" -k "$keychain" -P "$password" -T /usr/bin/codesign >/dev/null
security set-key-partition-list -S apple-tool:,apple: -s -k "$password" "$keychain" >/dev/null
leaf=$(shasum build/update.cer | cut -c1-40)
codesign --force --keychain "$keychain" --sign "$leaf" "$app"
# macOS keeps the permissions of an app as long as the next version fits this.
codesign --verify --strict -R="identifier \"io.github.abtektas.lectsave\" and certificate leaf = H\"$leaf\"" "$app"
ditto -c -k --keepParent "$app" "$work/Lectsave-mac.zip"

cd "$work"
"$OLDPWD/build/update-file.sh" "$key" "$version" Lectsave.exe Lectsave-mac.zip > update.txt
{
    echo "$notes"; echo
    echo "| File | SHA-256 |"; echo "| --- | --- |"
    shasum -a 256 Lectsave.exe Lectsave-mac.zip | awk '{ print "| " $2 " | `" $1 "` |" }'; echo
    echo "\`Lectsave.exe\` contains FFmpeg (GPL v3) and NAudio (MIT): [licences and source code](https://github.com/$repo/blob/main/THIRD-PARTY-NOTICES.md)."
} > notes.md
gh release create "v$version" -R $repo --target "$commit" --latest -t "Lectsave $version" -F notes.md Lectsave.exe Lectsave-mac.zip update.txt
