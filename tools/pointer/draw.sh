#!/bin/zsh
# Draws the game's pointer (A14) from the SVG files beside this script into the strip the game cuts up (GamePointer, PointerArt).
# The order is that of the enum PointerLook. Needs a Mac with the Xcode command line tools.
set -e
here=${0:A:h}
swift $here/draw.swift $here/../../Assets/_Project/Interface/Pointer/pointers.png 4 $here/{arrow,hand,grab,turn,text}.svg
