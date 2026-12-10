\ Copyright (c) 2023-2025 Travis Bemann
\ Copyright (c) 2024-2026 Serialcomms (GitHub)
\ Copyright (c) 2025 Paul Koning
\ Copyright (c) 2026 Yaroslav Salnikov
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

\ The composite USB device this build presents.
\
\ This is the only file that knows which classes are present, and the
\ selection is made twice over.  A setup file sets the build's defaults by
\ defining any of usb-cdc?, usb-msc? and usb-ncm? before including this
\ file; whatever it leaves undefined takes the default below, which is the
\ console and mass storage, as the builds have always been.  Then at every
\ boot the dictionary is searched for use-usb-cdc?, use-usb-msc? and
\ use-usb-ncm?, so the selection can be changed without rebuilding:
\
\   compile-to-flash
\   true constant use-usb-ncm?
\   commit-flash
\
\ (commit-flash matters: flash writes are buffered, and a reboot before
\ the flush loses the definition) and a reboot - usb-detach-reboot
\ (usb_core.fs) leaves the bus tidily, giving a hub time to see the
\ device go and the host a clean re-enumeration - brings the device up
\ with NCM.  A name not found takes the build's default, so a kernel with
\ nothing compiled after it enumerates as built; recompiling a constant
\ shadows the old one, so the latest compiled value wins.
\
\ The boot lookup walks the flash dictionary linearly (find-all-dict), so
\ the newest definition always decides, and the boot names differ from
\ the build names.  Both guard against the same thing: a word inside the
\ image save-flash-mini-dict stores cannot be shadowed across a reboot
\ where ordinary lookup is concerned, and the image is re-saved whenever
\ the newest flash word is not in it, absorbing new definitions.  The linear
\ walk keeps the selection correct whatever the image holds; the fresh
\ names keep the console honest for the first definition at least.  After
\ later toggles the console's own reading of a flag can be stale, so the
\ word that tells the truth about the running selection is usb-classes
\ below.  Two guards apply at boot: a build whose
\ console is USB keeps CDC whatever the flags say, because losing it
\ would take the console too, and a selection with nothing in it falls
\ back to the build's defaults.
\
\ Interface numbers are allocated at boot, in order, to the classes that
\ are present, so leaving one out renumbers those after it rather than
\ leaving a gap, and the configuration descriptor is written at boot from
\ each enabled class's own descriptor fragment. Endpoint numbers are
\ chosen by the class files themselves, and a class that is not registered
\ claims none.
\
\ Every class file is loaded whichever classes are selected, because
\ #include is resolved by the loader rather than by Forth and so cannot be
\ made conditional. An unselected class therefore costs its code in flash
\ but registers nothing: no interface, no endpoints, no task, nothing run.
\
\ Requires usb_core.fs and the class files it names below.

\ ------------------------------------------------------------------
\ Class selection
\ ------------------------------------------------------------------

defined? usb-cdc? not [if] true  constant usb-cdc? [then]
defined? usb-msc? not [if] true  constant usb-msc? [then]
defined? usb-ncm? not [if] false constant usb-ncm? [then]

0

usb-console? usb-cdc? not and [if]
  ." 'usb-cdc?' must be true to carry a USB console" cr
  1+
[then]

usb-cdc? usb-msc? or usb-ncm? or not [if]
  ." at least one USB class must be selected" cr
  1+
[then]

0> [if]
  usb-class-selection-invalid
[then]

begin-module usb-device

  usb-core import
  usb-constants import
  usb-class-cdc import
  usb-class-msc import
  usb-class-ncm import

  \ ------------------------------------------------------------------
  \ Interface numbering
  \ ------------------------------------------------------------------

  \ Each class takes its interfaces after the one before it, numbered at
  \ boot in build-and-register-usb-classes below, and a class that is
  \ absent takes none.  CDC takes two, MSC one, NCM two.
  \
  \ Endpoint numbers are not allocated here.  Each class fixes its own in
  \ its own file, so they do not move when a class is left out:
  \
  \   0  control, both directions      core
  \   1  bulk, both directions         CDC   console data
  \   2  bulk, both directions         NCM   NTB blocks, alt setting 1 only
  \   3  interrupt in                  CDC   serial state
  \   4  bulk, both directions         MSC   bulk-only transport
  \   5  interrupt in                  NCM   link and speed notifications
  \
  \ 2 and 5 were spare for a second CDC that was never used.  max-usb-
  \ endpoints is 16, so anything added later takes 6 upwards.
  \ ------------------------------------------------------------------
  \ Boot-time class selection
  \ ------------------------------------------------------------------

  \ Which classes this boot offers, read from the dictionary by init-usb
  variable usb-cdc-enabled?
  variable usb-msc-enabled?
  variable usb-ncm-enabled?

  \ The value of a flag constant found in the flash dictionary, or the
  \ default where none is.  Searched at boot, so a constant compiled to
  \ flash after the USB stack is what the next boot sees.  The search is
  \ find-all-dict, a linear walk from flash-latest, deliberately: the
  \ newest definition then always wins.  Looked up through find, a flag
  \ absorbed into the saved mini-dictionary image cannot be shadowed
  \ across a reboot, and since the image is re-saved when the newest
  \ flash word is not in it, the first boot after any definition absorbs
  \ it, so the very next toggle would silently revert.
  : find-flag ( addr bytes default -- flag )
    { default }
    flash-latest find-all-dict ?dup if >xt execute else default then
  ;

  \ Read the class flags, with the two guards the header describes: a USB
  \ console keeps CDC, and an empty selection becomes the build's own.
  : read-usb-class-flags ( -- )
    s" use-usb-cdc?" usb-cdc? find-flag usb-console? or usb-cdc-enabled? !
    s" use-usb-msc?" usb-msc? find-flag usb-msc-enabled? !
    s" use-usb-ncm?" usb-ncm? find-flag usb-ncm-enabled? !
    usb-cdc-enabled? @ usb-msc-enabled? @ or usb-ncm-enabled? @ or not if
      usb-cdc? usb-cdc-enabled? !
      usb-msc? usb-msc-enabled? !
      usb-ncm? usb-ncm-enabled? !
    then
  ;

  \ The classes this boot actually selected.  The authoritative answer:
  \ reading a flag constant at the console can show a stale value once
  \ the mini-dictionary image has absorbed an older definition of it,
  \ but this is what init-usb read.
  : usb-classes ( -- )
    ." cdc: " usb-cdc-enabled? @ if ." yes" else ." no" then
    ."   msc: " usb-msc-enabled? @ if ." yes" else ." no" then
    ."   ncm: " usb-ncm-enabled? @ if ." yes" else ." no" then cr
  ;

  \ ------------------------------------------------------------------
  \ String descriptors
  \ ------------------------------------------------------------------

  : usb-string-1 ( -- addr ) c" zeptoforth" ;
  : usb-string-2 ( -- addr ) c" zeptoforth CDC Console" ;

  \ The index the NCM Ethernet functional descriptor points at for the MAC
  \ address, after the manufacturer, product and serial number
  4 constant ncm-mac-string-index

  \ The string at each index of 1 or more, or zero where there is none.
  \ Index 0 is the language ID, which the core answers itself.
  \ usb-string-3 is the serial number the core generates from the board's
  \ unique ID, and ncm-mac-string is the MAC address.
  : device-string-xt@ { index -- xt | 0 }
    0 { xt }
    index case
      1 of ['] usb-string-1 to xt endof
      2 of ['] usb-string-2 to xt endof
      3 of ['] usb-string-3 to xt endof
      ncm-mac-string-index of
        usb-ncm-enabled? @ if ['] ncm-mac-string to xt then
      endof
    endcase
    xt
  ;

  \ ------------------------------------------------------------------
  \ Device descriptor
  \ ------------------------------------------------------------------

  \ USB Standard Device Descriptor - 18 bytes
  create device-data
  USB_DT_DEVICE :desc
  \ USB_VERSION_BCD
  $00 c, $02 c,
  \ USB_MISC_IAD_DEVICE (IAD = Interface Association Device)
  $EF c, $02 c, $01 c,
  \ USB_EP0_MAX
  $40 c,

  \ https://github.com/pidcodes/pidcodes.github.com/pull/1024
  \ USB_VENDOR_ID
  $09 c, $12 c,
  \ USB_PRODUCT_ID
  $CC c, $CC c,

  \ USB_PRODUCT_BCD
  $00 c, $02 c,
  \ STRING_MANUFACTURER
  $01 c,
  \ STRING_PRODUCT
  $02 c,
  \ STRING_SERIAL
  $03 c,
  \ CONFIGURATIONS
  $01 c,
  ;desc4

  \ ------------------------------------------------------------------
  \ Configuration descriptor
  \ ------------------------------------------------------------------

  \ The configuration descriptor is written at boot into usb-config-buffer
  \ (usb_core.fs): the header, then each enabled class's own interface and
  \ endpoint descriptors in interface number order, then the totals
  \ patched into the header.  Each class is registered as its descriptors
  \ are written, so the interface numbers in the descriptors and in the
  \ registry cannot disagree.
  : build-and-register-usb-classes ( -- config-addr config-bytes )
    desc-here @ { config-start }
    0 { interfaces }
    USB_DT_CONFIG begin-desc
      0 desc-c, 0 desc-c,                 \ wTotalLength, patched below
      0 desc-c,                           \ bNumInterfaces, patched below
      $01 desc-c, $00 desc-c, $80 desc-c, $FA desc-c,
    end-desc
    usb-cdc-enabled? @ if
      interfaces register-cdc-class
      interfaces cdc-config-descriptors
      cdc-interface-count +to interfaces
    then
    usb-msc-enabled? @ if
      interfaces register-msc-class
      interfaces msc-config-descriptors
      msc-interface-count +to interfaces
    then
    usb-ncm-enabled? @ if
      interfaces register-ncm-class
      interfaces ncm-mac-string-index ncm-config-descriptors
      ncm-interface-count +to interfaces
    then
    desc-here @ config-start - { config-bytes }
    config-bytes config-start 2 + c!
    config-bytes 8 rshift config-start 3 + c!
    interfaces config-start 4 + c!
    config-start config-bytes
  ;

  \ ------------------------------------------------------------------
  \ Bring-up
  \ ------------------------------------------------------------------

  \ Read the class selection from the dictionary, register what it names,
  \ write the matching configuration descriptor, then start USB.
  : init-usb ( -- )
    init-usb-class-registry
    read-usb-class-flags
    init-usb-descriptors
    build-and-register-usb-classes { config-addr config-bytes }
    device-data config-addr config-bytes
    ['] device-string-xt@ usb-descriptors!
    init-usb-core
  ;

end-module
