#!/bin/sh
# Run the FAT32 name handling code from src/common/forth/fat32.fs under gforth
# against a FAT32 image, then check the image with fsck.fat and mtools.
#
# Requires gforth, dosfstools, mtools and python3. extract.py copies the name
# handling words out of fat32.fs and hoists quotations into named words;
# shim.fs stands in for the zeptoforth words they depend on, with the directory
# entry and FAT accessors operating on the image held in memory. One sector
# per cluster is used so directories span clusters after 16 entries.
#
# The free cluster summary reported by fsck.fat is expected to be wrong, as
# shim.fs does not maintain the info sector.
set -e
cd "$(dirname "$0")"
work=$(mktemp -d)
trap 'rm -rf "$work"' EXIT
python3 extract.py ../../../src/common/forth/fat32.fs "$work/lfn.fs"
mkfs.fat -F 32 -s 1 -C "$work/test.img" 40000 > /dev/null
echo hi > "$work/f.txt"
mcopy -i "$work/test.img" "$work/f.txt" "::Host Long Name.txt"
mcopy -i "$work/test.img" "$work/f.txt" "::lower.txt"
mmd -i "$work/test.img" "::SubDir"
here=$(pwd)
cd "$work"
gforth "$here/shim.fs" lfn.fs "$here/test_names.fs" 2>&1 | grep -v '^redefined'
gforth "$here/shim.fs" lfn.fs "$here/test_buffers.fs" 2>&1 | grep -v '^redefined'
mmd -i test.img "::Other Dir" "::Other Dir/Inner Dir"
mcopy -i test.img f.txt "::Other Dir/Inner Dir/deep file.txt"
gforth "$here/shim.fs" lfn.fs "$here/test_move.fs" 2>&1 | grep -v '^redefined'
gforth "$here/shim.fs" lfn.fs "$here/test_utf16.fs" 2>&1 | grep -v '^redefined'
python3 "$here/extract_list.py" "$here/../../../src/common/forth/fat32_tools.fs" list.fs
gforth "$here/list_shim.fs" list.fs "$here/test_list.fs" 2>&1 | grep -v '^redefined'
fsck.fat -n test.img || true
python3 "$here/list_lfn.py" test.img | grep -a -e emoji -e pair
mdir -i test.img ::
mdir -i test.img -/ ::SubDir "::Top Level Again"
