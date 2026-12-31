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

\ USB CDC-NCM class driver, carrying Ethernet frames over USB.
\
\ Owns two interfaces. The communication interface carries an interrupt IN
\ endpoint for notifications. The data interface has alternate setting 0,
\ with no endpoints, and alternate setting 1, which carries the bulk IN/OUT
\ pair; a host selects setting 1 to bring the link up, which is why the core
\ had to learn SET_INTERFACE before this file could exist.
\
\ Frames travel in NCM transfer blocks: a header, the datagrams, and a
\ pointer table saying where in the block each datagram starts. This driver
\ reads blocks holding any number of datagrams and writes blocks holding
\ one, which is enough for the light use intended and keeps a frame's
\ latency down. Full speed USB carries 64 bytes at a time, so a block is
\ assembled and sent a packet at a time.
\
\ The raw frame interface is:
\
\   ncm-frame-handler!  ( xt -- )          xt: ( addr bytes -- )
\   ncm-tx-handler!     ( xt -- )          xt: ( -- )
\   ncm-send-frame      ( addr bytes -- sent? )
\   ncm-tx-ready?       ( -- ready? )
\   ncm-link-up?        ( -- up? )
\
\ A block can carry several frames, and a transmit handler with more than
\ one waiting should fill one rather than send each on its own:
\
\   ncm-begin-tx-ntb    ( -- )
\   ncm-add-tx-datagram ( addr bytes -- consumed? )
\   ncm-send-tx-ntb     ( -- sent? )
\
\ A false from ncm-add-tx-datagram means the frame will not fit in the
\ block being built and should be offered to the next one; a frame it
\ cannot carry at all is discarded rather than refused, so one bad frame
\ cannot stall the queue behind it.  ncm-send-frame is these three in
\ order, for a caller with a single frame.
\
\ Both handlers run on this driver's own task, not in the interrupt
\ handler. A received frame's buffer is valid only for the duration of the
\ handler call. ncm-send-frame returning false while ncm-tx-ready? is false
\ is back pressure; the tx handler says when to try again.
\
\ Nothing here knows about zeptoIP. The frame interface that joins this
\ driver to the IP stack is a separate module under extra/, because
\ <frame-interface> and <buffer-queue> are loaded at runtime and this file
\ is compiled into the image.
\
\ ncm-status reports the link state and the counters.
\
\ Requires usb_core.fs.

begin-module usb-class-ncm

  usb-core import
  usb-constants import

  task import

  \ ------------------------------------------------------------------
  \ Configuration
  \ ------------------------------------------------------------------

  \ NCM task priority
  1 constant ncm-priority
  
  \ ------------------------------------------------------------------
  \ Endpoint and interface allocation
  \ ------------------------------------------------------------------

  \ NCM data endpoint number (bulk, IN and OUT)
  2 constant ncm-data-ep

  \ NCM notification endpoint number (interrupt, IN only)
  5 constant ncm-notify-ep

  \ Endpoint addresses as they appear in the descriptors
  ncm-data-ep $80 or   constant ncm-data-ep-in
  ncm-data-ep          constant ncm-data-ep-out
  ncm-notify-ep $80 or constant ncm-notify-ep-in

  \ Maximum packet sizes.  A notification is at most a 8 byte header plus
  \ an 8 byte payload, so 16 bytes is the whole of the largest one.
  64 constant ncm-data-packet-size
  16 constant ncm-notify-packet-size

  \ Notification endpoint polling interval in milliseconds
  16 constant ncm-notify-interval

  \ Number of interfaces this class uses
  2 constant ncm-interface-count

  \ Alternate settings of the data interface
  0 constant ncm-data-alt-idle
  1 constant ncm-data-alt-active

  \ ------------------------------------------------------------------
  \ Sizes
  \ ------------------------------------------------------------------

  \ Smallest NTB size the specification permits either side to use
  2048 constant ncm-ntb-min-size

  \ Largest NTB we will send to the host, and the largest we accept from
  \ it.  The IN size holds several maximum length frames so that a burst
  \ goes to the host as one transfer: a block costs the same USB overhead
  \ whether it carries one frame or four, and on a full speed link that
  \ overhead is most of the cost of a small frame.
  \ raising these costs RAM in the assembly buffers.
  6144 constant ncm-ntb-in-max-size
  \ Largest block we accept from the host, advertised as dwNtbOutMaxSize.
  \
  \ At 2048 the host can fit one maximum length frame per block, so it
  \ pays a USB transfer for every frame.  Receiving an iperf2 test that
  \ was about 1900 transfers for 2.6 MB, at 268 KB/s, and doubling the
  \ advertised TCP window bought only 23% - so the cost is per transfer
  \ or per segment rather than per round trip, and this is the lever for
  \ the first of those.
  \
  \ 8192 holds five maximum length frames.  rx-frame-count is 8, so even
  \ a fully packed block cannot overflow the receive queue; raising this
  \ further means raising that first.  It costs 6 KB of RAM for the
  \ larger receive buffer.
  8192 constant ncm-ntb-out-max-size

  \ How many datagrams we will pack into one NTB sent to the host.  The
  \ size above is the real limit; this only bounds the pointer table.
  8 constant ncm-in-max-datagrams

  \ How many datagrams the host may pack into one NTB sent to us.  One
  \ keeps the receive path simple; it is a limit the host must respect.
  1 constant ncm-out-max-datagrams

  \ Largest Ethernet frame carried, which is zeptoIP's MTU plus a 14 byte
  \ Ethernet header
  1514 constant ncm-max-segment-size

  \ Link speed reported to the host, in bits per second.  Full speed USB
  \ cannot reach this; it is what the host displays.
  12000000 constant ncm-bitrate

  \ NTB parameter structure length in bytes
  28 constant ncm-ntb-parameters-size

  \ ------------------------------------------------------------------
  \ Class requests and notifications
  \ ------------------------------------------------------------------

  $43 constant NCM_SET_ETHERNET_PACKET_FILTER
  $80 constant NCM_GET_NTB_PARAMETERS
  $85 constant NCM_GET_NTB_INPUT_SIZE
  $86 constant NCM_SET_NTB_INPUT_SIZE

  $00 constant NCM_NOTIFY_NETWORK_CONNECTION
  $2A constant NCM_NOTIFY_CONNECTION_SPEED_CHANGE

  \ ------------------------------------------------------------------
  \ NTB-16 layout
  \ ------------------------------------------------------------------

  \ The signatures as the little-endian cells they read back as: "NCMH"
  \ heads a transfer block and "NCM0" a datagram pointer table without
  \ per-datagram CRCs, which is all we advertise.
  $484D434E constant NCM_NTH16_SIGNATURE
  $304D434E constant NCM_NDP16_SIGNATURE

  \ Offsets within the transfer block header
  0  constant nth16-signature
  4  constant nth16-header-length
  6  constant nth16-sequence
  8  constant nth16-block-length
  10 constant nth16-ndp-index
  12 constant nth16-size

  \ Offsets within a datagram pointer table
  0 constant ndp16-signature
  4 constant ndp16-length
  6 constant ndp16-next-index
  8 constant ndp16-first-entry

  \ One entry is a datagram index and a datagram length, and a table is
  \ terminated by an entry of two zeros
  4 constant ndp16-entry-size

  \ The smallest legal table: the fixed part and a terminating entry
  ndp16-first-entry ndp16-entry-size + constant ndp16-min-size

  \ A table holding one datagram: the fixed part, its entry, and the
  \ terminating entry
  ndp16-first-entry ndp16-entry-size 2 * + constant ndp16-one-datagram-size

  \ How many pointer tables we will follow in one received block before
  \ deciding the chain is malformed
  8 constant ncm-max-rx-ndps

  \ ------------------------------------------------------------------
  \ Class state
  \ ------------------------------------------------------------------

  \ This class's communication interface number, set at registration.  The
  \ data interface is the one after it.
  variable ncm-comm-interface

  \ The frame filter the host has asked us to apply
  variable ncm-packet-filter

  \ The NTB input size the host has selected
  variable ncm-ntb-input-size

  \ NTB parameter structure, answered to GET_NTB_PARAMETERS
  ncm-ntb-parameters-size aligned-buffer: ncm-ntb-parameters

  \ Notification buffer: an 8 byte header and up to 8 bytes of payload
  16 aligned-buffer: ncm-notification

  \ Which notification the interrupt endpoint is carrying
  0 constant ncm-notify-idle
  1 constant ncm-notify-speed
  2 constant ncm-notify-connection

  variable ncm-notify-state

  \ The MAC address as six octets, and as the counted string of 12
  \ uppercase hex characters the Ethernet functional descriptor points to
  6 buffer: ncm-mac-addr
  13 buffer: ncm-mac-string

  \ NTB assembly buffer for frames arriving from the host
  ncm-ntb-out-max-size aligned-buffer: ncm-rx-ntb

  \ How much of the NTB being received has been assembled so far
  variable ncm-rx-offset

  \ The buffer that was emptied and deliberately not handed back, so the
  \ endpoint stops at the end of a block while the task decodes it.  -1
  \ when both buffers are with the hardware.
  variable ncm-rx-stalled-buffer

  \ The buffer software will take next.  The hardware also keeps this, in
  \ USB_BUFFER_CPU_SHOULD_HANDLE, but whether that register advances when
  \ software empties a buffer or only when the hardware fills one is not
  \ stated in terms this can rely on, so the order is tracked here and
  \ the register is only compared against it.
  \ Does the block being sent need a zero length packet after it to tell
  \ the host where it ends.  Only the single buffered path below needs
  \ this: usb-send-packet-count counts the packet in instead.
  variable ncm-tx-zlp?

  \ Transmit using both hardware buffers.  The receive side of this has
  \ been run on hardware; the transmit side has not, and if the
  \ assumptions about the sending half of a buffer control register are
  \ wrong the link carries nothing out at all, which presents as the
  \ address never being obtained.
  \
  \ To fall back to one packet per interrupt, which is what shipped
  \ before, set this false and then unplug and replug the link: it is
  \ read when the host selects the data interface's alternate setting,
  \ and re-plugging is what makes the host select it again.  The console
  \ is on UART, so it survives both.
  variable ncm-tx-double-buffered?

  \ What the transmit endpoint actually is, as opposed to what the next
  \ link up will make it.  ncm-tx-double-buffered? is latched here when
  \ the host selects the data interface's alternate setting, and the
  \ sending code reads the latch.  Read live instead, a change to the
  \ flag would take effect mid flight: the link stays up until the
  \ replug, an ARP reply is enough to start a transfer in that window,
  \ and single buffered code on a double buffered endpoint writes both
  \ halves of a register the hardware is using one half of.
  variable ncm-tx-two-buffers?

  variable ncm-rx-next-buffer

  \ How often a drain stopped on its own limit with a buffer still
  \ waiting.  Stopping on the limit with nothing left to take is the
  \ ordinary way a drain of exactly its limit ends and is not counted.
  variable ncm-rx-drain-full

  \ NTB buffer for the frame being sent to the host
  ncm-ntb-in-max-size aligned-buffer: ncm-tx-ntb

  \ Datagrams in the block being built, an offset and a length each.  They
  \ are recorded here rather than written straight into the pointer table
  \ because the table sits after the last datagram, so where it goes is
  \ not known until the block is finished.
  ncm-in-max-datagrams 2 * cells aligned-buffer: ncm-tx-entries

  \ How many datagrams the block being built holds
  variable ncm-tx-datagram-count

  \ Where the last datagram in the block being built ends
  variable ncm-tx-payload-end

  \ Sequence number of the next block we send
  variable ncm-tx-sequence

  \ Does the block being sent need a zero length packet to end it?

  \ Called on the NCM task with each Ethernet frame received from the
  \ host: ( addr bytes -- ).  The buffer is only valid for the call.
  variable ncm-frame-handler

  \ Called on the NCM task when the transmitter has become free: ( -- )
  variable ncm-tx-handler

  \ Counters, for bring-up diagnosis
  variable ncm-rx-ntbs
  variable ncm-rx-bytes
  variable ncm-rx-frames
  variable ncm-rx-frame-bytes
  variable ncm-rx-overruns
  variable ncm-rx-errors
  variable ncm-tx-frames
  variable ncm-tx-frame-bytes
  variable ncm-tx-oversize

  \ Task carrying the NTB work, which must not run in the interrupt
  \ handler because decoding and handing frames onward can block
  variable ncm-mailbox
  variable ncm-task
  \ MEASUREMENT: where a received frame's time goes.
  \
  \ A receive moves 2237 frames in 10.25 s, 4.6 ms a frame, and a send is
  \ 8.2 ms a segment.  Neither responds to the levers that give more data
  \ per unit of work: twice the TCP window bought 23%, and five frames per
  \ USB transfer bought nothing because neither end will batch.  So the
  \ cost looks like a fixed charge per frame somewhere common to both
  \ directions, and this says where.
  \
  \ A frame passes four points: the completion interrupt, the class task
  \ waking to decode, the decoded frame being handed to the frame
  \ interface, and the stack taking it off the queue.  Each mark adds the
  \ interval that just ended to its own total.
  \
  \ One timestamp is carried, not one per frame, so this is only valid
  \ while frames are handled strictly one at a time.  They are: the
  \ receive frame and block counts come out equal, so nothing queues.  If
  \ either end ever batches, these figures stop meaning anything.
  \
  \ systick-counter is tenths of a millisecond, so a stage under 100 us
  \ reads as zero.  Good for finding which stage holds the bulk, not for
  \ showing a stage is free.
  variable ncm-stage-last
  variable ncm-stage-notify
  variable ncm-stage-decode
  variable ncm-stage-handoff
  variable ncm-stage-rest
  variable ncm-stage-frames
  variable ncm-stage-idles

  \ variable does not clear its storage, and after a load that storage
  \ holds whatever the loader left there
  0 ncm-stage-last !
  0 ncm-stage-notify !
  0 ncm-stage-decode !
  0 ncm-stage-handoff !
  0 ncm-stage-rest !
  0 ncm-stage-frames !
  0 ncm-stage-idles !

  \ Longer than this and the gap was the link sitting idle between
  \ transfers, not a stage of one frame's passage.  A stage of a frame runs
  \ to a few milliseconds, so 100 ms separates the two with room to spare.
  \ Without this the totals collect the wait for a connection: a first run
  \ reported 32.9 s of stages across a 10.4 s transfer.
  1000 constant ncm-stage-idle-ticks

  \ Marking a stage reads the system tick and does arithmetic, and the
  \ receive mark runs once per packet, which is 24 times a frame.  That
  \ is now a measurable part of what is being measured, so it can be
  \ turned off without rebuilding: set this to false, run, and compare.
  \ DIAG ncm-stage: per-stage timing, documented in docs/words/usb_ncm.md
  variable ncm-stage-on?

  \ Add the interval since the previous mark to this total, unless the link
  \ was idle across it
  : ncm-stage! { accum -- }
    ncm-stage-on? @ 0= if exit then
    systick::systick-counter { now }
    ncm-stage-last @ ?dup if
      now swap - { elapsed }
      elapsed ncm-stage-idle-ticks < if
        elapsed accum +!
      else
        1 ncm-stage-idles +!
      then
    then
    now ncm-stage-last !
  ;

  \ Report the stage totals, and how many frames they cover
  : ncm-stage-report. ( -- )
    ." frames "  ncm-stage-frames @ .
    ." notify "  ncm-stage-notify @ .
    ." decode "  ncm-stage-decode @ .
    ." handoff " ncm-stage-handoff @ .
    ." rest "    ncm-stage-rest @ .
    ." tenths of a ms, idle gaps " ncm-stage-idles @ . cr
  ;

  \ Start again
  : ncm-stage-clear ( -- )
    0 ncm-stage-last !
    0 ncm-stage-notify !
    0 ncm-stage-decode !
    0 ncm-stage-handoff !
    0 ncm-stage-rest !
    0 ncm-stage-frames !
    0 ncm-stage-idles !
  ;

  variable ncm-rx-event
  variable ncm-tx-event

  \ NCM data endpoint to Host
  usb-endpoint-profile buffer: EP2-to-Host
  \ NCM data endpoint to Pico
  usb-endpoint-profile buffer: EP2-to-Pico
  \ NCM notification endpoint to Host
  usb-endpoint-profile buffer: EP5-to-Host

  \ Are the data endpoints live?  Whether a profile has been initialised
  \ cannot be told from its contents: these buffers are RAM that nothing
  \ clears, and RAM survives a warm reboot, so before the data interface
  \ has first been selected they hold whatever was last at that address.
  variable ncm-data-live?

  \ Orderly detach waits, in milliseconds, set in init-ncm and changeable
  \ from the console: how long a notification gets to reach the host, and
  \ how long the host gets to take the data interface down itself once
  \ told the link is down
  variable ncm-detach-notify-ms
  variable ncm-detach-link-ms

  \ This class's data interface number
  : ncm-data-interface ( -- interface )
    ncm-comm-interface @ 1+
  ;

  \ Is the data interface carrying endpoints?
  : ncm-link-up? ( -- up? )
    ncm-data-interface usb-interface-alt@ ncm-data-alt-active =
  ;

  \ ------------------------------------------------------------------
  \ MAC address
  \ ------------------------------------------------------------------

  \ Render one nibble as an uppercase hex character
  : nibble>hex ( nibble -- c )
    dup 10 < if $30 + else 10 - $41 + then \ '0' to '9' then 'A' to 'F'
  ;

  \ Render the MAC octets into the counted string the host reads
  : render-ncm-mac-string ( -- )
    12 ncm-mac-string c!
    6 0 do
      ncm-mac-addr i + c@
      dup 4 rshift nibble>hex ncm-mac-string 1 + i 2 * + c!
      $0F and     nibble>hex ncm-mac-string 2 + i 2 * + c!
    loop
  ;

  \ Derive a locally administered unicast MAC address from the board's
  \ unique ID: the low bit of the first octet clear so it is not a
  \ multicast address, the next bit set so it is locally administered.
  : generate-ncm-mac ( -- )
    unique-id { id-low id-high }
    id-low $FF and $FE and $02 or ncm-mac-addr 0 + c!
    id-low  8 rshift $FF and      ncm-mac-addr 1 + c!
    id-low 16 rshift $FF and      ncm-mac-addr 2 + c!
    id-low 24 rshift $FF and      ncm-mac-addr 3 + c!
    id-high $FF and               ncm-mac-addr 4 + c!
    id-high 8 rshift $FF and      ncm-mac-addr 5 + c!
    render-ncm-mac-string
  ;

  \ ------------------------------------------------------------------
  \ Endpoint initialisation
  \ ------------------------------------------------------------------

  \ The notification endpoint goes live with the configuration, because the
  \ communication interface has no alternate settings
  : init-ncm-notify-endpoint ( -- )
    ncm-notify-packet-size true USB_EP_TYPE_INTERRUPT
      ncm-notify-ep EP5-to-Host init-usb-endpoint-x
  ;

  \ The data endpoints go live only with alternate setting 1
  \ Both data endpoints get both of their hardware buffers.  A 1514 byte
  \ frame is 24 packets arriving or 25 going out at this packet size, and
  \ with one buffer each of them costs a full bus turnaround: the host is
  \ held off at every packet in, and the endpoint has nothing to offer
  \ between packets out.  The notification endpoint keeps one buffer; it
  \ carries one short notification at a time and gains nothing.
  : init-ncm-tx-endpoint ( -- )
    ncm-tx-double-buffered? @ ncm-tx-two-buffers? !
    ncm-tx-two-buffers? @ if
      ncm-data-packet-size true USB_EP_TYPE_BULK
        ncm-data-ep EP2-to-Host init-usb-double-buffered-endpoint-x
    else
      ncm-data-packet-size true USB_EP_TYPE_BULK
        ncm-data-ep EP2-to-Host init-usb-endpoint-x
    then
  ;

  : init-ncm-data-endpoints ( -- )
    init-ncm-tx-endpoint
    ncm-data-packet-size false USB_EP_TYPE_BULK
      ncm-data-ep EP2-to-Pico init-usb-double-buffered-endpoint-x
  ;

  \ How many buffers one drain will take before giving up its turn.  The
  \ handler can afford to clear a burst; the task drains with interrupts
  \ masked and takes only what is already there.
  8 constant ncm-rx-drain-isr-limit
  2 constant ncm-rx-drain-task-limit

  \ Start receiving from cold, with both buffers given to the hardware
  : ncm-start-rx ( -- )
    0 ncm-rx-offset !
    0 ncm-rx-next-buffer !
    -1 ncm-rx-stalled-buffer !
    EP2-to-Pico usb-start-double-buffered-receive
  ;

  \ ------------------------------------------------------------------
  \ Notifications
  \ ------------------------------------------------------------------

  \ Lay down a notification header in the notification buffer
  : ncm-notification! { notification value length -- }
    $A1 ncm-notification 0 + c!
    notification ncm-notification 1 + c!
    value ncm-notification 2 + uh!
    ncm-comm-interface @ ncm-notification 4 + uh!
    length ncm-notification 6 + uh!
  ;

  \ Send the notification already laid down in the buffer
  : ncm-send-notification { bytes -- }
    true EP5-to-Host endpoint-busy? !
    EP5-to-Host bytes ncm-notification usb-start-transfer-to-host
  ;

  \ Tell the host the link speed, which it wants before it will carry
  \ traffic.  The payload is the downlink then the uplink bit rate.
  : ncm-send-connection-speed ( -- )
    NCM_NOTIFY_CONNECTION_SPEED_CHANGE 0 8 ncm-notification!
    ncm-bitrate ncm-notification  8 + !
    ncm-bitrate ncm-notification 12 + !
    16 ncm-send-notification
  ;

  \ Tell the host whether the link is up
  : ncm-send-network-connection { connected? -- }
    NCM_NOTIFY_NETWORK_CONNECTION
    connected? if 1 else 0 then
    0 ncm-notification!
    8 ncm-send-notification
  ;

  \ Report the link as up: speed first, then connection, which is the
  \ order hosts expect.  The second is sent when the first completes,
  \ because the endpoint carries one notification at a time.
  : ncm-report-link-up ( -- )
    ncm-notify-speed ncm-notify-state !
    ncm-send-connection-speed
  ;

  \ Notification endpoint buffer completion
  : ep5-handler-to-host ( -- )
    EP5-to-Host usb-toggle-data-pid
    false EP5-to-Host endpoint-busy? !
    ncm-notify-state @ ncm-notify-speed = if
      ncm-notify-connection ncm-notify-state !
      true ncm-send-network-connection
    else
      ncm-notify-idle ncm-notify-state !
    then
  ;

  \ ------------------------------------------------------------------
  \ Class requests
  \ ------------------------------------------------------------------

  \ Build the NTB parameter structure the host reads once at bring-up.
  \ The divisors, remainders and alignments describe where we need the
  \ host to place an NDP within an NTB.
  : init-ncm-ntb-parameters ( -- )
    ncm-ntb-parameters ncm-ntb-parameters-size 0 fill
    ncm-ntb-parameters-size ncm-ntb-parameters  0 + uh! \ wLength
    1                       ncm-ntb-parameters  2 + uh! \ NTB-16 only
    ncm-ntb-in-max-size     ncm-ntb-parameters  4 + !   \ dwNtbInMaxSize
    4                       ncm-ntb-parameters  8 + uh! \ wNdpInDivisor
    0                       ncm-ntb-parameters 10 + uh! \ wNdpInPayloadRemainder
    4                       ncm-ntb-parameters 12 + uh! \ wNdpInAlignment
    \ offset 14 is reserved and stays zero
    ncm-ntb-out-max-size    ncm-ntb-parameters 16 + !   \ dwNtbOutMaxSize
    4                       ncm-ntb-parameters 20 + uh! \ wNdpOutDivisor
    0                       ncm-ntb-parameters 22 + uh! \ wNdpOutPayloadRemainder
    4                       ncm-ntb-parameters 24 + uh! \ wNdpOutAlignment
    ncm-out-max-datagrams   ncm-ntb-parameters 26 + uh! \ wNtbOutMaxDatagrams
  ;

  \ Answer GET_NTB_PARAMETERS
  : ncm-get-ntb-parameters ( -- )
    ncm-ntb-parameters-size ncm-ntb-parameters
    usb-start-control-transfer-to-host
  ;

  \ Answer GET_NTB_INPUT_SIZE
  : ncm-get-ntb-input-size ( -- )
    4 ncm-ntb-input-size usb-start-control-transfer-to-host
  ;

  \ Receive the NTB input size the host has chosen, as the EP0 to-Pico
  \ callback, clamped to what we can actually produce
  : ncm-receive-ntb-input-size ( -- )
    EP0-to-Pico dpram-address @ @
    ncm-ntb-min-size max ncm-ntb-in-max-size min ncm-ntb-input-size !
    0 EP0-to-Pico callback-handler !
    usb-ack-control-out-request
  ;

  \ Arrange to receive the four byte data stage of SET_NTB_INPUT_SIZE
  : ncm-set-ntb-input-size ( -- )
    ['] ncm-receive-ntb-input-size EP0-to-Pico callback-handler !
    EP0-to-Pico 4 usb-receive-data-packet
  ;

  \ The host tells us which kinds of frame it wants to receive
  : ncm-set-packet-filter ( -- )
    usb-ack-control-out-request
    usb-setup setup-value h@ ncm-packet-filter !
  ;

  \ Handle an NCM class request directed to the host
  : ncm-request-to-host ( -- handled? )
    true { handled? }
    usb-setup setup-request c@ case
      NCM_GET_NTB_PARAMETERS of ncm-get-ntb-parameters endof
      NCM_GET_NTB_INPUT_SIZE of ncm-get-ntb-input-size endof
      false to handled?
    endcase
    handled?
  ;

  \ Handle an NCM class request directed to the Pico
  : ncm-request-to-pico ( -- handled? )
    true { handled? }
    usb-setup setup-request c@ case
      NCM_SET_ETHERNET_PACKET_FILTER of ncm-set-packet-filter endof
      NCM_SET_NTB_INPUT_SIZE of ncm-set-ntb-input-size endof
      false to handled?
    endcase
    handled?
  ;

  \ ------------------------------------------------------------------
  \ Receive path
  \ ------------------------------------------------------------------

  \ Append a received packet to the NTB being assembled, reporting
  \ whether it fitted
  : ncm-append-rx-packet { addr bytes -- fitted? }
    ncm-rx-offset @ bytes + ncm-ntb-out-max-size <= if
      addr
      ncm-rx-ntb ncm-rx-offset @ + bytes move
      bytes ncm-rx-offset +!
      true
    else
      false
    then
  ;

  \ The host ends an NTB with a short packet, or with a zero length
  \ packet where the NTB is a whole number of packets long
  : ncm-rx-ntb-complete? ( bytes -- complete? )
    ncm-data-packet-size <
  ;

  \ Drop the block being assembled.  The endpoint is left alone: nothing
  \ here aborts or clears a buffer, so the published faults in the abort
  \ path cannot be reached.
  : ncm-discard-rx-ntb ( -- )
    0 ncm-rx-offset !
  ;

  \ Is the header at the start of the received block one we can follow?
  \ wBlockLength is the host's own account of the block's length, so it
  \ is checked against what actually arrived before being trusted.
  : ncm-nth16-valid? { bytes -- valid? }
    false { valid? }
    bytes nth16-size >= if
      ncm-rx-ntb nth16-signature +     u@  NCM_NTH16_SIGNATURE =
      ncm-rx-ntb nth16-header-length + uh@ nth16-size =       and
      ncm-rx-ntb nth16-block-length +  uh@ nth16-size >       and
      ncm-rx-ntb nth16-block-length +  uh@ bytes <=           and
      to valid?
    then
    valid?
  ;

  \ Does a datagram the host points at lie wholly inside the block, and
  \ is it a plausible Ethernet frame?
  : ncm-datagram-valid? { index length block -- valid? }
    length 0>
    length ncm-max-segment-size <= and
    index nth16-size >=           and
    index length + block <=       and
  ;

  \ Hand one datagram to the frame handler
  : ncm-deliver-datagram { index length -- }
    ncm-frame-handler @ { handler }
    handler if
      ncm-rx-ntb index + length handler execute
      1 ncm-rx-frames +!
      length ncm-rx-frame-bytes +!
    then
  ;

  \ Walk one datagram pointer table, delivering each datagram it points
  \ at, and return the offset of the next table or zero if this was the
  \ last.  The table ends at an entry of two zeros or at its own length.
  : ncm-walk-ndp { ndp block -- next-ndp }
    ncm-rx-ntb ndp + { ndp-addr }
    ndp-addr ndp16-length +     uh@ { ndp-length }
    ndp-addr ndp16-next-index + uh@ { next-ndp }
    ndp16-first-entry 0 0 true { entry index length more? }
    \ the length the table declares for itself is the host's word, so it
    \ is checked against the block before any entry is read through it
    ndp-length ndp16-min-size < ndp ndp-length + block > or if
      1 ncm-rx-errors +!
      0 to next-ndp
      false to more?
    then
    begin
      more? entry ndp16-entry-size + ndp-length <= and
    while
      ndp-addr entry +     uh@ to index
      ndp-addr entry + 2 + uh@ to length
      index 0= length 0= and if
        \ the terminating entry
        false to more?
      else
        index length block ncm-datagram-valid? if
          index length ncm-deliver-datagram
          entry ndp16-entry-size + to entry
        else
          1 ncm-rx-errors +!
          false to more?
        then
      then
    repeat
    next-ndp
  ;

  \ Does a pointer table at this offset lie inside the block, clear of
  \ the header?
  : ncm-ndp-in-block? { ndp block -- in? }
    ndp nth16-size >=
    ndp ndp16-min-size + block <= and
  ;

  \ Decode a complete received block and deliver its datagrams.  The
  \ table chain is followed for a bounded number of steps, so a block
  \ whose tables point at each other cannot spin here.
  : ncm-decode-rx-ntb { bytes -- }
    bytes ncm-nth16-valid? 0= if
      1 ncm-rx-errors +!
    else
      ncm-rx-ntb nth16-block-length + uh@ { block }
      ncm-rx-ntb nth16-ndp-index +    uh@ { ndp }
      ncm-max-rx-ndps { guard }
      begin ndp 0= not guard 0> and while
        ndp block ncm-ndp-in-block? if
          ncm-rx-ntb ndp + ndp16-signature + u@ NCM_NDP16_SIGNATURE = if
            ndp block ncm-walk-ndp to ndp
          else
            1 ncm-rx-errors +! 0 to ndp
          then
        else
          1 ncm-rx-errors +! 0 to ndp
        then
        guard 1- to guard
      repeat
    then
  ;

  \ Move on to the other buffer
  : ncm-advance-rx-buffer ( -- )
    ncm-rx-next-buffer @ 1+ 1 and ncm-rx-next-buffer !
  ;

  \ Is the buffer whose turn it is filled, and which one is it.
  \
  \ A held buffer means a block is complete and waiting for the task, and
  \ nothing is taken until it has been. Two things go wrong otherwise.
  \ The buffer still armed at the end of a block can take the first
  \ packet of the next one, which would be appended to a block already
  \ finished with. And a held buffer has AVAILABLE clear, the same as a
  \ filled one, so coming round to it again would take a packet that was
  \ never there.
  \
  \ Past that guard the buffer whose turn it is was armed when it was
  \ last emptied, or at the start, so AVAILABLE being clear means the
  \ hardware has put a packet in it.
  : ncm-rx-buffer-waiting? ( -- buffer waiting? )
    ncm-rx-stalled-buffer @ -1 <> if 0 false exit then
    ncm-rx-next-buffer @
    dup EP2-to-Pico endpoint-buffer-done?
  ;

  \ Take one filled buffer into the block being assembled, reporting
  \ whether to look for another.
  \
  \ A short packet ends the block, and the buffer it arrived in is not
  \ handed back.  The hardware takes the two buffers strictly in turn, so
  \ leaving this one with software stops the endpoint at exactly this
  \ point and the host is answered with NAKs until the block has been
  \ decoded.  That is the same back pressure a single buffered endpoint
  \ gave at the end of a block, without the per packet cost inside one.
  : ncm-take-rx-buffer ( buffer -- more? )
    0 { buffer bytes }
    buffer EP2-to-Pico endpoint-buffer-length to bytes
    buffer EP2-to-Pico endpoint-buffer-address bytes ncm-append-rx-packet if
      bytes ncm-rx-ntb-complete? if
        buffer ncm-rx-stalled-buffer !
        ncm-advance-rx-buffer
        1 ncm-rx-event !
        0 ncm-task @ notify
        false
      else
        buffer EP2-to-Pico usb-arm-receive-buffer
        ncm-advance-rx-buffer
        true
      then
    else
      \ the host sent a block larger than we told it we would accept
      1 ncm-rx-overruns +!
      ncm-discard-rx-ntb
      buffer EP2-to-Pico usb-arm-receive-buffer
      ncm-advance-rx-buffer
      true
    then
  ;

  \ Take up to this many filled buffers.  One interrupt can cover both,
  \ and the status bits are cleared before the handler runs, so a buffer
  \ filled during the handler would otherwise wait for the next
  \ interrupt.  The limit is what guarantees the loop ends: the host
  \ cannot fill a buffer faster than the bus allows, but the loop should
  \ not depend on that being true.
  : ncm-drain-rx-buffers ( limit -- )
    0 { limit taken }
    begin
      taken limit < if
        ncm-rx-buffer-waiting? if
          1 +to taken
          ncm-take-rx-buffer
        else
          drop false
        then
      else
        \ out of turns: only a fault if there was more to take
        ncm-rx-buffer-waiting? if 1 ncm-rx-drain-full +! then
        drop false
      then
    while
    repeat
  ;

  : ep2-handler-to-pico ( -- )
    \ MEASUREMENT: closes the previous frame's last stage
    ncm-stage-rest ncm-stage!
    ncm-rx-drain-isr-limit ncm-drain-rx-buffers
  ;

  \ The task has finished with a block.  Hand back the buffer that was
  \ held and take anything that arrived while it was decoding, which the
  \ handler will not do on its own: its status bit was cleared when it
  \ last ran.  Interrupts are masked because the handler drains the same
  \ two buffers, and the limit keeps the masked stretch short.
  \
  \ Masking is only enough while the handler and this task are on the
  \ same core, which they are: the task is spawned by whichever core
  \ brings USB up, and that is the core the interrupt is enabled on.
  \ Moving the task to the other core would need a lock here instead,
  \ because disabling interrupts on one core does not mask the other.
  : ncm-resume-rx ( -- )
    0 ncm-rx-offset !
    disable-int
    ncm-rx-stalled-buffer @ dup -1 <> if
      EP2-to-Pico usb-arm-receive-buffer
      -1 ncm-rx-stalled-buffer !
    else
      drop
    then
    ncm-rx-drain-task-limit ncm-drain-rx-buffers
    enable-int
  ;

  \ Deal with one complete received block: count it, decode it, then
  \ listen again
  : ncm-handle-rx-ntb ( -- )
    1 ncm-rx-ntbs +!
    ncm-rx-offset @ dup ncm-rx-bytes +! ncm-decode-rx-ntb
    ncm-resume-rx
  ;

  \ ------------------------------------------------------------------
  \ Transmit path
  \ ------------------------------------------------------------------

  \ Round an offset up to the four byte boundary we told the host to
  \ expect a datagram pointer table on
  : ncm-align4 ( offset -- offset )
    3 + [ 4 1- not ] literal and
  ;

  \ The length of a pointer table holding this many datagrams, including
  \ the zero entry that terminates it
  : ncm-ndp-length ( datagrams -- bytes )
    1+ ndp16-entry-size * ndp16-first-entry +
  ;

  \ The largest block the host will take.  SET_NTB_INPUT_SIZE lets it ask
  \ for less than we advertise, so the selected size bounds this, not the
  \ constant.
  : ncm-tx-limit ( -- bytes )
    ncm-ntb-input-size @ ncm-ntb-in-max-size min
  ;

  \ Where a datagram added now would start
  : ncm-tx-next-offset ( -- offset )
    ncm-tx-payload-end @ ncm-align4
  ;

  \ Start a new block, discarding anything part built
  : ncm-begin-tx-ntb ( -- )
    0 ncm-tx-datagram-count !
    nth16-size ncm-tx-payload-end !
  ;

  \ Is this a frame we can carry at all?
  : ncm-datagram-valid? ( bytes -- valid? )
    dup 0> swap ncm-max-segment-size <= and
  ;

  \ Would a datagram of this length still leave a block the host takes?
  : ncm-datagram-fits? { bytes -- fits? }
    ncm-tx-next-offset bytes + ncm-align4
    ncm-tx-datagram-count @ 1+ ncm-ndp-length +
    ncm-tx-limit <=
  ;

  \ Note a datagram in the block being built
  : ncm-record-datagram { offset bytes -- }
    ncm-tx-entries ncm-tx-datagram-count @ 2 * cells + { entry }
    offset entry !
    bytes  entry cell + !
    1 ncm-tx-datagram-count +!
  ;

  \ Add a frame to the block being built, reporting whether it was taken
  \ off the caller's hands.  A frame that is empty or too long is counted
  \ and discarded, because leaving it queued would block the frames behind
  \ it.  A false return means only that it will not fit in this block, and
  \ it should be offered to the next one.
  : ncm-add-tx-datagram { addr bytes -- consumed? }
    bytes ncm-datagram-valid? not if
      1 ncm-tx-oversize +!
      true exit
    then
    ncm-tx-datagram-count @ ncm-in-max-datagrams >= if false exit then
    bytes ncm-datagram-fits? not if false exit then
    ncm-tx-next-offset { offset }
    addr ncm-tx-ntb offset + bytes move
    offset bytes ncm-record-datagram
    offset bytes + ncm-tx-payload-end !
    1 ncm-tx-frames +!
    bytes ncm-tx-frame-bytes +!
    true
  ;

  \ Write one pointer table entry
  : ncm-write-ndp-entry { table index -- }
    ncm-tx-entries index 2 * cells + { entry }
    table ndp16-first-entry + index ndp16-entry-size * + { dest }
    entry @        dest     uh!
    entry cell + @ dest 2 + uh!
  ;

  \ Write the pointer table of the block being built.  The entry that
  \ terminates it is left zero by the caller's fill.
  : ncm-write-tx-ndp { ndp -- }
    ncm-tx-ntb ndp + { table }
    NCM_NDP16_SIGNATURE              table ndp16-signature +  !
    ncm-tx-datagram-count @ ncm-ndp-length
                                     table ndp16-length +     uh!
    0                                table ndp16-next-index + uh!
    ncm-tx-datagram-count @ 0 ?do table i ncm-write-ndp-entry loop
  ;

  \ Write the block header of the block being built
  : ncm-write-tx-nth { ndp total -- }
    NCM_NTH16_SIGNATURE ncm-tx-ntb nth16-signature +     !
    nth16-size          ncm-tx-ntb nth16-header-length + uh!
    ncm-tx-sequence @   ncm-tx-ntb nth16-sequence +      uh!
    total               ncm-tx-ntb nth16-block-length +  uh!
    ndp                 ncm-tx-ntb nth16-ndp-index +     uh!
  ;

  \ Can a frame be handed over right now?
  : ncm-tx-ready? ( -- ready? )
    ncm-link-up? EP2-to-Host endpoint-busy? @ 0= and
  ;

  \ Hand the block being built to the endpoint, reporting whether it went.
  \ An empty block is not sent.  Only the pointer table is cleared first:
  \ any padding between datagrams keeps whatever the last block left
  \ there, which the host never reads, and clearing the whole buffer would
  \ cost more than the frames themselves.
  : ncm-send-tx-ntb ( -- sent? )
    ncm-tx-datagram-count @ 0= if false exit then
    ncm-tx-ready? not if false exit then
    ncm-tx-next-offset ncm-align4 { ndp }
    ndp ncm-tx-datagram-count @ ncm-ndp-length + { total }
    ncm-tx-ntb ndp + total ndp - 0 fill
    ndp total ncm-write-tx-nth
    ndp ncm-write-tx-ndp
    \ a block that is a whole number of packets long needs a zero length
    \ packet to tell the host where it ends
    1 ncm-tx-sequence +!
    \ a block that is a whole number of packets long needs a zero length
    \ packet to tell the host where it ends.  usb-send-packet-count counts
    \ one in; the single buffered path has to remember it.
    total ncm-data-packet-size 1 - and 0= ncm-tx-zlp? !
    ncm-tx-two-buffers? @ if
      EP2-to-Host total ncm-tx-ntb usb-start-double-buffered-send
    else
      0 EP2-to-Host processed-bytes !
      EP2-to-Host total ncm-tx-ntb usb-start-transfer-to-host
    then
    0 ncm-tx-datagram-count !
    true
  ;

  \ Send one Ethernet frame to the host in a block of its own, reporting
  \ whether it was taken.  For callers with a single frame to send; the
  \ transmit handler fills a block with as many as are waiting instead.
  : ncm-send-frame { addr bytes -- sent? }
    ncm-tx-ready? if
      ncm-begin-tx-ntb
      addr bytes ncm-add-tx-datagram drop
      ncm-send-tx-ntb
    else
      false
    then
  ;

  \ Data endpoint buffer completion, to the host.  A block is longer than
  \ one packet, so the rest of it is sent from here a packet at a time.
  \ One packet has gone, with nothing behind it: copy the next one in and
  \ send it.  This is what shipped before both buffers were used, kept as
  \ the fallback.
  : ncm-tx-packet-done-single ( -- done? )
    EP2-to-Host usb-update-transfer-bytes
    EP2-to-Host usb-toggle-data-pid
    EP2-to-Host usb-update-endpoint-byte-counts
    EP2-to-Host usb-get-next-packet-size-to-host { next-bytes }
    next-bytes 0> if
      EP2-to-Host next-bytes EP2-to-Host usb-get-continue-source-address
      usb-build-data-packet
      EP2-to-Host next-bytes usb-send-data-packet
      false
    else
      ncm-tx-zlp? @ if
        false ncm-tx-zlp? !
        EP2-to-Host 0 usb-send-data-packet
        false
      else
        true
      then
    then
  ;

  \ One packet of the block has gone.  With both buffers in use the next
  \ is already with the hardware, so this only prepares the one after it.
  : ep2-handler-to-host ( -- )
    ncm-tx-two-buffers? @ if
      EP2-to-Host usb-continue-double-buffered-send
    else
      ncm-tx-packet-done-single
    then if
      false EP2-to-Host endpoint-busy? !
      1 ncm-tx-event !
      0 ncm-task @ notify
    then
  ;

  \ ------------------------------------------------------------------
  \ Task
  \ ------------------------------------------------------------------

  \ Install the handler called with each received Ethernet frame
  : ncm-frame-handler! ( xt -- ) ncm-frame-handler ! ;

  \ Install the handler called when the transmitter wants work
  : ncm-tx-handler! ( xt -- ) ncm-tx-handler ! ;

  \ Ask for the transmit handler to be run, because a frame may now be
  \ waiting for it.  Callers outside this driver use this rather than
  \ calling ncm-send-frame themselves, so that every frame is handed over
  \ from this driver's own task and the endpoint has a single owner.
  : ncm-kick-tx ( -- )
    ncm-task @ { the-task }
    the-task if
      1 ncm-tx-event !
      0 the-task notify
    then
  ;

  : ncm-handler
    begin
      0 wait-notify-indefinite drop
      begin
        ncm-rx-event @ if
          0 ncm-rx-event !
          \ MEASUREMENT: the interrupt to this task running
          ncm-stage-notify ncm-stage!
          ncm-handle-rx-ntb
        then
        ncm-tx-event @ if
          0 ncm-tx-event !
          ncm-tx-handler @ ?execute
        then
      ncm-rx-event @ 0= ncm-tx-event @ 0= and until
    again
  ;

  : ncm-task-init ( -- )
    0 ncm-mailbox !
    0 ncm-rx-event !
    0 ncm-tx-event !
    0 ['] ncm-handler 1024 256 1024 spawn ncm-task !
    c" ncm-handler" ncm-task @ task-name!
    ncm-mailbox 1 ncm-task @ config-notify
    ncm-priority ncm-task @ task-priority!
    ncm-task @ run
  ;

  \ ------------------------------------------------------------------
  \ Alternate settings
  \ ------------------------------------------------------------------

  \ Bring the data interface up: endpoints live, listening, host told
  : ncm-start-data ( -- )
    init-ncm-data-endpoints
    true ncm-data-live? !
    ncm-start-rx
    ncm-report-link-up
  ;

  \ Take the data interface down.  Only the endpoints we have actually
  \ brought up are torn down: disabling one means writing to the control
  \ register whose address its profile holds, and an untouched profile
  \ holds no such address.
  : ncm-stop-data ( -- )
    ncm-data-live? @ if
      EP2-to-Host disable-usb-endpoint
      EP2-to-Pico disable-usb-endpoint
      false ncm-data-live? !
    then
    0 ncm-rx-offset !
    -1 ncm-rx-stalled-buffer !
  ;

  \ The host selects alternate setting 1 on the data interface to bring
  \ the link up and 0 to take it down.  The communication interface has
  \ setting 0 alone.
  : ncm-set-interface { alt-setting interface -- accepted? }
    false { accepted? }
    interface ncm-data-interface = if
      alt-setting case
        ncm-data-alt-idle   of ncm-stop-data  true to accepted? endof
        ncm-data-alt-active of ncm-start-data true to accepted? endof
      endcase
    else
      alt-setting 0= to accepted?
    then
    accepted?
  ;

  \ ------------------------------------------------------------------
  \ Descriptors
  \ ------------------------------------------------------------------

  \ Emit the NCM interface and endpoint descriptors into the
  \ configuration descriptor being built.  first-interface is the
  \ communication interface and the data interface follows it;
  \ mac-string-index is the string descriptor holding the MAC address.
  : ncm-config-descriptors { first-interface mac-string-index -- }
    first-interface 1+ { data-interface }
    \ Interface Association Descriptor (IAD)
    11 begin-desc first-interface desc-c, ncm-interface-count desc-c,
      $02 desc-c, $0D desc-c, $00 desc-c, $00 desc-c, end-desc
    \ NCM Communication Class Interface Descriptor
    4 begin-desc first-interface desc-c, $00 desc-c, $01 desc-c, $02 desc-c,
      $0D desc-c, $00 desc-c,
      $00 desc-c, end-desc
    \ CDC Functional Descriptor - Header (CDC Class revision 1.20)
    $24 begin-desc $00 desc-c, $20 desc-c, $01 desc-c, end-desc
    \ CDC Functional Descriptor - Union
    $24 begin-desc $06 desc-c, first-interface desc-c,
      data-interface desc-c, end-desc
    \ CDC Functional Descriptor - Ethernet Networking
    $24 begin-desc $0F desc-c,
      mac-string-index desc-c,                       \ iMACAddress
      $00 desc-c, $00 desc-c, $00 desc-c, $00 desc-c,
                    \ bmEthernetStatistics
      ncm-max-segment-size $FF and desc-c,           \ wMaxSegmentSize, low
      ncm-max-segment-size 8 rshift $FF and desc-c,  \ wMaxSegmentSize, high
      $00 desc-c, $00 desc-c,                             \ wNumberMCFilters
      $00 desc-c,                                    \ bNumberPowerFilters
      end-desc
    \ CDC Functional Descriptor - NCM (version 1.00, no optional
    \ capabilities beyond the mandatory requests)
    $24 begin-desc $1A desc-c, $00 desc-c, $01 desc-c, $00 desc-c, end-desc
    \ Endpoint Descriptor: notification In
    5 begin-desc ncm-notify-ep-in desc-c, $03 desc-c,
      ncm-notify-packet-size desc-c, $00 desc-c,
      ncm-notify-interval desc-c, end-desc
    \ NCM Data Class Interface Descriptor, alternate setting 0: idle,
    \ carrying no endpoints
    4 begin-desc data-interface desc-c, ncm-data-alt-idle desc-c,
      $00 desc-c, $0A desc-c, $00 desc-c,
      $01 desc-c, $00 desc-c, end-desc
    \ NCM Data Class Interface Descriptor, alternate setting 1: active
    4 begin-desc data-interface desc-c, ncm-data-alt-active desc-c,
      $02 desc-c, $0A desc-c, $00 desc-c,
      $01 desc-c, $00 desc-c, end-desc
    \ Endpoint Descriptor: data Out - Bulk Transfer Type
    5 begin-desc ncm-data-ep-out desc-c, $02 desc-c,
      ncm-data-packet-size desc-c, $00 desc-c,
      $00 desc-c, end-desc
    \ Endpoint Descriptor: data In - Bulk Transfer Type
    5 begin-desc ncm-data-ep-in desc-c, $02 desc-c,
      ncm-data-packet-size desc-c, $00 desc-c,
      $00 desc-c, end-desc
  ;

  \ ------------------------------------------------------------------
  \ Diagnostics
  \ ------------------------------------------------------------------

  \ Report what the host has done with this interface so far
  : ncm-status ( -- )
    ." advertised MAC:   " ncm-mac-string count type cr
    ." comm interface:   " ncm-comm-interface @ . cr
    ." data interface:   " ncm-data-interface . cr
    ." data alt setting: " ncm-data-interface usb-interface-alt@ . cr
    ." link up:          " ncm-link-up? if ." yes" else ." no" then cr
    ." packet filter:    " ncm-packet-filter @ . cr
    ." NTB input size:   " ncm-ntb-input-size @ . cr
    ." blocks in:        " ncm-rx-ntbs @ . cr
    ." block bytes in:   " ncm-rx-bytes @ . cr
    ." frames in:        " ncm-rx-frames @ . cr
    ." frame bytes in:   " ncm-rx-frame-bytes @ . cr
    ." frames out:       " ncm-tx-frames @ . cr
    ." frame bytes out:  " ncm-tx-frame-bytes @ . cr
    ." transmit ready:   " ncm-tx-ready? if ." yes" else ." no" then cr
    ." block overruns:   " ncm-rx-overruns @ . cr
    ." malformed blocks: " ncm-rx-errors @ . cr
    ." frames too large: " ncm-tx-oversize @ . cr
    \ Both of these are expected to stay at zero.  A buffer mismatch says
    \ the hardware disagrees with the software over whose turn it is, and
    \ a full drain says a drain stopped on its own limit.
    ." drains at limit:  " ncm-rx-drain-full @ . cr
    ." two buffers out:  " ncm-tx-two-buffers? @ if ." yes" else ." no" then
    ncm-tx-two-buffers? @ ncm-tx-double-buffered? @ <> if
      ."  (changes at the next link up)"
    then cr
  ;

  \ ------------------------------------------------------------------
  \ Class driver hooks and registration
  \ ------------------------------------------------------------------

  \ Called once at USB initialisation
  \ Zero the bring-up counters
  : init-ncm-counters ( -- )
    0 ncm-rx-ntbs !
    0 ncm-rx-bytes !
    0 ncm-rx-frames !
    0 ncm-rx-frame-bytes !
    0 ncm-rx-overruns !
    0 ncm-rx-errors !
    0 ncm-tx-frames !
    0 ncm-tx-frame-bytes !
    0 ncm-tx-oversize !
  ;

  \ Clear the endpoint profiles, so that nothing reads a stale address out
  \ of one before the endpoint it describes has been brought up
  : init-ncm-endpoint-profiles ( -- )
    EP2-to-Host usb-endpoint-profile 0 fill
    EP2-to-Pico usb-endpoint-profile 0 fill
    EP5-to-Host usb-endpoint-profile 0 fill
    false ncm-data-live? !
  ;

  : init-ncm ( -- )
    generate-ncm-mac
    init-ncm-endpoint-profiles
    init-ncm-ntb-parameters
    ncm-ntb-in-max-size ncm-ntb-input-size !
    0 ncm-packet-filter !
    ncm-notify-idle ncm-notify-state !
    0 ncm-rx-offset !
    0 ncm-rx-next-buffer !
    -1 ncm-rx-stalled-buffer !
    0 ncm-rx-drain-full !
    true ncm-stage-on? !
    true ncm-tx-double-buffered? !
    true ncm-tx-two-buffers? !
    false ncm-tx-zlp? !
    0 ncm-tx-sequence !
    ncm-begin-tx-ntb
    0 ncm-frame-handler !
    0 ncm-tx-handler !
    init-ncm-counters
    100 ncm-detach-notify-ms !
    500 ncm-detach-link-ms !
    ncm-task-init
  ;

  \ Called when the host sets the device configuration.  Only the
  \ notification endpoint goes live; the data interface starts idle in
  \ alternate setting 0 and waits for the host to select setting 1.  The
  \ data endpoints are disabled explicitly, because the core returns the
  \ interface to setting 0 here and the hardware has to agree with it.
  : configure-ncm ( -- )
    ncm-stop-data
    init-ncm-notify-endpoint
    ncm-notify-idle ncm-notify-state !
  ;

  \ Called on bus reset, where the host has dropped everything.  A bus
  \ reset does not clear the endpoint control registers, so the data
  \ endpoints are disabled here too.
  : reset-ncm ( -- )
    ncm-stop-data
    ncm-notify-idle ncm-notify-state !
  ;

  \ ------------------------------------------------------------------
  \ Orderly detach
  \ ------------------------------------------------------------------
  \
  \ Called from the core's detach path (usb-orderly-detach and the reboot
  \ hook) so the bus is left tidily: the host is told the link is down,
  \ given the chance to take the data interface down itself, and only then
  \ are the data endpoints stopped.  Told the link is down, the host's NCM
  \ driver deselects the data interface's alternate setting, which runs the
  \ class's own stop path and stops traffic before anything is pulled away.
  \ The waits are bounded so a host that does not bother cannot hang the
  \ caller, and every step is a no-op when already done, so running the
  \ sequence twice is harmless.  The waits themselves are
  \ ncm-detach-notify-ms and ncm-detach-link-ms, defined with the other
  \ state variables and set in init-ncm.

  \ Wait for a condition to hold, up to a limit, polling once a
  \ millisecond.  True if it held before the limit ran out.  A busy wait,
  \ like the reboot hook's own delays, because the detach path can run on
  \ the way into a reset.
  : ncm-wait-until ( xt limit-ms -- met? )
    0 false { xt limit waited met? }
    begin
      xt execute to met?
      met? not waited limit < and
    while
      1000. timer::delay-us
      1 +to waited
    repeat
    met?
  ;

  \ Is the notification endpoint free to carry another notification?
  \ ncm-send-notification does not check, so asking first is what keeps
  \ this from writing over one still in flight.
  : ncm-notify-idle? ( -- idle? )
    ncm-notify-state @ ncm-notify-idle =
    EP5-to-Host endpoint-busy? @ 0= and
  ;

  \ Has the host taken the data interface down?
  : ncm-host-link-down? ( -- down? )
    ncm-data-live? @ 0=
  ;

  \ Tell the host the link is down, if there is a link and the endpoint is
  \ free to say so.  A courtesy: the teardown goes ahead either way.
  : ncm-report-link-down ( -- )
    ncm-link-up? if
      ['] ncm-notify-idle? ncm-detach-notify-ms @ ncm-wait-until if
        false ncm-send-network-connection
        ['] ncm-notify-idle? ncm-detach-notify-ms @ ncm-wait-until drop
      then
    then
  ;

  \ Called from the reboot hook and usb-orderly-detach
  : detach-ncm ( -- )
    ncm-report-link-down
    ['] ncm-host-link-down? ncm-detach-link-ms @ ncm-wait-until drop
    ncm-stop-data
  ;

  \ Register the NCM class driver with the USB core
  : register-ncm-class { first-interface -- }
    register-usb-class { driver }
    first-interface ncm-comm-interface !
    first-interface ncm-interface-count driver class-interfaces!
    ['] init-ncm             driver class-init-hook !
    ['] configure-ncm        driver class-configured-hook !
    ['] reset-ncm            driver class-reset-hook !
    ['] detach-ncm           driver class-detach-hook !
    ['] ncm-request-to-host  driver class-request-to-host-hook !
    ['] ncm-request-to-pico  driver class-request-to-pico-hook !
    ['] ncm-set-interface    driver class-set-interface-hook !
    0                        driver class-configured-connected-hook !
    ['] ep2-handler-to-host  ncm-data-ep   register-ep-to-host
    ['] ep2-handler-to-pico  ncm-data-ep   register-ep-to-pico
    ['] ep5-handler-to-host  ncm-notify-ep register-ep-to-host
  ;

end-module
