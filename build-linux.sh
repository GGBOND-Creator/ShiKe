#!/usr/bin/env bash
# 在 Ubuntu/Debian 构建自包含 x86-64 桌面版。支持从 Windows 交叉编译后在 WSL 打包。
set -euo pipefail
cd "$(dirname "$0")"
umask 022
version=$(sed -n 's|.*<Version>\([^<]*\)</Version>.*|\1|p' Directory.Build.props)
[[ "$version" =~ ^[0-9]+\.[0-9]+\.[0-9]+$ ]]
work=$(mktemp -d)
trap 'rm -rf -- "$work"' EXIT
project=src/Linux/Shike.Linux.csproj
if [[ $# == 2 && $1 == --from-publish ]]; then
    published=$2
elif [[ $# == 0 ]]; then
    published="$work/publish"
    dotnet restore "$project" --locked-mode
    dotnet publish "$project" -c Release --no-restore -o "$published"
    export DOTNET_ROOT="${DOTNET_ROOT:-$(dirname "$(readlink -f "$(command -v dotnet)")")}"
else
    echo 'Usage: bash build-linux.sh [--from-publish <directory>]' >&2
    exit 2
fi

portable="Shike-$version-linux-x64"
deb="Shike-$version-linux-amd64.deb"
app="$work/$portable"
python3 packaging/linux/prepare.py "$published" "$app"
export SHIKE_DATA_HOME="$work/smoke"
test "$("$app/shike" --version)" = "Shike $version"
"$app/shike-plan" check "$app/examples/week.md"
tar -C "$work" --sort=name --owner=0 --group=0 --numeric-owner -czf "$work/$portable.tar.gz" "$portable"

root="$work/debian"
install -d "$root/DEBIAN" "$root/usr/bin" "$root/usr/lib" "$root/usr/share/doc/shike"
install -Dm644 packaging/linux/shike.desktop "$root/usr/share/applications/shike.desktop"
install -Dm644 "$app/shike.png" "$root/usr/share/icons/hicolor/256x256/apps/shike.png"
install -m644 LICENSE "$root/usr/share/doc/shike/copyright"
mv "$app" "$root/usr/lib/shike"
ln -s ../lib/shike/shike "$root/usr/bin/shike"
ln -s ../lib/shike/shike-plan "$root/usr/bin/shike-plan"
cat > "$root/DEBIAN/control" <<EOF
Package: shike
Version: $version
Architecture: amd64
Section: utils
Priority: optional
Maintainer: Shike contributors <GGBOND-Creator@users.noreply.github.com>
Homepage: https://github.com/GGBOND-Creator/ShiKe
Installed-Size: $(du -sk "$root/usr" | cut -f1)
Depends: libc6 (>= 2.35), libgcc-s1, libstdc++6, libgssapi-krb5-2, zlib1g, libssl3t64 | libssl3, libicu78 | libicu76 | libicu74 | libicu72 | libicu70 | libicu-dev, libx11-6, libxext6, libxi6, libxrandr2, libxcursor1, libxrender1, libxfixes3, libice6, libsm6, libfontconfig1, libfreetype6, fonts-noto-cjk, tesseract-ocr, tesseract-ocr-chi-sim, tesseract-ocr-eng
Recommends: gnome-session-canberra, sound-theme-freedesktop
Description: Shike desktop calendar, planning and reminders
 Floating desktop scheduler with local screenshot OCR, recurring events
 and optional AI-assisted planning. Requires X11 or XWayland.
EOF
dpkg-deb --root-owner-group -Zxz -z4 --build "$root" "$work/$deb"
mkdir -p dist
for file in "$deb" "$portable.tar.gz"; do
    install -m644 "$work/$file" "dist/$file"
    (cd dist && sha256sum "$file" > "$file.sha256")
done
echo "Created dist/$deb and dist/$portable.tar.gz"
