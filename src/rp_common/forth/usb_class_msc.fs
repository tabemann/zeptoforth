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

\ USB Mass Storage class driver, bulk-only transport with a SCSI command set.
\
\ Owns one interface and one bulk IN/OUT endpoint pair.  The block device it
\ presents is set with usb-msc-blocks!; zero means no medium is present.
\ SCSI work runs on its own task rather than in the USB interrupt handler,
\ because reading and writing blocks can block.
\
\ Requires usb_core.fs.

begin-module usb-class-msc

  usb-core import
  usb-constants import

  oo import
  block-dev import
  task import
  systick import

  \ ------------------------------------------------------------------
  \ Endpoint and interface allocation
  \ ------------------------------------------------------------------

  \ Mass storage data endpoint number (bulk, IN and OUT)
  4 constant msc-data-ep

  \ Endpoint addresses as they appear in the descriptors
  msc-data-ep $80 or constant msc-data-ep-in
  msc-data-ep        constant msc-data-ep-out

  \ Maximum packet size
  64 constant msc-data-packet-size

  \ Number of interfaces this class uses
  1 constant msc-interface-count

  \ Bulk-only transport class request: get the highest logical unit number
  $FE constant MSC_CLASS_GET_MAX_LUN

  \ Bulk-only transport class request: reset the interface.  This is how a
  \ host recovers the transport, so it has to be answered or a stall can
  \ never be cleared.
  $FF constant MSC_CLASS_RESET

  \ Command status wrapper length in bytes
  13 constant msc-csw-size

  \ Command block wrapper length in bytes
  31 constant msc-cbw-size

  \ ------------------------------------------------------------------
  \ Class state
  \ ------------------------------------------------------------------

  \ The block device presented to the host, or 0 for no medium
  0 value blks

  variable LUNS
  variable CBW-phase
  variable response-cmd
  variable prevent-removal

  variable EP4-mailbox
  variable EP4-task
  variable EP4-to-Pico-event
  variable EP4-to-Host-event

  variable LBA-CURRENT
  variable LBA-COUNT

  \ Sense data the next REQUEST SENSE answers with, after a command was
  \ answered with CHECK CONDITION, or 0 to let the medium state decide
  variable pending-sense

  \ DIAG msc-faults:
  \ Commands that failed with an exception from the block device, and the
  \ last exception itself, for inspection from the console
  variable msc-faults
  variable msc-last-fault

  \ SYNCHRONIZE CACHE commands received, for inspection from the console:
  \ whether a host's eject flushed the block cache to flash, or only the
  \ settle timer stood between a reboot and losing the write-back, is a
  \ question this answers from the bench
  \ DIAG msc-syncs
  variable msc-syncs

  \ START STOP UNIT commands received, likewise for the bench: a host's
  \ eject reaches the device this way when it sends no SYNCHRONIZE CACHE
  \ at all, which Ubuntu's was measured doing
  \ DIAG msc-stops
  variable msc-stops

  \ Whether the medium is write protected.  Set with msc-write-protect!,
  \ which also raises a unit attention so the host revalidates and sees
  \ the change.  Enforced on WRITE 10, which is refused with
  \ write-protected sense, and reported in the mode sense data, so a well
  \ behaved host mounts read-only and never writes at all.  Takes effect
  \ at the next command: a write already in its data phase completes.
  variable msc-write-protected?

  \ The status wrapper is staged, then sent when the data phase, if the
  \ command announced one, is over: its status, its residue, and how much
  \ of a rejected OUT data phase remains to be accepted and discarded
  variable csw-status
  variable csw-residue
  variable discard-remaining

  \ Whether the transport has stalled on an invalid command block wrapper.
  \ This latches: the bulk-only transport requires both bulk endpoints to
  \ stay stalled until the host asks for a reset, because an invalid
  \ wrapper leaves neither end knowing how much data was meant to follow.
  variable CBW-stalled?

  \ Set when the medium is changed, so that the next command reports a unit
  \ attention.  That is how a host is told the medium may have changed and
  \ that what it knows about the device is stale; without it, it finds out
  \ only on its next poll of its own accord.
  variable medium-changed?

  \ Mass Storage endpoint to Host
  usb-endpoint-profile buffer: EP4-to-Host
  \ Mass Storage endpoint to Pico
  usb-endpoint-profile buffer: EP4-to-Pico

  \ Set the block device presented by the mass storage class
  \ Set the block device presented to the host.  Changing it raises a unit
  \ attention, pending until the host asks for the sense data.
  : usb-msc-blocks! ( blocks-object -- )
    dup blks <> if true medium-changed? ! then
    to blks
  ;

  \ ------------------------------------------------------------------
  \ SCSI response data
  \ ------------------------------------------------------------------

  create SCSI-inquiry-response-data
  \ from tinyusb/src/class/msc/msc.h
  ( uint8_t peripheral_device_type     : 5;) 0 c,
  ( uint8_t peripheral_qualifier       : 3;)

  ( uint8_t                            : 7;)
  ( uint8_t is_removable               : 1;) 7 bit c,

  ( uint8_t version;)            2 c,

  ( uint8_t response_data_format       : 4;) 2 c,
  ( uint8_t hierarchical_support       : 1;)
  ( uint8_t normal_aca                 : 1;)
  ( uint8_t                            : 2;)

  ( uint8_t additional_length;)       36 5 - c,

  ( uint8_t protect                    : 1;) 0 c,
  ( uint8_t                            : 2;)
  ( uint8_t third_party_copy           : 1;)
  ( uint8_t target_port_group_support  : 2;)
  ( uint8_t access_control_coordinator : 1;)
  ( uint8_t scc_support                : 1;)

  ( uint8_t addr16                     : 1;) 0 c,
  ( uint8_t                            : 3;)
  ( uint8_t multi_port                 : 1;)
  ( uint8_t                            : 1; // vendor specific)
  ( uint8_t enclosure_service          : 1;)
  ( uint8_t                            : 1;)

  ( uint8_t                            : 1; // vendor specific) 0 c,
  ( uint8_t cmd_que                    : 1;)
  ( uint8_t                            : 2;)
  ( uint8_t sync                       : 1;)
  ( uint8_t wbus16                     : 1;)
  ( uint8_t                            : 2;)

  ( uint8_t vendor_id[8]  ; ///< 8 bytes of ASCII data identifying the vendor of the product.)
  char Z c, char e c, char p c, char t c, char o c, char f c, bl c, bl c,   \ zeptof
  ( uint8_t product_id[16]; ///< 16 bytes of ASCII data defined by the vendor.)
  char b c, char l c, char k c, bl c, char M c, char a c, char s c, char s c, bl c, char S c, char t c, char o c, char r c, char a c, char g c, char e c, \ blk Mass Storage
  ( uint8_t product_rev[4]; ///< 4 bytes of ASCII data defined by the vendor.)
  char 1 c, char . c, char 0 c, char 0 c,

  \ Inquiry response length in bytes
  36 constant SCSI-inquiry-response-size

  create SCSI-mode-sense-response-data
  3 c, 0 c,
  0 c,     \ $80 = write protected
  0 c,
  \ 4 bytes total ( from tinyusb/src/class/msc/msc.h )

  \ Mode sense response length in bytes
  4 constant SCSI-mode-sense-response-size

  \ The mode sense response is patched per request (the write protect
  \ bit), so it is assembled here rather than sent from the flash copy
  SCSI-mode-sense-response-size buffer: mode-sense-scratch

  create SCSI-request-sense-data
  $70 c,        \ error
  $00 c,
  $00 c,        \ no error
  0 c, 0 c, 0 c, 0 c,
  $0a c,        \ 10 additional bytes
  0 c, 0 c, 0 c, 0 c,
  $00 c, $00 c,       \ no error
  0 c,
  0 c, 0 c, 0 c,
  \ 18 bytes total

  create SCSI-request-sense-data-no-medium
  $70 c,        \ error
  $00 c,
  $02 c,        \ not ready
  0 c, 0 c, 0 c, 0 c,
  $0a c,        \ 10 additional bytes
  0 c, 0 c, 0 c, 0 c,
  $3a c, $00 c,       \ medium not present
  0 c,
  0 c, 0 c, 0 c,
  \ 18 bytes total

  create SCSI-request-sense-data-medium-changed
  $70 c,        \ error
  $00 c,
  $06 c,        \ unit attention
  0 c, 0 c, 0 c, 0 c,
  $0a c,        \ 10 additional bytes
  0 c, 0 c, 0 c, 0 c,
  $28 c, $00 c,       \ not ready to ready change, medium may have changed
  0 c,
  0 c, 0 c, 0 c,
  \ 18 bytes total

  create SCSI-request-sense-data-unsupported
  $70 c,        \ error
  $00 c,
  $05 c,        \ illegal request
  0 c, 0 c, 0 c, 0 c,
  $0a c,        \ 10 additional bytes
  0 c, 0 c, 0 c, 0 c,
  $20 c, $00 c,       \ invalid/supported command
  0 c,
  0 c, 0 c, 0 c,
  \ 18 bytes total

  create SCSI-request-sense-data-lba-range
  $70 c,        \ error
  $00 c,
  $05 c,        \ illegal request
  0 c, 0 c, 0 c, 0 c,
  $0a c,        \ 10 additional bytes
  0 c, 0 c, 0 c, 0 c,
  $21 c, $00 c,       \ logical block address out of range
  0 c,
  0 c, 0 c, 0 c,
  \ 18 bytes total

  create SCSI-request-sense-data-write-protected
  $70 c,        \ error
  $00 c,
  $07 c,        \ data protect
  0 c, 0 c, 0 c, 0 c,
  $0a c,        \ 10 additional bytes
  0 c, 0 c, 0 c, 0 c,
  $27 c, $00 c,       \ write protected
  0 c,
  0 c, 0 c, 0 c,
  \ 18 bytes total

  create SCSI-request-sense-data-medium-error
  $70 c,        \ error
  $00 c,
  $03 c,        \ medium error
  0 c, 0 c, 0 c, 0 c,
  $0a c,        \ 10 additional bytes
  0 c, 0 c, 0 c, 0 c,
  $11 c, $00 c,       \ unrecovered read error
  0 c,
  0 c, 0 c, 0 c,
  \ 18 bytes total

  \ Request sense response length in bytes
  18 constant SCSI-request-sense-size

  \ Read Format Capacity Response data
  12 buffer: SCSI-format-capacity-data

  \ Read format capacities response length in bytes
  12 constant SCSI-format-capacity-size

  \ Read Capacity Response data
  8 buffer: SCSI-capacity-data

  \ Read capacity response length in bytes
  8 constant SCSI-capacity-size

  \ ------------------------------------------------------------------
  \ Bulk-only transport wrappers
  \ ------------------------------------------------------------------

  \ Mass Storage CBW structure
  begin-structure CBW-size
    field:  CBW-dCBWSignature
    field:  CBW-dCBWTag
    field:  CBW-dCBWDataTransferLength
    cfield: CBW-bmCBWFlags
    cfield: CBW-bCBWLUN
    cfield: CBW-bCBWCBLength
    16 +field CBW-dCBWCB
  end-structure

  begin-structure CSW-size
    field:  CSW-dCSWSignature
    field:  CSW-dCSWTag
    field:  CSW-dCSWDataResidue
    cfield: CSW-bCSWStatus
  end-structure

  CBW-size buffer: CBW-COPY
  CSW-size buffer: CSW
  512 buffer: lba-buf

  \ ------------------------------------------------------------------
  \ Initialisation
  \ ------------------------------------------------------------------

  \ Initialise the mass storage endpoints
  : init-msc-endpoints ( -- )
    msc-data-packet-size true  USB_EP_TYPE_BULK
      msc-data-ep EP4-to-Host init-usb-endpoint-x
    msc-data-packet-size false USB_EP_TYPE_BULK
      msc-data-ep EP4-to-Pico init-usb-endpoint-x
  ;

  \ ------------------------------------------------------------------
  \ SCSI command handling
  \ ------------------------------------------------------------------

  : SCSI-prepare-format-capacity-data
    SCSI-format-capacity-data SCSI-format-capacity-size 0 fill
    8 SCSI-format-capacity-data 3 + c!                  \ list_length
    blks if blks block-count else $FFFF_FFFF then
    reverse-byte-order SCSI-format-capacity-data 4 + ! \ block_num    should be aligned
    2 SCSI-format-capacity-data 8 + c!                  \ 2 - formated media
    blks if blks block-size else 512 then
    dup $ff and 8 lshift swap $ff00 and 8 rshift or SCSI-format-capacity-data 10 + uh!
  ;

  \ What the wrapper in hand announced: how many data bytes it expects
  \ to move, and whether they flow to the host
  : CBW-announced ( -- bytes ) CBW-COPY CBW-dCBWDataTransferLength @ ;
  : CBW-data-in? ( -- in? ) CBW-COPY CBW-bmCBWFlags c@ $80 and 0<> ;

  \ Send the staged status wrapper.  Runs with the IN endpoint idle: at
  \ command time for a command with no data phase, or from the phase 0
  \ completion of whatever data preceded it.
  : send-csw ( -- )
    CBW-COPY CBW-dCBWTag CSW CSW-dCSWTag 4 move
    csw-residue @ CSW CSW-dCSWDataResidue !
    csw-status @ CSW CSW-bCSWStatus c!
    CSW EP4-to-Host dpram-address @ msc-csw-size move
    -1 response-cmd !
    EP4-to-Host msc-csw-size usb-send-data-packet
  ;

  \ Finish the command in hand.  The medium checks run only when nothing
  \ staged a failure already, so a rejection's status and sense survive
  \ the data phase that followed them.
  : SCSI-response ( -- )
    response-cmd @ 0 >= if
      csw-status @ 0= if
        0 { r-val }
        blks 0= medium-changed? @ or if 1 to r-val then
        response-cmd @ case
          SCSI_CMD_TEST_UNIT_READY of r-val endof
          SCSI_CMD_READ_CAPACITY_10 of r-val endof
          SCSI_CMD_READ_10 of r-val endof
          SCSI_CMD_WRITE_10 of r-val endof
          0 swap
        endcase
        csw-status !
        0 pending-sense !
      then
      send-csw
    then
  ;

  : stage-check-condition { sense-data -- }
    sense-data pending-sense !
    1 csw-status !
    CBW-announced csw-residue !
  ;

  \ Fail the command in hand at once, without seeing a data phase out.
  \ For exception recovery, where the data phase may be half done and the
  \ host is going to recover the transport anyway.
  : send-check-condition ( sense-data -- )
    response-cmd @ 0 >= if
      stage-check-condition
      send-csw
    else
      drop
    then
  ;

  \ Fail the command in hand with CHECK CONDITION, holding the given
  \ sense data for the REQUEST SENSE that asks why.  The wrapper is
  \ staged and the data phase the wrapper announced is seen out first,
  \ as the transport requires: no data means the wrapper goes now; data
  \ to the host is ended empty with a zero length packet, whose
  \ completion sends the wrapper; data from the host is accepted and
  \ discarded until the announced bytes have passed, and the wrapper
  \ follows them.  Callers reject at command time, before any data has
  \ moved, so the announced length is exactly what remains.
  : SCSI-check-condition-response ( sense-data -- )
    response-cmd @ 0 >= if
      stage-check-condition
      CBW-announced 0= if
        send-csw
      else
        CBW-data-in? if
          EP4-to-Host 0 usb-send-data-packet
        else
          CBW-announced discard-remaining !
          3 CBW-phase !
        then
      then
    else
      drop
    then
  ;

  \ Send a command's response data, no more of it than the host asked
  \ for, recording the residue.  Asked for none, there is no data stage,
  \ and the command finishes at once.
  : send-response-data { addr bytes -- }
    bytes CBW-announced min { actual }
    CBW-announced actual - csw-residue !
    actual 0> if
      addr EP4-to-Host dpram-address @ actual move
      EP4-to-Host actual usb-send-data-packet
    else
      SCSI-response
    then
  ;

  : read-next-lba
    LBA-COUNT @ 0> if
      lba-buf   blks block-size    LBA-CURRENT @   blks block@   \ read block to lba-buf
      1 LBA-CURRENT +!
      -1 LBA-COUNT +!
      0 EP4-to-Host processed-bytes !
      blks block-size EP4-to-Host total-bytes !
      lba-buf EP4-to-Host source-address !
      lba-buf     EP4-to-Host dpram-address @   EP4-to-Host max-packet-size @     move
      EP4-to-Host EP4-to-Host max-packet-size @ usb-send-data-packet
    else
      0 CBW-phase !
      SCSI-response
    then
  ;

  : write-next-lba { init? -- }
    0 EP4-to-Pico processed-bytes !
    blks block-size EP4-to-Pico total-bytes !
    lba-buf   EP4-to-Pico  source-address !

    init? 0= if
      lba-buf   blks block-size   LBA-CURRENT @  blks block!
      1 LBA-CURRENT +!
      -1 LBA-COUNT +!
    then

    LBA-COUNT @ 0 = if
      0 CBW-phase !
      SCSI-response
    then
  ;

  \ Does the span a command names fit the medium?  Guards the end of the
  \ medium and the wraparound of the 32-bit sum; a span the host should
  \ never ask for, but a corrupt filesystem on its side can, and without
  \ the check it reaches the block device as an out-of-range access.
  : lba-range-valid? { lba count -- valid? }
    lba count + { past-end }
    past-end lba u>=
    past-end blks block-count u<= and
  ;

  : SCSI-command { adr len -- }
    adr c@ case
      SCSI_CMD_INQUIRY of                  \ INQUIRY
        SCSI_CMD_INQUIRY response-cmd !
        SCSI-inquiry-response-data SCSI-inquiry-response-size
        send-response-data
      endof

      SCSI_CMD_TEST_UNIT_READY of                  \ Test unit ready
        SCSI_CMD_TEST_UNIT_READY response-cmd !
        SCSI-response
      endof

      SCSI_CMD_READ_CAPACITY_10 of                  \ Read Capacity
        SCSI_CMD_READ_CAPACITY_10 response-cmd !
        blks if
          blks block-count 1 - reverse-byte-order SCSI-capacity-data !
          blks block-size  reverse-byte-order SCSI-capacity-data 4 + !
          SCSI-capacity-data SCSI-capacity-size send-response-data
        else
          SCSI-request-sense-data-no-medium SCSI-check-condition-response
        then
      endof

      SCSI_CMD_READ_10 of                  \ Read(10)
        SCSI_CMD_READ_10 response-cmd !
        blks if
          CBW-COPY CBW-dCBWCB  2 + u@ reverse-byte-order
          CBW-COPY CBW-dCBWCB  7 + dup c@ swap 1+ c@ swap 8 lshift or
          ( lba num -- )
          2dup lba-range-valid? if
            dup blks block-size * CBW-announced swap - 0 max csw-residue !
            1 CBW-phase !
            LBA-COUNT !
            LBA-CURRENT !
            ['] read-next-lba EP4-to-Host callback-handler !
            read-next-lba
          else
            2drop
            SCSI-request-sense-data-lba-range SCSI-check-condition-response
          then
        else
          SCSI-request-sense-data-no-medium SCSI-check-condition-response
        then
      endof

      SCSI_CMD_MODE_SENSE of                  \ mode sense
        SCSI_CMD_MODE_SENSE response-cmd !
        SCSI-mode-sense-response-data mode-sense-scratch
        SCSI-mode-sense-response-size move
        msc-write-protected? @ if $80 mode-sense-scratch 2 + c! then
        mode-sense-scratch SCSI-mode-sense-response-size send-response-data
      endof

      SCSI_CMD_START_STOP_UNIT of                  \ handle STOP START UNIT
        SCSI_CMD_START_STOP_UNIT response-cmd !
        1 msc-stops +!
        \ A host's eject arrives here, and the one measured sent no
        \ SYNCHRONIZE CACHE first, so the flush rides this command: the
        \ status goes back only once the cache is in flash, which is what
        \ an eject is for
        blks if blks flush-blocks then
        SCSI-response
      endof

      SCSI_CMD_PREVENT_ALLOW_REMOVAL of                  \ prevent/allow media removal
        CBW-COPY CBW-dCBWCB 4 + c@ prevent-removal !
        SCSI_CMD_PREVENT_ALLOW_REMOVAL response-cmd !
        SCSI-response
      endof

      SCSI_CMD_WRITE_10 of                  \ write(10)
        SCSI_CMD_WRITE_10 response-cmd !
        blks 0<> msc-write-protected? @ 0= and if
          CBW-COPY CBW-dCBWCB  2 + u@ reverse-byte-order
          CBW-COPY CBW-dCBWCB  7 + dup c@ swap 1+ c@ swap 8 lshift or
          ( lba num -- )
          2dup lba-range-valid? if
            dup blks block-size * CBW-announced swap - 0 max csw-residue !
            2 CBW-phase !
            LBA-COUNT !
            LBA-CURRENT !
            ['] write-next-lba EP4-to-Pico callback-handler !
            true write-next-lba
          else
            2drop
            SCSI-request-sense-data-lba-range SCSI-check-condition-response
          then
        else
          msc-write-protected? @ if
            SCSI-request-sense-data-write-protected
            SCSI-check-condition-response
          else
            SCSI-request-sense-data-no-medium SCSI-check-condition-response
          then
        then
      endof

      SCSI_CMD_READ_FORMAT_CAPACITIES of                \ read format capacities
        SCSI_CMD_READ_FORMAT_CAPACITIES response-cmd !
        SCSI-prepare-format-capacity-data
        SCSI-format-capacity-data SCSI-format-capacity-size
        send-response-data
      endof

      SCSI_CMD_REQUEST_SENSE of                \ request sense
        pending-sense @ ?dup if
          0 pending-sense !
        else
          medium-changed? @ if
            false medium-changed? !
            SCSI-request-sense-data-medium-changed
          else
            blks 0= if
              SCSI-request-sense-data-no-medium
            else
              SCSI-request-sense-data
            then
          then
        then
        SCSI_CMD_REQUEST_SENSE response-cmd !
        SCSI-request-sense-size send-response-data
      endof

      SCSI_CMD_SYNCHRONIZE_CACHE_10 of                \ SYNCHRONIZE CACHE
        SCSI_CMD_SYNCHRONIZE_CACHE_10 response-cmd !
        1 msc-syncs +!
        blks if blks flush-blocks then
        SCSI-response
      endof

      dup response-cmd !
      SCSI-request-sense-data-unsupported SCSI-check-condition-response
    endcase
  ;

  \ Whether a command block wrapper is one this transport can act on:
  \ exactly thirty-one bytes, the right signature, a logical unit the
  \ device has, and a command block length that fits the field holding it.
  : CBW-valid? { CBW bytes -- valid? }
    bytes msc-cbw-size <> if false exit then
    CBW CBW-dCBWSignature 4 s" USBC" equal-strings? not if false exit then
    CBW CBW-bCBWLUN c@ LUNS @ > if false exit then
    CBW CBW-bCBWCBLength c@ { cb-len }
    cb-len 1 >= cb-len 16 <= and
  ;

  \ Stall both bulk endpoints until the host resets the transport
  : CBW-stall ( -- )
    true CBW-stalled? !
    EP4-to-Host usb-send-stall-packet
    EP4-to-Pico usb-send-stall-packet
  ;

  \ Act on a command block wrapper, or stall if it is not one.  Ignoring an
  \ invalid wrapper leaves the host waiting out its own timeout with no
  \ indication of what went wrong, so the transport stalls instead, which
  \ is what the host is prepared for.
  : CBW-parse { CBW bytes -- }
    CBW bytes CBW-valid? if
      CBW CBW-COPY msc-cbw-size move
      0 csw-status !
      CBW-announced csw-residue !
      CBW CBW-dCBWCB CBW CBW-bCBWCBLength c@  SCSI-command
    else
      CBW-stall
    then
  ;

  \ ------------------------------------------------------------------
  \ Endpoint buffer completion, on the EP4 task
  \ ------------------------------------------------------------------

  : ep4-handler-to-host ( -- )
    EP4-to-Host usb-update-transfer-bytes
    EP4-to-Host usb-toggle-data-pid
    false EP4-to-Host endpoint-busy? !
    CBW-phase @ case
      0 of
        SCSI-response
      endof
      1 of
        EP4-to-Host usb-update-endpoint-byte-counts
        EP4-to-Host usb-get-next-packet-size-to-host 0> if
          EP4-to-Host  usb-get-continue-source-address EP4-to-Host dpram-address @ EP4-to-Host usb-get-next-packet-size-to-host move
          EP4-to-Host EP4-to-Host usb-get-next-packet-size-to-host usb-send-data-packet
        else
          EP4-to-Host callback-handler @ execute
        then
      endof
    endcase
  ;

  : ep4-handler-to-pico ( -- )
    EP4-to-Pico usb-update-transfer-bytes
    EP4-to-Pico usb-toggle-data-pid
    CBW-phase @ case
      0 of
        EP4-to-Pico dpram-address @ EP4-to-Pico transfer-bytes @ CBW-parse
      endof
      2 of
        EP4-to-Pico dpram-address @ EP4-to-Pico source-address @ EP4-to-Pico transfer-bytes @ move
        EP4-to-Pico usb-update-endpoint-byte-counts
        EP4-to-Pico transfer-bytes @ EP4-to-Pico   source-address +!
        EP4-to-Pico usb-get-next-packet-size-to-host 0= if
          false EP4-to-Pico callback-handler @ execute
        then
      endof
      3 of                      \ a rejected command's data, discarded
        EP4-to-Pico transfer-bytes @ negate discard-remaining +!
        discard-remaining @ 0 <= if
          0 CBW-phase !
          send-csw
        then
      endof
    endcase
    CBW-stalled? @ not if
      EP4-to-Pico msc-data-packet-size usb-receive-data-packet
    then
  ;

  \ Default EP4-handler timeout
  10000 constant default-timeout

  \ Unmount test EP4-handler timeout
  20000 constant unmounted-timeout

  \ Mounted state
  0 constant unmounted
  1 constant mounted-0
  2 constant mounted-1

  \ Run one completion handler, catching anything it raises and restoring
  \ the data stack, because try leaves the aborted word's operands behind
  \ and this runs in a loop that must not accumulate them
  : ep4-try { xt -- exception }
    depth { base }
    xt try { exception }
    begin depth base > while drop repeat
    exception
  ;

  \ A command died of an exception, from the block device or beneath it:
  \ an SD card timing out, a read failing its checks, anything blocks
  \ raise.  Without this the exception would kill the EP4 task and the
  \ transport with it, silently, until the next reboot.  Instead the
  \ command in hand is answered with CHECK CONDITION and medium-error
  \ sense, and the transport returns to waiting for a wrapper.  The IN
  \ endpoint is idle here: a handler runs on a completion, which cleared
  \ it, and the exception struck before anything else was armed.  The
  \ receive side is re-armed only when its own handler threw, because the
  \ exception skipped the re-arm at the bottom of that handler and the
  \ other handler leaves it armed.
  : ep4-recover { rearm-out? exception -- }
    1 msc-faults +!
    exception msc-last-fault !
    0 CBW-phase !
    SCSI-request-sense-data-medium-error send-check-condition
    rearm-out? CBW-stalled? @ not and if
      EP4-to-Pico msc-data-packet-size usb-receive-data-packet
    then
  ;

  : EP4-handler
    unmounted { mounted-state }
    systick-counter { begin-tick }
    default-timeout { current-timeout }
    begin
      systick-counter begin-tick - current-timeout > if
        mounted-state case
          unmounted of
            prevent-removal @ if
              mounted-0 to mounted-state
            then
            default-timeout to current-timeout
          endof
          mounted-0 of
            prevent-removal @ 0= if
              mounted-1 to mounted-state
              unmounted-timeout to current-timeout
            else
              default-timeout to current-timeout
            then
          endof
          mounted-1 of
            prevent-removal @ 0= if
              blks if
                blks ['] flush-blocks try if drop 1 msc-faults +! then
              then
              unmounted to mounted-state
            then
            default-timeout to current-timeout
          endof
        endcase
        systick-counter to begin-tick
      then
      current-timeout begin-tick 0 ['] wait-notify-timeout try
      dup ['] x-timed-out = if 2drop drop 0 then ?raise drop
      begin
        EP4-to-Host-event @ if    \ EP4-to-Host interrupt
          0 EP4-to-Host-event !
          ['] ep4-handler-to-host ep4-try ?dup if
            false swap ep4-recover
          then
        then
        EP4-to-Pico-event @ if  \ EP4-to-Pico interrupt
          0 EP4-to-Pico-event !
          ['] ep4-handler-to-pico ep4-try ?dup if
            true swap ep4-recover
          then
        then
      EP4-to-Host-event @ 0= EP4-to-Pico-event @ 0= and until
    again
  ;

  : EP4-task-init
    0 EP4-mailbox !
    0 EP4-to-Pico-event !
    0 EP4-to-Host-event !
    0 ['] EP4-handler 1024 256 512 spawn EP4-task !
    c" EP4-handler" EP4-task @ task-name!
    EP4-mailbox 1 EP4-task @ config-notify
    EP4-task @ run
  ;

  \ Interrupt-side handler: hand the to-host completion to the EP4 task
  : ep4-notify-to-host ( -- )
    1 EP4-to-Host-event !
    0 EP4-task @ notify
  ;

  \ Interrupt-side handler: hand the to-Pico completion to the EP4 task
  : ep4-notify-to-pico ( -- )
    1 EP4-to-Pico-event !
    0 EP4-task @ notify
  ;

  \ ------------------------------------------------------------------
  \ Class requests
  \ ------------------------------------------------------------------

  \ Handle a mass storage class request directed to the host
  : msc-request-to-host ( -- handled? )
    usb-setup setup-request c@ MSC_CLASS_GET_MAX_LUN = if
      0 EP4-to-Pico-event !         \ reinitialize state variables
      0 EP4-to-Host-event !         \ in case of disconnect
      -1 response-cmd !
      0 CBW-phase !
      1 LUNS usb-start-control-transfer-to-host
      true
    else
      false
    then
  ;

  \ ------------------------------------------------------------------
  \ Descriptors
  \ ------------------------------------------------------------------

  \ Emit the mass storage interface and endpoint descriptors into the
  \ configuration descriptor being built.
  : msc-config-descriptors { first-interface -- }
    \ Interface Descriptor MSC
    4 begin-desc first-interface desc-c, $00 desc-c, $02 desc-c, $08 desc-c,
      $06 desc-c, $50 desc-c, $00 desc-c, end-desc
    \ Endpoint Descriptor BULK-IN
    5 begin-desc msc-data-ep-in desc-c, $02 desc-c,
      msc-data-packet-size desc-c, $00 desc-c,
      $00 desc-c, end-desc
    \ Endpoint Descriptor BULK-OUT
    5 begin-desc msc-data-ep-out desc-c, $02 desc-c,
      msc-data-packet-size desc-c, $00 desc-c,
      $00 desc-c, end-desc
  ;

  \ ------------------------------------------------------------------
  \ Class driver hooks and registration
  \ ------------------------------------------------------------------

  \ Return the transport to its ready state, without touching the EP4 task
  \ or the endpoint configuration.  A phase left part way through is the
  \ thing to clear: were it left at the data stage, the next command block
  \ wrapper would be taken for the data that stage was waiting on.
  : reset-msc-transport ( -- )
    0 CBW-phase !
    \ -1 is the no-response-pending sentinel; 0 is a command code, and a
    \ completion straggling in after a reset would answer it with a stale
    \ status wrapper just as the host is resynchronising
    -1 response-cmd !
    0 pending-sense !
    0 csw-status !
    0 csw-residue !
    0 discard-remaining !
    false CBW-stalled? !
    0 LBA-CURRENT !
    0 LBA-COUNT !
    false EP4-to-Host endpoint-busy? !
    false EP4-to-Pico endpoint-busy? !
  ;

  \ Answer a bulk-only mass storage reset.  The host clears the endpoint
  \ halts itself with CLEAR_FEATURE afterwards, so this returns the
  \ transport to its ready state and waits for the next wrapper.  No
  \ SET_CONFIGURATION follows a reset, so the receive endpoint has to be
  \ armed here rather than left to configure-msc.
  : msc-bulk-reset ( -- )
    usb-ack-control-out-request
    reset-msc-transport
    EP4-to-Pico msc-data-packet-size usb-receive-data-packet
  ;

  \ Handle a mass storage class request directed to the Pico
  : msc-request-to-pico ( -- handled? )
    true { handled? }
    usb-setup setup-request c@ case
      MSC_CLASS_RESET of msc-bulk-reset endof
      false to handled?
    endcase
    handled?
  ;

  \ Called once at USB initialisation
  \ Write protect the medium, or release it.  Raises a unit attention so
  \ the host revalidates and sees the change; expect its mount to go
  \ stale until remounted, as with a real card's tab.  When to protect
  \ is the application's affair: anything reading the medium from this
  \ side, a file server included, is only coherent while the host cannot
  \ write under it.
  : msc-write-protect! ( protected? -- )
    msc-write-protected? !
    true medium-changed? !
  ;

  : init-msc ( -- )
    0 LUNS !
    s" USBS" CSW CSW-dCSWSignature swap move
    0 prevent-removal !
    false medium-changed? !
    0 msc-faults !
    0 msc-last-fault !
    0 msc-syncs !
    0 msc-stops !
    false msc-write-protected? !
    reset-msc-transport
    EP4-task-init
  ;

  \ Called when the host sets the device configuration
  : configure-msc ( -- )
    init-msc-endpoints
    EP4-to-Pico msc-data-packet-size usb-receive-data-packet
  ;

  \ Register the mass storage class driver with the USB core.  Its single
  \ interface has only alternate setting 0, so it needs no
  \ class-set-interface-hook; the core handles SET_INTERFACE for it.
  \ Called from the reboot hook and usb-orderly-detach: whatever is
  \ dirty in the block cache goes to flash before the device leaves the
  \ bus or resets.  The periodic flush and the eject-time flush normally
  \ leave nothing to do; this is the guarantee that a reboot cannot race
  \ them, which one measurably did.
  : detach-msc ( -- )
    blks if blks ['] flush-blocks try if drop then then
  ;

  : register-msc-class { first-interface -- }
    register-usb-class { driver }
    first-interface msc-interface-count driver class-interfaces!
    ['] init-msc             driver class-init-hook !
    ['] configure-msc        driver class-configured-hook !
    ['] reset-msc-transport  driver class-reset-hook !
    ['] detach-msc           driver class-detach-hook !
    ['] msc-request-to-host  driver class-request-to-host-hook !
    ['] msc-request-to-pico  driver class-request-to-pico-hook !
    ['] ep4-notify-to-host  msc-data-ep register-ep-to-host
    ['] ep4-notify-to-pico  msc-data-ep register-ep-to-pico
  ;

end-module
