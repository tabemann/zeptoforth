\ Copyright (c) 2023-2026 Travis Bemann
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
\ The interrupt handler does see each transfer to the host through, a
\ packet at a time, once the task has started it, and within a READ it
\ starts the next block's transfer itself when the task has one fetched.
\
\ A host's eject withdraws the medium; msc-eject does the same from this
\ side, and msc-insert puts it back and tells the host it changed.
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

  \ The medium an eject withdrew, kept so that it can be put back, or 0
  0 value ejected-blks

  \ Whether init-msc has run, so that the class task exists
  false value msc-started?

  \ Whether the medium was withdrawn by the host's own eject, which a
  \ load from the host or a fresh enumeration undoes; an eject from this
  \ side stays until msc-insert
  variable host-ejected?

  \ An eject asked for from another task, carried out by the class task
  \ once no command is in hand
  variable eject-request?

  \ Whether a read has first been started
  variable read-first-started?

  \ Priority of the class task.  Above the default of 0, so that a
  \ completion is acted on ahead of the console and network tasks: every
  \ command and every block of a READ waits on this task being scheduled.
  \ It blocks between completions, so the others run then; a write-back
  \ to flash does hold them off for as long as it takes.  On a board with
  \ nothing else running, 0 and 1 measured the same.
  0 ( 1 ) constant msc-task-priority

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

  \ DIAG msc-read-timing:
  \ Where the time of a READ goes, a block at a time, in microseconds
  \ summed over read-blocks blocks: fetching the block from the block
  \ device, sending it (from the transfer starting to its last packet
  \ completing), and the class task being woken for the next (from that
  \ completion to the task acting on it, with the longest single wait).
  \ read-irqs counts the interrupt handler's calls while blocks were being
  \ sent: eight a block means it ran once per packet, so the packets left
  \ at the pace the host collected them; nearer four means it found two
  \ packets gone each time, so it was the handler that ran late.
  \ read-irq-log holds, for the latest block, when each of those calls
  \ came (microseconds from the transfer starting) and how many packets
  \ had gone by the end of it.
  \ Displayed and zeroed by msc-read-timing.
  16 constant read-irq-log-size
  read-irq-log-size 2 * cells buffer: read-irq-log
  variable read-irq-log-count
  variable read-blocks
  variable read-irqs
  variable read-fetch-us
  variable read-send-us
  variable read-wake-us
  variable read-wake-max-us
  \ Stamps: a block's fetch started, its transfer started, and completed
  variable read-fetch-stamp
  variable read-start-stamp
  variable read-done-stamp

  : reset-read-timing ( -- )
    0 read-blocks !
    0 read-irq-log-count !
    0 read-irqs !
    0 read-fetch-us !
    0 read-send-us !
    0 read-wake-us !
    0 read-wake-max-us !
  ;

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

  \ Set when a medium is inserted or its write protection changes, so
  \ that the next command other than INQUIRY and REQUEST SENSE fails once
  \ with a unit attention (SPC-2 5.6.5).  That is how a host is told that
  \ what it knows about the medium is stale, and reads it again.
  variable medium-changed?

  \ Mass Storage endpoint to Host
  usb-endpoint-profile buffer: EP4-to-Host
  \ Mass Storage endpoint to Pico
  usb-endpoint-profile buffer: EP4-to-Pico

  \ Set the block device presented to the host, or 0 for none.  A new
  \ medium raises a unit attention, reported to the host's next command;
  \ taking the medium away does not, as that is reported as no medium.
  \ Not to be used to take the medium away while the host may be
  \ transferring: msc-eject is for that.
  : usb-msc-blocks! ( blocks-object -- )
    0 to ejected-blks
    false host-ejected? !
    dup 0<> over blks <> and if true medium-changed? ! then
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

  create SCSI-request-sense-data-removal-prevented
  $70 c,        \ error
  $00 c,
  $05 c,        \ illegal request
  0 c, 0 c, 0 c, 0 c,
  $0a c,        \ 10 additional bytes
  0 c, 0 c, 0 c, 0 c,
  $53 c, $02 c,       \ medium removal prevented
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

  \ Read-ahead.  A READ keeps one block on the wire and meanwhile fetches
  \ the next into the other of two buffers, so that a block's fetch and
  \ its predecessor's send overlap: measured one after the other they
  \ took 384 us and 583 us a block, 314 kB/s, and overlapped 435 kB/s.
  \
  \ The class task fetches; whichever of the task and the interrupt
  \ handler finds the wire idle and a fetched block waiting starts its
  \ send.  The task decides with interrupts masked, the handler runs on
  \ the same core, so exactly one of them does.  The handler takes the
  \ waiting block only when read-ahead-ready? is set, which the task sets
  \ only after its fetch is complete, so the task never writes to a
  \ buffer the handler may send.
  512 buffer: lba-buf-b

  \ The buffer on the wire or last sent, and the one fetched into
  variable read-send-buf
  variable read-ahead-buf

  \ Set by the task: the fetched block has not been sent yet
  variable read-ahead-ready?

  \ A block's transfer is in progress
  variable read-sending?

  \ Blocks of this READ not yet completely sent
  variable read-unsent

  \ Bytes in a block of the medium being read
  variable read-bytes

  \ The exception a fetch raised, held until the wire is idle
  variable read-fault

  \ ------------------------------------------------------------------
  \ Initialisation
  \ ------------------------------------------------------------------

  \ Initialise the mass storage endpoints.  The endpoint to the host has
  \ both of its hardware buffers in use, so that a packet is ready while
  \ another is on the wire: a block's eight packets measured 73 us apart
  \ on an RP2350.  The endpoint to the Pico keeps one.
  : init-msc-endpoints ( -- )
    msc-data-packet-size true  USB_EP_TYPE_BULK
      msc-data-ep EP4-to-Host init-usb-double-buffered-endpoint-x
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
    blks if 2 else 3 then
    SCSI-format-capacity-data 8 + c!        \ 2 formatted media, 3 no media
    blks if blks block-size else 512 then
    dup $ff and 8 lshift swap $ff00 and 8 rshift or SCSI-format-capacity-data 10 + uh!
  ;

  \ What the wrapper in hand announced: how many data bytes it expects
  \ to move, and whether they flow to the host
  : CBW-announced ( -- bytes ) CBW-COPY CBW-dCBWDataTransferLength @ ;
  : CBW-data-in? ( -- in? ) CBW-COPY CBW-bmCBWFlags c@ $80 and 0<> ;

  \ Send to the host: a whole response, status wrapper or block as one
  \ transfer of exactly its length, or nothing, which is one zero length
  \ packet.  The data is copied a packet at a time as the transfer goes,
  \ so it has to stay put until the completion.  Runs on the class task
  \ with the endpoint idle.
  : msc-send ( addr bytes -- )
    swap EP4-to-Host -rot usb-start-double-buffered-send-exact
  ;

  \ Send the staged status wrapper.  Runs with the IN endpoint idle: at
  \ command time for a command with no data phase, or from the phase 0
  \ completion of whatever data preceded it.
  : send-csw ( -- )
    CBW-COPY CBW-dCBWTag CSW CSW-dCSWTag 4 move
    csw-residue @ CSW CSW-dCSWDataResidue !
    csw-status @ CSW CSW-bCSWStatus c!
    -1 response-cmd !
    CSW msc-csw-size msc-send
  ;

  \ Finish the command in hand.  The medium checks run only when nothing
  \ staged a failure already, so a rejection's status and sense survive
  \ the data phase that followed them.
  : SCSI-response ( -- )
    response-cmd @ 0 >= if
      csw-status @ 0= if
        0 { r-val }
        blks 0= if 1 to r-val then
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
          0 0 msc-send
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
      addr actual msc-send
    else
      SCSI-response
    then
  ;

  \ Send the fetched block and make the buffer just sent the one to fetch
  \ into.  For the class task with interrupts masked, or the interrupt
  \ handler; msc-send unmasks them as it returns, so it comes last.
  : read-send-ahead ( -- )
    read-ahead-buf @ read-send-buf @ read-ahead-buf ! dup read-send-buf !
    false read-ahead-ready? !
    true read-sending? !
    timer::us-counter-lsb read-start-stamp !    \ DIAG msc-read-timing
    0 read-irq-log-count !                      \ DIAG msc-read-timing
    read-bytes @ msc-send
  ;

  \ End the READ's data phase once every block has gone: raise what a
  \ fetch raised, now that the endpoint is idle for the answer, or send
  \ the status.
  : read-finish? ( -- )
    CBW-phase @ 1 = read-unsent @ 0= and read-sending? @ not and if
      0 CBW-phase !
      read-fault @ ?dup if 0 read-fault ! ?raise then
      SCSI-response
    then
  ;

  \ A fetch failed.  No further block is fetched or sent; the one on the
  \ wire, if any, finishes first.
  : read-fetch-failed ( exception -- )
    read-fault !
    0 LBA-COUNT !
\    disable-int
    read-sending? @ if 1 else 0 then read-unsent !
\    enable-int
  ;

  \ Fetch blocks for as long as there is a buffer free to fetch into, and
  \ start a block's send when the wire is idle.  Runs on the class task:
  \ when a READ arrives, and whenever a block's send completes.
  : read-pump ( -- )
    begin
      read-ahead-ready? @ not LBA-COUNT @ 0> and read-fault @ 0= and
    while
      timer::us-counter-lsb read-fetch-stamp !  \ DIAG msc-read-timing
      read-ahead-buf @ read-bytes @ LBA-CURRENT @ blks ['] block@ try
      ?dup if
        >r 2drop 2drop r> read-fetch-failed
      else
        \ DIAG msc-read-timing
        timer::us-counter-lsb read-fetch-stamp @ - read-fetch-us +!
        1 read-blocks +!
        1 LBA-CURRENT +!
        -1 LBA-COUNT +!
\        disable-int
        \ a reset since the fetch began has ended the READ
        CBW-phase @ 1 <> if ( enable-int ) exit then
        read-sending? @ if
          true read-ahead-ready? !
\          enable-int
        else
          read-send-ahead
        then
      then
    repeat
    read-finish?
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

  \ Write back, then take the medium away from the host, keeping it for
  \ restore-medium.  From then on commands that need it answer no medium.
  \ For the class task with no data phase in progress: a host's eject
  \ command, or an eject request picked up between commands.  A failed
  \ write-back is counted and the medium goes regardless.
  : withdraw-medium ( -- )
    blks ?dup if
      dup ['] flush-blocks try if drop 1 msc-faults +! then
      to ejected-blks
      0 to blks
    then
  ;

  \ Put back the medium an eject withdrew.  Safe from any task and from
  \ the interrupt handler: with no medium there is no transfer to
  \ disturb, and the flag is set before the medium appears.
  : restore-medium { attention? -- }
    ejected-blks ?dup if
      attention? if true medium-changed? ! then
      false host-ejected? !
      to blks
      0 to ejected-blks
    then
  ;

  \ START STOP UNIT.  LoEj without Start is the host's eject: write back
  \ and withdraw the medium, refused while the host has removal
  \ prevented.  LoEj with Start loads again what the host itself ejected.
  \ Anything else writes back: a host's eject may send no SYNCHRONIZE
  \ CACHE at all, and the status goes back only once the cache is in
  \ flash.
  : SCSI-start-stop { flags -- }
    flags 3 and case
      2 of
        prevent-removal @ if
          SCSI-request-sense-data-removal-prevented
          SCSI-check-condition-response
        else
          blks if withdraw-medium true host-ejected? ! then
          SCSI-response
        then
      endof
      3 of
        host-ejected? @ if false restore-medium then
        SCSI-response
      endof
      blks if blks flush-blocks then
      SCSI-response
    endcase
  ;

  \ A pending unit attention is reported to any command but INQUIRY and
  \ REQUEST SENSE, once: the command fails, and the REQUEST SENSE that
  \ follows is told the medium may have changed
  : report-unit-attention? { opcode -- reported? }
    medium-changed? @
    opcode SCSI_CMD_INQUIRY <> and
    opcode SCSI_CMD_REQUEST_SENSE <> and if
      false medium-changed? !
      opcode response-cmd !
      SCSI-request-sense-data-medium-changed SCSI-check-condition-response
      true
    else
      false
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
    adr c@ report-unit-attention? if exit then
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
            dup read-unsent !
            LBA-COUNT !
            LBA-CURRENT !
            blks block-size read-bytes !
            false read-ahead-ready? !
            false read-sending? !
            0 read-fault !
            1 CBW-phase !
            read-pump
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
        CBW-COPY CBW-dCBWCB 4 + c@ SCSI-start-stop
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

  \ A transfer to the host has gone: a response, a status wrapper, or
  \ one block of a READ, whose completion fetches and sends the next.
  \ The interrupt handler has seen its packets through
  \ (ep4-notify-to-host).
  : ep4-handler-to-host ( -- )
    CBW-phase @ case
      0 of SCSI-response endof
      1 of
        read-first-started? @ if
          false read-first-started? !
          \ DIAG msc-read-timing
          timer::us-counter-lsb dup read-done-stamp !
          read-start-stamp @ - read-send-us +!
          \ a block has gone: send the next if it is waiting
          -1 read-unsent +!
          read-ahead-ready? @ if
            read-send-ahead
          else
            false read-sending? !
          then
        then
        \ DIAG msc-read-timing
        timer::us-counter-lsb read-done-stamp @ -
        dup read-wake-us +!
        read-wake-max-us @ max read-wake-max-us !
        read-pump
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
  \ it, and the exception struck before anything else was armed; a READ,
  \ which fetches with a block on the wire, holds its exception until
  \ that block has gone (read-finish?).  The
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

  \ Carry out an eject asked for by msc-eject, once no command is in
  \ hand.  Runs on the class task at every pass of its loop, which a
  \ completion, the request's own notify or the loop's timeout brings
  \ round.
  : service-eject-request ( -- )
    eject-request? @ if
      response-cmd @ -1 = CBW-phase @ 0= and if
        withdraw-medium
        false host-ejected? !
        false eject-request? !
      then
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
      service-eject-request
    again
  ;

  : EP4-task-init
    0 EP4-mailbox !
    0 EP4-to-Pico-event !
    0 EP4-to-Host-event !
    0 ['] EP4-handler 1024 256 1024 spawn EP4-task !
    c" EP4-handler" EP4-task @ task-name!
    EP4-mailbox 1 EP4-task @ config-notify
\    msc-task-priority EP4-task @ task-priority!
    EP4-task @ run
  ;

  \ Interrupt-side handler for the endpoint to the host.  Packets of the
  \ transfer in progress are replaced from here as they go, so that one
  \ is always ready while another is on the wire, and the class task is
  \ woken once, when the whole transfer has gone.
  \ DIAG msc-read-timing: note one interrupt of a block's transfer
  : log-read-irq ( -- )
    read-irq-log-count @ { index }
    index read-irq-log-size < if
      timer::us-counter-lsb read-start-stamp @ -
      read-irq-log index 2 * cells + !
      EP4-to-Host packets-done @
      read-irq-log index 2 * 1+ cells + !
      index 1+ read-irq-log-count !
    then
  ;

  : ep4-notify-to-host ( -- )
    CBW-phase @ 1 = { reading? }
    reading? if 1 read-irqs +! then          \ DIAG msc-read-timing
    EP4-to-Host usb-continue-double-buffered-send
    reading? if log-read-irq then            \ DIAG msc-read-timing
    if
      false EP4-to-Host endpoint-busy? !
      reading? if
        true read-first-started? !
      then
      1 EP4-to-Host-event !
      0 EP4-task @ notify
    then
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
    lba-buf read-send-buf !
    lba-buf-b read-ahead-buf !
    false read-ahead-ready? !
    false read-sending? !
    0 read-unsent !
    0 read-fault !
    false EP4-to-Host endpoint-busy? !
    false EP4-to-Pico endpoint-busy? !
  ;

  \ Answer a bulk-only mass storage reset.  The host clears the endpoint
  \ halts itself with CLEAR_FEATURE afterwards, so this returns the
  \ transport to its ready state and waits for the next wrapper.  No
  \ SET_CONFIGURATION follows a reset, so the receive endpoint has to be
  \ armed here rather than left to configure-msc.
  \
  \ A halt on the endpoint to the host sits in the low half of its buffer
  \ control, which the next transfer rewrites only if its first packet
  \ goes in buffer 0, so it is cleared here.  What is not put right is
  \ the data toggle: the host returns to DATA0 when it clears a halt,
  \ and whether the next packet from here is DATA0 depends on where the
  \ last transfer left off.  A mismatch costs the host a further reset,
  \ of the port, which starts both ends afresh.  The single buffered
  \ endpoint this replaces carried its toggle across in the same way.
  : msc-bulk-reset ( -- )
    usb-ack-control-out-request
    CBW-stalled? @ if
      USB_BUF_CTRL_STALL EP4-to-Host buffer-control @ bic!
    then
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
  \ Write protect the medium, or release it.  With a medium present this
  \ raises a unit attention, so the host revalidates and sees the change
  \ (an inserted medium raises its own); expect its mount to go
  \ stale until remounted, as with a real card's tab.  When to protect
  \ is the application's affair: anything reading the medium from this
  \ side, a file server included, is only coherent while the host cannot
  \ write under it.
  : msc-write-protect! ( protected? -- )
    msc-write-protected? !
    blks if true medium-changed? ! then
  ;

  \ Display DIAG msc-read-timing as averages per block, and zero it, so
  \ that each use reports the reads since the one before
  : msc-read-timing. ( -- )
    read-blocks @ { blocks }
    cr ." blocks read: " blocks .
    blocks 0> if
      cr ." us per block, fetch: " read-fetch-us @ blocks / .
      cr ." us per block, send:  " read-send-us @ blocks / .
      cr ." us per block, wake:  " read-wake-us @ blocks / .
      cr ." longest wake, us:    " read-wake-max-us @ .
      cr ." interrupts per 100 blocks: " read-irqs @ 100 * blocks / .
      cr ." latest block, us from start / packets gone:"
      0 { index }
      begin index read-irq-log-count @ < while
        cr ."   " read-irq-log index 2 * cells + @ .
        ." / " read-irq-log index 2 * 1+ cells + @ .
        index 1+ to index
      repeat
    then
    reset-read-timing
  ;

  \ How long msc-eject waits for the class task, in ticks
  50000 constant msc-eject-timeout

  \ Whether the host is being shown a medium
  : msc-medium-present? ( -- present? ) blks 0<> ;

  \ Eject from this side: write back, then show the host no medium until
  \ msc-insert.  The class task does it between commands, so a transfer
  \ in progress finishes first; this waits for that, up to
  \ msc-eject-timeout, and returns whether the medium is gone.  With a
  \ filesystem mounted on the host, unmount it there first.
  : msc-eject ( -- ejected? )
    msc-started? if
      true eject-request? !
      0 EP4-task @ notify
      systick-counter { start }
      begin
        eject-request? @
        systick-counter start - msc-eject-timeout < and
      while
        pause
      repeat
    else
      withdraw-medium
      false host-ejected? !
    then
    blks 0=
  ;

  \ Insert again the medium an eject withdrew, whichever side ejected
  \ it, and tell the host the medium changed: its next command fails
  \ with a unit attention, and it reads the capacity and the write
  \ protection again.
  : msc-insert ( -- )
    false eject-request? !
    true restore-medium
  ;

  : init-msc ( -- )
    0 LUNS !
    s" USBS" CSW CSW-dCSWSignature swap move
    false read-first-started? !
    0 prevent-removal !
    false medium-changed? !
    0 msc-faults !
    0 msc-last-fault !
    0 msc-syncs !
    0 msc-stops !
    reset-read-timing
    false msc-write-protected? !
    false host-ejected? !
    false eject-request? !
    reset-msc-transport
    EP4-task-init
    true to msc-started?
  ;

  \ Called when the host sets the device configuration
  \ A fresh enumeration finds the disk again after the host's own
  \ eject, as a memory stick does when plugged back in, and needs no
  \ unit attention: the host reads everything anyway.
  : configure-msc ( -- )
    host-ejected? @ if false restore-medium then
    false medium-changed? !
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
    0                        driver class-configured-connected-hook !
    ['] ep4-notify-to-host  msc-data-ep register-ep-to-host
    ['] ep4-notify-to-pico  msc-data-ep register-ep-to-pico
  ;

end-module
