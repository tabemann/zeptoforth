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

\ USB device core.
\
\ Owns the USB hardware, endpoint 0, control transfers, the setup packet
\ dispatcher and the interrupt handler.  Knows nothing about any particular
\ USB class.
\
\ A class driver registers itself with register-usb-class, fills in the
\ hooks it needs, and claims its endpoints with register-ep-to-host and
\ register-ep-to-pico.  The composite device definition (usb_device.fs)
\ decides which classes are present and supplies the descriptor set via
\ usb-descriptors!.
\
\ Load order: usb_constants.fs, usb_cdc_buffers.fs, usb_core.fs, the class
\ files, usb_device.fs, usb_classes.fs.

\ Constants this core needs and usb_constants.fs lacks.  They are added
\ here so that usb_constants.fs, which usb_core_and_cdc.fs also loads, is
\ unchanged.

continue-module usb-constants

  \ Which of a double buffered endpoint's two buffers software is to deal
  \ with next, one bit per endpoint and direction as in USB_BUFFER_STATUS.
  \ The hardware keeps this, so software does not track the order itself.
  USB_Base $5C + constant USB_BUFFER_CPU_SHOULD_HANDLE

  \ Endpoint control: the endpoint is double buffered
  30 bit constant USB_EP_DOUBLE_BUFFERED

  10 constant USB_REQUEST_GET_INTERFACE
  11 constant USB_REQUEST_SET_INTERFACE

end-module

begin-module usb-core

  armv6m import
  interrupt import
  usb-constants import

  \ ------------------------------------------------------------------
  \ Descriptor construction
  \ ------------------------------------------------------------------

  \ Start a descriptor
  : :desc ( desc-id -- desc-start ) here 1 allot swap c, ;

  \ End a descriptor
  : ;desc ( desc-start -- ) here over - swap ccurrent! ;

  \ Ditto but then align things
  : ;desc4 ( desc-start -- ) ;desc cell align, ;

  \ The words above compile a descriptor when the kernel is built, for
  \ data that never changes.  The configuration descriptor is instead
  \ written into this buffer at every boot, because which classes the
  \ device offers is read from the dictionary at boot (usb_device.fs).
  \ The budget with every class present is 9 for the header, 66 for CDC,
  \ 23 for MSC and 85 for NCM: 183 of the 256.
  256 constant usb-config-buffer-size
  usb-config-buffer-size buffer: usb-config-buffer

  \ Where the next descriptor byte goes
  variable desc-here

  : init-usb-descriptors ( -- ) usb-config-buffer desc-here ! ;

  \ Write one descriptor byte
  : desc-c, ( b -- ) desc-here @ c! 1 desc-here +! ;

  \ Start a descriptor in the buffer: a placeholder for the length, then
  \ the descriptor type
  : begin-desc { desc-id -- desc-start }
    desc-here @
    0 desc-c,
    desc-id desc-c,
  ;

  \ End a descriptor in the buffer, filling the length in
  : end-desc ( desc-start -- )
    desc-here @ over - swap c!
  ;

  \ ------------------------------------------------------------------
  \ Unaligned access and byte order helpers
  \ ------------------------------------------------------------------

  : u@  ( adr -- x ) \ unaligned read for RP2040
    [ rp2350? ] [if] [inlined] @ [else]
      dup c@ swap dup 1+ c@ 8 lshift swap dup 2 + c@ 16 lshift swap 3 + c@ 24 lshift
      or or or
    [then]
  ;

  : uh@ ( adr -- h ) \ unaligned 16-bit read
    [ rp2350? ] [if] [inlined] h@ [else]
      dup c@ swap 1+ c@ 8 lshift or
    [then]
  ;

  : uh! ( x adr -- ) \ unaligned 16-bit write
    [ rp2350? ] [if] [inlined] h! [else]
      over $ff and over c! swap $ff00 and 8 rshift swap 1+  c!
    [then]
  ;

  : reverse-byte-order ( u_in -- u_out )
    [inlined] code[ r6 r6 rev_,_ ]code
  ;

  \ ------------------------------------------------------------------
  \ Core device state
  \ ------------------------------------------------------------------

  \ Device connected to USB host
  variable usb-device-connected?

  \ Device configuration set by host
  variable usb-device-configured?
  variable usb-device-confignum

  \ Has the USB CDC console been readied
  variable usb-readied?

  \ USB Start-Of-Frame callback handler
  variable sof-callback-handler

  \ Saved reboot hook
  variable saved-reboot-hook

  \ ------------------------------------------------------------------
  \ Structures
  \ ------------------------------------------------------------------

  \ USB Endpoint structure
  begin-structure usb-endpoint-profile
    \ Is endpoint transmit to host (USB Direction = In)
    field: endpoint-tx?
    \ Send ACK on buffer completion (control transfers)
    field: endpoint-ack?
    \ Is endpoint currently active tx/rx ? (As set by Forth - not USB hardware)
    field: endpoint-busy?
    \ Endpoint transfer type (Control, Bulk, Interrupt)
    field: endpoint-type
    \ Endpoint number, for debug etc.
    field: endpoint-number
    \ Endpoint maximum packet size
    field: max-packet-size
    \ DPRAM address in Pico hardware
    field: dpram-address
    \ Endpoint next PID (0 for PID0 or 8192 for PID1)
    field: next-pid
    \ Endpoint buffer control register address
    field: buffer-control
    \ Endpoint control register address
    field: endpoint-control
    \ Endpoint transfer bytes (sent or received on buffer completion)
    field: transfer-bytes
    \ Endpoint processed bytes (Multipacket)
    field: processed-bytes
    \ Endpoint bytes pending (Multipacket)
    field: pending-bytes
    \ Total transfer bytes (Multipacket)
    field: total-bytes
    \ Source data address (Multipacket transmit)
    field: source-address
    \ Callback handler, used by class drivers for staged transfers
    field: callback-handler
    \ double buffered transmission: packets of the current transfer given
    \ to the hardware and sent by it, and the parity the next transfer
    \ starts on, since a bulk data toggle runs on across transfers
    field: packets-total
    field: packets-filled
    field: packets-done
    field: packet-parity
  end-structure

  \ USB Setup Command structure
  begin-structure usb-setup-command
    \ Setup descriptor type (if used)
    cfield: setup-descriptor-type
    \ Setup descriptor index (if used)
    cfield: setup-descriptor-index
    \ Setup packet request type
    cfield: setup-request-type
    \ Setup direction ($80/true = Pico to Host)
    cfield: setup-direction?
    \ Setup Recipient (device, interface, endpoint)
    cfield: setup-recipient
    \ Setup packet request
    cfield: setup-request
    \ Setup packet length
    hfield: setup-length
    \ Setup packet value
    hfield: setup-value
    \ Setup packet index
    hfield: setup-index
  end-structure

  \ Setup packet buffer
  usb-setup-command buffer: usb-setup

  \ Default endpoint 0 to Host
  usb-endpoint-profile buffer: EP0-to-Host
  \ Default endpoint 0 to Pico
  usb-endpoint-profile buffer: EP0-to-Pico

  \ ------------------------------------------------------------------
  \ Class driver registry
  \ ------------------------------------------------------------------

  \ Maximum number of class drivers in one composite device
  4 constant max-usb-classes

  \ Number of endpoints the USB hardware provides
  16 constant max-usb-endpoints

  \ Highest number of interfaces one composite device may declare
  8 constant max-usb-interfaces

  \ A class driver's hooks into the core.  Any hook may be left zero.
  begin-structure usb-class-driver
    \ Lowest interface number this class owns, set at registration
    field: class-first-interface
    \ How many consecutive interfaces this class owns
    field: class-interface-count
    \ Called once from init-usb-core, before interrupts are enabled
    field: class-init-hook
    \ Called from usb-set-device-configuration
    field: class-configured-hook
    \ Called from usb-handle-bus-reset
    field: class-reset-hook
    \ Called from the reboot hook, before the device is removed
    field: class-detach-hook
    \ Class request to the host; the hook returns true if it handled it
    field: class-request-to-host-hook
    \ Class request to the Pico; the hook returns true if it handled it
    field: class-request-to-pico-hook
    \ The host selected an alternate setting for one of this class's
    \ interfaces: ( alt-setting interface -- accepted? ).  With no hook,
    \ only alternate setting 0 is accepted, which is all a class whose
    \ interfaces have a single setting needs.
    field: class-set-interface-hook
    \ Deferred device configured/connected hook
    field: class-configured-connected-hook
  end-structure

  \ The registered class drivers
  max-usb-classes usb-class-driver * buffer: usb-class-drivers

  \ How many class drivers are registered
  variable usb-class-count

  \ Endpoint buffer completion handlers, indexed by endpoint number
  max-usb-endpoints cells buffer: ep-to-host-handlers
  max-usb-endpoints cells buffer: ep-to-pico-handlers

  \ Each interface's currently selected alternate setting
  max-usb-interfaces buffer: usb-interface-alts

  \ Address of the class driver at an index
  : usb-class-driver@ ( index -- driver )
    usb-class-driver * usb-class-drivers +
  ;

  \ Address of an interface's current alternate setting
  : usb-interface-alt-addr ( interface -- addr )
    usb-interface-alts +
  ;

  \ An interface's current alternate setting
  : usb-interface-alt@ ( interface -- alt-setting )
    usb-interface-alt-addr c@
  ;

  \ Record an interface's current alternate setting
  : usb-interface-alt! { alt-setting interface -- }
    alt-setting interface usb-interface-alt-addr c!
  ;

  \ Return every interface to alternate setting 0, as a bus reset and a
  \ SET_CONFIGURATION both do
  : init-usb-interface-alts ( -- )
    usb-interface-alts max-usb-interfaces 0 fill
  ;

  \ Discard all registered class drivers and endpoint handlers
  : init-usb-class-registry ( -- )
    0 usb-class-count !
    usb-class-drivers max-usb-classes usb-class-driver * 0 fill
    ep-to-host-handlers max-usb-endpoints cells 0 fill
    ep-to-pico-handlers max-usb-endpoints cells 0 fill
    init-usb-interface-alts
  ;

  \ More class drivers registered than max-usb-classes allows
  : x-too-many-usb-classes ( -- ) ." too many USB class drivers" cr ;

  \ More interfaces declared than max-usb-interfaces allows
  : x-too-many-usb-interfaces ( -- ) ." too many USB interfaces" cr ;

  \ Claim a class driver slot; returns the driver for its hooks to be set
  : register-usb-class ( -- driver )
    usb-class-count @ max-usb-classes < averts x-too-many-usb-classes
    usb-class-count @ usb-class-driver@
    1 usb-class-count +!
  ;

  \ Record the run of interface numbers a class driver owns
  : class-interfaces! { first count driver -- }
    first count + max-usb-interfaces <= averts x-too-many-usb-interfaces
    first driver class-first-interface !
    count driver class-interface-count !
  ;

  \ Does a class driver own this interface number?
  : class-owns-interface? { interface driver -- owns? }
    interface driver class-first-interface @ >=
    interface driver class-first-interface @ driver class-interface-count @ +
    < and
  ;

  \ The class driver owning an interface number, or zero if none does
  : usb-class-for-interface { interface -- driver | 0 }
    0 0 { found driver }
    usb-class-count @ 0 ?do
      found 0= if
        i usb-class-driver@ to driver
        interface driver class-owns-interface? if driver to found then
      then
    loop
    found
  ;

  \ Ask the interface's owning class driver to select an alternate setting
  : usb-select-interface-alt { alt-setting interface -- accepted? }
    false 0 { accepted? hook }
    interface usb-class-for-interface { driver }
    driver if
      driver class-set-interface-hook @ to hook
      hook if
        alt-setting interface hook execute to accepted?
      else
        alt-setting 0= to accepted?
      then
    then
    accepted?
  ;

  \ Register an endpoint-to-host buffer completion handler
  : register-ep-to-host ( xt ep-number -- )
    cells ep-to-host-handlers + !
  ;

  \ Register an endpoint-to-Pico buffer completion handler
  : register-ep-to-pico ( xt ep-number -- )
    cells ep-to-pico-handlers + !
  ;

  \ Run every class driver's init hook
  : init-usb-classes ( -- )
    usb-class-count @ 0 ?do i usb-class-driver@ class-init-hook @ ?execute loop
  ;

  \ Run every class driver's configured hook
  : configure-usb-classes ( -- )
    usb-class-count @ 0 ?do
      i usb-class-driver@ class-configured-hook @ ?execute
    loop
  ;

  \ Run every class driver's reset hook
  : reset-usb-classes ( -- )
    usb-class-count @ 0 ?do i usb-class-driver@ class-reset-hook @ ?execute loop
  ;

  \ Run every class driver's detach hook
  : detach-usb-classes ( -- )
    usb-class-count @ 0 ?do i usb-class-driver@ class-detach-hook @ ?execute loop
  ;

  \ ------------------------------------------------------------------
  \ Descriptor registry
  \ ------------------------------------------------------------------

  \ The device descriptor, supplied by the composite device definition
  variable usb-device-descriptor

  \ The configuration descriptor and its total length
  variable usb-config-descriptor
  variable usb-config-descriptor-size

  \ A word the device definition supplies, mapping a string descriptor
  \ index of 1 or more to an xt returning that string, or to zero where
  \ there is no such string: ( index -- xt | 0 ).  Index 0 is always the
  \ language ID descriptor, which this file answers itself.
  variable usb-string-lookup

  \ Install the descriptor set for this composite device
  : usb-descriptors!
    { device config config-size lookup -- }
    device usb-device-descriptor !
    config usb-config-descriptor !
    config-size usb-config-descriptor-size !
    lookup usb-string-lookup !
  ;

  \ USB Language String Descriptor
  create language-id-string-data
  \ Language String for LANGUAGE_ENGLISH_US
  USB_DT_STRING :desc $09 c, $04 c, ;desc4

  \ USB ASCII character generated serial number buffer
  17 buffer: usb-string-3 \ (size byte + 16 ASCII Characters)

  \ USB ASCII to unicode string conversion buffer
  64 buffer: unicode-buffer

  \ ------------------------------------------------------------------
  \ Endpoint initialisation
  \ ------------------------------------------------------------------

  \ Clear down setup packet buffer to zeros
  : usb-init-setup-packet ( -- )
    usb-setup usb-setup-command 0 fill
  ;

  \ Endpoint common initialisation (code de-duplication)
  : init-ep-common { ep-max ep-tx? ep-number endpoint }
    endpoint usb-endpoint-profile 0 fill
    ep-number endpoint endpoint-number !
    ep-max endpoint max-packet-size !
    ep-tx? endpoint endpoint-tx? !
  ;

  \ Initialise Control Endpoint 0 (fixed dpram, no EP control register)
  : init-usb-endpoint-0 { ep-max ep-tx? ep-buffer-control endpoint -- }
    ep-max ep-tx? 0 endpoint init-ep-common
    USB_EP_TYPE_CONTROL endpoint endpoint-type !
    ep-buffer-control endpoint buffer-control !
    EP0_DPRAM_SHARED endpoint dpram-address !
    0 endpoint buffer-control @ !
    \ there is no endpoint control register for EP0
    \ interrupt enable for EP0 comes from SIE_CTRL
  ;

  \ Calculate and set endpoint x dpram address in endpoint profile
  : set-ep-x-dpram-address { ep-number endpoint dpram-start-address }
    128 ep-number 1 - * { dpram-offset }
    USB_DPRAM_Base dpram-start-address or dpram-offset +
    endpoint dpram-address !
  ;

  \ Initialise Endpoint x to Host (set dpram and control registers calculation)
  : init-ep-x-to-host { ep-number endpoint -- }
    ep-number endpoint $0180 set-ep-x-dpram-address \ 1st half of usb h/w dpram
    USB_EP_CONTROL_TO_HOST_BASE ep-number 3 lshift + endpoint endpoint-control !
    USB_BUFFER_CONTROL_TO_HOST_BASE ep-number 3 lshift +
    endpoint buffer-control !
  ;

  \ Initialise Endpoint x to Pico (set dpram and control registers calculation)
  : init-ep-x-to-pico { ep-number endpoint -- }
    ep-number endpoint $0900 set-ep-x-dpram-address \ 2nd half of usb h/w dpram
    USB_EP_CONTROL_TO_PICO_BASE ep-number 3 lshift + endpoint endpoint-control !
    USB_BUFFER_CONTROL_TO_PICO_BASE ep-number 3 lshift +
    endpoint buffer-control !
  ;

  \ Lay down everything about Endpoint x to Host or to Pico except the
  \ bits that start it
  : configure-usb-endpoint-x { ep-max ep-tx? ep-type ep-number endpoint -- }
    ep-max ep-tx? ep-number endpoint init-ep-common
    ep-type EP_CTRL_BUFFER_TYPE_LSB lshift endpoint endpoint-type !
    ep-number endpoint ep-tx? if init-ep-x-to-host else init-ep-x-to-pico then
    0 endpoint buffer-control @ !
    endpoint endpoint-type @              endpoint endpoint-control @ bis!
    endpoint dpram-address @ $FFC0 and    endpoint endpoint-control @ bis!
  ;

  \ Start it
  : enable-usb-endpoint-x { endpoint -- }
    USB_EP_ENABLE_INTERRUPT_PER_BUFFER    endpoint endpoint-control @ bis!
    USB_EP_ENABLE                         endpoint endpoint-control @ bis!
  ;

  \ Initialise Endpoint x to Host or to Pico
  : init-usb-endpoint-x { ep-max ep-tx? ep-type ep-number endpoint -- }
    ep-max ep-tx? ep-type ep-number endpoint configure-usb-endpoint-x
    endpoint enable-usb-endpoint-x
  ;

  \ As above, with both of the endpoint's buffers in use.  The double
  \ buffer bit goes down before the endpoint is enabled rather than being
  \ added to a control register the hardware is already acting on.
  : init-usb-double-buffered-endpoint-x
    { ep-max ep-tx? ep-type ep-number endpoint -- }
    ep-max ep-tx? ep-type ep-number endpoint configure-usb-endpoint-x
    USB_EP_DOUBLE_BUFFERED                endpoint endpoint-control @ bis!
    endpoint enable-usb-endpoint-x
  ;

  \ Disable an endpoint, as an interface dropping back to alternate
  \ setting 0 does.  Endpoint 0 has no control register and is never
  \ disabled, so it is left alone.
  : disable-usb-endpoint { endpoint -- }
    endpoint endpoint-control @ ?dup if
      USB_EP_ENABLE swap bic!
    then
    false endpoint endpoint-busy? !
  ;

  \ Initialize USB default/control endpoints 0
  : init-usb-default-endpoints ( -- )
    64 true  USB_BUFFER_CONTROL_TO_HOST_BASE EP0-to-Host init-usb-endpoint-0
    64 false USB_BUFFER_CONTROL_TO_PICO_BASE EP0-to-Pico init-usb-endpoint-0
  ;

  \ ------------------------------------------------------------------
  \ Packet primitives
  \ ------------------------------------------------------------------

  \ Toggle data PID DATA0/DATA1 on endpoint buffer completion
  : usb-toggle-data-pid { endpoint -- }
    endpoint next-pid @ if
      USB_BUF_CTRL_DATA0_PID
    else
      USB_BUF_CTRL_DATA1_PID
    then endpoint next-pid !
  ;

  \ ------------------------------------------------------------------
  \ Double buffered endpoints
  \ ------------------------------------------------------------------
  \
  \ A single buffered endpoint takes one packet per interrupt and cannot
  \ accept the next until software has armed it again, so the host is
  \ answered with NAKs for as long as that takes.  At a 64 byte maximum
  \ packet size a 1514 byte frame is 24 packets, and the gap is paid 24
  \ times.
  \
  \ The hardware will hold two buffers per endpoint.  Arming both leaves
  \ one available while the other is being emptied, which is what removes
  \ the gap.  The 128 byte stride per endpoint in set-ep-x-dpram-address
  \ already reserves the space.
  \
  \ Published faults in other drivers on this silicon are all in the
  \ abort path: a short packet arriving while a buffer is being cleared,
  \ an abort applied to the wrong endpoint of the pair, and a saved short
  \ packet that never completes.  Nothing here aborts or clears a buffer,
  \ which is why none of those paths exists.

  \ AVAILABLE crosses into the USB clock domain, so the hardware can act
  \ on it before the rest of the half has landed.  On RP2040 the gap is
  \ made explicitly; RP2350 does not need it.
  : usb-buffer-sync-delay ( -- )
    [ rp2040? ] [if]
      code[ b> >mark b> >mark b> >mark b> >mark b> >mark b> >mark ]code
    [then]
  ;

  \ Buffer 0 sits in the low half of the buffer control register and
  \ buffer 1 in the high half.  The halves are written one at a time: a
  \ 32 bit write to arm one buffer would rewrite the other, which the
  \ hardware may be filling.
  : endpoint-buffer-half { buffer endpoint -- addr }
    endpoint buffer-control @ buffer 1 and 1 lshift +
  ;

  \ Each buffer has its own region, laid out one after the other from the
  \ endpoint's address.  The stride is the maximum packet size, which is
  \ right for the 64 byte bulk endpoints this is used on; whether the
  \ hardware places a smaller endpoint's second buffer at its packet size
  \ or at 64 has not been established here, so check before double
  \ buffering one.
  : endpoint-buffer-address { buffer endpoint -- addr }
    endpoint dpram-address @ buffer 1 and endpoint max-packet-size @ * +
  ;

  \ Buffer 0 carries DATA0 and buffer 1 DATA1, permanently.  The hardware
  \ takes the buffers strictly in turn, so packet n lands in buffer n mod
  \ 2, and a bulk endpoint's PID toggles with n: the two agree for as
  \ long as every packet goes to the next buffer in sequence.  Arming one
  \ buffer out of turn would break the agreement and the host would see a
  \ sequence error, so the endpoint is only ever started by arming both.
  : endpoint-buffer-pid { buffer -- pid }
    buffer 1 and if USB_BUF_CTRL_DATA1_PID else USB_BUF_CTRL_DATA0_PID then
  ;

  \ Bit position of this endpoint and direction in the status registers:
  \ bit 2n is endpoint n to host, bit 2n+1 is endpoint n to Pico
  : endpoint-status-bit { endpoint -- bit }
    endpoint endpoint-number @ 1 lshift
    endpoint endpoint-tx? @ 0= if 1+ then
  ;

  \ The buffer the hardware expects software to deal with next
  : endpoint-buffer-to-handle { endpoint -- buffer }
    USB_BUFFER_CPU_SHOULD_HANDLE @
    endpoint endpoint-status-bit rshift 1 and
  ;

  \ Has the hardware finished with this buffer?  It clears AVAILABLE when
  \ it has: filled it, on an endpoint to the Pico, or sent it, on one to
  \ the host.
  : endpoint-buffer-done? { buffer endpoint -- done? }
    buffer endpoint endpoint-buffer-half uh@ USB_BUF_CTRL_AVAIL and 0=
  ;

  \ How much arrived in one buffer
  : endpoint-buffer-length { buffer endpoint -- bytes }
    buffer endpoint endpoint-buffer-half uh@ USB_BUF_CTRL_LENGTH_MASK and
  ;

  \ Hand one buffer to the hardware to be filled.  The length and PID go
  \ down first and AVAILABLE follows in a second write, as it does for a
  \ single buffered endpoint: AVAILABLE crosses into the USB clock domain
  \ and the hardware can act on it before the rest of the half has
  \ landed.
  : usb-arm-receive-buffer { buffer endpoint -- }
    buffer endpoint endpoint-buffer-half { half }
    buffer endpoint-buffer-pid endpoint max-packet-size @ or half uh!
    usb-buffer-sync-delay
    half uh@ USB_BUF_CTRL_AVAIL or half uh!
  ;

  \ Start a double buffered receive endpoint.  Both buffers go down, in
  \ order, so the PID agreement above holds from the first packet.
  : usb-start-double-buffered-receive { endpoint -- }
    \ there is a receive outstanding on this endpoint from here until the
    \ interface is taken down, rather than one per packet
    true endpoint endpoint-busy? !
    0 endpoint transfer-bytes !
    0 endpoint usb-arm-receive-buffer
    1 endpoint usb-arm-receive-buffer
  ;

  \ ------------------------------------------------------------------
  \ Double buffered transmission
  \ ------------------------------------------------------------------
  \
  \ Sending costs what receiving did: one packet leaves per interrupt, and
  \ the endpoint has nothing to offer from a packet completing until
  \ software has copied the next one in.  A 1514 byte frame in an NTB is
  \ 25 packets, which is where the 8.2 ms a segment measured on the HTTP
  \ send path comes from, and that figure held across a 2.2 times change
  \ in segment size, as a per packet cost would.
  \
  \ A transfer is a numbered sequence of packets.  Two counts carry the
  \ state: how many have been given to the hardware and how many it has
  \ sent.  Their difference never exceeds two, and while it is under two
  \ the buffer to fill next is free, so a packet can always be prepared
  \ while the one before it is on the wire.

  \ Packets a transfer needs, including the zero length packet that ends
  \ one whose length is a whole number of packets.  A transfer of nothing
  \ is one such packet.
  : usb-send-packet-count { bytes endpoint -- packets }
    endpoint max-packet-size @ { max }
    bytes max + max /
  ;

  \ Packets a transfer needs when nothing marks its end: a transfer that
  \ divides exactly gets no zero length packet after it.  For a protocol
  \ that knows its lengths in advance, as mass storage does, where a zero
  \ length packet after a full block would be taken for the status that
  \ follows.  A transfer of nothing is still one zero length packet.
  : usb-send-packet-count-exact { bytes endpoint -- packets }
    endpoint max-packet-size @ { size }
    bytes size + 1- size / 1 max
  ;

  \ What packet n of the current transfer carries.  Nothing, for the last
  \ packet of a transfer that divides exactly.
  : usb-send-packet-bytes ( index endpoint -- bytes )
    0 { index endpoint remaining }
    endpoint total-bytes @ index endpoint max-packet-size @ * - to remaining
    remaining 0> if remaining endpoint max-packet-size @ min else 0 then
  ;

  \ The buffer packet n of this transfer goes in, and so the data PID it
  \ carries.  The agreement between the two is the same one the receive
  \ path relies on: the hardware uses the buffers in turn and the PID
  \ toggles per packet, so buffer and PID stay in step.  The toggle runs
  \ on across transfers, so a transfer of an odd number of packets leaves
  \ the next one starting on the other buffer.
  : usb-send-packet-buffer { index endpoint -- buffer }
    endpoint packet-parity @ index + 1 and
  ;

  \ Copy one packet of the transfer into its buffer
  : usb-copy-send-packet { index endpoint bytes -- }
    bytes 0> if
      endpoint source-address @ index endpoint max-packet-size @ * +
      index endpoint usb-send-packet-buffer endpoint endpoint-buffer-address
      bytes move
    then
  ;

  \ Hand a filled buffer to the hardware.  FULL says there is data in it
  \ and goes down with the length and PID; AVAILABLE follows separately,
  \ as it does everywhere else.
  : usb-arm-send-buffer { buffer endpoint bytes -- }
    buffer endpoint endpoint-buffer-half { half }
    buffer endpoint-buffer-pid USB_BUF_CTRL_FULL or bytes or half uh!
    usb-buffer-sync-delay
    half uh@ USB_BUF_CTRL_AVAIL or half uh!
  ;

  \ Give the hardware the next packet of the transfer, if there is one
  : usb-fill-next-send-packet ( endpoint -- filled? )
    0 0 { endpoint index bytes }
    endpoint packets-filled @ to index
    index endpoint packets-total @ < if
      index endpoint usb-send-packet-bytes to bytes
      index endpoint bytes usb-copy-send-packet
      index endpoint usb-send-packet-buffer endpoint bytes usb-arm-send-buffer
      index 1+ endpoint packets-filled !
      true
    else
      false
    then
  ;

  \ Start a transfer with both buffers loaded.
  \
  \ Interrupts are masked across the two fills because this runs on a
  \ task and the completion handler fills too.  The first buffer can be
  \ taken while the second is still being filled here, and the handler
  \ then fills the same index itself: the buffer is armed twice, the
  \ hardware's turn has already moved past it, and with the buffer it is
  \ waiting for never armed, nothing is sent again.  Blocks of one or two
  \ packets are immune, the handler having nothing left to fill, which is
  \ why 64 byte frames echoed sustained while larger blocks wedged.
  \
  \ Masking is only enough while the handler and the caller are on the
  \ same core, as usb_class_ncm.fs documents for ncm-resume-rx.
  : usb-start-double-buffered-packets { endpoint bytes source packets -- }
    disable-int
    true endpoint endpoint-busy? !
    bytes endpoint total-bytes !
    source endpoint source-address !
    0 endpoint packets-filled !
    0 endpoint packets-done !
    packets endpoint packets-total !
    endpoint usb-fill-next-send-packet drop
    endpoint usb-fill-next-send-packet drop
    enable-int
  ;

  \ A transfer ended by a short or zero length packet
  : usb-start-double-buffered-send { endpoint bytes source -- }
    endpoint bytes source bytes endpoint usb-send-packet-count
    usb-start-double-buffered-packets
  ;

  \ A transfer of exactly its length, with nothing to mark its end
  : usb-start-double-buffered-send-exact { endpoint bytes source -- }
    endpoint bytes source bytes endpoint usb-send-packet-count-exact
    usb-start-double-buffered-packets
  ;

  \ Packets have gone.  Replace them, and report whether the transfer is
  \ over.  On the last, the parity the next transfer starts on is carried
  \ forward, so the data toggle runs on unbroken.
  \
  \ However many: USB_BUFFER_STATUS carries one bit for an endpoint and
  \ not one per buffer, and the handler clears the bits it read before it
  \ dispatches anything, so one call here can stand for both buffers
  \ having been taken.  Counting a single completion per call loses the
  \ other, packets-done never reaches packets-total, and the endpoint
  \ stays busy for good - nothing is transmitted again, and a receive
  \ stalls with it, because acknowledgements go out this way.  A 90 byte
  \ block carrying a 60 byte acknowledgement is two packets, so the first
  \ one is enough to do it.
  \
  \ The same coalescing cuts the other way once a transfer is over: the
  \ bit can be set again for a completion a previous call already drained,
  \ so an event can arrive with nothing outstanding.  Without the guard
  \ below, such a call reported the transfer over again and re-applied the
  \ parity rotation, which for a transfer of an odd number of packets
  \ flips the parity: the next transfer then arms the buffer the hardware
  \ is not waiting for, and since the hardware takes the buffers strictly
  \ in turn, nothing is ever sent again.  Blocks of two packets were
  \ immune, an even rotation being a no-op, which is why 64 byte frames
  \ echoed sustained while anything larger wedged within seconds.
  : usb-continue-double-buffered-send { endpoint -- done? }
    endpoint packets-done @ endpoint packets-total @ >= if false exit then
    begin
      endpoint packets-done @ endpoint packets-filled @ < if
        endpoint packets-done @ endpoint usb-send-packet-buffer
        endpoint endpoint-buffer-done?
      else
        false
      then
    while
      endpoint packets-done @ 1+ endpoint packets-done !
      endpoint usb-fill-next-send-packet drop
    repeat
    endpoint packets-done @ endpoint packets-total @ >= if
      endpoint packet-parity @ endpoint packets-total @ + 1 and
      endpoint packet-parity !
      true
    else
      false
    then
  ;

  \ Set buffer available to Host - final step in sending data packet
  : usb-set-buffer-available { buffer-available endpoint -- }
    usb-buffer-sync-delay
    buffer-available endpoint buffer-control @ bis!
  ;

  \ Mark buffer as full and set to available
  : usb-dispatch-buffer { endpoint -- }
    USB_BUF_CTRL_FULL endpoint buffer-control @ bis!
    USB_BUF_CTRL_AVAIL endpoint usb-set-buffer-available
  ;

  \ Receive zero-length-packet (ZLP) from host - control and function endpoints
  : usb-receive-zero-length-packet  { endpoint -- }
    endpoint next-pid @ endpoint buffer-control @ !
    USB_BUF_CTRL_AVAIL endpoint usb-set-buffer-available
  ;

  \ Send zero-length-packet (ZLP) to host - control and function endpoints
  : usb-send-zero-length-packet { endpoint -- }
    endpoint next-pid @ USB_BUF_CTRL_FULL or endpoint buffer-control @ !
    USB_BUF_CTRL_AVAIL endpoint usb-set-buffer-available
  ;

  \ Send stall packet for unsupported requests
  : usb-send-stall-packet { endpoint -- }
    true endpoint endpoint-busy? !
    endpoint next-pid @ endpoint buffer-control @ !
    [ rp2040? ] [if]
      code[ b> >mark b> >mark b> >mark b> >mark b> >mark b> >mark ]code
    [then]
    USB_BUF_CTRL_STALL endpoint buffer-control @ bis!
  ;

  \ Start data packet transmission - set bytes and next-pid then dispatch
  : usb-send-data-packet { endpoint bytes -- }
    true endpoint endpoint-busy? !
    0 endpoint transfer-bytes !
    endpoint next-pid @ bytes or endpoint buffer-control @ !
    endpoint usb-dispatch-buffer
  ;

  \ Start data packet reception - complete when buffer IRQ received
  : usb-receive-data-packet { endpoint bytes -- }
    true endpoint endpoint-busy? !
    0 endpoint transfer-bytes !
    endpoint next-pid @ bytes or endpoint buffer-control @ !
    USB_BUF_CTRL_AVAIL endpoint buffer-control @ bis!
  ;

  \ Acknowledge USB control-out request (zero length packet)
  : usb-ack-control-out-request ( -- )
    EP0-to-Host usb-send-zero-length-packet
  ;

  \ Acknowledge USB control-in request (zero length packet)
  : usb-ack-control-in-request ( -- )
    EP0-to-Pico usb-receive-zero-length-packet
  ;

  \ ------------------------------------------------------------------
  \ Multipacket transfer helpers
  \ ------------------------------------------------------------------

  \ Update endpoint structure transfer bytes for data packets sent/received
  : usb-update-transfer-bytes { endpoint -- }
    endpoint buffer-control @ @ USB_BUF_CTRL_LENGTH_MASK and
    endpoint transfer-bytes !
  ;

  \ Update endpoint byte counts for multipacket transfers
  : usb-update-endpoint-byte-counts { endpoint -- }
    endpoint processed-bytes @ endpoint transfer-bytes @ +
    endpoint processed-bytes !
    endpoint total-bytes @ endpoint processed-bytes @ - endpoint pending-bytes !
  ;

  \ Calculate next source address for multipacket transfers
  : usb-get-continue-source-address { endpoint -- addr }
    endpoint source-address @ endpoint processed-bytes @ +
  ;

  \ Calculate next packet size for multipacket transfers
  : usb-get-next-packet-size-to-host { endpoint -- bytes }
    \ check against negative values
    endpoint pending-bytes @ endpoint max-packet-size @ min 0 max
  ;

  \ Build data packet from supplied source starting address
  : usb-build-data-packet { endpoint bytes source-data -- }
    endpoint max-packet-size @ bytes min { packet-bytes }
    source-data endpoint dpram-address @ packet-bytes move
  ;

  \ Start data transfer to host (single or multi-packet)
  : usb-start-transfer-to-host
    { host-endpoint total-data-bytes source-data-address -- }
    total-data-bytes host-endpoint total-bytes !
    source-data-address host-endpoint source-address !
    \ do not exceed max packet size
    host-endpoint max-packet-size @ total-data-bytes min { packet-bytes }
    host-endpoint packet-bytes source-data-address usb-build-data-packet
    host-endpoint packet-bytes usb-send-data-packet
  ;

  \ ------------------------------------------------------------------
  \ Control transfers and standard requests
  \ ------------------------------------------------------------------

  \ Return USB device address as previously set by host, or 0 if not set
  : usb-get-device-address ( -- address )
    USB_DEVICE_ADDRESS @ $7F and
  ;

  \ Start control transfer to host (single or multi-packet)
  : usb-start-control-transfer-to-host
    { total-data-bytes source-data-address -- }
    0 EP0-to-Host processed-bytes !
    total-data-bytes EP0-to-Host total-bytes !
    total-data-bytes EP0-to-Host pending-bytes !
    usb-get-device-address if
      true EP0-to-Host endpoint-ack? !
      EP0-to-Host total-data-bytes source-data-address
      usb-start-transfer-to-host
    else
      false EP0-to-Host endpoint-ack? !
      EP0-to-Host total-data-bytes source-data-address
      usb-start-transfer-to-host
      usb-ack-control-in-request
    then
  ;

  \ End control transfer to host (single or multi-packet)
  : usb-end-control-transfer-to-host ( -- )
    usb-ack-control-in-request
    false EP0-to-Host endpoint-ack? !
    false EP0-to-Host endpoint-busy? !
  ;

  \ Set USB hardware device address as instructed by host
  : usb-set-device-address ( -- )
    usb-ack-control-out-request
    1000. timer::delay-us
    usb-setup setup-value h@ USB_DEVICE_ADDRESS !
  ;

  \ Stall incoming request we cannot process
  : usb-stall-ep0-request-to-pico ( -- )
    EP0_STALL_TO_PICO EP0_STALL_ARM bis!
    EP0-to-Host usb-send-stall-packet
  ;

  \ Stall outgoing request we cannot process
  : usb-stall-ep0-respond-to-host ( -- )
    EP0_STALL_TO_HOST EP0_STALL_ARM bis!
    EP0-to-Host usb-send-stall-packet
  ;

  \ Send a descriptor to the host, trimming the length sent if the
  \ host asked for less than the full descriptor size.
  : usb-send-descriptor ( desc -- )
    dup c@ usb-setup setup-length h@ min swap usb-start-control-transfer-to-host
  ;

  \ Send device descriptor to host
  : usb-send-device-descriptor ( -- )
    usb-device-descriptor @ usb-send-descriptor
  ;

  \ Send configuration descriptor to host
  : usb-send-config-descriptor ( -- )
    usb-setup setup-length h@ usb-config-descriptor-size @ min
    usb-config-descriptor @ usb-start-control-transfer-to-host
  ;

  \ Send language string descriptor to host
  : usb-send-language-id-string-to-host ( -- )
    language-id-string-data usb-send-descriptor
  ;

  \ Send usb string descriptor to host as unicode characters
  : usb-send-string-descriptor-to-host { string-descriptor -- }
    unicode-buffer 64 0 fill \ clear unicode buffer (64 bytes)
    string-descriptor count 31 min { string-length } drop
    string-length 2 * 2 + { unicode-bytes }
    string-descriptor 1 + { string-start }
    unicode-bytes unicode-buffer 0 + c! \ descriptor length
    USB_DT_STRING unicode-buffer 1 + c! \ descriptor type 3 = string
    string-length 0 do
      string-start i + c@ unicode-buffer 2 + i 2 * + c!
    loop
    unicode-buffer usb-send-descriptor
  ;

  \ Ask the device definition for the string at an index of 1 or more
  : usb-string-xt@ { index -- xt | 0 }
    0 { xt }
    usb-string-lookup @ { lookup }
    lookup if index lookup execute to xt then
    xt
  ;

  \ Send requested string descriptor to host
  : usb-send-string-descriptor ( -- )
    usb-setup setup-descriptor-index c@ { index }
    index 0= if
      usb-send-language-id-string-to-host
    else
      index usb-string-xt@ ?dup if
        execute usb-send-string-descriptor-to-host
      else
        usb-stall-ep0-respond-to-host
      then
    then
  ;

  \ Send requested descriptor type to host
  : usb-send-descriptor-to-host ( -- )
    usb-setup setup-descriptor-type c@ case
      USB_DT_DEVICE of usb-send-device-descriptor endof
      USB_DT_CONFIG of usb-send-config-descriptor endof
      USB_DT_STRING of usb-send-string-descriptor endof
      \ A device qualifier request falls through to the stall below on
      \ purpose: a full-speed-only device must answer it with a request
      \ error (USB 2.0 9.6.2), which is how the host learns there is no
      \ other speed to ask about.  Hosts probing through a high-speed hub
      \ expect that stall from a full-speed device and carry on.
      usb-stall-ep0-respond-to-host
    endcase
  ;

  \ Send current configuration number to host
  : usb-send-config-to-host ( -- )
    1 usb-device-confignum usb-start-control-transfer-to-host
  ;

  \ Trigger deferred device configured/connected hooks if applicable
  : usb-trigger-configured-connected-hooks ( -- )
    usb-device-configured? @ usb-device-connected? @ and if
      usb-class-count @ 0 ?do
        i usb-class-driver@ class-configured-connected-hook @ ?dup if
          0 i usb-class-driver@ class-configured-connected-hook ! execute
        then
      loop
    then
  ;

  \ Set device configuration when instructed to by host
  : usb-set-device-configuration ( -- )
    usb-ack-control-out-request
    init-usb-interface-alts
    configure-usb-classes
    \ device not ready to use until this point reached
    true usb-device-configured? !
    1 usb-device-confignum !
    usb-trigger-configured-connected-hooks
  ;

  \ Host selected an alternate setting for an interface.  A class whose
  \ interfaces have only one setting needs no hook for this: the core
  \ accepts setting 0 and stalls anything else on its behalf.
  : usb-set-interface ( -- )
    usb-setup setup-index h@ { interface }
    usb-setup setup-value h@ { alt-setting }
    alt-setting interface usb-select-interface-alt if
      alt-setting interface usb-interface-alt!
      usb-ack-control-out-request
    else
      usb-stall-ep0-request-to-pico
    then
  ;

  \ Host asked which alternate setting an interface is using
  : usb-get-interface ( -- )
    usb-setup setup-index h@ { interface }
    interface usb-class-for-interface if
      1 interface usb-interface-alt-addr usb-start-control-transfer-to-host
    else
      usb-stall-ep0-respond-to-host
    then
  ;

  \ Route standard setup type request to Host request handler word
  : usb-setup-type-standard-respond-to-host ( -- )
    usb-setup setup-request c@ case
      USB_REQUEST_GET_DESCRIPTOR of usb-send-descriptor-to-host endof
      USB_REQUEST_GET_CONFIGURATION of usb-send-config-to-host endof
      USB_REQUEST_GET_INTERFACE of usb-get-interface endof
      usb-stall-ep0-respond-to-host
    endcase
  ;

  \ Route standard setup type request to Pico request handler word
  : usb-setup-type-standard-request-to-pico ( -- )
    usb-setup setup-request c@ case
      USB_REQUEST_SET_ADDRESS of usb-set-device-address endof
      USB_REQUEST_SET_CONFIGURATION of usb-set-device-configuration endof
      USB_REQUEST_SET_INTERFACE of usb-set-interface endof
      usb-stall-ep0-request-to-pico
    endcase
  ;

  \ USB standard setup type direction routing
  : usb-setup-type-standard ( -- )
    usb-setup setup-direction? c@ if
      usb-setup-type-standard-respond-to-host
    else
      usb-setup-type-standard-request-to-pico
    then
  ;

  \ ------------------------------------------------------------------
  \ Class requests
  \ ------------------------------------------------------------------

  \ Run one class driver's to-host class request hook
  : try-class-request-to-host { driver -- handled? }
    false 0 { handled? hook }
    driver if
      driver class-request-to-host-hook @ to hook
      hook if hook execute to handled? then
    then
    handled?
  ;

  \ Run one class driver's to-Pico class request hook
  : try-class-request-to-pico { driver -- handled? }
    false 0 { handled? hook }
    driver if
      driver class-request-to-pico-hook @ to hook
      hook if hook execute to handled? then
    then
    handled?
  ;

  \ Offer a to-host class request to each class driver until one takes it
  : offer-class-request-to-host ( -- handled? )
    false 0 { handled? driver }
    usb-class-count @ 0 ?do
      handled? not if
        i usb-class-driver@ to driver
        driver try-class-request-to-host to handled?
      then
    loop
    handled?
  ;

  \ Offer a to-Pico class request to each class driver until one takes it
  : offer-class-request-to-pico ( -- handled? )
    false 0 { handled? driver }
    usb-class-count @ 0 ?do
      handled? not if
        i usb-class-driver@ to driver
        driver try-class-request-to-pico to handled?
      then
    loop
    handled?
  ;

  \ The class driver the host addressed, where it named an interface in
  \ wIndex, and zero otherwise
  : usb-addressed-class ( -- driver | 0 )
    usb-setup setup-recipient c@ USB_REQ_TYPE_RECIPIENT_INTERFACE = if
      usb-setup setup-index h@ usb-class-for-interface
    else
      0
    then
  ;

  \ Route a to-host class request to the class owning the interface the
  \ host named, falling back to offering it to every class driver
  : dispatch-class-request-to-host ( -- handled? )
    usb-addressed-class try-class-request-to-host
    dup not if drop offer-class-request-to-host then
  ;

  \ Route a to-Pico class request, as above
  : dispatch-class-request-to-pico ( -- handled? )
    usb-addressed-class try-class-request-to-pico
    dup not if drop offer-class-request-to-pico then
  ;

  \ USB class setup type direction routing.  An unhandled class request is
  \ ignored rather than stalled, which is the long-standing behaviour here.
  : usb-setup-type-class ( -- )
    usb-setup setup-direction? c@ if
      dispatch-class-request-to-host not if usb-stall-ep0-respond-to-host then
    else
      dispatch-class-request-to-pico not if usb-stall-ep0-request-to-pico then
    then
  ;

  \ ------------------------------------------------------------------
  \ Setup packet handling
  \ ------------------------------------------------------------------

  \ Prepare setup packet once here for use by subsequent handlers
  : usb-prepare-setup-packet ( -- )
    USB_SETUP_PACKET 0 + c@ $80 and usb-setup setup-direction? c!
    USB_SETUP_PACKET 0 + c@ $1f and usb-setup setup-recipient c!
    USB_SETUP_PACKET 0 + c@ $60 and usb-setup setup-request-type c!
    USB_SETUP_PACKET 1 + c@ usb-setup setup-request c!
    USB_SETUP_PACKET 2 + c@ usb-setup setup-descriptor-index c!
    USB_SETUP_PACKET 3 + c@ usb-setup setup-descriptor-type c!
    USB_SETUP_PACKET 2 + h@ usb-setup setup-value h!
    USB_SETUP_PACKET 4 + h@ usb-setup setup-index h!
    USB_SETUP_PACKET 6 + h@ usb-setup setup-length h!
  ;

  \ USB setup packet buffer preparation
  : usb-prepare-setup-direction ( -- )
    usb-setup setup-direction? c@ if
      USB_BUF_CTRL_AVAIL  EP0-to-Host buffer-control @ bis!
      USB_BUF_CTRL_AVAIL  EP0-to-Pico buffer-control @ bic!
    else
      USB_BUF_CTRL_AVAIL  EP0-to-Host buffer-control @ bic!
      USB_BUF_CTRL_AVAIL  EP0-to-Pico buffer-control @ bis!
    then
  ;

  \ USB setup packet handler, including setup request-type routing
  : usb-handle-setup-packet ( -- )
    USB_SIE_STATUS_SETUP_REC USB_SIE_STATUS !
    usb-prepare-setup-packet
    usb-prepare-setup-direction
    USB_BUF_CTRL_DATA1_PID EP0-to-Host next-pid !
    USB_BUF_CTRL_DATA1_PID EP0-to-Pico next-pid !

    usb-setup setup-request-type c@  case
      USB_REQUEST_TYPE_STANDARD of usb-setup-type-standard endof
      USB_REQUEST_TYPE_CLASS of usb-setup-type-class endof
      usb-stall-ep0-respond-to-host
    endcase
  ;

  \ USB bus reset handler
  : usb-handle-bus-reset ( -- )
    USB_SIE_STATUS_BUS_RESET USB_SIE_STATUS !
    0 USB_DEVICE_ADDRESS !
    false usb-device-configured? !
    0 usb-device-confignum !
    false usb-readied? !
    init-usb-interface-alts
    reset-usb-classes
  ;

  \ ------------------------------------------------------------------
  \ Endpoint 0 buffer completion
  \ ------------------------------------------------------------------

  \ EP0 to Host buffer completion handler - including Multipacket transfers
  : ep0-handler-to-host ( -- )
    USB_BUFFER_STATUS_EP0_TO_HOST USB_BUFFER_STATUS !  \ Write 1 to clear
    EP0-to-Host usb-update-transfer-bytes
    EP0-to-Host usb-toggle-data-pid
    EP0-to-Host usb-update-endpoint-byte-counts
    EP0-to-Host usb-get-next-packet-size-to-host { next-packet-size }
    next-packet-size if
      EP0-to-Host usb-get-continue-source-address { continue-source-address }
      EP0-to-Host next-packet-size continue-source-address usb-build-data-packet
      EP0-to-Host next-packet-size usb-send-data-packet
    else
      EP0-to-Host endpoint-ack? @ if usb-end-control-transfer-to-host then
    then
  ;

  \ EP0 to Pico buffer completion handler - including callback handler.
  \ A class driver sets EP0-to-Pico callback-handler to an xt to receive the
  \ data stage of a control-out transfer.
  : ep0-handler-to-pico ( -- )
    USB_BUFFER_STATUS_EP0_TO_PICO USB_BUFFER_STATUS !
    EP0-to-Pico usb-update-transfer-bytes
    EP0-to-Pico usb-toggle-data-pid
    EP0-to-Pico callback-handler @ ?execute
  ;

  \ ------------------------------------------------------------------
  \ Interrupt handling
  \ ------------------------------------------------------------------

  \ USB Start-of-Frame handler - used by zeptoforth console
  : usb-handle-start-of-frame ( -- )
    \ this could probably be designed out eventually but
    \ is useful as a kind of USB console watchdog for now
    \ Read SOF register to clear IRQ
    USB_SOF_READ @ { frame-number }
    usb-device-configured? @ if sof-callback-handler @ ?execute then
  ;

  \ USB buffer completion handler distribution - Control EP0 to/from Host
  : usb-buffer-status-control-endpoints ( -- )
    USB_BUFFER_STATUS @ USB_BUFFER_STATUS_EP0_TO_HOST and if
      ep0-handler-to-host
    then
    USB_BUFFER_STATUS @ USB_BUFFER_STATUS_EP0_TO_PICO and if
      ep0-handler-to-pico
    then
  ;

  \ Dispatch one endpoint's to-host buffer completion to its class handler
  : dispatch-ep-to-host ( ep-number -- )
    cells ep-to-host-handlers + @ ?execute
  ;

  \ Dispatch one endpoint's to-Pico buffer completion to its class handler
  : dispatch-ep-to-pico ( ep-number -- )
    cells ep-to-pico-handlers + @ ?execute
  ;

  \ Class endpoint priorities
  create usb-buffer-status-priorities
  3 c, 1 c, 4 c, 2 c, 5 c,
  here constant usb-buffer-status-priorities-end

  \ USB buffer completion handler distribution for the class endpoints.
  \ In USB_BUFFER_STATUS, bit 2n is endpoint n to host and bit 2n+1 is
  \ endpoint n to Pico, so endpoint 1 upwards starts two bits in.
  : usb-buffer-status-function-endpoints ( -- )
    \ clear all buffer status IRQ in advance for any read-blocking Linux
    \ clients (e.g. Minicom)
    usb-buffer-status-priorities-end usb-buffer-status-priorities do
      USB_BUFFER_STATUS @ dup 0= if drop unloop exit then
      i c@ dup { ep-number }
      1 lshift rshift 3 and { pending' }
      pending' 1 and if ep-number dispatch-ep-to-host then
      pending' 2 and if ep-number dispatch-ep-to-pico then
      pending' ep-number 1 lshift lshift USB_BUFFER_STATUS !
    loop
  ;

  \ USB buffer completion handler routing
  : usb-handle-buffer-status ( -- )
    \ EP0-to-Host and/or EP0-to-Pico
    USB_BUFFER_STATUS @
    dup USB_BUFFER_STATUS_EP0 and if usb-buffer-status-control-endpoints then
    [ USB_BUFFER_STATUS_EP0 not ] literal and if
      usb-buffer-status-function-endpoints
    then
  ;

  \ Device connected to active USB host (SIE = Serial Interface Engine)
  : usb-handle-device-connect ( -- )
    USB_SIE_STATUS @ USB_SIE_STATUS_DEVICE_CONNECTED and if
      true usb-device-connected? !
    else
      false usb-device-connected? !
    then
    \ write to clear
    USB_SIE_STATUS_DEVICE_CONNECTED USB_SIE_STATUS bis!
    usb-trigger-configured-connected-hooks
  ;

  \ General USB hardware interrupt handler
  : usb-irq-handler ( -- )
    USB_INTS @ { ints }
    ints USB_INTS_START_OF_FRAME and if usb-handle-start-of-frame then
    ints USB_INTS_BUFFER_STATUS and if usb-handle-buffer-status then
    ints USB_INTS_SETUP_REQ and if usb-handle-setup-packet then
    ints USB_INTS_BUS_RESET and if usb-handle-bus-reset then
    ints USB_INTS_DEV_CONNECT and if usb-handle-device-connect then
  ;

  \ ------------------------------------------------------------------
  \ Attach, detach and initialisation
  \ ------------------------------------------------------------------

  \ Prepare registers and simulate physical insertion of device to host
  : usb-insert-device ( -- )
    USB_INTS_BUS_RESET              USB_INTE bis!
    USB_INTS_SETUP_REQ              USB_INTE bis!
    USB_INTS_DEV_CONNECT            USB_INTE bis!
    USB_INTS_BUFFER_STATUS          USB_INTE bis!
    USB_SIE_CTRL_EP0_INT_1BUF       USB_SIE_CONTROL bis!
    USB_SIE_CTRL_PULLUP_EN          USB_SIE_CONTROL bis!
  ;

  \ Clear registers and simulate physical removal of device from host
  : usb-remove-device ( -- )
    0 USB_INTE !
    0 USB_INTS !
    0 USB_SIE_CONTROL !
    0 USB_MAIN_CONTROL !
  ;

  \ How long to stay detached before anything else happens, such as the
  \ reset usb-detach-reboot goes on to.  The host needs only milliseconds
  \ to process a disconnect, but a hub that is slow to notice is the
  \ reason this exists, so the wait is generous rather than minimal.  Set
  \ in init-usb-core and changeable from the console.
  variable usb-detach-settle-ms

  \ Take the device off the bus tidily.  Every class driver's detach hook
  \ runs first, from the top of the stack down, so at each step the other
  \ end has already been told what is coming: the NCM class tells the
  \ host the link is down and gives it the chance to take the data
  \ interface down itself, the CDC class drops the modem signals.  Then
  \ the device is removed and left detached long enough for the host to
  \ see it go.  The reboot hook runs the same class hooks, so a plain
  \ reboot is already orderly; this word is the sequence on its own, for
  \ a UART console build where the board should stay up to be watched.
  : usb-orderly-detach ( -- )
    detach-usb-classes
    false usb-device-connected? !
    false usb-device-configured? !
    false usb-readied? !
    usb-remove-device
    usb-detach-settle-ms @ 1000 * 0 timer::delay-us
  ;

  \ Orderly detach, then reset.  The reboot hook's own pass over the
  \ class detach hooks finds everything already down and does nothing.
  : usb-detach-reboot ( -- )
    usb-orderly-detach
    reboot
  ;

  \ Reset USB hardware and wait until complete
  : reset-usb-hardware ( -- )
    RESETS_USBCTRL RESETS_RESET_Set !
    RESETS_USBCTRL RESETS_RESET_Clr !
    begin RESETS_RESET_DONE @ not RESETS_USBCTRL and while repeat
  ;

  \ Simulate a counted string for USB serial number enumeration
  : generate-usb-serial ( -- )
    base @ { orig-base }
    [: $10 base !
      $10 usb-string-3 c! \ simulate 16-byte counted string
      unique-id <# $10 0 do # loop #> \ 16 hexadecimal characters
      usb-string-3 1 + swap move
    ;] try
    orig-base base !
    ?raise
  ;

  \ Install the reboot hook, so the host is told the device is going away
  : init-usb-reboot-hook ( -- )
    reboot-hook @ saved-reboot-hook !
    [:
      saved-reboot-hook @ ?execute
      detach-usb-classes
      false usb-device-connected? !
      false usb-device-configured? !
      false usb-readied? !
      20000. timer::delay-us
      usb-remove-device
      20000. timer::delay-us
    ;] reboot-hook !
  ;

  \ The USB interrupt's priority.  Below SysTick, which is at $00: the
  \ handler drains every completed transfer before it returns and can run
  \ for longer than the 100 microsecond tick, and an interrupt at SysTick's
  \ own priority holds the tick off until it finishes.  Above PendSV, at
  \ $FF, so that task code and the context switch do not delay packet
  \ handling.  $80 is a level both chips implement: the RP2350 keeps the
  \ top four bits of the byte and the RP2040 the top two.
  $80 constant usb-irq-priority

  \ Bring up the USB hardware and enable its interrupt
  : start-usb-hardware ( -- )
    ['] usb-irq-handler usbctrl-vector vector!
    USB_USB_MUXING_TO_PHY                 USB_USB_MUXING bis!
    USB_USB_MUXING_SOFTCON                USB_USB_MUXING bis!
    USB_USB_PWR_VBUS_DETECT               USB_USB_POWER bis!
    USB_USB_PWR_VBUS_DETECT_OVERRIDE_EN   USB_USB_POWER bis!
    \ Clear bit to remove isolation
    [ rp2350? ] [if] USB_MAIN_CTRL_PHY_ISOLATE USB_MAIN_CONTROL bic! [then]
    USB_MAIN_CTRL_CONTROLLER_EN           USB_MAIN_CONTROL bis!
    usb-irq-priority usbctrl-irq NVIC_IPR_IP!
    usbctrl-irq NVIC_ISER_SETENA!
  ;

  \ Initialize the USB core and every registered class driver.  Class
  \ drivers and descriptors must already be registered.
  : init-usb-core ( -- )
    reset-usb-hardware
    generate-usb-serial
    usb-init-setup-packet
    0 sof-callback-handler !
    USB_DPRAM_Base dpram-size 0 fill
    init-usb-default-endpoints
    false usb-device-connected? !
    false usb-device-configured? !
    false usb-readied? !
    333 usb-detach-settle-ms !
    init-usb-classes
    start-usb-hardware
    init-usb-reboot-hook
  ;

end-module
