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

\ USB CDC/ACM class driver, carrying the zeptoforth console.
\
\ Owns two interfaces (communication and data), one interrupt IN endpoint for
\ line state notifications and one bulk IN/OUT pair for console data.  The
\ console ring buffers live in usb_cdc_buffers.fs.
\
\ Requires usb_core.fs.

\ The console's public flag lives in the usb module, where it is
\ documented (docs/words/console.md); the module is created here, owned
\ by the console class, and usb_classes.fs continues it.
begin-module usb

  \ Are USB console special characters enabled?
  variable usb-special-enabled?

end-module> import

begin-module usb-class-cdc

  usb import
  usb-core import
  usb-constants import
  usb-cdc-buffers import

  \ ------------------------------------------------------------------
  \ Endpoint and interface allocation
  \ ------------------------------------------------------------------

  \ CDC class driver
  variable cdc-class-driver
  
  \ Console data endpoint number (bulk, IN and OUT)
  1 constant cdc-data-ep

  \ Line state notification endpoint number (interrupt, IN only)
  3 constant cdc-notify-ep

  \ Endpoint addresses as they appear in the descriptors
  cdc-data-ep $80 or   constant cdc-data-ep-in
  cdc-data-ep          constant cdc-data-ep-out
  cdc-notify-ep $80 or constant cdc-notify-ep-in

  \ Maximum packet sizes
  64 constant cdc-data-packet-size
  16 constant cdc-notify-packet-size

  \ Number of interfaces this class uses
  2 constant cdc-interface-count

  \ Line state notification length in bytes
  10 constant cdc-notification-size

  \ CDC line coding length in bytes
  7 constant cdc-line-coding-size

  \ ------------------------------------------------------------------
  \ Class state
  \ ------------------------------------------------------------------

  \ Line state notification to host complete
  variable line-notification-complete?

  \ (Host - DTR) Data Terminal Ready
  variable DTR?

  \ (Host - RTS) Ready to Send
  variable RTS?

  \ (Pico - DSR) Data Set Ready
  variable DSR?

  \ (Pico - DCD) Data Carrier Detect
  variable DCD?

  \ (Pico - RI) Ring Indicate
  variable RING?

  \ USB CDC/ACM Class line state notification descriptor
  begin-structure line-state-notification-descriptor
    cfield: line-request-type
    cfield: line-request
    hfield: line-value
    hfield: line-index
    hfield: line-length
    hfield: dce-signals
  end-structure  \ 10 bytes to send

  \ CDC Serial Port Settings - 7 bytes
  begin-structure cdc-line-coding-profile
    field:  cdc-line-baud
    cfield: cdc-line-parity
    cfield: cdc-line-stop
    cfield: cdc-line-data
  end-structure

  cdc-line-coding-profile buffer: cdc-line-coding
  line-state-notification-descriptor buffer: line-state-notification

  \ Console data endpoint to Host
  usb-endpoint-profile buffer: EP1-to-Host
  \ Console data endpoint to Pico
  usb-endpoint-profile buffer: EP1-to-Pico
  \ Line state notification endpoint to Host
  usb-endpoint-profile buffer: EP3-to-Host

  \ ------------------------------------------------------------------
  \ Initialisation
  \ ------------------------------------------------------------------

  \ Initialise all port signals off
  : init-port-signals ( -- )
    \ Data Terminal Ready - from Host to Pico
    false DTR? !
    \ Ready to Send       - from Host to Pico
    false RTS? !
    \ Data Set Ready      - from Pico to Host
    false DSR? !
    \ Data Carrier Detect - from Pico to Host
    false DCD? !
    \ Ring Indicate       - from Pico to Host
    false RING? !
  ;

  \ Initialise serial port settings to 115200-8-N-1 default
  : init-cdc-line-coding ( -- )
    \ 115200 baud
    115200 cdc-line-coding cdc-line-baud !
    \ no parity
    0 cdc-line-coding cdc-line-parity c!
    \ 1 stop bit
    0 cdc-line-coding cdc-line-stop c!
    \ 8 data bits
    8 cdc-line-coding cdc-line-data c!
  ;

  \ USB CDC Class descriptor sent to Host - 10 bytes
  : init-line-state-notification ( -- )
    $A1 line-state-notification line-request-type c!
    $20 line-state-notification line-request c!
    0 line-state-notification line-value h!
    0 line-state-notification line-index h!
    2 line-state-notification line-length h!
    0 line-state-notification dce-signals h!
    0 EP3-to-Host next-pid !
  ;

  \ Initialise the CDC/ACM function endpoints
  : init-cdc-endpoints ( -- )
    cdc-data-packet-size   true  USB_EP_TYPE_BULK
      cdc-data-ep   EP1-to-Host init-usb-endpoint-x
    cdc-data-packet-size   false USB_EP_TYPE_BULK
      cdc-data-ep   EP1-to-Pico init-usb-endpoint-x
    cdc-notify-packet-size true  USB_EP_TYPE_INTERRUPT
      cdc-notify-ep EP3-to-Host init-usb-endpoint-x
  ;

  \ ------------------------------------------------------------------
  \ Line state notification
  \ ------------------------------------------------------------------

  \ Inform host of Pico's line signal state (send line state notification)
  : usb-send-line-state-notification ( -- )
    1000. timer::delay-us \ This is a hack
    true EP3-to-Host endpoint-busy? !
    false line-notification-complete? !
    0 line-state-notification dce-signals !
    DSR?  @ if BITMAP_DSR line-state-notification dce-signals hbis! then
    DCD?  @ if BITMAP_DCD line-state-notification dce-signals hbis! then
    RING? @ if BITMAP_RING line-state-notification dce-signals hbis! then
    EP3-to-Host cdc-notification-size line-state-notification
    usb-start-transfer-to-host
  ;

  \ Attempt to send line state notification
  : usb-try-send-line-state-notification ( -- )
    usb-device-configured? @ usb-device-connected? @ and if
      usb-send-line-state-notification
    else
      ['] usb-send-line-state-notification
      cdc-class-driver class-configured-connected-hook !
    then
  ;

  \ Tell host client that Pico is online (useful to some clients)
  : usb-set-modem-online ( -- )
    \ data carrier detected
    true DCD? !
    \ data set (modem) ready
    true DSR? !
    \ Ring Indicate off
    false RING? !
    usb-try-send-line-state-notification
  ;

  \ Tell host client that Pico is offline (useful to some clients)
  : usb-set-modem-offline ( -- )
    \ data carrier lost
    false DCD? !
    \ data set (modem) not ready
    false DSR? !
    \ Ring Indicate off
    false RING? !
    usb-try-send-line-state-notification
  ;

  \ Get DTR (Data Terminal Ready) signal setting from host client
  : usb-dtr? ( -- dtr? )
    DTR? @
  ;

  \ Get modem online status (set in response to host raising DTR)
  : usb-modem-online? ( -- online? )
    DSR? @ DCD? @ and line-notification-complete? @ and
  ;

  \ ------------------------------------------------------------------
  \ Class requests
  \ ------------------------------------------------------------------

  \ Tell host our current speed/data/parity/stop bit settings
  \ e.g. 115200-8-N-1
  : usb-class-get-line-coding ( -- )
    cdc-line-coding-size cdc-line-coding usb-start-control-transfer-to-host
  ;

  \ Receive the line coding the host asked us to adopt.  Runs as the EP0
  \ to-Pico callback, so it must clear the callback when it is done.
  : cdc-receive-line-coding ( -- )
    EP0-to-Pico dpram-address @ cdc-line-coding cdc-line-coding-size move
    0 EP0-to-Pico callback-handler !
    usb-ack-control-out-request
  ;

  \ Arrange a callback if host wants us to set our speed/data/parity/stop
  \ bit settings
  : usb-class-set-line-coding ( -- )
    ['] cdc-receive-line-coding EP0-to-Pico callback-handler !
    EP0-to-Pico cdc-line-coding-size usb-receive-data-packet
  ;

  \ DTE signals from host terminal client (zeptocomjs, Minicom, PuTTY, tio
  \ et al)
  : usb-class-set-line-control ( -- )
    usb-ack-control-out-request
    usb-setup setup-value h@ { DTE_SIGNALS }
    100000. timer::delay-us \ allow hosts and clients time to settle
    DTE_SIGNALS BITMAP_DTR and if true DTR? ! else false DTR? ! then
    DTE_SIGNALS BITMAP_RTS and if true RTS? ! else false RTS? ! then

    \ some hosts/clients may not ack line notification until they have set DTR
    \ & RTS
    \ set online here, not in console
    DTR? @ RTS? @ and if usb-set-modem-online then
  ;

  \ Process CDC break condition received from client
  : usb-class-set-line-break ( -- )
    usb-ack-control-out-request
    \ some clients may toggle break by sending with setup value = $FFFF
    \ followed by $0000
    \ CDC break is a usable signal state here as many clients are capable of
    \ sending it.
    usb-setup setup-value h@ $FFFF = if
      \ useful action can go here
    then
  ;

  \ Handle a CDC class request directed to the host
  : cdc-request-to-host ( -- handled? )
    usb-setup setup-request c@ CDC_CLASS_GET_LINE_CODING = if
      usb-class-get-line-coding true
    else
      false
    then
  ;

  \ Handle a CDC class request directed to the Pico
  : cdc-request-to-pico ( -- handled? )
    true { handled? }
    usb-setup setup-request c@ case
      CDC_CLASS_SET_LINE_BREAK   of usb-class-set-line-break   endof
      CDC_CLASS_SET_LINE_CODING  of usb-class-set-line-coding  endof
      CDC_CLASS_SET_LINE_CONTROL of usb-class-set-line-control endof
      false to handled?
    endcase
    handled?
  ;

  \ ------------------------------------------------------------------
  \ Endpoint buffer completion
  \ ------------------------------------------------------------------

  \ De-queue bytes from ring buffer to EP1 dpram and send packet to host
  : ep1-start-ring-transfer-to-host ( -- )
    tx-used cdc-data-packet-size min { tx-bytes }
    tx-bytes 0 do
      read-tx EP1-to-Host dpram-address @ i + c!
    loop
    EP1-to-Host tx-bytes usb-send-data-packet
  ;

  \ USB buffer completion IRQ handler - CDC data from console to host
  : ep1-handler-to-host ( -- )
    EP1-to-Host usb-update-transfer-bytes
    EP1-to-Host usb-toggle-data-pid
    tx-empty? if
      \ USB 2.0, page 53, section 5.8.3
      \ bulk transfer complete (required by some, but not all clients)
      EP1-to-Host transfer-bytes @ cdc-data-packet-size = if
        EP1-to-Host 0 usb-send-data-packet
      else
        false EP1-to-Host endpoint-busy? !
      then
    else
      ep1-start-ring-transfer-to-host
    then
  ;

  \ Handle one received console byte with the special characters enabled
  : cdc-handle-special-byte ( rx-byte -- )
    dup ctrl-c = if
      drop reboot
    else
      attention? @ if
        [: attention-hook @ ?execute ;] try drop
      else
        dup ctrl-t = if
          drop [: attention-start-hook @ ?execute ;] try drop
        else
          write-rx
        then
      then
    then
  ;

  \ Handle one received console byte
  : cdc-handle-rx-byte ( rx-byte -- )
    usb-special-enabled? @ if
      cdc-handle-special-byte
    else
      write-rx
    then
  ;

  \ Re-arm the console receive endpoint if the ring buffer has room
  : ep1-rearm-to-pico ( -- )
    rx-free cdc-data-packet-size 1 - > if
      EP1-to-Pico cdc-data-packet-size usb-receive-data-packet
    else
      false EP1-to-Pico endpoint-busy? !
    then
  ;

  \ Add EP1 received data to rx ring buffer and process special characters
  \ (if enabled)
  : ep1-handler-to-pico ( -- )
    EP1-to-Pico usb-update-transfer-bytes
    EP1-to-Pico usb-toggle-data-pid
    EP1-to-Pico transfer-bytes @ 0 ?do
      EP1-to-Pico dpram-address @ i + c@ cdc-handle-rx-byte
    loop
    ep1-rearm-to-pico
  ;

  \ USB buffer completion IRQ handler - CDC line state notification to Host
  : ep3-handler-to-host ( -- )
    EP3-to-Host usb-toggle-data-pid
    false EP3-to-Host endpoint-busy? !
    true line-notification-complete? !
    \ nothing else to do here for line state nofification
    \ N.B. no corresponding EP3-to-Pico endpoint required
  ;

  \ ------------------------------------------------------------------
  \ Descriptors
  \ ------------------------------------------------------------------

  \ Emit the CDC/ACM interface and endpoint descriptors into the
  \ configuration descriptor being built.  first-interface is the
  \ communication interface; the data interface follows it.
  : cdc-config-descriptors { first-interface -- }
    first-interface 1+ { data-interface }
    \ Interface Association Descriptor (IAD)
    11 begin-desc first-interface desc-c, cdc-interface-count desc-c,
      $02 desc-c, $02 desc-c, $00 desc-c, $00 desc-c, end-desc
    \ CDC Class Interface Descriptor (CCI)
    4 begin-desc first-interface desc-c, $00 desc-c, $01 desc-c, $02 desc-c,
      $02 desc-c, $00 desc-c, $00 desc-c, end-desc
    \ CDC Functional Descriptor - Header (CDC Class revision 1.20)
    $24 begin-desc $00 desc-c, $20 desc-c, $01 desc-c, end-desc
    \ CDC Functional Descriptor - Abstract Control Management
    $24 begin-desc $02 desc-c, $06 desc-c, end-desc
    \ CDC Functional Descriptor - Union
    $24 begin-desc $06 desc-c, first-interface desc-c,
      data-interface desc-c, end-desc
    \ CDC Functional Descriptor - Call Management
    $24 begin-desc $01 desc-c, $01 desc-c, data-interface desc-c, end-desc
    \ Endpoint Descriptor: notification In
    5 begin-desc cdc-notify-ep-in desc-c, $03 desc-c,
      cdc-notify-packet-size desc-c, $00 desc-c,
      $FF desc-c, end-desc
    \ CDC Data Class Interface Descriptor: CDC Data
    4 begin-desc data-interface desc-c, $00 desc-c, $02 desc-c, $0A desc-c,
      $00 desc-c, $00 desc-c, $00 desc-c, end-desc
    \ Endpoint Descriptor: data In - Bulk Transfer Type
    5 begin-desc cdc-data-ep-in desc-c, $02 desc-c,
      cdc-data-packet-size desc-c, $00 desc-c,
      $00 desc-c, end-desc
    \ Endpoint Descriptor: data Out - Bulk Transfer Type
    5 begin-desc cdc-data-ep-out desc-c, $02 desc-c,
      cdc-data-packet-size desc-c, $00 desc-c,
      $00 desc-c, end-desc
  ;

  \ ------------------------------------------------------------------
  \ Class driver hooks and registration
  \ ------------------------------------------------------------------

  \ Called once at USB initialisation
  : init-cdc ( -- )
    init-port-signals
    false line-notification-complete? !
    true usb-special-enabled? !
  ;

  \ Called when the host sets the device configuration
  : configure-cdc ( -- )
    init-cdc-line-coding
    init-cdc-endpoints
    init-line-state-notification
    EP1-to-Pico cdc-data-packet-size usb-receive-data-packet
  ;

  \ Called from the reboot hook, to let the client see the modem drop
  : detach-cdc ( -- )
    init-port-signals
    usb-set-modem-offline
  ;

  \ Register the CDC/ACM class driver with the USB core.  Both of this
  \ class's interfaces have only alternate setting 0, so it needs no
  \ class-set-interface-hook; the core handles SET_INTERFACE for it.
  : register-cdc-class { first-interface -- }
    register-usb-class { driver }
    driver cdc-class-driver !
    first-interface cdc-interface-count driver class-interfaces!
    ['] init-cdc             driver class-init-hook !
    ['] configure-cdc        driver class-configured-hook !
    ['] detach-cdc           driver class-detach-hook !
    ['] cdc-request-to-host  driver class-request-to-host-hook !
    ['] cdc-request-to-pico  driver class-request-to-pico-hook !
    0                        driver class-configured-connected-hook !
    ['] ep1-handler-to-host  cdc-data-ep   register-ep-to-host
    ['] ep1-handler-to-pico  cdc-data-ep   register-ep-to-pico
    ['] ep3-handler-to-host  cdc-notify-ep register-ep-to-host
  ;

end-module
