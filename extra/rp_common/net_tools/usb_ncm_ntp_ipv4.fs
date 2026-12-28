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

\ VERSION  V01  2026-12-15
\
\ Set the clock from NTP over the USB CDC-NCM link.  The counterpart of
\ pico_w_ntp_ipv4_no_handler.fs: the SNTP client is zeptoIP's own, and this
\ points it at the NCM interface and gives it a task, because the link is
\ brought up without an endpoint handler process.
\
\ The board needs a route to an NTP server and a DNS server that resolves
\ its name: a host sharing its connection (the quick start's nmcli
\ "shared" method) provides both.  The client takes a host name only.
\
\ Load after the link is up, with the SNTP client for the chip first:
\
\   extra/rp2350/net/net_ntp_ipv4.fs      (or extra/rp2040/net/...)
\   extra/rp_common/net_tools/usb_ncm_ntp_ipv4.fs
\
\ then, once usb-ncm-net::init-dhcp-ipv4 or init-static-ipv4 has run:
\
\   usb-ncm-ntp::start-client
\   usb-ncm-ntp::time.
\
\ The client uses one UDP endpoint of net-config::max-endpoints.

begin-module usb-ncm-ntp

  oo import
  task import
  net import
  net-ipv4 import
  endpoint-process import
  ntp-ipv4 import
  rtc import

  <ntp-ipv4> class-size buffer: my-ntp

  \ Whether start-client has run; the client cannot be started twice
  variable client-started?

  : init-usb-ncm-ntp ( -- ) false client-started? ! ;
  initializer init-usb-ncm-ntp
  init-usb-ncm-ntp

  : x-ntp-already-started ( -- ) ." NTP client already started" cr ;

  \ Start the SNTP client against a named server
  : start-client-with { name-addr name-bytes -- }
    client-started? @ triggers x-ntp-already-started
    true client-started? !
    usb-ncm-net::my-interface @ <ntp-ipv4> my-ntp init-object
    name-addr name-bytes ntp-port my-ntp init-ntp
    0 [:
      begin
        my-ntp ntp-ipv4-internal::ntp-endpoint @ dup { endpoint } if
          endpoint usb-ncm-net::my-interface @ wait-ready-endpoint
          endpoint my-ntp handle-endpoint
        else
          pause
        then
      again
    ;] 1024 512 1024 spawn c" ntp" over task-name! run
  ;

  \ Start the SNTP client against pool.ntp.org
  : start-client ( -- ) s" pool.ntp.org" start-client-with ;

  \ Whether a time has been received
  : ntp-time-set? ( -- set? )
    client-started? @ if my-ntp time-set? else false then
  ;

  \ Display the date and time (UTC) from the clock the client sets
  : time. ( -- )
    ntp-time-set? if
      date-time-size [: { date-time }
        date-time date-time@ date-time date-time.
      ;] with-aligned-allot
    else
      ." no time received yet"
    then
  ;

  \ Display the time once a second until a key is pressed
  : watch-time ( -- )
    begin key? not while
      cr time.
      1000 ms
    repeat
    key drop
  ;

end-module
