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

\ Serve HTTP over the USB CDC-NCM link.
\
\ net_tools/http_server.fs needs nothing added for this: it takes a port
\ and an interface and is the same code whichever device carries the
\ frames.  All this file does is point it at the NCM interface and register
\ the sample handler that comes with it.
\
\ After bringing the link up with usb-ncm-net::init-static-ipv4 or
\ usb-ncm-net::init-dhcp-ipv4:
\
\   usb-ncm-http::start-http-server
\
\ Then from the host, against the address the board reported:
\
\   http://<address>/time

begin-module usb-ncm-http

  net-http import
  net-http-time import
  usb-ncm-net import

  begin-module usb-ncm-http-internal

    \ The port served
    80 constant server-port

  end-module> import

  \ Serve HTTP on the NCM interface
  : start-http-server ( -- )
    init-time
    server-port my-interface @ start-server
    cr ." HTTP server listening on port " server-port . cr
  ;

end-module
