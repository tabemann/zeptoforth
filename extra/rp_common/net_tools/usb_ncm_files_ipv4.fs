\ Copyright (c) 2026 Serialcomms (GitHub)
\
\ Permission is hereby granted, free of charge, to any person obtaining a copy
\ of this software and associated documentation files (the "Software"), to deal
\ in the Software without restriction, including without limitation the rights
\ to use, copy, modify, merge, publish, distribute, sublicense, and/or sell
\ copies of the Software, and to permit persons to whom the Software is
\ furnished to do so, subject to the following conditions:
\
\ The above copyright notice and this permission notice shall be included in
\ all copies or substantial portions of the Software.
\
\ THE SOFTWARE IS PROVIDED "AS IS", WITHOUT WARRANTY OF ANY KIND, EXPRESS OR
\ IMPLIED, INCLUDING BUT NOT LIMITED TO THE WARRANTIES OF MERCHANTABILITY,
\ FITNESS FOR A PARTICULAR PURPOSE AND NONINFRINGEMENT. IN NO EVENT SHALL THE
\ AUTHORS OR COPYRIGHT HOLDERS BE LIABLE FOR ANY CLAIM, DAMAGES OR OTHER
\ LIABILITY, WHETHER IN AN ACTION OF CONTRACT, TORT OR OTHERWISE, ARISING FROM,
\ OUT OF OR IN CONNECTION WITH THE SOFTWARE OR THE USE OR OTHER DEALINGS IN THE
\ SOFTWARE.

\ VERSION  V02  2026-12-20
\
\ Serve files from the board's own flash over the USB CDC-NCM link.
\
\ net_tools/http_server_files.fs serves a FAT32 filesystem, and
\ simple_blocks_fat32.fs builds one on the block store that block.fs keeps
\ in the flash above the image.  The same block store is what mass storage
\ exposes, so with a build that has both MSC and NCM the host can mount the
\ board as a drive, copy a site onto it, and then fetch it over the network
\ interface.
\
\ The medium must hold an MBR with a FAT32 partition in slot 0.  A new
\ medium is formatted from the board:
\
\   usb-ncm-files::format-site-medium
\
\ after which the host sees the drive change and can mount it and copy
\ files to it.  Eject the drive at the host before serving: nothing
\ arbitrates between the host writing blocks and this reading them.  true
\ usb-class-msc::msc-write-protect! before serving is the guard the host
\ cannot forget: the medium goes read-only at the device until released.
\
\ After bringing the link up with usb-ncm-net::init-static-ipv4 or
\ usb-ncm-net::init-dhcp-ipv4:
\
\   usb-ncm-files::start-file-server
\
\ Then from the host, against the address the board reported:
\
\   http://<address>/
\
\ A directory without an index is listed, and a request for a directory
\ without its trailing slash is answered with a 301 to the slashed form.

begin-module usb-ncm-files

  oo import
  blk import
  net-http import
  net-http-files import
  fat32 import
  usb-ncm-net import

  begin-module usb-ncm-files-internal

    \ The port served
    80 constant server-port

    \ Where in the filesystem the served tree starts
    : site-base ( -- D: path ) s" /" ;

    \ The URI prefix it is served under
    : site-uri ( -- D: uri ) s" /" ;

    \ The filesystem, mounted over the same block device mass storage
    \ presents (msc-blocks below), deliberately: a <blocks> object is a
    \ write-back cache with a lock, and two of them over one flash are
    \ two caches that cannot see each other's dirty sectors and two locks
    \ that serialise nothing.  One shared device means the host's writes
    \ land in the cache this reads, and the mass storage task and the
    \ server tasks take turns on the same lock.
    <fat32-fs> class-size buffer: the-fs

    \ Whether it has been built.  This is RAM, which a warm reboot leaves
    \ alone, so it is cleared at load and on every reboot after that.
    variable fs-built?

    \ The block device mass storage presents to the host, so a site can be
    \ copied onto the same store this serves from
    <blocks> class-size buffer: msc-blocks

  end-module> import

  \ Hand the block store to mass storage, with writes to block zero
  \ allowed so the host can lay down a partition table.  Nothing does this
  \ otherwise: init-usb passes usb-msc-blocks! whatever a word named
  \ usb-msc-blocks evaluates to at compile time, and there is none, so the
  \ host would see a drive with no medium.
  \
  \ Doing it from an initializer means the medium is there before the host
  \ enumerates, so there is no transition for the host to notice and no
  \ waiting for it to poll.
  : init-msc-medium ( -- )
    <blocks> msc-blocks init-object
    true msc-blocks write-blk-block-zero!
    msc-blocks usb-class-msc::usb-msc-blocks!
  ;

  \ Unconditionally: msc-blocks is the store the served filesystem mounts
  \ over as well as the medium mass storage presents, so it must exist
  \ whatever classes a boot selects - and the selection is made at boot
  \ (use-usb-msc?), so a build constant cannot gate it correctly anyway.
  \ Handing it to an unregistered mass storage class just parks it there.
  initializer init-msc-medium

  : init-fs-built-flag ( -- ) false fs-built? ! ;
  initializer init-fs-built-flag
  init-fs-built-flag

  \ Raised when the filesystem has already been built.  Building it again
  \ would leave the file server holding directory and file objects from the
  \ old one.
  : x-usb-ncm-fs-already-built ( -- )
    ." filesystem already built; reboot to rebuild it" cr
  ;

  \ Format the medium from the board: the master boot record, one FAT32
  \ partition filling the store, and the filesystem, one sector to a
  \ cluster, which suits a store this size.  Formatting from this side
  \ ends the dependence on what the host's tools choose for a small
  \ volume, which is FAT16 or FAT12 and a mount error here.  Available
  \ when extra/common/init_fat32.fs was loaded, which the loader file
  \ does; refused under a built filesystem view, so format, reboot,
  \ populate from the host, and serve.  The host is told the medium
  \ changed, so a drive it has mounted goes stale and wants remounting.
  defined? init-fat32-tool [if]
  : format-site-medium ( -- )
    fs-built? @ triggers x-usb-ncm-fs-already-built
    1 msc-blocks init-fat32-tool::init-partition-and-fat32
    msc-blocks block-dev::flush-blocks
    true usb-class-msc::medium-changed? !
  ;
  [then]

  \ Build the filesystem over the block store.  This reads the MBR and the
  \ FAT32 partition in slot 0, so it raises if the drive is unformatted.
  : init-fs ( -- )
    fs-built? @ triggers x-usb-ncm-fs-already-built
    msc-blocks <mbr> [:
      <partition> [: { mbr partition }
        partition 0 mbr partition@
        partition msc-blocks <fat32-fs> the-fs init-object
      ;] with-object
    ;] with-object
    true fs-built? !
  ;

  \ The filesystem being served, for words outside this module that want to
  \ work against the same one rather than build a second view of the store
  : served-fs ( -- fs ) the-fs ;

  \ Serve the filesystem on the NCM interface
  : start-file-server ( -- )
    init-fs
    site-base the-fs site-uri init-files
    server-port my-interface @ start-server
    cr ." file server listening on port " server-port . cr
  ;

end-module
