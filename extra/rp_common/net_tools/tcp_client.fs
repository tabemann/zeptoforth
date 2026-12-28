\ Copyright (c) 2023-2026 Travis Bemann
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

\ Note that prior to running this code, one must have uploaded the CYW43439
\ firmware, CYW43439 driver, and zeptoIP to one's Raspberry Pi Pico W (this
\ does not work on a Raspberry Pi Pico) as follows:
\ 
\ Execute from the base directory of zeptoforth:
\ 
\ utils/load_cyw43_fw.sh <tty device> <43439A0.bin path> <43439A0_clm.bin path>
\ 
\ 43439A0.bin and 43439A0_clm.bin can be gotten from:
\ https://github.com/tabemann/cyw43-firmware/tree/master/cyw43439-firmware
\ 
\ Then execute from the base directory of zeptoforth:
\ 
\ utils/codeload3.sh -B 115200 -p <tty device> serial extra/rp_common/pico_w_net_ipv4_all.fs
\
\ or:
\
\ utils/codeload3.sh -B 115200 -p <tty device> serial extra/rp_common/pico_w_net_ipv6_all.fs
\ 
\ Afterwards, if you had not already installed the CYW43439 firmware, driver,
\ and zeptoIP, make sure to reboot zeptoforth, either by executing:
\
\ reboot
\
\ or by entering control-C at a terminal or Reboot with zeptocom.js.
\
\ Then ensure that extra/rp_common/net_tools/pico_w_ipv4_base_no_handler.fs or
\ extra/rp_common/net_tools/pico_w_ipv6_base_no_handler.h4 is loaded into
\ RAM and configured per the directions therein.
\
\ Once that is done, execute:
\
\ 7779 ['] my-handler pico-w-net::my-interface @ 1024 256 1024 0
\ net-tcp-client::start-client
\
\ where 7779 is the port; a different value can be used if one wants to use
\ a different port
\
\ Replace my-handler with the name of your handler word.

begin-module net-tcp-client
    
  oo import
  closure import
  dynamic import
  console import
  net-misc import
  net-consts import
  net-config import
  net import
  systick import
  task import

  \ Failed to get endpoint
  : x-no-free-endpoint ( -- ) ." no free endpoint" cr ;

  \ Unable to resolve DNS name
  : x-unable-to-resolve-dns ( -- ) ." unable to resolve DNS name" cr ;

  \ Connection rejected
  : x-connect-rejected ( -- ) ." connection rejected" cr ;

  \ Connection timed out
  : x-connect-timed-out ( -- ) ." connection timed out" cr ;

  begin-module net-tcp-client-internal

    \ Current TCP client dynamically-scoped variable
    dyn current-tcp-client
    
    \ The TCP input buffer size
    512 constant tcp-buffer-size

    \ Output buffer size
    512 constant out-buffer-size

    \ Close delay in ticks
    50000 constant close-delay
    
    \ Timed out connection close delay
    1000 constant timed-out-close-delay

  end-module> import

  \ TCP client class
  <object> begin-class <tcp-client>

    continue-module net-tcp-client-internal

      \ TCP client interface
      cell member tcp-interface
      
      \ TCP client endpoint
      cell member tcp-endpoint
      
      \ TCP port
      cell member tcp-port

      \ Our closing state
      cell member closing?

      \ The TCP buffer
      tcp-buffer-size cell align member tcp-buffer

      \ The TCP buffer offset
      cell member tcp-buffer-offset

      \ The TCP buffer fill size
      cell member tcp-buffer-fill-size

      \ The endpoint RX offset
      cell member endpoint-rx-offset
      
      \ Output buffer
      out-buffer-size cell align member out-buffer

      \ Output buffer offset
      cell member out-buffer-offset
      
      \ TCP start tick
      cell member tcp-start

      \ TCP start tick set
      cell member tcp-start-set?

      \ Is this a new connection
      cell member new-tcp?

      \ EMIT closure
      closure-size cell align member tcp-emit

      \ TYPE closure
      closure-size cell align member tcp-type

      \ FLUSH-CONSOLE closure
      closure-size cell align member tcp-flush-console

      \ KEY closure
      closure-size cell align member tcp-key

      \ KEY? closure
      closure-size cell align member tcp-key?

      \ ACCEPT-RAW closure
      closure-size cell align member tcp-accept-raw

      \ TCP handler
      cell member tcp-handler

      \ Core of receiving TCP data
      method recv-data ( self -- )
      
      \ Carry out EMIT
      method do-tcp-emit ( c self -- )

      \ Carry out TYPE
      method do-tcp-type ( addr bytes self -- )

      \ Carry out FLUSH-CONSOLE
      method do-tcp-flush-console ( self -- )
      
      \ Carry out KEY
      method do-tcp-key ( self -- c )

      \ Carry out KEY?
      method do-tcp-key? ( self -- flag )

      \ Carry out ACCEPT-RAW
      method do-tcp-accept-raw ( addr bytes delimiter self -- bytes' )

      \ Initialize state
      method init-tcp-state ( self -- ) 
      
      \ Send output
      method send-output ( self -- ) 

      \ Add text to the output buffer
      method add-output ( addr bytes self -- ) 

      \ Add data to the TCP buffer
      method add-tcp-buffer ( in-buffer in-size self -- ) 

      \ Handle input
      method handle-tcp ( self -- )
      
      \ Close a connection
      method close-tcp ( self -- )

      \ Test TCP closing
      method test-tcp-closing ( self -- )

    end-module

    \ Main client loop
    method tcp-main ( handler endpoint intf self -- )
    
  end-class

  <tcp-client> begin-implement

    \ Construct TCP client
    :noname { self -- }
      self <object>->new
      0 self tcp-interface !
      false self closing? !
      0 self tcp-buffer-offset !
      0 self tcp-buffer-fill-size !
      -1 self endpoint-rx-offset !
      0 self out-buffer-offset !
      0 self tcp-endpoint !
      0 self tcp-start !
      false self tcp-start-set? !
      true self new-tcp? !
      handler self tcp-handler !
      self self tcp-emit ['] do-tcp-emit bind
      self self tcp-type ['] do-tcp-type bind
      self self tcp-flush-console ['] do-tcp-flush-console bind
      self self tcp-key ['] do-tcp-key bind
      self self tcp-key? ['] do-tcp-key? bind
      self self tcp-accept-raw ['] do-tcp-accept-raw bind
    ; define new

    \ Carry out EMIT
    :noname { W^ c self -- }
      c 1 self add-output
    ; define do-tcp-emit

    \ Carry out TYPE
    :noname ( addr bytes self -- )
      add-output
    ; define do-tcp-type

    \ Carry out FLUSH-CONSOLE
    :noname ( self -- )
      send-output
    ; define do-tcp-flush-console

    \ Carry out KEY
    :noname { self -- c }
      begin
        self tcp-buffer-offset @ { offset }
        self tcp-buffer-fill-size @ offset - 0> if
          self tcp-buffer offset + c@
          1 self tcp-buffer-offset +!
          true
        else
          0 self tcp-buffer-offset !
          0 self tcp-buffer-fill-size !
          self closing? @ not self do-tcp-key? or if
            self recv-data false
          else
            0 true
          then
        then
      until
    ; define do-tcp-key

    \ Carry out KEY?
    :noname { self -- flag }
      self tcp-buffer-fill-size @ self tcp-buffer-offset @ - 0>
      self tcp-endpoint @ ?dup if endpoint-rx-data@ nip else 0 then
      self endpoint-rx-offset @ 0 max - 0> or
      self tcp-endpoint @ ?dup if waiting-rx-data? else false then or
    ; define do-tcp-key?

    \ Carry out ACCEPT-RAW
    :noname { addr bytes delimiter self -- bytes' }
      self tcp-buffer-fill-size @ self tcp-buffer-offset @ = if
        self do-tcp-key? if self recv-data then
      then
      self tcp-buffer-offset @ { offset }
      self tcp-buffer-fill-size @ { fill-size }
      fill-size offset - bytes min to bytes
      self tcp-buffer offset + { buf }
      delimiter if
        bytes 0 ?do
          buf i + c@ delimiter execute if i 1+ to bytes leave then
        loop
      then
      buf addr bytes move
      bytes self tcp-buffer-offset +!
      fill-size self tcp-buffer-offset @ = if
        0 self tcp-buffer-offset !
        0 self tcp-buffer-fill-size !
      then
      bytes
    ; define do-tcp-accept-raw

    \ Initialize state
    :noname { self -- }
      0 self tcp-buffer-fill-size !
      0 self tcp-buffer-offset !
      -1 self endpoint-rx-offset !
      0 self out-buffer-offset !
      false self closing? !
      0 self tcp-endpoint !
      0 self tcp-start !
      false self tcp-start-set? !
      true self new-tcp? !
    ; define init-tcp-state

    \ Main loop of handling TCP connections
    :noname ( handler endpoint intf self -- )
      [:
        { handler endpoint intf self }
        self init-tcp-state
        handler self tcp-handler !
        endpoint self tcp-endpoint !
        intf self tcp-interface !
        systick-counter self tcp-start !
        true self tcp-start-set? !
        false { established? }
        begin
          self tcp-endpoint @ ?dup if { endpoint }
            self tcp-start-set? @ if
              self tcp-start @ close-delay + systick-counter - 0 max timeout !
            else
              no-timeout timeout !
            then
            endpoint intf ['] wait-ready-endpoint try
            dup 0= if
              drop
              endpoint endpoint-tcp-state@ { state }
              state TCP_ESTABLISHED = state TCP_CLOSE_WAIT = or if
                false self tcp-start-set? !
                no-timeout timeout !
                true to established?
                state TCP_CLOSE_WAIT = if true self closing? ! then
                0 self endpoint-rx-offset !
                self [: dup recv-data dup handle-tcp send-output ;] try
                ?dup if
                  nip
                  \ Received data not yet retired leaves the endpoint
                  \ marked pending, and a pending endpoint is never
                  \ queued as ready again
                  self endpoint-rx-offset @ -1 <> if
                    endpoint self tcp-interface @ ['] endpoint-done try
                    if 2drop then
                    0 self endpoint-rx-offset !
                  then
                  timed-out-close-delay timeout !
                  endpoint self tcp-interface @ ['] close-tcp-endpoint try
                  if 2drop then
                  0 self tcp-handler !
                  0 self tcp-endpoint !
                  ?raise
                else
                  self close-tcp
                  0 self tcp-handler !
                  0 self tcp-endpoint !
                then
                exit
              else
                endpoint intf endpoint-done
                state TCP_CLOSED = if
                  no-timeout timeout !
                  self close-tcp
                  established? averts x-connect-rejected
                  0 self tcp-handler !
                  0 self tcp-interface !
                  exit
                then
              then
            else
              dup ['] x-timed-out = if
                2drop drop
                timed-out-close-delay timeout !
                endpoint intf ['] close-tcp-endpoint try
                no-timeout timeout !
                dup ['] x-timed-out = if 2drop drop 0 then
                0 self tcp-handler !
                0 self tcp-endpoint !
                0 self tcp-interface !
                ?raise
                ['] x-connect-timed-out ?raise
              else
                0 self tcp-handler !
                0 self tcp-endpoint !
                0 self tcp-interface !
                ?raise
              then
            then
          else
            no-timeout timeout !
            0 self tcp-handler !
            0 self tcp-interface !
            exit
          then
        again
      ;] over current-tcp-client dyn!
    ; define tcp-main

    \ Send output
    :noname { self -- }
      self tcp-endpoint @ ?dup if { endpoint }
        self out-buffer self out-buffer-offset @
        endpoint self tcp-interface @ send-tcp-endpoint
      then
      0 self out-buffer-offset !
    ; define send-output

    \ Add text to the output buffer
    :noname { addr bytes self -- }
      begin bytes 0> while
        out-buffer-size self out-buffer-offset @ - bytes min { bytes-to-send }
        addr self out-buffer self out-buffer-offset @ + bytes-to-send move
        bytes-to-send self out-buffer-offset +!
        self out-buffer-offset @ out-buffer-size = if self send-output then
        bytes-to-send negate +to bytes
        bytes-to-send +to addr
      repeat
    ; define add-output

    \ Add data to the TCP buffer
    :noname { in-buffer in-size self -- }
      in-buffer self tcp-buffer self tcp-buffer-fill-size @ + in-size move
      in-size self tcp-buffer-fill-size +!
    ; define add-tcp-buffer

    \ Receive TCP data
    :noname { self -- }
      self tcp-endpoint @ { endpoint }
      endpoint 0= if true self closing? ! exit then
      self endpoint-rx-offset @ -1 = if
        endpoint if
          endpoint self tcp-interface @ wait-ready-endpoint
          endpoint endpoint-tcp-state@ { state }
          state TCP_ESTABLISHED =
          state TCP_CLOSE_WAIT = or if
            state TCP_CLOSE_WAIT = if true self closing? ! then
            0 self endpoint-rx-offset !
            true
          else
            endpoint self tcp-interface @ endpoint-done
            state TCP_CLOSED = if self close-tcp then
            false
          then
        else
          false
        then
      else
        endpoint if
          endpoint endpoint-tcp-state@ { state }
          state TCP_CLOSE_WAIT = if true self closing? ! then
          state TCP_ESTABLISHED = state TCP_CLOSE_WAIT = or
        else
          -1 self endpoint-rx-offset !
          false
        then
      then
      if
        endpoint endpoint-rx-data@ { addr bytes }
        bytes self endpoint-rx-offset @ -
        tcp-buffer-size self tcp-buffer-fill-size @ - min { accept-bytes }
        addr self endpoint-rx-offset @ + accept-bytes self add-tcp-buffer
        accept-bytes self endpoint-rx-offset +!
        self endpoint-rx-offset @ bytes = if
          endpoint self tcp-interface @ endpoint-done
          -1 self endpoint-rx-offset !
        then
      then
    ; define recv-data

    \ Handle TCP connection
    :noname { self -- }
      self self tcp-key self tcp-key? self tcp-accept-raw [: { self }
        self self tcp-emit ['] true self tcp-flush-console self tcp-type
        self tcp-handler @ with-output-and-type
      ;] with-input-and-accept-raw
    ; define handle-tcp

    \ Close a connection
    :noname { self -- }
      self tcp-endpoint @ if
        self endpoint-rx-offset @ -1 <> if
          self tcp-endpoint @ self tcp-interface @ endpoint-done
          -1 self endpoint-rx-offset !
        then
        self tcp-endpoint @ self tcp-interface @ close-tcp-endpoint
      then
      0 self tcp-endpoint !
    ; define close-tcp

    \ Test TCP closing
    :noname { self -- }
      self tcp-endpoint @ ?dup if
        endpoint-tcp-state@ TCP_CLOSE_WAIT = if
          true self closing? !
        then
      then
    ; define test-tcp-closing

  end-implement
  
  \ Get whether a connection is closing
  : tcp-closing? ( -- closing? )
    current-tcp-client dyn@ { client }
    client test-tcp-closing
    client closing? @
  ;

  \ Get the TCP endpoint
  : tcp-endpoint@ ( -- endpoint ) current-tcp-client dyn@ tcp-endpoint @ ;

  defined? net-ipv4 [if]

    net-ipv4 import

    \ Get the current TCP connection's remote IPv4 address and port
    : tcp-ipv4-remote@ ( -- ipv4-addr port )
      tcp-endpoint@ endpoint-ipv4-remote@
    ;

    \ Connect IPv4 TCP client with object
    : connect-ipv4-client-w/-object
      ( src-port dest-ipv4-addr dest-port handler intf client -- )
      { handler intf client }
      intf allocate-tcp-connect-ipv4-endpoint averts x-no-free-endpoint
      handler swap intf client tcp-main
    ;
      
    \ Connect IPv4 TCP client
    : connect-ipv4-client ( src-port dest-ipv4-addr dest-port handler intf -- )
      <tcp-client> ['] connect-ipv4-client-w/-object with-object
    ;

    \ Connect IPv4 TCP client with DNS address with object
    : connect-ipv4-client-dns-w/-object
      { src-port dns-addr dns-bytes dest-port handler intf client -- }
      src-port dns-addr dns-bytes intf resolve-dns-ipv4-addr
      averts x-unable-to-resolve-dns
      dest-port handler intf client connect-ipv4-client-w/-object
    ;

    \ Connect IPv4 TCP client with DNS address
    : connect-ipv4-client-dns
      { src-port dns-addr dns-bytes dest-port handler intf -- }
      src-port dns-addr dns-bytes intf resolve-dns-ipv4-addr
      averts x-unable-to-resolve-dns
      dest-port handler intf connect-ipv4-client
    ;

    net-ipv4 unimport
    
  [then]

  defined? net-ipv6 [if]

    net-ipv6 import

    \ Get the current TCP connection's remote IPv6 address and port
    : tcp-ipv6-remote@ ( -- addr-0 addr-1 addr-2 addr-3 port )
      tcp-endpoint@ endpoint-ipv6-remote@
    ;

    \ Connect IPv6 TCP client with object
    : connect-ipv6-client-w/-object
      ( src-port dest-0 dest-1 dest-2 dest-3 dest-port handler intf client -- )
      { handler intf client }
      intf allocate-tcp-connect-ipv6-endpoint averts x-no-free-endpoint
      handler swap intf client tcp-main
    ;
    
    \ Connect IPv6 TCP client
    : connect-ipv6-client
      ( src-port dest-0 dest-1 dest-2 dest-3 dest-port handler intf -- )
      <tcp-client> ['] connect-ipv6-client-w/-object with-object
    ;

    \ Connect IPv6 TCP client with DNS address with object
    : connect-ipv6-client-dns-w/-object
      { src-port dns-addr dns-bytes dest-port handler intf client -- }
      src-port dns-addr dns-bytes intf resolve-dns-ipv6-addr
      averts x-unable-to-resolve-dns
      dest-port handler intf client connect-ipv6-client-w/-object
    ;

    \ Connect IPv6 TCP client with DNS address
    : connect-ipv6-client-dns
      { src-port dns-addr dns-bytes dest-port handler intf -- }
      src-port dns-addr dns-bytes intf resolve-dns-ipv6-addr
      averts x-unable-to-resolve-dns
      dest-port handler intf connect-ipv6-client
    ;

    net-ipv6 unimport
    
  [then]

end-module
