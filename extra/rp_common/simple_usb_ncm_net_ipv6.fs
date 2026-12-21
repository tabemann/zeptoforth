\ Copyright (c) 2026 Serialcomms (GitHub)
\ Copyright (c) 2026 Travis Bemann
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

\ zeptoIPv6 over the USB CDC-NCM link, after the pattern of
\ simple_enc28j60_net_ipv6.fs.
\
\ The constructor takes nothing: the NCM function is part of the USB device
\ and is already running by the time this is built, so there is no bus or
\ pin to configure and no device to start.  Whether the link is up is the
\ host's decision, which ncm-link-up? reports.

begin-module simple-usb-ncm-net-ipv6

  oo import
  usb-ncm-frame import
  simple-net-ipv6 import

  \ A simple USB NCM networking and interface class
  <simple-net-ipv6> begin-class <simple-usb-ncm-net-ipv6>

    begin-module simple-usb-ncm-net-ipv6-internal

      \ The NCM frame interface
      <usb-ncm-frame-interface> class-size member my-usb-ncm-frame-interface

    end-module> import

  end-class

  \ Implement the USB NCM networking and interface class
  <simple-usb-ncm-net-ipv6> begin-implement

    \ The constructor
    :noname { self -- }
      self <simple-net-ipv6>->new
      <usb-ncm-frame-interface> self my-usb-ncm-frame-interface init-object
    ; define new

    \ Get the frame interface
    :noname ( self -- frame-interface )
      my-usb-ncm-frame-interface
    ; define device-frame-interface@

  end-implement

end-module
