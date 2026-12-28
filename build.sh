#!/usr/bin/env bash
# Builds Package Animation into <out>/PackageAnimation. Usage: build.sh <game Managed folder> <out, on a local disk>
set -euo pipefail
cd "$(dirname "$0")"
game=$1 out=$2
build() { # <project> <name> <more properties>
  dotnet build "$1" -c Release -v q -nologo -o "$out/build/$2" "-p:TimberbornManagedDirectory=$game" "-p:BaseIntermediateOutputPath=$out/obj/$2/" "-p:MSBuildProjectExtensionsPath=$out/obj/$2/" "${@:3}"
}
build PackageAnimation.csproj kit
build stubs/ModSettings.Core.csproj stub
build optional/PackageAnimation.ModSettings.csproj settings "-p:ModSettingsDirectory=$out/build/stub" "-p:PackageAssembly=$out/build/kit/PackageAnimation.dll"
rm -rf "$out/PackageAnimation" && mkdir -p "$out/PackageAnimation/docs"
cp -r mod/. "$out/PackageAnimation/"
cp "$out/build/kit/PackageAnimation.dll" "$out/PackageAnimation/"
# .bin, so the game never reads it by itself: without Mod Settings its missing parts would stop the game.
cp "$out/build/settings/PackageAnimation.ModSettings.dll" "$out/PackageAnimation/PackageAnimation.ModSettings.bin"
cp docs/MODDERS.md "$out/PackageAnimation/docs/"
