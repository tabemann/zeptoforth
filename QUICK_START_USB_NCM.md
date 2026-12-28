# Quick start: zeptoforth with USB CDC-NCM on an RP2350

From a clone of the repository to a board serving web pages over its own
USB port, on a Linux host. Commands are for Ubuntu and for a board with
16 MiB of flash (`rp2350_16mib`); substitute `rp2350` for a 4 MiB board.
The steps have been run in this order on an RP2350 against Ubuntu.

The NCM class makes the board's USB port an Ethernet link to the host, with
no extra hardware. The mass storage class presents the board's flash to the
host as a drive, which is how files reach the board in part 2.

## Part 1: build, flash, network

### 1. Tools

```
sudo apt update
sudo apt install git make binutils-arm-none-eabi python3 python3-venv
```

The kernel is assembled and linked with `arm-none-eabi-as` and
`arm-none-eabi-ld`; no C compiler is used. `python3-venv` is for the
loader in `utils/`.

### 2. Source

With the GitHub command line tool (`sudo apt install gh`, then `gh auth
login` once):

```
gh repo clone <owner>/<repository>
cd <repository>
```

or with git alone:

```
git clone https://github.com/<owner>/<repository>.git
cd <repository>
```

If the work is on a branch other than the default, `git checkout <branch>`.

### 3. Kernel

```
make rp2350_16mib
```

This produces `obj/zeptoforth.rp2350_16mib.uf2`. Hold BOOTSEL while
connecting the board, then copy the file to the drive that appears:

```
cp obj/zeptoforth.rp2350_16mib.uf2 /media/$USER/RP2350/
```

The board restarts into a bare kernel. Its console is UART0 at 115200
baud: a USB-to-serial adapter with RXD to GPIO0 and TXD to GPIO1.

### 4. Forth layer

The kernel has no USB. A setup file compiles the rest onto the board
through the console, from the root of the repository. Choose one:

| Setup file | Console afterwards | USB classes |
| --- | --- | --- |
| `setup_full_ncm_only.fs` | UART, as before | NCM; others can be added at boot |
| `setup_full_usb_all.fs` | USB serial (`/dev/ttyACM0`) | serial console, mass storage and NCM |

```
./utils/codeload3.sh -B 115200 -p /dev/ttyUSB0 serial src/rp2350_16mib/forth/setup_full_ncm_only.fs
```

The first run creates a Python environment for the loader. When the file
has loaded, type `reboot` at the console; with `setup_full_usb_all.fs`
the console is on `/dev/ttyACM0` from then on. The UART console is the
better choice while testing: it stays up whatever the USB side is doing.

### 5. Classes

`usb-device::usb-classes` at the console prints what this boot selected:

```
cdc: no   msc: no   ncm: yes
```

A class the build left out is added without rebuilding by compiling a
flag to flash and rebooting. Mass storage is needed for part 2:

```
compile-to-flash
true constant use-usb-msc?
commit-flash
compile-to-ram
reboot
```

`use-usb-cdc?` and `use-usb-ncm?` work the same way, and `false` turns a
class off. `commit-flash` matters: without it the definition is still
buffered at the reboot and is lost. Compile the flag before loading the
network layer, since `erase-net` removes everything compiled after it.

### 6. Network layer

For the network alone:

```
./utils/codeload3.sh -B 115200 -p /dev/ttyUSB0 serial extra/rp_common/usb_ncm_net_ipv4_all.fs
```

For the network with the HTTP file server, which part 2 uses, load this
instead:

```
./utils/codeload3.sh -B 115200 -p /dev/ttyUSB0 serial extra/rp_common/usb_ncm_files_ipv4_all.fs
```

Then `reboot` at the console. `erase-net` removes whichever was loaded,
to load the other.

### 7. Host side of the link

A USB device does not serve DHCP; the host does. On Ubuntu,
NetworkManager's shared mode provides a DHCP server on the link. Find the
interface the board created, named `enx` followed by its MAC address:

```
ip -o link show | grep enx
```

and share it, substituting that name:

```
sudo nmcli connection add type ethernet ifname enx<address> con-name usb-ncm ipv4.method shared
sudo nmcli connection up usb-ncm
```

The host is then `10.42.0.1` and hands out addresses in `10.42.0.0/24`.

### 8. Address

At the board's console:

```
usb-ncm-net::init-dhcp-ipv4
```

```
Discovering IPv4 address...
IPv4 address: 10.42.0.124
IPv4 netmask: 255.255.255.0
Gateway IPv4 address: 10.42.0.1
DNS server IPv4 address: 10.42.0.1
```

`ping 10.42.0.124` from the host should answer. For a static address
instead, see *Bringing up the USB NCM link and zeptoIP* in
`BUILDING_AND_USING_ZEPTOIP.md`.

## Part 2: serve files from the board's flash

This needs the mass storage class (step 5) and the file server loader
(step 6). The example content is `html/` in this repository, the built
documentation.

### 9. Format, on the board

```
usb-ncm-files::format-site-medium
reboot
```

This writes a partition table and a FAT32 filesystem filling the block
store, about 14 MiB on a 16 MiB board. Format before starting the file
server: it is refused once the server has opened the filesystem. Format
from the board and not from the host, whose tools choose FAT16 or FAT12
for a volume this small, which the board does not read.

### 10. Copy, from the host

Find the drive and mount it if the desktop has not:

```
lsblk -o NAME,SIZE,FSTYPE,MOUNTPOINT
udisksctl mount -b /dev/sdX1
```

Copy the tree, leaving out two directories a browser does not need
(6.4 MiB of the 9.8 MiB):

```
rsync -r --exclude .doctrees --exclude _sources html/ /media/$USER/<mount name>/
sync
```

### 11. Eject, and wait

```
udisksctl unmount -b /dev/sdX1
eject /dev/sdX
```

Leave the board alone for ten seconds. The eject is what makes the board
write its block cache to flash; a reset that races it can lose part of
the copy. `usb-class-msc::msc-stops @ .` counts the ejects received.

The board then reports no medium, so the drive stays empty on the host
until `usb-class-msc::msc-insert`, or until the board is reset or plugged
in again.

### 12. Protect and serve

```
true usb-class-msc::msc-write-protect!
usb-ncm-net::init-dhcp-ipv4
usb-ncm-files::start-file-server
```

`http://10.42.0.124/` then shows the front page. A directory is answered
with its `index.html` where it has one and a listing where it does not.

Write protect makes the drive read-only at the board, so the host cannot
change files under the server. It is off again after every reboot.

### Updating the files

```
false usb-class-msc::msc-write-protect!
usb-class-msc::msc-insert
```

The drive reappears on the host. Copy and eject as in steps 10 and 11,
wait, then `reboot` so the file server reads the new contents, and repeat
step 12. A browser keeps served
files for ten minutes (`net-http-files::file-cache-seconds`), so force a
reload to see a change sooner.

## Part 3: set the clock from NTP

The board needs a DNS server and a route to an NTP server. A host sharing
its connection, as in step 7, provides both when it is itself online.

### 13. Load the client

With the address obtained (step 8), from the host:

```
./utils/codeload3.sh -B 115200 -p /dev/ttyUSB0 serial extra/rp2350/net/net_ntp_ipv4.fs
./utils/codeload3.sh -B 115200 -p /dev/ttyUSB0 serial extra/rp_common/net_tools/usb_ncm_ntp_ipv4.fs
```

Use `extra/rp2040/net/net_ntp_ipv4.fs` on an RP2040. Loaded like this both
are in RAM and last until the next reboot.

### 14. Start it and read the time

```
usb-ncm-ntp::start-client
usb-ncm-ntp::time.
```

`start-client` uses `pool.ntp.org`; `s" <name>" usb-ncm-ntp::start-client-with`
names another server. The client takes a host name, not an address. The
first reply takes a few seconds, until when `time.` prints `no time
received yet`. `usb-ncm-ntp::watch-time` prints the time once a second
until a key is pressed. The time is UTC, and it sets the clock the `rtc`
module reads.

The client holds one UDP endpoint. With the file server running that is
the last of `net-config::max-endpoints`.

## If something goes wrong

| Symptom | Cause |
| --- | --- |
| `time.` stays at `no time received yet` | Check `usb-ncm-net::print-ipv4-config` shows the host as the DNS server, and that the host itself can reach the server named. |
| `unable to parse: usb-ncm-net::init-dhcp-ipv4` | The network layer is not loaded, or was loaded to RAM and lost at a reboot. Load one of the loaders in step 6. |
| No `enx` interface on the host | NCM is not among the classes this boot selected; check `usb-device::usb-classes`. |
| `Discovering IPv4 address...` and nothing more | No DHCP server on the link; see step 7. |
| `FAT32 version not supported` | The volume was formatted by the host as FAT16 or FAT12; format from the board, step 9. |
| `unmount` reports the drive busy | A file manager has it open; close its window, or `nautilus -q`. |
| A page loads without its styling | Fewer HTTP server tasks than the browser's parallel connections; `net-config::max-endpoints` sets the count. |

`extra/rp_common/diagnostics/README.md` describes the tools for looking
further: endpoint states, the frame-process stack probes, and the
frame-level echo.
