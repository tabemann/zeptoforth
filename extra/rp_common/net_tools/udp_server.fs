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
\ net-udp-server::start-server
\
\ where 7779 is the port; a different value can be used if one wants to use
\ a different port
\
\ Replace my-handler with the name of your handler word.

begin-module net-udp-server
    
  oo import
  dynamic import
  net import
  task import

  begin-module net-udp-server-internal

    \ Current UDP server dynamically-scoped variable
    dyn current-udp-server
    
    \ UDP server class
    <object> begin-class <udp-server>

      \ UDP server interface
      cell member udp-interface
      
      \ UDP server endpoint
      cell member udp-endpoint

      \ UDP port
      cell member udp-port

      \ UDP handler
      cell member udp-handler

      \ Main server loop
      method udp-main ( self -- )

      \ Initialize state
      method init-udp-state ( self -- ) 

      \ Handle input
      method handle-udp ( self -- )

    end-class

    <udp-server> begin-implement

      \ Construct UDP server
      :noname
        { port handler intf self -- }
        self <object>->new
        intf self udp-interface !
        port self udp-port !
        0 self udp-endpoint !
        handler self udp-handler !
      ; define new

      \ Initialize state
      :noname { self -- }
        self udp-endpoint @ 0= if
          self udp-port @ self udp-interface @ allocate-udp-listen-endpoint if
            self udp-endpoint !
          else
            drop 0 self udp-endpoint !
          then
        then
      ; define init-udp-state

      \ Main loop of handling UDP connections
      :noname { self -- }
        self init-udp-state
        self current-udp-server dyn-no-scope!
        begin
          self udp-endpoint @ ?dup if { endpoint }
            no-timeout timeout !
            endpoint self udp-interface @ ['] wait-ready-endpoint try
            dup 0= if
              drop
              self [: handle-udp ;] try
              ?dup if
                nip
                [: display-red try drop display-normal bel ;]
                with-error-console
              then
              endpoint self udp-interface @ endpoint-done
            else
              nip
              [: display-red try drop display-normal bel ;]
              with-error-console
            then
          else
            pause self init-udp-state
          then
        again
      ; define udp-main

      \ Handle UDP packet
      :noname { self -- }
        self udp-handler @ execute
      ; define handle-udp

    end-implement
    
  end-module> import

  \ Get the UDP endpoint
  : udp-endpoint@ ( -- endpoint ) current-udp-server dyn@ udp-endpoint @ ;

  \ Get the current UDP packet's payload
  : udp-payload@ ( -- addr bytes )
    udp-endpoint@ endpoint-rx-data@
  ;

  defined? net-ipv4 [if]

    net-ipv4 import
    
    \ Get the current UDP packet's remote IPv4 address and port
    : udp-ipv4-remote@ ( -- ipv4-addr port )
      udp-endpoint@ endpoint-ipv4-remote@
    ;

    \ Send a packet to an IPv4 address
    : send-ipv4-udp { addr bytes src-port dest-addr dest-port -- }
      addr bytes src-port dest-addr dest-port bytes
      [: swap move true ;] current-udp-server dyn@ udp-interface @
      send-ipv4-udp-packet drop
    ;

    \ Send a reply packet over IPv4
    : send-ipv4-udp-reply ( addr bytes -- )
      current-udp-server dyn@ udp-port @ udp-ipv4-remote@ send-ipv4-udp
    ;

    net-ipv4 unimport

  [then]

  defined? net-ipv6 [if]
    
    net-ipv6 import
    
    \ Get the current UDP packet's remote IPv6 address and port
    : udp-ipv6-remote@ ( -- addr-0 addr-1 addr-2 addr-3 port )
      udp-endpoint@ endpoint-ipv6-remote@
    ;

    \ Send a packet to an IPv6 address
    : send-ipv6-udp
      { addr bytes src-port dest-0 dest-1 dest-2 dest-3 dest-port -- }
      addr bytes src-port dest-0 dest-1 dest-2 dest-3 dest-port bytes
      [: swap move true ;] current-udp-server dyn@ udp-interface @
      send-ipv6-udp-packet drop
    ;

    \ Send a reply packet over IPv6
    : send-ipv6-udp-reply ( addr bytes -- )
      current-udp-server dyn@ udp-port @ udp-ipv6-remote@ send-ipv6-udp
    ;

    net-ipv6 unimport

  [then]
  
  \ Start UDP server
  : start-server { port handler intf dict-size stack-size rstack-size core -- }
    cell align, ram-here { server } <udp-server> class-size ram-allot
    port handler intf <udp-server> server init-object
    server 1 ['] udp-main dict-size stack-size rstack-size core spawn-on-core
    c" udp" over task-name! run
  ;
  
end-module
