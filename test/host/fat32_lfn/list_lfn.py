#!/usr/bin/env python3
"""List the long file names in the root directory of a FAT32 image, decoded as
UTF-16. This is an independent check of names outside the Basic Multilingual
Plane, which mtools does not display."""
import struct
import sys

LFN_CHAR_OFFSETS = (1, 3, 5, 7, 9, 14, 16, 18, 20, 22, 24, 28, 30)


class Image:
    def __init__(self, data):
        self.data = data
        self.cluster_bytes = data[13] * 512
        reserved, = struct.unpack_from('<H', data, 14)
        fat_sectors, self.root_cluster = struct.unpack_from('<I4xI', data, 36)
        self.fat_start = reserved * 512
        self.data_start = (reserved + data[16] * fat_sectors) * 512

    def chain(self, cluster):
        while 2 <= cluster < 0x0FFFFFF0:
            yield cluster
            cluster, = struct.unpack_from('<I', self.data,
                                          self.fat_start + cluster * 4)
            cluster &= 0x0FFFFFFF

    def dir_entries(self, cluster):
        for c in self.chain(cluster):
            start = self.data_start + (c - 2) * self.cluster_bytes
            for offset in range(start, start + self.cluster_bytes, 32):
                yield self.data[offset:offset + 32]


def lfn_units(entry):
    return b''.join(entry[o:o + 2] for o in LFN_CHAR_OFFSETS)


def long_names(image):
    units = b''
    for entry in image.dir_entries(image.root_cluster):
        if entry[0] == 0:
            return
        if entry[0] != 0xE5 and entry[11] == 0x0F:
            units = lfn_units(entry) + units
        else:
            if units and entry[0] != 0xE5:
                name = units.split(b'\x00\x00\xff\xff')[0]
                yield name.decode('utf-16-le').rstrip('\x00')
            units = b''


if __name__ == '__main__':
    for name in long_names(Image(open(sys.argv[1], 'rb').read())):
        print(name)
