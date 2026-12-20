# USB Device Words

This page describes the class-based USB stack, built on the RP2350 and
on the `rp2040_big` platforms by two setup files:

| Setup file | Console | Classes enabled as built |
| --- | --- | --- |
| `setup_full_usb_device.fs` | UART | none |
| `setup_full_usb_console.fs` | USB CDC | CDC |

`setup_full_usb.fs` and `setup_full_msc_only.fs` build the earlier stack
in `usb_core_and_cdc.fs`, to which this page does not apply.

The class-based stack defines too many words for the flash dictionary
index of the `rp2040` and `rp2040_1core` platforms, so there are no
setup files for those. On the RP2040 it has had a functional test only,
on `rp2040_big`.

The stack is a composite device assembled from class drivers: CDC (a
serial port, and the console where the build puts it there), MSC (a mass
storage drive backed by a block device) and NCM (a network interface).
Every class is compiled into both builds. Which of them a boot offers is
decided at every boot, each class on its own, so the class mix is changed
from the console without rebuilding.

## Building

Both are loaded like `setup_full_usb.fs`. `<platform>` is one of the
`rp2350` platforms or one of the `rp2040` platforms with `big` in its
name. Onto a board running the kernel, with the console on the UART:

```
utils/codeload3.sh -B 115200 -p <tty device> serial src/<platform>/forth/setup_full_usb_device.fs
```

or, for a complete image:

```
utils/make_uf2_image.sh <version> <platform> <tty device> full_usb_device
```

and likewise `setup_full_usb_console.fs` and `full_usb_console`. The
release image scripts do not build either.

After a reboot, `setup_full_usb_device.fs` leaves the console on the
UART and the board off the USB bus until a class is selected.
`setup_full_usb_console.fs` moves the console to the USB serial port, as
`setup_full_usb.fs` does.

## What each class needs

Selecting a class makes it enumerate. Two of the three need something
more before they are of use:

| Class | Host sees | Also needed |
| --- | --- | --- |
| CDC | a serial port | nothing |
| Mass storage | a drive with no medium | a block device |
| NCM | a network interface | a network stack on the board |

Mass storage presents the block device given to `usb::set-usb-blocks`.
Until one is given the host is told there is no medium, and a desktop
shows no drive. *Exposing Filesystems with USB Mass Storage Device Class*
in the README has the lines to compile for each kind of block device;
they apply to these builds as to `full_usb`.

NCM carries Ethernet frames and nothing else; see USB NCM Words for the
frame interface a network stack attaches to.

Two loaders in `extra/rp_common` supply both:

| Loader | Gives |
| --- | --- |
| `usb_ncm_net_ipv4_all.fs` | zeptoIPv4 on the NCM link |
| `usb_ncm_files_ipv4_all.fs` | that, the HTTP file server, and the flash block store as the mass storage drive |

Load one over the console and reboot; `BUILDING_AND_USING_ZEPTOIP.md`
has the steps. `usb_ncm_files_ipv4_all.fs` sets the mass storage block
device itself, so do not also compile an `init-usb-blocks` from the
README with it.

## Selecting classes at boot

`usb-cdc!`, `usb-msc!` and `usb-ncm!` take a flag and select or deselect
a class from the next boot on. To turn NCM on:

```
true usb-device::usb-ncm!
usb-core::usb-detach-reboot
```

`false` turns a class off again. The selection can be changed any number
of times.

Each word compiles a constant to flash, `use-usb-cdc?`, `use-usb-msc?` or
`use-usb-ncm?`, and commits it. At boot the flash dictionary is searched
for those names: one that is found decides its class, and one that is not
takes the build's default. The search is a linear walk of the flash
dictionary, so the most recently compiled definition wins. Defining the
constant by hand does the same, provided `commit-flash` follows it: flash
writes are buffered, and a reboot before the flush loses the definition.

A build whose console is on USB keeps CDC whatever the flags say, since
losing it would take the console too. With no class selected the device
is not attached to the bus and the host sees nothing.

Enabling CDC on the UART build gives the host a serial port but leaves
the console on the UART. `usb::usb-console` moves the console to that
port until the next boot, and raises `x-usb-cdc-not-enabled` if CDC is
off.

Interface numbers are assigned at boot, in order, to the classes that
are present, and the configuration descriptor is written at boot to
match, so leaving a class out renumbers those after it rather than
leaving a gap.

## Detaching tidily

`reboot` already detaches tidily: every class driver's detach hook runs
before the device is removed. The words below expose the same sequence
for use without a reset, or with a settle wait before one, which gives a
hub time to see the device go and the host a clean re-enumeration. The
NCM class's detach hook tells the host the link is down and gives it the
chance to take the data interface down itself before the data endpoints
stop; its waits are bounded, so a host that does not cooperate cannot
hang the caller.

### `usb-device`

These words are in `usb-device`.

##### `usb-classes`
( -- )

Print which classes this boot selected, e.g.
`cdc: yes   msc: yes   ncm: no`. This is what `init-usb` read at boot,
so it can differ from the flag constants where a USB console kept CDC or
a flag was changed since the boot.

##### `usb-cdc!`
( flag -- )

##### `usb-msc!`
( flag -- )

##### `usb-ncm!`
( flag -- )

Select (true) or deselect (false) the class from the next boot on. Takes
effect at the next boot; `usb-core::usb-detach-reboot` leaves the bus
tidily first.

##### `usb-any-class?`
( -- flag )

Whether this boot selected any class. Where it did not, the device is
not attached to the bus.

### `usb-core`

These words are in `usb-core`.

##### `usb-orderly-detach`
( -- )

Take the device off the bus tidily: run every class driver's detach
hook, remove the device, and wait out `usb-detach-settle-ms`. For use
from a UART console, where the board should stay up to be watched.

##### `usb-detach-reboot`
( -- )

`usb-orderly-detach`, then `reboot`. The way to apply a class selection
change.

##### `usb-irq-priority`
( -- priority )

The priority the USB interrupt is given when the hardware is started,
`$80`. Lower values are higher priorities. SysTick and the other
peripheral drivers are at `$00` and PendSV, the context switch, is at
`$FF`, so the USB handler can be interrupted by the system tick and
itself interrupts task code. The handler drains every completed
transfer before returning and can outlast the 100 microsecond tick; at
SysTick's own priority it would hold the tick off for that long.

To try another level without rebuilding, set it from the console on
core 0; it lasts until reboot:

```
$40 usb-constants::usbctrl-irq interrupt::NVIC_IPR_IP!
usb-constants::usbctrl-irq interrupt::NVIC_IPR_IP@ .
```

`$40`, `$80` and `$C0` are levels both the RP2040 and the RP2350
implement.

##### `usb-detach-settle-ms`
( -- addr )

How long to stay detached before anything else happens, in
milliseconds; 333 at boot. The host needs only milliseconds to see a
disconnect; the generosity is for hubs that are slow to notice.

### `usb-class-msc`

These words are in `usb-class-msc`.

##### `msc-write-protect!`
( protected? -- )

Write protect the medium, or release it. Enforced on the device — a
write while protected is refused with write-protected sense — and
reported in the mode sense data, so a well behaved host mounts the drive
read-only. Raises a unit attention, so the host revalidates and sees the
change; expect its mount to go stale until remounted, as with a real
card's write tab. It takes effect at the next command, so a write
already in its data phase completes. When to protect is the
application's affair: anything reading the medium from the board's side,
a file server included, is only coherent while the host cannot write
under it, so protect while serving and release to let the host edit —
and rebuild any filesystem view afterwards, since the host will have
changed the medium.

##### `msc-eject`
( -- ejected? )

Eject from the board's side: write the block cache back, then show the
host no medium until `msc-insert`. The class task does it between
commands, so a transfer in progress finishes first; this waits for that,
up to `msc-eject-timeout` ticks, and returns whether the medium is gone.
Unmount the filesystem on the host first. The block device itself is
untouched, so a filesystem the board has mounted over it stays usable.

##### `msc-insert`
( -- )

Insert again the medium an eject withdrew, whether the board or the host
ejected it. The host's next command other than INQUIRY and REQUEST SENSE
fails once with a unit attention (medium may have changed), so the host
reads the capacity and the write protection again and a desktop offers
the drive as newly inserted.

##### `msc-medium-present?`
( -- present? )

Whether the host is being shown a medium.

##### `msc-task-priority`
( -- priority )

Priority of the class task, 1. A build constant: the task is above the
default priority of 0 so that a completion is acted on ahead of the
console and network tasks. It blocks between completions; a write-back
to flash holds the other tasks on its core off while it lasts.

##### `msc-read-timing.`
( -- )

Display where the time of the READs since its last use went, a block at
a time and in microseconds: fetching the block from the block device,
sending it, and the wait before the class task acted on its completion,
with the longest such wait; then the interrupts taken per 100 blocks and
the time of each interrupt of the latest block. Fetch and send overlap,
so they do not add up to the time a block takes. A fetch far above a
millisecond points at the block device, not at USB.

##### `msc-faults`
( -- addr )

Commands that failed with an exception from the block device; the
command in hand is answered with medium-error sense rather than the
exception killing the transport. `msc-last-fault` holds the last
exception, and `msc-last-fault @ ?execute` replays it so it prints its
own message.

##### `msc-syncs`
( -- addr )

SYNCHRONIZE CACHE commands received, each of which flushed the block
cache. Measured on the bench: Ubuntu's eject sends none, which is why
the flush also rides START STOP UNIT and the class detach hook.

##### `msc-stops`
( -- addr )

START STOP UNIT commands received — a host's eject, typically. Each
flushes the block cache before its status returns, so an eject means the
data is in flash whatever the host did or did not send first; the class
detach hook flushes too, so an orderly detach or reboot cannot race the
write-back.

A host's eject (LoEj set, Start clear) also withdraws the medium: the
host sees an empty drive until `msc-insert`, a load from the host (LoEj
and Start), or the next enumeration. It is refused with "medium removal
prevented" while the host has removal prevented.

### `usb-class-ncm`

These words are in `usb-class-ncm`.

##### `ncm-detach-notify-ms`
( -- addr )

How long to wait for the notification endpoint to come free, in
milliseconds, before and after telling the host the link is down; 100
at boot.

##### `ncm-detach-link-ms`
( -- addr )

How long to give the host to take the data interface down itself once
told the link is down, in milliseconds; 500 at boot.
