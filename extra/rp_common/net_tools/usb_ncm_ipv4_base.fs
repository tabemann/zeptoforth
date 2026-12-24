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

\ Bring zeptoIPv4 up over the USB CDC-NCM link. This is the counterpart of
\ net_tools/pico_w_ipv4_base_no_handler.fs, and exposes the same two names,
\ my-interface and the net object, so a tool written against the pico_w
\ files needs only its imports changed.
\
\ init-usb-ncm-net builds the interface without the endpoint process, which
\ is what net-http needs: its server tasks wait on endpoints themselves,
\ and the endpoint process would take ready endpoints off the queue before
\ they ever saw them. Code that registers an endpoint handler instead
\ wants init-usb-ncm-net-with-handler, which is the equivalent of
\ pico_w_ipv4_base.fs, followed by set-static-ipv4 or discover-dhcp-ipv4 to
\ take an address. init-static-ipv4 and init-dhcp-ipv4 below are those two
\ pairs for the no-handler case, which is the one this fork has tested.
\
\ Load extra/rp_common/usb_ncm_net_ipv4_all.fs first, then one of:
\
\   192 168 7 1 net-misc::make-ipv4-addr
\   255 255 255 0 net-misc::make-ipv4-addr
\   192 168 7 2 net-misc::make-ipv4-addr
\   192 168 7 2 net-misc::make-ipv4-addr
\   "your-hostname.local" usb-ncm-net::init-static-ipv4
\
\   "your-hostname.local" usb-ncm-net::init-dhcp-ipv4
\
\ where you put your multicast DNS hostname in the *.local domain in the place
\ of your-hostname.local
\
\ A USB device does not serve DHCP; only a host should. So unless the host
\ is running a DHCP server on this link, of its own accord or through
\ internet connection sharing, configure both ends by hand with
\ init-static-ipv4. The gateway and DNS addresses in that case are
\ whatever the host offers, or the host's own address on this link if it is
\ routing for you.

begin-module usb-ncm-net

  oo import
  net-misc import
  net-consts import
  net-config import
  net import
  net-ipv4 import
  frame-process import
  endpoint-process import
  simple-net-ipv4 import
  simple-usb-ncm-net-ipv4 import
  usb-ncm-frame import
  usb-class-ncm import

  \ The networking and interface object
  <simple-usb-ncm-net-ipv4> class-size buffer: my-usb-ncm-net

  \ The zeptoIP interface, for tools to send and listen on
  variable my-interface

  \ Whether the interface has been built since the last reboot
  variable net-up?

  \ net-up? is RAM, which a warm reboot leaves alone, so clear it both at
  \ load and on every reboot after that
  : init-net-up-flag ( -- ) false net-up? ! ;
  initializer init-net-up-flag

  \ Raised when the interface has already been built. Building it again
  \ calls init-object on it, which resets its endpoint array: any server
  \ task still waiting on an endpoint is left holding one that no longer
  \ exists, and the endpoints it had look free while nothing listens on
  \ them. Refusing is better than failing quietly an hour later.
  : x-usb-ncm-net-already-up ( -- )
    ." USB NCM network already up; reboot to rebuild it" cr
  ;

  \ Wait until the host brings the link up, which it does by selecting the
  \ data interface's second alternate setting
  : wait-for-link ( -- )
    ncm-link-up? not if
      cr ." Waiting for the host to bring the NCM link up..."
      begin ncm-link-up? dup not if 100 ms then until
    then
  ;

  \ Report the addresses in use
  : print-ipv4-config ( -- )
    my-interface @ intf-ipv4-addr@ cr ." IPv4 address: " ipv4.
    my-interface @ intf-ipv4-netmask@ cr ." IPv4 netmask: " ipv4.
    my-interface @ gateway-ipv4-addr@ cr ." Gateway IPv4 address: " ipv4.
    my-interface @ dns-server-ipv4-addr@ cr ." DNS server IPv4 address: " ipv4.
    cr
  ;

  \ Report the state of the link itself. Both MAC addresses come from
  \ usb-ncm-frame-status, the device's and the host's being different.
  : print-link-status ( -- )
    cr ." network up: " net-up? @ if ." yes" else ." no" then cr
    ncm-status
    usb-ncm-frame-status
  ;

  \ Build the interface and start the stack's processes, without taking an
  \ address. init-xt is the interface initializer to use, which decides
  \ whether the endpoint process is started alongside the frame process.
  : init-usb-ncm-net-with { init-xt -- }
    net-up? @ triggers x-usb-ncm-net-already-up
    <simple-usb-ncm-net-ipv4> my-usb-ncm-net init-object
    my-usb-ncm-net net-interface@ my-interface !
    my-usb-ncm-net init-xt execute
    my-usb-ncm-net run-net-process
    true net-up? !
  ;

  \ Build the interface without the endpoint process, which is what
  \ net-http needs. Its server tasks call wait-ready-endpoint themselves,
  \ and the endpoint process takes ready endpoints off the queue with
  \ get-ready-endpoint before those tasks ever see endpoint-enqueued? go
  \ true: the connection is accepted, reaches TCP_ESTABLISHED and is never
  \ served, while the server task parks indefinitely. http_server.fs says
  \ as much at the top, requiring the no-handler base. DHCP is unaffected,
  \ being handled in frame-process rather than through an endpoint.
  : init-usb-ncm-net ( -- )
    ['] init-net-no-handler init-usb-ncm-net-with
  ;

  \ Build the interface with the endpoint process, for code that registers
  \ an endpoint handler instead of waiting on endpoints itself
  : init-usb-ncm-net-with-handler ( -- )
    ['] init-net init-usb-ncm-net-with
  ;

  \ Set addresses by hand on an interface that is already up
  : set-static-ipv4 { ipv4 netmask gateway dns -- }
    ipv4    my-interface @ intf-ipv4-addr!
    netmask my-interface @ intf-ipv4-netmask!
    gateway my-interface @ gateway-ipv4-addr!
    dns     my-interface @ dns-server-ipv4-addr!
    print-ipv4-config
  ;

  \ Ask the host for an address on an interface that is already up. This
  \ needs the host to be running a DHCP server on this link; with nothing
  \ answering, discover-ipv4-addr takes dhcp-sema with no timeout and so
  \ blocks here rather than failing.
  : discover-dhcp-ipv4 ( -- )
    wait-for-link
    cr ." Discovering IPv4 address..."
    my-interface @ discover-ipv4-addr
    print-ipv4-config
  ;

  \ Initialize multicast DNS
  : init-mdns ( D: hostname -- )
    true my-interface @ mdns-enabled! my-interface @ mdns-hostname!
  ;

  \ Bring the interface up with addresses set by hand
  : init-static-ipv4 { ipv4 netmask gateway dns D: hostname -- }
    init-usb-ncm-net
    ipv4 netmask gateway dns set-static-ipv4
    hostname init-mdns
  ;

  \ Bring the interface up and ask the host for an address
  : init-dhcp-ipv4 { D: hostname -- }
    init-usb-ncm-net
    discover-dhcp-ipv4
    hostname init-mdns
  ;
  
end-module
