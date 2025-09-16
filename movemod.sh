#!/bin/sh

MODS_DIR="$HOME/.config/VintagestoryData/Mods"

# Find the mod zip file
ZIP_FILE=$(find ./Releases -maxdepth 1 -name "*.zip" | sort | tail -n 1)

if [ -z "$ZIP_FILE" ]; then
    echo "❌ No zip file found in ./Releases/"
    exit 1
fi

BASENAME=$(basename "$ZIP_FILE")
DEST_PATH="$MODS_DIR/$BASENAME"
OLD_PATH="$MODS_DIR/$BASENAME.old"

echo "📦 Installing $BASENAME to $MODS_DIR"

# Ensure Mods directory exists
mkdir -p "$MODS_DIR"

# If a file with the same name exists, rename it
if [ -f "$DEST_PATH" ]; then
    echo "⚠️  File already exists. Removing existing file to $BASENAME.old"
    mv "$DEST_PATH" "$OLD_PATH"
fi

# Copy the new mod file
cp "$ZIP_FILE" "$DEST_PATH"

echo "✅ Mod installed successfully at $DEST_PATH"
