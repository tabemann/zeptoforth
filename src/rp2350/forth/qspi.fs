\ Copyright (c) 2022-2024 Travis Bemann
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

\ Compile this to flash
compile-to-flash

begin-module qspi

  internal import

  begin-module qspi-internal
  
    \ Quad SPI map base
    $10000000 constant QUADSPI_Map_Base

    \ Size of the area at the start of flash used by the kernel and dictionary
    $200000 constant QUADSPI_Hidden_Size

    \ Size of the largest supported flash
    $1000000 constant QUADSPI_Max_Size

    \ Flash address translation registers, one per 4 MiB of address space
    $400D0034 constant QMI_ATRANS0
    4 constant QMI_ATRANS_COUNT

    \ Get the physical flash address a translation register maps to
    : atrans-base@ ( index -- bytes )
      cells QMI_ATRANS0 + @ $FFF and 12 lshift
    ;

    \ Get the number of bytes a translation register maps
    : atrans-size@ ( index -- bytes )
      cells QMI_ATRANS0 + @ 16 rshift $7FF and 12 lshift
    ;

    \ Get the physical end of the flash mapped contiguously from the start of
    \ the address space; with a partition this is the end of the partition
    : mapped-end ( -- bytes )
      0 atrans-base@ ( end )
      QMI_ATRANS_COUNT 0 do
        i atrans-base@ over <> if unloop exit then
        i atrans-size@ tuck + swap ( end' size )
        $400000 <> if unloop exit then
      loop
    ;

    \ Usable Quad SPI base address, set on boot
    variable qspi-base-addr

    \ Usable Quad SPI size, set on boot
    variable qspi-bytes

    \ Find the usable Quad SPI flash. Sectors have to be aligned physically, and
    \ a partition need not start on a sector boundary, so this is calculated with
    \ physical flash addresses.
    : init-qspi-range ( -- )
      0 atrans-base@ { offset }
      offset QUADSPI_Hidden_Size + $FFFF + $FFFF bic { start }
      mapped-end flash-chip-size min $FFFF bic { end }
      QUADSPI_Map_Base start offset - + qspi-base-addr !
      end start - 0 max qspi-bytes !
    ;

  end-module> import
    
  \ Internal words which are exported through this module
  ' mass-qspi! export mass-qspi! \ ( data-addr bytes addr -- )
  ' cqspi! export cqspi! \ ( c addr -- )
  ' hqspi! export hqspi! \ ( h addr -- )
  ' qspi!  export qspi!  \ ( x addr -- )
  ' 2qspi! export 2qspi! \ ( d addr -- )
  ' erase-qspi-sector export erase-qspi-sector \ ( addr -- )

  \ Get whether QSPI is initialized
  : qspi-inited? ( -- flag ) true ;

  \ Get whether mapping QSPI is enabled
  : map-qspi-enabled? ( -- flag ) true ;

  \ Get the base usable Quad SPI address
  : qspi-base ( -- addr ) qspi-base-addr @ ;

  \ Get the usable Quad SPI flash size, as limited by the flash chip and, if
  \ there is one, by the partition
  : qspi-size ( -- bytes ) qspi-bytes @ ;

  \ The largest possible value of QSPI-SIZE, for sizing buffers
  QUADSPI_Max_Size QUADSPI_Hidden_Size - constant qspi-max-size

  \ Bulk erase QSPI
  : erase-qspi-bulk ( -- )
    qspi-base qspi-size + qspi-base ?do i erase-qspi-sector $10000 +loop
  ;
    
end-module

\ Initialize
: init ( -- )
  init
  qspi::qspi-internal::init-qspi-range
;

\ Reboot
reboot
