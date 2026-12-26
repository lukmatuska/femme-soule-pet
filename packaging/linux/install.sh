#!/bin/sh
# Build Femme Soule Pet from this checkout and install it for the current user (no root needed):
#   binary        ~/.local/bin/femme-soule-pet
#   menu entry    ~/.local/share/applications/femme-soule-pet.desktop
#   icon          ~/.local/share/icons/hicolor/256x256/apps/femme-soule-pet.png
#
#   packaging/linux/install.sh              build and install (re-run to update)
#   packaging/linux/install.sh --uninstall  remove all of the above
set -eu

ROOT=$(cd "$(dirname "$0")/../.." && pwd)
BIN=${XDG_BIN_HOME:-$HOME/.local/bin}/femme-soule-pet
DATA=${XDG_DATA_HOME:-$HOME/.local/share}
DESKTOP=$DATA/applications/femme-soule-pet.desktop
ICON=$DATA/icons/hicolor/256x256/apps/femme-soule-pet.png

refresh_menus() {
    command -v update-desktop-database >/dev/null 2>&1 && update-desktop-database "$DATA/applications" >/dev/null 2>&1 || true
    command -v gtk-update-icon-cache >/dev/null 2>&1 && gtk-update-icon-cache -q -t "$DATA/icons/hicolor" >/dev/null 2>&1 || true
}

if [ "${1:-}" = "--uninstall" ]; then
    rm -f "$BIN" "$DESKTOP" "$ICON"
    refresh_menus
    echo "Removed Femme Soule Pet. (If you enabled Launch on Startup, turn it off in the pet's menu first.)"
    exit 0
fi

command -v dotnet >/dev/null 2>&1 || { echo "dotnet SDK not found: install the .NET 8 SDK (or newer) first." >&2; exit 1; }
case $(uname -m) in
    x86_64) RID=linux-x64 ;;
    aarch64|arm64) RID=linux-arm64 ;;
    *) echo "Unsupported CPU architecture: $(uname -m)" >&2; exit 1 ;;
esac

OUT=$(mktemp -d)
trap 'rm -rf "$OUT"' EXIT
# --no-self-contained: with SDK 10, "--self-contained false" is misparsed and bundles the whole runtime
dotnet publish "$ROOT/src/JiuguiPet/JiuguiPet.csproj" -c Release -r "$RID" --no-self-contained \
    -p:PublishSingleFile=true -o "$OUT" --nologo -v quiet

install -Dm755 "$OUT/JiuguiPet" "$BIN"
install -Dm644 "$ROOT/packaging/linux/femme-soule-pet.png" "$ICON"
mkdir -p "$(dirname "$DESKTOP")"
# Absolute Exec path: launchers often don't have ~/.local/bin on PATH
sed "s|^Exec=.*|Exec=\"$BIN\"|" "$ROOT/packaging/linux/femme-soule-pet.desktop" > "$DESKTOP"
refresh_menus

echo "Installed Femme Soule Pet:"
echo "  $BIN"
echo "  $DESKTOP"
echo "Start it from your app launcher or run: $BIN"
