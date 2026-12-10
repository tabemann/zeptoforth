# USB NCM Words

The NCM class driver gives the RP2040 and RP2350 a network interface
over USB: the device appears to the host as a CDC-NCM Ethernet adapter,
which Linux, macOS and Windows 10 or later drive with their own in-box
drivers. The class driver carries whole Ethernet frames in both
directions and knows nothing of IP; a network stack attaches to it
through the frame interface below (zeptoIP attaches through
`extra/rp_common/usb_ncm/usb_ncm_frame.fs`), and frame-level tools can
use it directly with no network stack at all.

Frames are carried packed into NCM transfer blocks (NTBs), several to a
block when several are waiting, and the driver runs on a task of its
own: received frames are handed to the frame handler on that task, and
transmission is likewise driven from it, so the endpoints have a single
owner. Whether the class is offered at all is decided at boot; see
`usb_device`, which also documents the orderly detach and its NCM
timing variables.

These words are in `usb-class-ncm`.

### `usb-class-ncm`

## Receiving

##### `ncm-frame-handler!`
( xt -- )

Install the handler called with each received Ethernet frame, as
( addr bytes -- ). It runs on the class driver's task; the frame is
read-only and valid only for the duration of the call. The handler may
block — decoding and handing frames onward can take time — and while it
does, further receive traffic is held off by NAK, which is the natural
back pressure. With no handler installed (the state at boot), received
frames are counted and dropped.

## Transmitting

##### `ncm-send-frame`
( addr bytes -- sent? )

Send one Ethernet frame to the host in a block of its own, reporting
whether it was taken. For callers with a single frame to send, such as
a frame handler answering what it just received; a network stack with a
queue registers a transmit handler instead, which packs as many waiting
frames as fit into each block.

##### `ncm-tx-ready?`
( -- ready? )

Whether the transmit path can take a block now. One block is in flight
at a time; readiness returns from the USB interrupt when the block
completes.

##### `ncm-tx-handler!`
( xt -- )

Install the handler called, as ( -- ), on the class driver's task when
the transmitter wants work: after a block completes, and when kicked.
The handler offers waiting frames with the block-building words below.

##### `ncm-kick-tx`
( -- )

Ask for the transmit handler to be run, because a frame may now be
waiting for it. Callers outside the driver use this rather than sending
themselves, so every frame is handed over from the driver's own task.

##### `ncm-begin-tx-ntb`
( -- )

Start building a transfer block.

##### `ncm-add-tx-datagram`
( addr bytes -- consumed? )

Add a frame to the block being built, reporting whether it was taken
off the caller's hands. False means only that it does not fit in this
block and should be offered to the next one. A frame that is empty or
longer than `ncm-max-segment-size` is counted, discarded, and reported
taken, because leaving it queued would block the frames behind it.

##### `ncm-send-tx-ntb`
( -- sent? )

Send the block being built. A block that is a whole number of USB
packets long is followed by a zero-length packet, which is how the host
knows where it ends.

## Link and status

##### `ncm-link-up?`
( -- up? )

Whether the host has selected the data interface and been told the link
is up. Frames move only while this holds.

##### `ncm-status`
( -- )

Print the driver's state and counters: interface numbers, link state,
block and frame counts in each direction, errors, and whether transmit
is ready and double buffered.

##### `ncm-mac-addr`
( -- addr )

The six-byte MAC address advertised to the host, derived from the
board's unique identifier; this is the address the host's interface
takes. The device sends frames from an address differing in the last
octet, so the two ends of the link are distinct.

##### `ncm-max-segment-size`
( -- bytes )

The largest Ethernet frame carried, 1514 bytes.

## Tuning

##### `ncm-tx-double-buffered?`
( -- addr )

Whether the next link up runs the transmit endpoint double buffered,
true at boot. Read when the host selects the data interface, so a
change takes effect at the next unplug and replug, never mid flight.
Setting it false falls back to one packet per interrupt, the path that
shipped first, kept as a recovery lever.

## Instrumentation

##### `ncm-stage-on?`
( -- addr )

Whether the per-stage timing instrumentation accumulates, true at
boot. It prices the stages of the frame path in systick ticks for
performance work.

##### `ncm-stage-report.`
( -- )

Print the accumulated stage timings.

##### `ncm-stage-clear`
( -- )

Clear them.

## Tools

`extra/rp_common/usb_ncm/usb_ncm_frame.fs` attaches zeptoIP to the
frame interface. `extra/rp_common/diagnostics/usb_ncm_frame_echo.fs` echoes
frames of the IEEE local experimental ethertype $88B5 below any IP
stack, for frame-path timing with the matching host tool, and is also a
compact example of the frame interface in use. The other diagnostic
tools are described in `extra/rp_common/diagnostics/README.md`.
