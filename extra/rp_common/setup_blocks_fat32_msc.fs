\ Copyright (c) 2024-2027 Travis Bemann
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

compile-to-ram

#include extra/common/init_fat32.fs

begin-module prepare-blocks-fat32

  oo import
  fat32 import
  block-dev import
  blk import
  
  \ Prepare the FAT32 filesystem
  : prepare ( -- )
    <blocks> [:
      dup <mbr> [: { dev mbr }
        mbr mbr-valid? not if
          block::erase-all-blocks
          true dev write-blk-block-zero!
          true dev write-through!
          4 dev init-fat32-tool::init-partition-and-fat32
        else
          \ The first partition need not start at sector one.
          dev mbr <partition> [: { dev mbr part }
            part 0 mbr partition@
            part dev simple-blocks-fat32::simple-blocks-fat32-internal::check-volume-size
            part partition-first-sector @
          ;] with-object { first }
          dev first fat32::fat32-internal::sector-size [: { dev first scratchpad }
            scratchpad fat32::fat32-internal::sector-size first dev block@
            s\" \xEB\x58\x90MSWIN4.1" scratchpad $000 + over equal-strings? not
            scratchpad $1FE + c@ $55 <> or
            scratchpad $1FF + c@ $AA <> or
            \ Keep the legacy repair local to the layout initialized here.
            first 1 = and if
              true dev write-through!
              \ Magic for Windows
              s\" \xEB\x58\x90MSWIN4.1" scratchpad $000 + swap move
              $55 scratchpad $1FE + c! \ magic 55
              $AA scratchpad $1FF + c! \ magic AA
              scratchpad fat32::fat32-internal::sector-size first dev block!
            then
          ;] with-aligned-allot
        then         
      ;] with-object
    ;] with-object
  ;
  
end-module> import

\ BE AWARE THAT THIS STEP CAN TAKE A LENGTHY AMOUNT OF TIME, ESPECIALLY WITH
\ 16 MiB OF FLASH (E.G. WITH THE PIMORONI PICO PLUS 2).
\
\ ALSO BE AWARE THAT WHEN EXECUTING THIS STEP USING THE USB CDC CONSOLE THE
\ CONSOLE MAY DISCONNECT AT THIS POINT WITH 16 MiB OF FLASH, RESULTING IN AN
\ ERROR. IF THIS HAPPENS PLEASE REBOOT AND RELOAD THIS FILE.
prepare

compile-to-flash

\ Compile code to set up blocks FAT32 on boot
defined? setup-blocks-fat32 not [if]

  begin-module setup-blocks-fat32

    oo import
    simple-blocks-fat32 import
    
    \ The blocks FAT32 filesystem
    <simple-blocks-fat32-fs> class-size aligned-buffer: my-fs
    
    \ Setup the blocks FAT32 filesystem
    : mount-blocks ( -- )
      <simple-blocks-fat32-fs> my-fs init-object
      true my-fs write-through!
      my-fs fat32-tools::current-fs!
      my-fs simple-blocks-fat32-internal::simple-blocks-fat32-dev
      usb-msc-class::usb-msc-blocks!
    ;
    
    \ Let the user reach the console even if the old volume no longer fits.
    : setup ( -- )
      ['] mount-blocks try dup ['] x-invalid-blocks-volume = if
        execute
      else
        ?raise
      then
    ;

  end-module> import

  initializer setup

[then]

reboot
