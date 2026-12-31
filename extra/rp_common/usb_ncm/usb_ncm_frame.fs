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

\ FILE     extra/rp_common/usb_ncm/usb_ncm_frame.fs
\ VERSION  V05  2026-12-06
\
\ grep VERSION for the copy on disk, and usb-ncm-frame-version on the
\ console for the copy actually loaded.  Those are different questions: a
\ measurement run reported no frames because the kernel had been rebuilt
\ with a new class driver while the chain still held an older copy of this
\ file, which nothing on disk would have shown.

\ zeptoIP frame interface for the USB CDC-NCM class driver, after the
\ pattern of the ENC28J60 driver.
\
\ The class driver itself is compiled into the image and knows nothing of
\ zeptoIP; this module joins the two. A received frame goes into the
\ receive queue, and zeptoIP's frame process takes it from there. A frame
\ zeptoIP wants sent goes into the transmit queue, and the class driver's
\ own task takes it from there.
\
\ There is no runner task here. The ENC28J60 needs one to sequence SPI and
\ DMA, but the class driver already has a task and it is the only thing
\ that may touch the data endpoint, so the transmit pump runs there: a put
\ into the transmit queue calls ncm-kick-tx, and the class driver runs the
\ pump on its own task. That keeps one owner for the endpoint.
\
\ Requires buffer_queue.fs and frame_interface.fs. Load before the net
\ stack, as the ENC28J60 driver is.

begin-module usb-ncm-frame

  oo import
  frame-interface import
  buffer-queue import
  usb-class-ncm import
  systick import

  begin-module usb-ncm-frame-internal

    \ How many received frames the queue holds.  Light use is assumed, so
    \ these are shallower than the ENC28J60's; each frame costs its own
    \ slot in RAM.
    8 constant rx-frame-count

    \ How many frames waiting to be sent the queue holds
    4 constant tx-frame-count

    \ The largest frame the link carries, which the class driver decides
    ncm-max-segment-size constant usb-ncm-frame-size

    \ One queue slot: a frame plus the queue's own per-frame overhead
    usb-ncm-frame-size cell + constant frame-slot-size

    \ The IP MTU, which is the largest frame less its Ethernet header
    1500 constant usb-ncm-mtu

    \ The host takes the address in the iMACAddress string descriptor for
    \ its own end of the link, so the device cannot also use it: both ends
    \ of the link would answer to one address.  The device uses the
    \ advertised address with the low bit of the last octet inverted, which
    \ leaves the OUI, the locally-administered bit and the multicast bit
    \ untouched and cannot collide with the host.
    $01 constant device-mac-last-octet-xor

    \ The index of the last octet, the only one that differs
    5 constant device-mac-last-octet

    \ One octet of the device's own MAC address
    : device-mac-octet { index -- byte }
      ncm-mac-addr index + c@
      index device-mac-last-octet = if device-mac-last-octet-xor xor then
    ;

  end-module> import

  \ Frames dropped on arrival because the receive queue was full.  An
  \ Ethernet device drops rather than blocks, and blocking in the class
  \ driver's frame handler would stall reception for everything.
  variable usb-ncm-rx-drops

  \ The USB NCM frame interface
  <frame-interface> begin-class <usb-ncm-frame-interface>

    continue-module usb-ncm-frame-internal

      \ Receive buffer queue data
      frame-slot-size rx-frame-count * cell align member usb-ncm-rx-queue-data

      \ Transmit buffer queue data
      frame-slot-size tx-frame-count * cell align member usb-ncm-tx-queue-data

      \ Receive buffer queue
      <buffer-queue> class-size member usb-ncm-rx-queue

      \ Transmit buffer queue
      <buffer-queue> class-size member usb-ncm-tx-queue

    end-module

  end-class

  \ There is one of these, because the board has one USB port and so one
  \ NCM function.  The class driver's handlers are plain execution tokens
  \ with no argument for an object, so this is how they find it.
  variable the-usb-ncm-frame-interface

  \ MEASUREMENT: how long the stack holds a frame, which splits the time
  \ after the handoff into work and waiting.  The accumulator lives here
  \ rather than beside the others so that adding it needs no rebuild;
  \ ncm-stage! takes any address.
  \
  \ With this, the stage after handoff is the stack's own processing of a
  \ frame, and rest becomes the wait for the host's next one.
  \ Not cleared here: a store executed at load time rather than inside a
  \ definition failed to load in this module, so the total starts at
  \ whatever the loader left in that RAM.  usb-ncm-stage-clear sets it,
  \ and it has to be called before a run regardless.
  variable usb-ncm-stage-process

  \ Which copy of this file is loaded.  The console is the only place that
  \ can answer it, and a wrong answer here explains more than a capture
  \ will.
  : usb-ncm-frame-version ( -- )
    ." usb_ncm_frame V05 2026-12-06" cr
  ;

  \ MEASUREMENT: where a transmitted frame's time goes, as far as it can
  \ be followed without touching the class driver.
  \
  \ Transmit is what a receive waits on, because it cannot outrun its own
  \ acknowledgements and those go out this way.  The 8.2 ms a segment
  \ measured earlier was almost all waiting, not cost.
  \
  \ Each stage counts its own intervals.  The transmit handler runs twice
  \ per frame -- once for the frame, once more on completion with the
  \ queue already empty -- so a single counter divides three stages by
  \ the wrong denominator and the per-frame figures come out mixed.
  \
  \ Each interval is anchored to its own start, rather than to whatever
  \ marked last as the receive stages are.  The receive version only
  \ works because an idle filter covers for three execution contexts
  \ sharing one timestamp; the sender task, the class task and the
  \ interrupt interleave here too, and anchoring removes the problem
  \ instead of filtering its symptoms.
  \
  \ Two of the four points on the path are reachable from here: zeptoIP
  \ handing a frame over, and the class task picking it up and handing it
  \ to USB.  The completion interrupt is in the class driver and would
  \ need a rebuild, so the USB transfer itself is not measured and shows
  \ up only as whatever these two do not account for.
  variable tx-t-put
  variable tx-t-pump
  variable tx-t-filled
  variable tx-queue-time
  variable tx-queue-count
  variable tx-fill-time
  variable tx-fill-count
  variable tx-send-time
  variable tx-send-count
  variable tx-pumps-empty
  variable tx-t-empty
  variable tx-send-empty-time

  \ zeptoIP has handed us a frame
  : mark-tx-put ( -- )
    systick-counter tx-t-put !
  ;

  \ The class task has taken it off the queue
  : mark-tx-pump ( -- )
    systick-counter { now }
    tx-t-put @ ?dup if
      now swap - tx-queue-time +!
      1 tx-queue-count +!
    then
    0 tx-t-put !
    now tx-t-pump !
  ;

  \ The block is built and about to be submitted.  Splitting here says
  \ whether the cost is assembling the block or handing it to the
  \ endpoint.
  \
  \ A pump cycle that found nothing queued is counted and left
  \ unanchored, so the send stage below charges only cycles that carried
  \ a frame.  ncm-send-tx-ntb returns at once on an empty block, and
  \ averaging that early return in with real sends understates the real
  \ ones by half.
  : mark-tx-filled ( -- )
    systick-counter { now }
    tx-t-pump @ ?dup if
      now swap - tx-fill-time +!
      1 tx-fill-count +!
      now tx-t-filled !
      0 tx-t-empty !
    else
      1 tx-pumps-empty +!
      0 tx-t-filled !
      \ CONTROL: time the empty cycle too.  ncm-send-tx-ntb returns on its
      \ first line when the block carries nothing, so this interval holds
      \ two systick reads and a comparison and nothing else.  If it comes
      \ out near the real send, these stages are not measuring their own
      \ contents and there is no point optimising what is named in them.
      now tx-t-empty !
    then
    0 tx-t-pump !
  ;

  \ The block has gone to the endpoint
  : mark-tx-sent ( -- )
    systick-counter { now }
    tx-t-filled @ ?dup if
      now swap - tx-send-time +!
      1 tx-send-count +!
    then
    tx-t-empty @ ?dup if now swap - tx-send-empty-time +! then
    0 tx-t-filled !
    0 tx-t-empty !
  ;

  \ Report it alongside the class driver's own totals
  : usb-ncm-stage-report. ( -- )
    ncm-stage-report.
    ." process " usb-ncm-stage-process @ . ." tenths of a ms" cr
    ." tx queue " tx-queue-time @ . ." over " tx-queue-count @ . cr
    ." tx fill "  tx-fill-time @ .  ." over " tx-fill-count @ . cr
    ." tx send "  tx-send-time @ .  ." over " tx-send-count @ . cr
    ." tx none "  tx-send-empty-time @ . ." over " tx-pumps-empty @ . cr
    ." tenths of a ms" cr
  ;

  : usb-ncm-stage-clear ( -- )
    ncm-stage-clear
    0 usb-ncm-stage-process !
    0 tx-t-put !
    0 tx-t-pump !
    0 tx-t-filled !
    0 tx-queue-time !
    0 tx-queue-count !
    0 tx-fill-time !
    0 tx-fill-count !
    0 tx-send-time !
    0 tx-send-count !
    0 tx-pumps-empty !
    0 tx-t-empty !
    0 tx-send-empty-time !
  ;

  \ Take a frame the host sent us.  This runs on the class driver's task.
  : usb-ncm-rx-frame { addr bytes -- }
    \ MEASUREMENT: the task waking to this frame being handed over
    ncm-stage-decode ncm-stage!
    1 ncm-stage-frames +!
    the-usb-ncm-frame-interface @ { self }
    self if
      addr bytes self poll-put-rx-frame 0= if
        1 usb-ncm-rx-drops +!
      then
    then
  ;

  \ Offer the frame at the head of the queue to the block being built,
  \ reporting whether filling should stop.  A frame the driver takes is
  \ retired, whether it was carried or discarded as one it cannot send, so
  \ one bad frame cannot block the ones behind it.  A frame it will not
  \ take stays queued for the next block.
  : usb-ncm-offer-tx-frame { self -- done? }
    self poll-tx-frame if
      \ MEASUREMENT: the class task taking it off the queue
      mark-tx-pump
      ncm-add-tx-datagram
      dup if self retire-tx-frame then
      not
    else
      2drop true
    then
  ;

  \ Fill one block with the frames waiting to be sent and hand it over.
  \ One block is in flight at a time and the driver calls back when it is
  \ done, so what queues up meanwhile goes in the next one: a burst
  \ crosses the link as a few transfers rather than one per frame.  This
  \ runs on the class driver's task.
  : usb-ncm-pump-tx ( -- )
    the-usb-ncm-frame-interface @ { self }
    self if
      ncm-tx-ready? if
        ncm-begin-tx-ntb
        begin self usb-ncm-offer-tx-frame until
        \ MEASUREMENT: the block is built, nothing submitted yet
        mark-tx-filled
        ncm-send-tx-ntb drop
        \ MEASUREMENT: the block has gone to the endpoint
        mark-tx-sent
      then
    then
  ;

  \ Implement the USB NCM frame interface
  <usb-ncm-frame-interface> begin-implement

    \ Constructor
    :noname { self -- }
      self <frame-interface>->new

      self usb-ncm-rx-queue-data
      frame-slot-size rx-frame-count * cell align
      <buffer-queue> self usb-ncm-rx-queue init-object

      self usb-ncm-tx-queue-data
      frame-slot-size tx-frame-count * cell align
      <buffer-queue> self usb-ncm-tx-queue init-object

      0 usb-ncm-rx-drops !

      \ take delivery of frames from the class driver
      self the-usb-ncm-frame-interface !
      ['] usb-ncm-rx-frame ncm-frame-handler!
      ['] usb-ncm-pump-tx  ncm-tx-handler!
    ; define new

    \ Get the MTU size
    :noname ( self -- bytes )
      drop usb-ncm-mtu
    ; define mtu-size@

    \ Get the MAC address, as the cell pair zeptoIP uses: the high cell
    \ holds the first two octets and the low cell the remaining four.
    \ This is the device's own address, which differs from the advertised
    \ one in the last octet; see device-mac-octet.
    :noname ( self -- D: mac-addr )
      drop
      2 device-mac-octet 24 lshift
      3 device-mac-octet 16 lshift or
      4 device-mac-octet  8 lshift or
      5 device-mac-octet           or
      0 device-mac-octet  8 lshift
      1 device-mac-octet           or
    ; define mac-addr@

    \ Set the MAC address.  The host was told this address in a descriptor
    \ when it enumerated the device and cannot be told another without the
    \ device being enumerated again, so this is ignored.
    :noname ( D: mac-addr self -- )
      2drop drop
    ; define mac-addr!

    \ Add a MAC address to the multicast filter.  There is no filter in
    \ the device: the host decides what it sends us.
    :noname ( D: mac-addr self -- )
      2drop drop
    ; define add-multicast-filter

    \ Remove a MAC address from the multicast filter
    :noname ( D: mac-addr self -- )
      2drop drop
    ; define remove-multicast-filter

    \ Attempt to put a received frame
    :noname ( addr bytes self -- success? )
      usb-ncm-rx-queue poll-put-buffer
    ; define poll-put-rx-frame

    \ Put a received frame
    :noname ( addr bytes self -- )
      usb-ncm-rx-queue put-buffer
    ; define put-rx-frame

    \ Get a received frame
    :noname ( self -- addr bytes )
      usb-ncm-rx-queue get-buffer
      \ MEASUREMENT: handed over to the stack taking it off the queue
      ncm-stage-handoff ncm-stage!
    ; define get-rx-frame

    \ Poll a received frame
    :noname ( self -- addr bytes found? )
      usb-ncm-rx-queue poll-buffer
    ; define poll-rx-frame

    \ Retire a received frame
    :noname ( self -- )
      \ MEASUREMENT: the stack taking the frame to finishing with it
      usb-ncm-stage-process ncm-stage!
      usb-ncm-rx-queue retire-buffer
    ; define retire-rx-frame

    \ Attempt to put a frame to transmit
    :noname { addr bytes self -- success? }
      addr bytes self usb-ncm-tx-queue poll-put-buffer
      dup if ncm-kick-tx then
    ; define poll-put-tx-frame

    \ Put a frame to transmit
    :noname ( addr bytes self -- )
      { self }
      \ MEASUREMENT: zeptoIP handing a frame over
      mark-tx-put
      self usb-ncm-tx-queue put-buffer
      ncm-kick-tx
    ; define put-tx-frame

    \ Get a frame to transmit
    :noname ( self -- addr bytes )
      usb-ncm-tx-queue get-buffer
    ; define get-tx-frame

    \ Poll a frame to transmit
    :noname ( self -- addr bytes found? )
      usb-ncm-tx-queue poll-buffer
    ; define poll-tx-frame

    \ Retire a frame to transmit
    :noname ( self -- )
      usb-ncm-tx-queue retire-buffer
    ; define retire-tx-frame

  end-implement

  \ Report the queue side of the link, to go with ncm-status
  \ Print six octets as a MAC address
  : print-mac-octets { xt -- }
    6 0 ?do
      i xt execute h.2
      i 5 < if ." :" then
    loop
  ;

  \ Print the device's own MAC address
  : print-device-mac ( -- ) ['] device-mac-octet print-mac-octets ;

  \ Print the address the host took for its end of the link
  : print-host-mac ( -- )
    [: ncm-mac-addr swap + c@ ;] print-mac-octets
  ;

  : usb-ncm-frame-status ( -- )
    ." receive queue drops: " usb-ncm-rx-drops @ . cr
    ." transmit ready:      " ncm-tx-ready? if ." yes" else ." no" then cr
    ." link up:             " ncm-link-up? if ." yes" else ." no" then cr
    ." device MAC:          " print-device-mac cr
    ." host MAC:            " print-host-mac cr
  ;

end-module
