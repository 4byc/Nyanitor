#!/bin/sh
# Packs the published Linux version into one AppImage. Runs on Linux (or WSL); needs mksquashfs and a C compiler.
#   dotnet publish src/Nyanitor.Linux -c Release -r linux-x64 --self-contained -o <publish>
#   sh packaging/linux/build-appimage.sh <publish> <runtime-x86_64> <output>
# The runtime comes from https://github.com/AppImage/type2-runtime/releases
set -eu
here=$(dirname "$(readlink -f "$0")"); publish=$1; runtime=$2; out=$3
work=$(mktemp -d); trap 'rm -rf "$work"' EXIT
app=$work/AppDir
mkdir -p "$app/usr/lib/nyanitor" "$app/usr/share/doc/nyanitor"
cp -r "$publish"/. "$app/usr/lib/nyanitor/"
# Parts for other systems and for debugging .NET itself
rm -f "$app"/usr/lib/nyanitor/Avalonia.Win32*.dll "$app"/usr/lib/nyanitor/Avalonia.Native.dll "$app"/usr/lib/nyanitor/libmscordbi.so "$app"/usr/lib/nyanitor/libmscordaccore.so "$app"/usr/lib/nyanitor/libcoreclrtraceptprovider.so
cc -shared -fPIC -nostdlib -Os -s -Wl,-soname,libICE.so.6 -o "$app/usr/lib/nyanitor/libICE.so.6" "$here/noice.c"
cp "$here/AppRun" "$here/nyanitor.desktop" "$app/"
cp "$here/../../assets/nyanitor.png" "$app/nyanitor.png"
ln -s nyanitor.png "$app/.DirIcon"
cp "$here/../../src/Nyanitor.Linux/licenses-full.txt" "$app/usr/share/doc/nyanitor/licenses.txt"
find "$app" -type d -exec chmod 755 {} + ; find "$app" -type f -exec chmod 644 {} +
chmod 755 "$app/AppRun" "$app/usr/lib/nyanitor/nyanitor"
mksquashfs "$app" "$work/app.sqfs" -root-owned -noappend -comp zstd -Xcompression-level 19 -quiet -no-progress
cat "$runtime" "$work/app.sqfs" > "$out"
chmod 755 "$out"
