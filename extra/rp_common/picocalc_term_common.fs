\ Copyright (c) 2025-2026 Travis Bemann
\ Copyright (c) 2026 Ken Mitton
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

begin-module picocalc-term-common

  \ Alternate displays
  defined? st7789v-8-common defined? st7789v-text-common or
  constant use-st7789v?
  defined? ili9341-8-common defined? ili9341-text-common or use-st7789v? not and
  constant use-ili9341?
  defined? st7796s-8-common defined? st7796s-text-common or use-st7789v? not and use-ili9341? not and
  constant use-st7796s?

  \ Select fonts automatically based on what fonts are loaded
  defined? simple-font-4x8 constant use-4x8-font?
  defined? simple-font-5x8 use-4x8-font? not and constant use-5x8-font?
  defined? simple-font-5x8-v2 use-4x8-font? not and use-5x8-font? not and
  constant use-5x8-v2-font?
  defined? simple-font-6x8 use-4x8-font? not and use-5x8-font? not and
  use-5x8-v2-font? not and
  constant use-6x8-font?
  defined? simple-font-6x12 use-4x8-font? not and use-5x8-font? not and
  use-5x8-v2-font? not and use-6x8-font? not and
  constant use-6x12-font?
  defined? simple-font use-4x8-font? not and use-5x8-font? not and
  use-5x8-v2-font? not and use-6x8-font? not and use-6x12-font? not and
  constant use-7x8-font?

  \ Select a core to use for the PicoCalc tasks
  defined? select-picocalc-tasks-core [if]
    select-picocalc-tasks-core constant picocalc-tasks-core
  [else]
    1 constant picocalc-tasks-core
  [then]

  \ Ensure that at least one font is available
  : font-test ( -- )
    use-4x8-font? use-5x8-font? or use-5x8-v2-font? or use-6x8-font? or
    use-6x12-font? or use-7x8-font? or not if
      [: ." no font is available" cr ;] ?raise
    then
  ;
  font-test

  oo import
  picocalc-bios import
  picocalc-sound import
  task import
  lock import
  stream import
  console import

  use-4x8-font? [if]
    simple-font-4x8 import
  [then]
  use-5x8-font? [if]
    simple-font-5x8 import
  [then]
  use-5x8-v2-font? [if]
    simple-font-5x8-v2 import
  [then]
  use-6x8-font? [if]
    simple-font-6x8 import
  [then]
  use-6x12-font? [if]
    simple-font-6x12 import
  [then]
  use-7x8-font? [if]
    simple-font import
  [then]

  defined? pixmap8 [if]
    pixmap8 import
  [else]
    text8 import
  [then]

  \ Color is not 8-bit
  : x-color-not-8-bit ( -- ) ." color is not 8-bit" cr ;
  
  begin-module picocalc-term-common-internal

    \ Initialize the font
    use-4x8-font? [if]
      initializer init-simple-font-4x8
    [then]
    use-5x8-font? [if]
      initializer init-simple-font-5x8
    [then]
    use-5x8-v2-font? [if]
      initializer init-simple-font-5x8-v2
    [then]
    use-6x8-font? [if]
      initializer init-simple-font-6x8
    [then]
    use-6x12-font? [if]
      initializer init-simple-font-6x12
    [then]
    use-7x8-font? [if]
      initializer init-simple-font
    [then]

    \ Font character with
    use-4x8-font? [if]
      4 constant char-width
    [then]
    use-5x8-font? use-5x8-v2-font? or [if]
      5 constant char-width
    [then]
    use-6x8-font? use-6x12-font? or [if]
      6 constant char-width
    [then]
    use-7x8-font? [if]
      7 constant char-width
    [then]

    \ Font character height
    use-6x12-font? [if]
      12 constant char-height
    [else]
      8 constant char-height
    [then]

    \ Display width
    use-st7796s? not [if]
      320 constant display-width
    [else]
      480 constant display-width
    [then]
    
    \ Display height
    use-st7789v? not use-ili9341? not and [if]
      320 constant display-height
    [else]
      240 constant display-height
    [then]
    
    \ Terminal width
    display-width char-width / constant term-width

    \ Terminal height
    display-height char-height / constant term-height

    \ Display SPI device
    1 constant display-spi-device

    \ Display SCK pin
    10 constant display-spi-sck-pin

    \ Display TX pin
    11 constant display-spi-tx-pin

    \ Display CS pin
    13 constant display-spi-cs-pin

    \ Display DC pin
    14 constant display-dc-pin

    \ Display RST pin
    15 constant display-rst-pin

    \ Display backlight pin
    use-st7789v? use-ili9341? or use-st7796s? or [if]
      12 constant display-bl-pin
    [then]
    
    \ Do we invert the display
    use-st7789v? not use-ili9341? not and use-st7796s? not and [if]
      true constant display-invert
    [then]
    
    \ The input stream size
    256 constant input-stream-size

    \ The output stream-size
    256 constant output-stream-size

    \ The input receive buffer size
    64 constant output-recv-buf-size

    \ Input limit
    8 constant input-limit
    
    \ Output limit
    term-width term-height * 2 / 3 * constant output-limit

    \ Attributes
    0 bit constant attr-bold
    1 bit constant attr-dim
    2 bit constant attr-underline
    3 bit constant attr-reverse

    \ The default foreground color
    ansi-term::b-green value default-fg-color

    \ The default background color
    ansi-term::black value default-bk-color
    
    \ The terminal colors
    create term-colors
    0 0 0 rgb8 c, \ black
    191 0 0 rgb8 c, \ red
    0 191 0 rgb8 c, \ green
    191 191 0 rgb8 c, \ yellow
    0 0 191 rgb8 c, \ blue
    191 0 191 rgb8 c, \ magenta
    0 191 191 rgb8 c, \ cyan
    191 191 191 rgb8 c, \ white
    63 63 63 rgb8 c, \ b-black
    255 0 0 rgb8 c, \ b-red
    0 255 0 rgb8 c, \ b-green
    255 255 0 rgb8 c, \ b-yellow
    0 0 255 rgb8 c, \ b-blue
    255 0 255 rgb8 c, \ b-magenta
    0 255 255 rgb8 c, \ b-cyan
    255 255 255 rgb8 c, \ b-white

    \ The current terminal colors
    16 buffer: current-term-colors

    \ Validate a color
    : validate-color { color -- }
      color ansi-term::black >= color ansi-term::white <= and
      color ansi-term::b-black >= color ansi-term::b-white <= and or
      averts ansi-term::x-not-color
    ;

    \ Modify the foreground color based on attributes
    : modify-color { color-const attr -- color-const' }
      attr attr-bold and if
        color-const ansi-term::black >=
        color-const ansi-term::white <= and if
          color-const ansi-term::black - ansi-term::b-black +
        else
          color-const
        then
      else
        attr attr-dim and if
          color-const ansi-term::b-black >=
          color-const ansi-term::b-white <= and if
            color-const ansi-term::b-black - ansi-term::black +
          else
            color-const
          then
        else
          color-const
        then
      then
    ;
    
    \ Get the color index
    : color-index { color-const -- index }
      color-const ansi-term::black >=
      color-const ansi-term::white <= and if
        color-const ansi-term::black -
      else
        color-const ansi-term::b-black >=
        color-const ansi-term::b-white <= and if
          color-const ansi-term::b-black - 8 +
        else
          0
        then
      then
    ;

    \ Get the color
    : get-color ( color-const -- color )
      color-index current-term-colors + c@
    ;

    \ Convert a control character
    : convert-control { c -- c' }
      c $20 >= c $3F <= and if c $20 - exit then
      c $40 >= c $5F <= and if c $40 - exit then
      c $60 >= c $7F <= and if c $60 - exit then
      c
    ;
    
    \ Character constants
    $1B constant escape
    $09 constant tab
    $7F constant delete
    $0A constant linefeed
    $0D constant return
    $08 constant backspace
    $07 constant bell

    \ Tab size (note as implemented this must be a power of two)
    8 constant tab-size

    \ Escape character timeout in ticks
    2500 constant escape-timeout

    \ Visual bell time in milliseconds
    63 constant visual-bell-ms

    \ PicoCalc boot delay in milliseconds
    63 constant boot-delay-ms
    
    \ Flag for if the welcome message has been displayed on the screen yet
    false value picocalc-welcome-displayed

    \ Picocalc welcome message
    : picocalc-welcome ( -- )
      cr ." *** zeptoforth on the PicoCalc ***"
    ;

    \ Saved attention hook
    variable saved-attention-hook

    \ Screenshot flag
    variable global-screenshot-task

    \ The attention handler
    : do-attention ( -- )
      dup [char] s = if
        drop false attention? !
        global-screenshot-task @ ?dup if 0 swap notify then
      else
        saved-attention-hook @ execute
      then
    ;
    
    \ Initialize screenshots
    : init-take-screenshots ( -- )
      0 global-screenshot-task !
      attention-hook @ saved-attention-hook !
      ['] do-attention attention-hook !
    ;
    initializer init-take-screenshots

  end-module> import

  \ Reset the terminal default foreground color
  : reset-term-default-fg-color ( -- ) ansi-term::b-green to default-fg-color ;

  \ Reset the terminal default background color
  : reset-term-default-bk-color ( -- ) ansi-term::black to default-bk-color ;

  \ Reset the terminal default foreground and background colors
  : reset-term-default-colors ( -- )
    reset-term-default-fg-color reset-term-default-bk-color
  ;
  
  \ Reset the terminal colors' RGB8 mappings
  : reset-term-colors-rgb8 ( -- ) term-colors current-term-colors 16 move ;

  \ Reset the terminal colors
  : reset-term-colors ( -- ) reset-term-default-colors reset-term-colors-rgb8 ;
  
  \ Initialize the terminal colors
  initializer reset-term-colors-rgb8

  \ The common PicoCalc terminal class
  <object> begin-class <picocalc-term-common>

    continue-module picocalc-term-common-internal

      \ The keyboard
      <picocalc-bios> class-size member bios-intf

      \ The character matrix
      term-width term-height * cell align member chars-buf

      \ The character attribute matrix
      term-width term-height * cell align member attrs-buf

      \ The character foreground colors matrix
      term-width term-height * cell align member fg-colors-buf

      \ The character background colors matrix
      term-width term-height * cell align member bk-colors-buf

      \ The foreground color
      cell member fg-color
      
      \ The background color
      cell member bk-color

      \ The foreground color is the default color
      cell member fg-color-default

      \ The background color is the default color
      cell member bk-color-default

      \ The attributes
      cell member attrs
      
      \ The cursor x coordinate
      cell member cursor-x

      \ The cursor y coordinate
      cell member cursor-y

      \ Is the cursor visible
      cell member cursor-visible

      \ The saved cursor x coordinate
      cell member saved-cursor-x

      \ The saved cursor y coordinate
      cell member saved-cursor-y

      \ The top margin
      cell member top-margin

      \ The bottom margin
      cell member bottom-margin

      \ Is setting left-right margins enabled
      cell member left-right-margins-enabled

      \ The left margin
      cell member left-margin

      \ The right margin
      cell member right-margin

      \ The terminal input task
      cell member input-task
      
      \ The terminal input mailbox
      cell member input-mailbox

      \ The terminal output task
      cell member output-task

      \ The terminal screenshot task
      cell member screenshot-task

      \ The terminal screenshot mailbox
      cell member screenshot-mailbox

      \ Visual bell enabled
      cell member visual-bell-enabled

      \ Audible bell enabled
      cell member audible-bell-enabled

      \ Screenshot hook
      cell member screenshot-hook

      \ The terminal lock
      lock-size member term-lock

      \ The raw key lock
      lock-size member raw-key-lock

      \ The input stream
      input-stream-size stream-size member input-stream

      \ The output stream
      output-stream-size stream-size member output-stream

      \ The input receive buffer
      output-recv-buf-size cell align member output-recv-buf

      \ Run the terminal input
      method run-input ( self -- )
      
      \ Run the terminal output
      method run-output ( self -- )

      \ Run the terminal screenshots
      method run-screenshot ( self -- )

      \ Start the terminal emulator tasks
      method start-term-task ( self -- )

      \ Update the display
      method do-update-display ( self -- )

      \ Take a screenshot
      method handle-screenshot ( self -- )

      \ Check whether the margins are maximal
      method max-margins? ( self -- max? )

      \ Check whether the left-right margins are maximal
      method max-left-right-margins? ( self -- max? )
      
      \ Draw the cursor
      method draw-cursor ( self -- )

      \ Clear the cursor
      method clear-cursor ( self -- )

      \ Draw a character with or without a cursor
      method draw-char-with-cursor ( cursor? x y self -- )
    
      \ Draw a character
      method draw-char ( x y self -- )

      \ Scroll up by a number of lines
      method scroll-up ( lines self -- )

      \ Scroll down by a number of lines
      method scroll-down ( lines self -- )

      \ Display a bell
      method display-bell ( self -- )

      \ Invert the display
      method invert-display ( self -- )
      
      \ Handle a normal key
      method handle-normal-key ( c self -- )

      \ Handle a control key
      method handle-ctrl-key ( c self -- )

      \ Handle an alt key
      method handle-alt-key ( c self -- )

      \ Handle a control-alt key
      method handle-ctrl-alt-key ( c self -- )
      
      \ Handle input
      method handle-input ( self -- )

      \ Handle output
      method handle-output ( self -- )

      \ Handle an escape
      method handle-escape ( self -- )

      \ Handle a bell
      method handle-bell ( self -- )
      
      \ Parse an escape
      method parse-escape ( addr bytes self -- )

      \ Parse a decimal number in a string
      method parse-dec ( default addr bytes self -- u size found? )
      
      \ Handle showing the cursor
      method handle-show-cursor ( self -- )

      \ Handle hiding the cursor
      method handle-hide-cursor ( self -- )

      \ Handle enabling setting left-right margins
      method handle-enable-set-left-right-margins ( self -- )

      \ Handle disabling setting left-right margins
      method handle-disable-set-left-right-margins ( self -- )
      
      \ Handle saving the cursor
      method handle-save-cursor ( self -- )

      \ Handle restoring the cursor
      method handle-restore-cursor ( self -- )

      \ Handle querying the cursor position
      method handle-query-cursor-position ( self -- )

      \ Handle moving the cursor up
      method handle-cursor-up ( addr bytes self -- )

      \ Handle moving the cursor down
      method handle-cursor-down ( addr bytes self -- )

      \ Handle moving the cursor forward
      method handle-cursor-forward ( addr bytes self -- )

      \ Handle moving the cursor back
      method handle-cursor-back ( addr bytes self -- )

      \ Handle moving the cursor to the start of a following line
      method handle-cursor-next-line ( addr bytes self -- )

      \ Handle moving the cursor to the start of a preceding line
      method handle-cursor-prev-line ( addr bytes self -- )

      \ Handle moving the cursor to a column
      method handle-horiz-abs ( addr bytes self -- )

      \ Handle setting the cursor position
      method handle-cursor-pos ( addr bytes self -- )

      \ Handle erasing in the display
      method handle-erase-in-display ( addr bytes self -- )

      \ Erase a character
      method erase-char ( x y self -- )

      \ Handle erasing down
      method handle-erase-down ( self -- )

      \ Handle erasing up
      method handle-erase-up ( self -- )

      \ Handle erasing the screen
      method handle-erase-screen ( self -- )
    
      \ Handle erasing in the line
      method handle-erase-in-line ( addr bytes self -- )

      \ Handle erasing to the right
      method handle-erase-right ( self -- )

      \ Handle erasing to the left
      method handle-erase-left ( self -- )

      \ Handle erasing the current line
      method handle-erase-line ( self -- )

      \ Handle scrolling up
      method handle-scroll-up ( addr bytes self -- )

      \ Handle scrolling down
      method handle-scroll-down ( addr bytes self -- )

      \ Parse the text color and style
      method parse-color-style ( addr bytes self -- )
      
      \ Handle setting top and bottom margins
      method handle-set-top-bottom-margins ( addr bytes self -- )

      \ Handle setting left and right margins
      method handle-set-left-right-margins ( addr bytes self -- )
      
      \ Handle setting the text color and style
      method handle-color-style ( style self -- )

      \ Handle setting the foreground color
      method handle-fg-color ( color self -- )

      \ Handle setting the background color
      method handle-bk-color ( color self -- )

      \ Handle resetting the color and stle
      method handle-reset-color-style ( self -- )

      \ Handle setting bold style
      method handle-bold ( self -- )

      \ Handle setting dim style
      method handle-dim ( self -- )

      \ Handle setting underlined style
      method handle-underline ( self -- )

      \ Handle setting reversed style
      method handle-reverse ( self -- )

      \ Handle setting normal style
      method handle-normal ( self -- )

      \ Handle setting non-underlined style
      method handle-not-underline ( self -- )

      \ Handle setting non-reversed style
      method handle-not-reverse ( self -- )

      \ Handle setting the default foreground color
      method handle-default-fg-color ( self -- )

      \ Handle setting the default background color
      method handle-default-bk-color ( self -- )

      \ Handle a carriage return
      method handle-return ( self -- )

      \ Handle a linefeed
      method handle-linefeed ( self -- )

      \ Handle a backspace
      method handle-backspace ( self -- )

      \ Handle a tab
      method handle-tab ( self -- )

      \ Handle an ordinary character
      method handle-char ( c self -- )

      \ Input a string
      method input-string ( c-addr u self -- )

      \ Handle break
      method handle-break ( self -- )

      \ Handle control-break
      method handle-control-break ( self -- )
      
    end-module

    \ Initialize the PicoCalc terminal
    method init-term ( self -- )
    
    \ Carry out an operation with the PicoCalc terminal locked. Note that
    \ executing operations that print to the PicoCalc terminal should be avoided
    \ because they may block indefinitely.
    method do-with-term-lock ( xt self -- )

    \ Carry out setting visual bell enabled
    method do-visual-bell-enabled! ( enabled self -- )

    \ Carry out getting visual bell enabled
    method do-visual-bell-enabled@ ( self -- enabled )

    \ Carry out setting audible bell enabled
    method do-audible-bell-enabled! ( enabled self -- )

    \ Carry out getting audible bell enabled
    method do-audible-bell-enabled@ ( self -- enabled )

    \ Carry out setting the screenshot hook
    method do-screenshot-hook! ( xt self -- )

    \ Carry out getting the screenshot hook
    method do-screenshot-hook@ ( self -- xt )

    \ Carry out setting raw keys enabled
    method do-raw-keys-enabled! ( enabled self -- )

    \ Carry out getting raw keys enabled
    method do-raw-keys-enabled@ ( self -- enabled )

    \ Get whether a raw key is available
    method do-raw-key>? ( self -- available )

    \ Get a raw key
    method do-raw-key> ( self -- attributes key )
    
    \ Inject a keycode
    method inject-keycode ( keycode self -- )

    \ Read the battery
    method do-read-battery ( self -- val )

    \ Set the backlight
    method do-set-backlight ( val self -- val' )

    \ Read the backlight
    method do-read-backlight ( self -- val )
    
    \ Set the keyboard backlight
    method do-set-kbd-backlight ( val self -- val' )

    \ Read the keyboard backlight
    method do-read-kbd-backlight ( self -- val )

    \ Test the output stream for room for a byte
    method >term? ( self -- room? )

    \ Enqueue a byte to the output stream
    method >term ( c self -- )

    \ Type to the output stream
    method type-term ( addr bytes self -- )

    \ Test the input stream for availability of a byte
    method term>? ( self -- available? )

    \ Dequeue a byte from the input stream
    method term> ( self -- c )

    \ Dequeue a string into a buffer into the input stream
    method accept-raw-term ( addr bytes delimiter self -- )

    \ Flush the output stream
    method flush-term ( self -- )

    \ Refresh the terminal
    method do-refresh-term ( self -- )

    \ Update the default foreground color
    method update-default-fg-color ( self -- )

    \ Update the default background color
    method update-default-bk-color ( self -- )
    
  end-class

  \ Implement the common PicoCalc terminal class
  <picocalc-term-common> begin-implement

    \ Constructor
    :noname { self -- }
      self <object>->new
      0 self input-task !
      0 self input-mailbox !
      0 self output-task !
      0 self screenshot-task !
      0 self screenshot-mailbox !
      0 self screenshot-hook !
      default-fg-color self fg-color !
      default-bk-color self bk-color !
      true self fg-color-default !
      true self bk-color-default !
      false self visual-bell-enabled !
      false self audible-bell-enabled !
      0 self attrs !
      0 self cursor-x !
      0 self cursor-y !
      true self cursor-visible !
      0 self saved-cursor-x !
      0 self saved-cursor-y !
      0 self top-margin !
      term-height 1- self bottom-margin !
      false self left-right-margins-enabled !
      0 self left-margin !
      term-width 1- self right-margin !
    ; define new

    \ Initialize the PicoCalc terminal
    :noname { self -- }
      <picocalc-bios> self bios-intf init-object
      self term-lock init-lock
      self raw-key-lock init-lock
      input-stream-size self input-stream init-stream
      output-stream-size self output-stream init-stream
      self chars-buf [ term-width term-height * ] literal $20 fill
      self attrs-buf [ term-width term-height * ] literal 0 fill
      self fg-colors-buf [ term-width term-height * ] literal
      default-fg-color fill
      self bk-colors-buf [ term-width term-height * ] literal
      default-bk-color fill
    ; define init-term

    \ Start the terminal emulator task
    :noname { self -- }
      picocalc-tasks-core self bios-intf init-picocalc-bios
      self 1 ['] run-input 320 128 768 picocalc-tasks-core spawn-on-core
      self input-task !
      c" term-input" self input-task @ task-name!
      self input-mailbox 1 self input-task @ config-notify
      self input-task @ run
      self 1 ['] run-output 1536 256 1024 picocalc-tasks-core spawn-on-core
      self output-task !
      c" term-output" self output-task @ task-name!
      self output-task @ run
      self 1 ['] run-screenshot 1536 256 1536 picocalc-tasks-core spawn-on-core
      self screenshot-task !
      c" term-screenshot" self screenshot-task @ task-name!
      self screenshot-mailbox 1 self screenshot-task @ config-notify
      self screenshot-task @ run
      self screenshot-task @ global-screenshot-task !
    ; define start-term-task

    \ Inject a keycode
    :noname ( keycode self -- )
      bios-intf picocalc-bios::inject-keycode
    ; define inject-keycode

    \ Read the battery
    :noname ( self -- val )
      bios-intf picocalc-bios::read-battery
    ; define do-read-battery

    \ Set the backlight
    :noname ( val self -- val' )
      bios-intf picocalc-bios::set-backlight
    ; define do-set-backlight

    \ Read the backlight
    :noname ( self -- val )
      bios-intf picocalc-bios::read-backlight
    ; define do-read-backlight
    
    \ Set the keyboard backlight
    :noname ( val self -- val' )
      bios-intf picocalc-bios::set-kbd-backlight
    ; define do-set-kbd-backlight

    \ Read the keyboard backlight
    :noname ( self -- val )
      bios-intf picocalc-bios::read-kbd-backlight
    ; define do-read-kbd-backlight

    \ Run the PicoCalc terminal input
    :noname { self -- } begin self handle-input pause again ; define run-input
    
    \ Run the PicoCalc terminal output
    :noname { self -- } begin self handle-output pause again ; define run-output

    \ Run the PicoCalc terminal screenshotting
    :noname { self -- }
      begin 0 wait-notify drop self handle-screenshot again
    ; define run-screenshot

    \ Take a screenshot
    :noname { self -- }
      self [: { self }
        self invert-display
        self do-update-display
        visual-bell-ms ms
        self invert-display
        self do-update-display
      ;] self do-with-term-lock
      self screenshot-hook @ ?execute
    ; define handle-screenshot
    
    \ Handle a normal key
    :noname { c self -- }
      attention? @ if
        c KEY_ESC = if $1B to c then
        c $80 < if c [: attention-hook @ ?execute ;] try drop then
      else
        c linefeed = if s\" \r" self input-string exit then
        c backspace = if s\" \x7F" self input-string exit then
        c KEY_ESC = if s\" \x1B" self input-string 100 ms exit then
        c KEY_F1 = if s\" \x1B\x4F\x50" self input-string exit then
        c KEY_F2 = if s\" \x1B\x4F\x51" self input-string exit then
        c KEY_F3 = if s\" \x1B\x4F\x52" self input-string exit then
        c KEY_F4 = if s\" \x1B\x4F\x53" self input-string exit then
        c KEY_F5 = if s\" \x1B\x5B\x31\x35\x7E" self input-string exit then
        c KEY_F6 = if s\" \x1B\x5B\x31\x37\x7E" self input-string exit then
        c KEY_F7 = if s\" \x1B\x5B\x31\x38\x7E" self input-string exit then
        c KEY_F8 = if s\" \x1B\x5B\x31\x39\x7E" self input-string exit then
        c KEY_F9 = if s\" \x1B\x5B\x32\x30\x7E" self input-string exit then
        c KEY_F10 = if s\" \x1B\x5B\x32\x31\x7E" self input-string exit then
        c KEY_UP = if s\" \x1B\x5B\x41" self input-string exit then
        c KEY_DOWN = if s\" \x1B\x5B\x42" self input-string exit then
        c KEY_RIGHT = if s\" \x1B\x5B\x43" self input-string exit then
        c KEY_LEFT = if s\" \x1B\x5B\x44" self input-string exit then
        c KEY_BREAK = if self handle-break exit then
        c KEY_INSERT = if s\" \x1B\x5B\x32\x7E" self input-string exit then
        c KEY_HOME = if s\" \x1B\x5B\x48" self input-string exit then
        c KEY_DEL = if s\" \x1B\x5B\x33\x7E" self input-string exit then
        c KEY_END = if s\" \x1B\x5B\x46" self input-string exit then
        c KEY_PUP = if s\" \x1B\x5B\x35\x7E" self input-string exit then
        c KEY_PDOWN = if s\" \x1B\x5B\x36\x7E" self input-string exit then
        c $7F < if c { W^ c } c 1 self input-string then
      then
    ; define handle-normal-key

    \ Handle a control key
    :noname { c self -- }
      attention? @ if
        c KEY_ESC = if $1B to c then
        c $80 < if
          c convert-control [: attention-hook @ ?execute ;] try drop
        then
      else
        c linefeed = if s\" \r" self input-string exit then
        c backspace = if s\" \x08" self input-string exit then
        c KEY_ESC = if s\" \x00" self input-string 100 ms exit then
        c KEY_F1 = if s\" \x1B\x5B\x31\x3B\x35\x50" self input-string exit then
        c KEY_F2 = if s\" \x1B\x5B\x31\x3B\x35\x51" self input-string exit then
        c KEY_F3 = if s\" \x1B\x5B\x31\x3B\x35\x52" self input-string exit then
        c KEY_F4 = if s\" \x1B\x5B\x31\x3B\x35\x53" self input-string exit then
        c KEY_F5 = if
          s\" \x1B\x5B\x31\x35\x3B\x35\x7E" self input-string exit
        then
        c KEY_F6 = if
          s\" \x1B\x5B\x31\x37\x3B\x35\x7E" self input-string exit
        then
        c KEY_F7 = if
          s\" \x1B\x5B\x31\x38\x3B\x35\x7E" self input-string exit
        then
        c KEY_F8 = if
          s\" \x1B\x5B\x31\x39\x3B\x35\x7E" self input-string exit
        then
        c KEY_F9 = if
          s\" \x1B\x5B\x32\x30\x3B\x35\x7E" self input-string exit
        then
        c KEY_F10 = if
          s\" \x1B\x5B\x32\x31\x3B\x35\x7E" self input-string exit
        then
        c KEY_UP = if
          s\" \x1B\x5B\x31\x3B\x35\x41" self input-string exit
        then
        c KEY_DOWN = if
          s\" \x1B\x5B\x31\x3B\x35\x42" self input-string exit
        then
        c KEY_RIGHT = if
          s\" \x1B\x5B\x31\x3B\x35\x43" self input-string exit
        then
        c KEY_LEFT = if
          s\" \x1B\x5B\x31\x3B\x35\x44" self input-string exit
        then
        c KEY_BREAK = if self handle-control-break exit then
        c KEY_INSERT = if
          s\" \x1B\x5B\x32\x3B\x35\x7E" self input-string exit
        then
        c KEY_HOME = if
          s\" \x1B\x5B\x31\x3B\x35\x48" self input-string exit
        then
        c KEY_DEL = if s\" \x1B\x5B\x33\x3B\x35\x7E" self input-string exit then
        c KEY_END = if s\" \x1B\x5B\x31\x3B\x35\x46" self input-string exit then
        c KEY_PUP = if s\" \x1B\x5B\x35\x3B\x35\x7E" self input-string exit then
        c KEY_PDOWN = if
          s\" \x1B\x5B\x36\x3B\x35\x7E" self input-string exit
        then
        c $7F < if
          c convert-control { W^ c } c 1 self input-string
        then
      then
    ; define handle-ctrl-key

    \ Handle an alt key
    :noname { c self -- }
      attention? @ not if
        c linefeed = if s\" \r" self input-string exit then
        c backspace = if s\" \x1B\x7F" self input-string exit then
        c KEY_ESC = if s\" \x1B\x1B" self input-string 100 ms exit then
        c KEY_F1 = if s\" \x1B\x5B\x31\x3B\x33\x50" self input-string exit then
        c KEY_F2 = if s\" \x1B\x5B\x31\x3B\x33\x51" self input-string exit then
        c KEY_F3 = if s\" \x1B\x5B\x31\x3B\x33\x52" self input-string exit then
        c KEY_F4 = if s\" \x1B\x5B\x31\x3B\x33\x53" self input-string exit then
        c KEY_F5 = if
          s\" \x1B\x5B\x31\x35\x3B\x33\x7E" self input-string exit
        then
        c KEY_F6 = if
          s\" \x1B\x5B\x31\x37\x3B\x33\x7E" self input-string exit
        then
        c KEY_F7 = if
          s\" \x1B\x5B\x31\x38\x3B\x33\x7E" self input-string exit
        then
        c KEY_F8 = if
          s\" \x1B\x5B\x31\x39\x3B\x33\x7E" self input-string exit
        then
        c KEY_F9 = if
          s\" \x1B\x5B\x32\x30\x3B\x33\x7E" self input-string exit
        then
        c KEY_F10 = if
          s\" \x1B\x5B\x32\x31\x3B\x33\x7E" self input-string exit
        then
        c KEY_UP = if
          s\" \x1B\x5B\x31\x3B\x33\x41" self input-string exit
        then
        c KEY_DOWN = if
          s\" \x1B\x5B\x31\x3B\x33\x42" self input-string exit
        then
        c KEY_RIGHT = if
          s\" \x1B\x5B\x31\x3B\x33\x43" self input-string exit
        then
        c KEY_LEFT = if
          s\" \x1B\x5B\x31\x3B\x33\x44" self input-string exit
        then
        c KEY_BREAK = if self handle-break exit then
        c KEY_INSERT = if
          s\" \x1B\x5B\x32\x3B\x33\x7E" self input-string exit
        then
        c KEY_HOME = if
          s\" \x1B\x5B\x31\x3B\x33\x48" self input-string exit
        then
        c KEY_DEL = if s\" \x1B\x5B\x33\x3B\x33\x7E" self input-string exit then
        c KEY_END = if s\" \x1B\x5B\x31\x3B\x33\x46" self input-string exit then
        c KEY_PUP = if s\" \x1B\x5B\x35\x3B\x33\x7E" self input-string exit then
        c KEY_PDOWN = if
          s\" \x1B\x5B\x36\x3B\x33\x7E" self input-string exit
        then
        c $7F < if c 8 lshift $1B or { W^ c } c 2 self input-string then
      then
    ; define handle-alt-key

    \ Handle a control-alt key
    :noname { c self -- }
      attention? @ not if
        c linefeed = if s\" \x1B\r" self input-string exit then
        c backspace = if s\" \x1B\x08" self input-string exit then
        c KEY_ESC = if s\" \x1B\x00" self input-string 100 ms exit then
        c KEY_F1 = if s\" \x1B\x5B\x31\x3B\x37\x50" self input-string exit then
        c KEY_F2 = if s\" \x1B\x5B\x31\x3B\x37\x51" self input-string exit then
        c KEY_F3 = if s\" \x1B\x5B\x31\x3B\x37\x52" self input-string exit then
        c KEY_F4 = if s\" \x1B\x5B\x31\x3B\x37\x53" self input-string exit then
        c KEY_F5 = if
          s\" \x1B\x5B\x31\x35\x3B\x37\x7E" self input-string exit
        then
        c KEY_F6 = if
          s\" \x1B\x5B\x31\x37\x3B\x37\x7E" self input-string exit
        then
        c KEY_F7 = if
          s\" \x1B\x5B\x31\x38\x3B\x37\x7E" self input-string exit
        then
        c KEY_F8 = if
          s\" \x1B\x5B\x31\x39\x3B\x37\x7E" self input-string exit
        then
        c KEY_F9 = if
          s\" \x1B\x5B\x32\x30\x3B\x37\x7E" self input-string exit
        then
        c KEY_F10 = if
          s\" \x1B\x5B\x32\x31\x3B\x37\x7E" self input-string exit
        then
        c KEY_UP = if
          s\" \x1B\x5B\x31\x3B\x37\x41" self input-string exit
        then
        c KEY_DOWN = if
          s\" \x1B\x5B\x31\x3B\x37\x42" self input-string exit
        then
        c KEY_RIGHT = if
          s\" \x1B\x5B\x31\x3B\x37\x43" self input-string exit
        then
        c KEY_LEFT = if
          s\" \x1B\x5B\x31\x3B\x37\x44" self input-string exit
        then
        c KEY_BREAK = if self handle-control-break exit then
        c KEY_INSERT = if
          s\" \x1B\x5B\x32\x3B\x37\x7E" self input-string exit
        then
        c KEY_HOME = if
          s\" \x1B\x5B\x31\x3B\x37\x48" self input-string exit
        then
        c KEY_DEL = if s\" \x1B\x5B\x33\x3B\x37\x7E" self input-string exit then
        c KEY_END = if s\" \x1B\x5B\x31\x3B\x37\x46" self input-string exit then
        c KEY_PUP = if s\" \x1B\x5B\x35\x3B\x37\x7E" self input-string exit then
        c KEY_PDOWN = if
          s\" \x1B\x5B\x36\x3B\x37\x7E" self input-string exit
        then
        c $7F < if
          c convert-control 8 lshift $1B or { W^ c } c 2 self input-string
        then
      then
    ; define handle-ctrl-alt-key

    \ Handle input
    :noname { self -- }
      self bios-intf picocalc-raw-keys@ if 0 wait-notify-indefinite drop then
      self bios-intf picocalc-keys> { attrs c }
      attrs 0= if
        c self handle-normal-key
      else
        attrs ATTR_CTRL = if
          c self handle-ctrl-key
        else
          attrs ATTR_ALT = if
            c self handle-alt-key
          else
            attrs [ ATTR_CTRL ATTR_ALT or ] literal = if
              c self handle-ctrl-alt-key
            then
          then
        then
      then
    ; define handle-input

    \ Handle break
    :noname { self -- }
      [: attention-start-hook @ ?execute ;] try drop
    ; define handle-break

    \ Handle control-break
    :noname { self -- }
      reboot
    ; define handle-control-break
    
    \ Handle output
    :noname { self -- }
      false { updated }
      output-limit { countdown }
      begin
        0 { W^ buf }
        countdown 0> if
          output-limit countdown = if
            buf 1 self output-stream recv-stream 0<>
          else
            buf 1 self output-stream recv-stream-no-block 0<>
          then
        else
          false
        then if
          updated not if
            self term-lock claim-lock
            self clear-cursor
            true to updated
          then
          
          buf c@ case
            escape of self handle-escape endof
            return of self handle-return endof
            linefeed of self handle-linefeed endof
            backspace of self handle-backspace endof
            tab of self handle-tab endof
            bell of self handle-bell endof
            dup self handle-char
          endcase

          -1 +to countdown
          
          false
        else
          updated if
            self draw-cursor
            self do-update-display
            self term-lock release-lock
          then
          true
        then
      until
    ; define handle-output

    \ Handle an escape
    :noname ( self -- )
      [: { self }
        systick::systick-counter { start-time }
        begin
          self [: { self }
            self output-recv-buf output-recv-buf-size
            self output-stream peek-stream { size }
            size 0> if
              self output-recv-buf c@ [char] [ = if
                false 0 { found found-size }
                size 0 ?do
                  self output-recv-buf i + c@
                  dup [char] A >= over [char] Z <= and
                  swap dup [char] a >= swap [char] z <= and or  if
                    i 1+ to found-size
                    true to found
                    leave
                  then
                loop
                found if
                  self output-recv-buf found-size self parse-escape
                  found-size self output-stream skip-stream drop
                then
                found
              else
                true
              then
            else
              false
            then
          ;]
          escape-timeout systick::systick-counter start-time - - 0 max
          task::with-timeout
        until
      ;] try dup ['] task::x-timed-out = if 2drop 0 then ?raise
    ; define handle-escape

    \ Parse an escape
    :noname { addr bytes self -- }

      \ DEBUG
      \      addr bytes [: over + dump flush-console ;] console::with-serial-output
      \ END DEBUG
      
      addr bytes s" [?25h" equal-strings? if self handle-show-cursor exit then
      addr bytes s" [?25l" equal-strings? if self handle-hide-cursor exit then
      addr bytes s" [?69h" equal-strings? if
        self handle-enable-set-left-right-margins exit
      then
      addr bytes s" [?69l" equal-strings? if
        self handle-disable-set-left-right-margins exit
      then
      addr bytes s" [s" equal-strings? if self handle-save-cursor exit then
      addr bytes s" [u" equal-strings? if self handle-restore-cursor exit then
      addr bytes s" [6n" equal-strings? if
        self handle-query-cursor-position exit
      then
      addr bytes 1- + c@ { last-char }

      last-char [char] A = if addr bytes self handle-cursor-up exit then
      last-char [char] B = if addr bytes self handle-cursor-down exit then
      last-char [char] C = if addr bytes self handle-cursor-forward exit then
      last-char [char] D = if addr bytes self handle-cursor-back exit then
      last-char [char] E = if addr bytes self handle-cursor-next-line exit then
      last-char [char] F = if addr bytes self handle-cursor-prev-line exit then
      last-char [char] G = if addr bytes self handle-horiz-abs exit then
      last-char [char] H = if addr bytes self handle-cursor-pos exit then
      last-char [char] J = if addr bytes self handle-erase-in-display exit then
      last-char [char] K = if addr bytes self handle-erase-in-line exit then
      last-char [char] S = if addr bytes self handle-scroll-up exit then
      last-char [char] T = if addr bytes self handle-scroll-down exit then
      last-char [char] f = if addr bytes self handle-cursor-pos exit then
      last-char [char] r = if
        addr bytes self handle-set-top-bottom-margins exit
      then
      last-char [char] s = if
        addr bytes self handle-set-left-right-margins exit
      then
      last-char [char] m = if addr bytes self parse-color-style exit then
    ; define parse-escape

    \ Parse a decimal number in a string
    :noname { default addr bytes self -- u size }
      0 true { offset searching? }
      begin offset bytes < searching? and while
        addr offset + c@ dup [char] 0 >= swap [char] 9 <= and if
          1 +to offset
        else
          false to searching?
        then
      repeat
      offset 0<> if
        addr offset parse-integer drop offset
      else
        default 0
      then
    ; define parse-dec

    \ Handle showing the cursor
    :noname { self -- }
      true self cursor-visible !
    ; define handle-show-cursor
    
    \ Handle hiding the cursor
    :noname { self -- }
      false self cursor-visible !
    ; define handle-hide-cursor

    \ Handle enabling setting left-right margins
    :noname { self -- }
      true self left-right-margins-enabled !
    ; define handle-enable-set-left-right-margins

    \ Handle disabling setting left-right margins
    :noname { self -- }
      false self left-right-margins-enabled !
      0 self left-margin !
      [ term-width 1- ] literal self right-margin !
    ; define handle-disable-set-left-right-margins

    \ Handle saving the cursor
    :noname { self -- }
      self cursor-x @ self saved-cursor-x !
      self cursor-y @ self saved-cursor-y !
    ; define handle-save-cursor
    
    \ Handle restoring the cursor
    :noname { self -- }
      self saved-cursor-x @ self cursor-x !
      self saved-cursor-y @ self cursor-y !
    ; define handle-restore-cursor
    
    \ Handle querying the cursor position
    :noname ( self -- )
      base @ { saved-base }
      [: { self }
        10 base !
        escape self output-recv-buf c!
        [char] [ self output-recv-buf 1+ c!
        self output-recv-buf 2 + self cursor-y @ 1+ format-integer nip { size }
        [char] ; self output-recv-buf size 2 + + c!
        self output-recv-buf size 3 + + self cursor-x @ 1+ format-integer nip
        +to size
        [char] R self output-recv-buf size 3 + + c!
        self output-recv-buf size 4 + self input-string
      ;] try
      saved-base base !
      ?raise
    ; define handle-query-cursor-position
    
    \ Handle moving the cursor up
    :noname { addr bytes self -- }
      1 addr 1+ bytes 1- self parse-dec bytes 2 - = if
        negate self cursor-y @ + 0 max self cursor-y !
      else
        drop
      then
    ; define handle-cursor-up
    
    \ Handle moving the cursor down
    :noname { addr bytes self -- }
      1 addr 1+ bytes 1- self parse-dec bytes 2 - = if
        self cursor-y @ + [ term-height 1- ] literal min self cursor-y !
      else
        drop
      then
    ; define handle-cursor-down
    
    \ Handle moving the cursor forward
    :noname { addr bytes self -- }
      1 addr 1+ bytes 1- self parse-dec bytes 2 - = if
        self cursor-x @ + [ term-width 1- ] literal min self cursor-x !
      else
        drop
      then
    ; define handle-cursor-forward
    
    \ Handle moving the cursor back
    :noname { addr bytes self -- }
      1 addr 1+ bytes 1- self parse-dec bytes 2 - = if
        negate self cursor-x @ + 0 max self cursor-x !
      else
        drop
      then
    ; define handle-cursor-back
    
    \ Handle moving the cursor to the start of a following line
    :noname { addr bytes self -- }
      1 addr 1+ bytes 1- self parse-dec bytes 2 - = if
        0 self cursor-x !
        self cursor-y @ + [ term-height 1- ] literal min self cursor-y !
      else
        drop
      then
    ; define handle-cursor-next-line
    
    \ Handle moving the cursor to the start of a preceding line
    :noname { addr bytes self -- }
      1 addr 1+ bytes 1- self parse-dec bytes 2 - = if
        0 self cursor-x !
        negate self cursor-y @ + 0 max self cursor-y !
      else
        drop
      then
    ; define handle-cursor-prev-line
    
    \ Handle moving the cursor to a column
    :noname { addr bytes self -- }
      1 addr 1+ bytes 1- self parse-dec bytes 2 - = if
        1- 0 max [ term-width 1- ] literal min self cursor-x !
      else
        drop
      then
    ; define handle-horiz-abs
    
    \ Handle setting the cursor position
    :noname { addr bytes self -- }
      1 addr 1+ bytes 1- self parse-dec { row row-bytes }
      addr 1+ row-bytes + c@ [char] ; = if
        1 addr 2 + row-bytes + bytes 2 - row-bytes - self parse-dec
        { col col-bytes }
        bytes 2 - row-bytes - col-bytes - 1 = if
          col 1- 0 max [ term-width 1- ] literal min self cursor-x !
          row 1- 0 max [ term-height 1- ] literal min self cursor-y !
        then
      else
        bytes 1- row-bytes - 1 = if
          0 self cursor-x !
          row 1- 0 max [ term-height 1- ] literal min self cursor-y !
        then
      then
    ; define handle-cursor-pos

    \ Handle setting top and bottom margins
    :noname { addr bytes self -- }
      1 addr 1+ bytes 1- self parse-dec { top top-bytes }
      addr 1+ top-bytes + c@ [char] ; = if
        1 addr 2 + top-bytes + bytes 2 - top-bytes - self parse-dec
        { bottom bottom-bytes }
        bytes 2 - top-bytes - bottom-bytes - 1 = if
          bottom 1- 0 max [ term-height 1- ] literal min to bottom
          top 1- 0 max [ term-height 1- ] literal min self top-margin !
          self top-margin @ bottom max self bottom-margin !
          0 self cursor-x !
          0 self cursor-y !
        then
      then
    ; define handle-set-top-bottom-margins

    \ Handle setting left and right margins
    :noname { addr bytes self -- }
      1 addr 1+ bytes 1- self parse-dec { left left-bytes }
      addr 1+ left-bytes + c@ [char] ; = if
        1 addr 2 + left-bytes + bytes 2 - left-bytes - self parse-dec
        { right right-bytes }
        bytes 2 - left-bytes - right-bytes - 1 = if
          right 1- 0 max [ term-width 1- ] literal min to right
          left 1- 0 max [ term-width 1- ] literal min self left-margin !
          self left-margin @ right max self right-margin !
          0 self cursor-x !
          0 self cursor-y !
        then
      then
    ; define handle-set-left-right-margins

    \ Handle erasing in the display
    :noname { addr bytes self -- }
      0 addr 1+ bytes 1- self parse-dec bytes 2 - = if
        case
          0 of self handle-erase-down endof
          1 of self handle-erase-up endof
          2 of self handle-erase-screen endof
        endcase
      else
        drop
      then
    ; define handle-erase-in-display

    \ Erase a character
    :noname { x y self -- }
      term-width y * x + { offset }
      $20 self chars-buf offset + dup { char-addr } c@ <>
      0 self attrs-buf offset + dup { attrs-addr } c@ <> or
      self fg-color @ dup { fg-color }
      self fg-colors-buf offset + dup { fg-color-addr } c@ <> or
      self bk-color @ dup { bk-color }
      self bk-colors-buf offset + dup { bk-color-addr } c@ <> or if
        $20 char-addr c!
        fg-color fg-color-addr c!
        bk-color bk-color-addr c!
        0 attrs-addr c!
        x y self draw-char
      then
    ; define erase-char
    
    \ Handle erasing down
    :noname { self -- }
      term-height self cursor-y @ 1+ ?do
        term-width 0 ?do i j self erase-char loop
      loop
    ; define handle-erase-down

    \ Handle erasing up
    :noname { self -- }
      self cursor-y @ 0 ?do
        term-width 0 ?do i j self erase-char loop
      loop
    ; define handle-erase-up

    \ Handle erasing the screen
    :noname { self -- }
      term-height 0 ?do
        term-width 0 ?do i j self erase-char loop
      loop
    ; define handle-erase-screen
    
    \ Handle erasing in the line
    :noname { addr bytes self -- }
      0 addr 1+ bytes 1- self parse-dec bytes 2 - = if
        case
          0 of self handle-erase-right endof
          1 of self handle-erase-left endof
          2 of self handle-erase-line endof
        endcase
      else
        drop
      then
    ; define handle-erase-in-line

    \ Handle erasing to the right
    :noname { self -- }
      self cursor-y @ { y }
      term-width self cursor-x @ ?do i y self erase-char loop
    ; define handle-erase-right

    \ Handle erasing to the left
    :noname { self -- }
      self cursor-y @ { y }
      self cursor-x @ 0 ?do i y self erase-char loop
    ; define handle-erase-left

    \ Handle erasing the current line
    :noname { self -- }
      self cursor-y @ { y }
      term-width 0 ?do i y self erase-char loop
    ; define handle-erase-line
    
    \ Handle scrolling up
    :noname { addr bytes self -- }
      1 addr 1+ bytes 1- self parse-dec bytes 2 - = if
        self scroll-up
      else
        drop
      then
    ; define handle-scroll-up
    
    \ Handle scrolling down
    :noname { addr bytes self -- }
      1 addr 1+ bytes 1- self parse-dec bytes 2 - = if
        self scroll-down
      else
        drop
      then
    ; define handle-scroll-down
    
    \ Parse the text color and style
    :noname { addr bytes self -- }
      1 +to addr
      -1 +to bytes
      addr bytes { valid-addr valid-bytes }
      begin valid-bytes 0> while
        0 valid-addr valid-bytes self parse-dec { style style-bytes }
        style-bytes 0= valid-bytes 1 = and if
          1 +to style-bytes
        else
          style-bytes valid-bytes 1- < if
            valid-addr style-bytes + c@ [char] ; <> if exit then
            1 +to style-bytes
          then
        then
        style-bytes +to valid-addr
        style-bytes negate +to valid-bytes
        valid-bytes 1 = if 0 to valid-bytes then
      repeat
      begin bytes 0> while
        0 addr bytes self parse-dec { style style-bytes }
        style-bytes 0= bytes 1 = and if
          1 +to style-bytes
        else
          style-bytes bytes 1- < if
            1 +to style-bytes
          then
        then
        style-bytes +to addr
        style-bytes negate +to bytes
        style self handle-color-style
        bytes 1 = if 0 to bytes then
      repeat
    ; define parse-color-style

    \ Handle setting the text color and style
    :noname { style self -- }
      style
      dup ansi-term::black >= over ansi-term::white <= and if
        self handle-fg-color exit
      then
      dup ansi-term::b-black >= over ansi-term::b-white <= and if
        self handle-fg-color exit
      then
      dup ansi-term::black ansi-term::background >=
      over ansi-term::white ansi-term::background <= and if
        self handle-bk-color exit
      then
      dup ansi-term::b-black ansi-term::background >=
      over ansi-term::b-white ansi-term::background <= and if
        self handle-bk-color exit
      then
      case
        0 of self handle-reset-color-style endof
        1 of self handle-bold endof
        2 of self handle-dim endof
        4 of self handle-underline endof
        7 of self handle-reverse endof
        22 of self handle-normal endof
        24 of self handle-not-underline endof
        27 of self handle-not-reverse endof
        39 of self handle-default-fg-color endof
        49 of self handle-default-bk-color endof
      endcase
    ; define handle-color-style
    
    \ Handle setting the foreground color
    :noname { color self -- }
      false self fg-color-default !
      color self fg-color !
    ; define handle-fg-color

    \ Handle setting the background color
    :noname { color self -- }
      false self bk-color-default !
      color ansi-term::ansi-term-internal::background-offset - self bk-color !
    ; define handle-bk-color

    \ Handle resetting the color and style
    :noname { self -- }
      self handle-normal
      self handle-default-fg-color
      self handle-default-bk-color
    ; define handle-reset-color-style

    \ Handle setting bold style
    :noname { self -- }
      attr-bold self attrs bis!
    ; define handle-bold

    \ Handle setting dim style
    :noname { self -- }
      attr-dim self attrs bis!
    ; define handle-dim

    \ Handle setting underlined style
    :noname { self -- }
      attr-underline self attrs bis!
    ; define handle-underline

    \ Handle setting reversed style
    :noname { self -- }
      attr-reverse self attrs bis!
    ; define handle-reverse

    \ Handle setting normal style
    :noname { self -- }
      0 self attrs !
    ; define handle-normal

    \ Handle setting non-underlined style
    :noname { self -- }
      attr-underline self attrs bic!
    ; define handle-not-underline

    \ Handle setting non-reversed style
    :noname { self -- }
      attr-reverse self attrs bic!
    ; define handle-not-reverse

    \ Handle setting the default foreground color
    :noname { self -- }
      default-fg-color self fg-color !
      true self fg-color-default !
    ; define handle-default-fg-color

    \ Handle setting the default background color
    :noname { self -- }
      default-bk-color self bk-color !
      true self bk-color-default !
    ; define handle-default-bk-color

    \ Handle a carriage return
    :noname { self -- }
      self left-margin @ self cursor-x !
    ; define handle-return
    
    \ Handle a linefeed
    :noname { self -- }
      self cursor-y @ self bottom-margin @ < if
        1 self cursor-y +!
      else
        self cursor-y @ self bottom-margin @ = if
          1 self scroll-up
        else
          self cursor-y @ [ term-height 1- ] literal < if
            1 self cursor-y +!
          then
        then
      then
    ; define handle-linefeed
    
    \ Handle a backspace
    :noname { self -- }
      -1 self cursor-x +!
      self cursor-x @ 0< if
        term-width 1- self cursor-x !
        self cursor-y @ 1- 0 max self cursor-y !
      then
    ; define handle-backspace

    \ Handle a tab
    :noname { self -- }
      self cursor-x @ 1+ tab-size align term-width min self cursor-x @ - 0 ?do
        bl self handle-char
      loop
    ; define handle-tab
    
    \ Handle an ordinary character
    :noname { c self -- }
      c $20 < c $7E > or if exit then
      self cursor-x @ self cursor-y @ { x y }
      x self right-margin @ 1+ = x term-width = or if
        self left-margin @ to x
        y self bottom-margin @ = if
          1 self scroll-up
        else
          y term-height 1- < if
            y 1+ to y
          then
        then
      then
      y self cursor-y !
      x 1+ self cursor-x !
      term-width y * x + { offset }
      c self chars-buf offset + dup { char-addr } c@ <>
      self attrs @ dup { this-attrs }
      self attrs-buf offset + dup { attrs-addr } c@ <> or
      self fg-color @ dup { this-fg-color }
      self fg-colors-buf offset + dup { fg-color-addr } c@ <> or
      self bk-color @ dup { this-bk-color }
      self bk-colors-buf offset + dup { bk-color-addr } c@ <> or if
        c char-addr c!
        this-attrs attrs-addr c!
        this-fg-color fg-color-addr c!
        this-bk-color bk-color-addr c!
        x y self draw-char
      then
    ; define handle-char

    \ Handle a bell
    :noname { self -- }
      self audible-bell-enabled @ if beep then
      self visual-bell-enabled @ if self display-bell then
    ; define handle-bell

    \ Display a visual bell
    :noname { self -- }
      self draw-cursor
      self do-update-display
      self invert-display
      self do-update-display
      visual-bell-ms ms
      self invert-display
      self do-update-display
      self clear-cursor
    ; define display-bell
    
    \ Carry out an operation with the PicoCalc terminal locked. Note that
    \ executing operations that print to the PicoCalc terminal should be avoided
    \ because they may block indefinitely.
    :noname ( xt self -- )
      term-lock with-lock
    ; define do-with-term-lock

    \ Carry out setting visual bell enabled
    :noname ( enabled self -- )
      visual-bell-enabled !
    ; define do-visual-bell-enabled!

    \ Carry out getting visual bell enabled
    :noname ( self -- enabled )
      visual-bell-enabled @
    ; define do-visual-bell-enabled@
    
    \ Carry out setting audible bell enabled
    :noname ( enabled self -- )
      audible-bell-enabled !
    ; define do-audible-bell-enabled!

    \ Carry out getting audible bell enabled
    :noname ( self -- enabled )
      audible-bell-enabled @
    ; define do-audible-bell-enabled@

    \ Carry out setting the screenshot hook
    :noname ( xt self -- )
      screenshot-hook !
    ; define do-screenshot-hook!

    \ Carry out getting the screenshot hook
    :noname ( self -- xt )
      screenshot-hook @
    ; define do-screenshot-hook@

    \ Carry out setting raw keys enabled
    :noname ( enabled self -- )
      [: { enabled self }
        enabled self bios-intf picocalc-raw-keys!
        enabled not if self input-task @ if 0 self input-task @ notify then then
      ;] over raw-key-lock with-lock
    ; define do-raw-keys-enabled!

    \ Carry out getting raw keys enabled
    :noname ( self -- enabled )
      bios-intf picocalc-raw-keys@
    ; define do-raw-keys-enabled@

    \ Get whether a raw key is available
    :noname ( self -- available )
      [: { self }
        self bios-intf picocalc-raw-keys@ if
          self bios-intf picocalc-keys>?
        else
          false
        then
      ;] over raw-key-lock with-lock
    ; define do-raw-key>?

    \ Get a raw key
    :noname { self -- attributes key }
      begin
        self [: { self }
          self bios-intf picocalc-raw-keys@ if
            self bios-intf picocalc-keys> true
          else
            false
          then
        ;] self raw-key-lock with-lock
        dup not if pause-reschedule-last then
      until
    ; define do-raw-key>

    \ Check whether the margins are maximal
    :noname { self -- max? }
      self top-margin @ 0=
      self bottom-margin @ [ term-height 1- ] literal = and
      self max-left-right-margins? and
    ; define max-margins?

    \ Check whether the left-right margins are maximal
    :noname { self -- max? }
      self left-margin @ 0= self right-margin @ [ term-width 1- ] literal = and
    ; define max-left-right-margins?
    
    \ Draw the cursor
    :noname { self -- }
      true self cursor-x @ self cursor-y @ self draw-char-with-cursor
    ; define draw-cursor

    \ Clear the cursor
    :noname { self -- }
      self cursor-visible @ { saved-cursor-visible }
      false self cursor-visible !
      self draw-cursor
      saved-cursor-visible self cursor-visible !
    ; define clear-cursor

    \ Draw a character
    :noname { x y self -- }
      false x y self draw-char-with-cursor
    ; define draw-char

    \ Input a string
    :noname ( c-addr u self -- )
      [: input-stream send-stream-no-block ;] try
      ?dup if dup ['] x-would-block = if 2drop 2drop else ?raise then then
    ; define input-string

    \ Test the output stream for room for a byte
    :noname ( self -- room )
      output-stream stream-full? not
    ; define >term?

    \ Enqueue a byte to the output stream
    :noname { W^ c self -- }
      c 1 self output-stream send-stream
    ; define >term

    \ Type to the output stream
    :noname ( addr bytes self -- )
      output-stream send-stream-parts
    ; define type-term
    
    \ Test the input stream for availability of a byte
    :noname ( self -- available? )
      input-stream stream-empty? not
    ; define term>?

    \ Dequeue a byte from the input stream
    :noname { self -- c }
      0 { W^ buf }
      buf 1 self input-stream recv-stream drop
      buf c@
    ; define term>

    \ Dequeue a string into a buffer into the input stream
    :noname { addr bytes delimieter self -- bytes' }
      self input-stream { stream }
      delimiter 0= if
        addr bytes stream recv-stream-no-block
      else
        bytes 0 ?do
          addr i + 1 stream recv-stream-no-block 0= if i to bytes leave then
          addr i + c@ delimiter execute if i 1+ to bytes leave then
        loop
        bytes
      then
    ; define accept-raw-term
    
    \ Flush terminal output
    :noname { self -- }
      begin self output-stream stream-empty? not while
        pause-reschedule-last
      repeat
    ; define flush-term

    \ Refresh the terminal
    :noname ( self -- )
      [: { self }
        term-height 0 ?do
          term-width 0 ?do true i j self draw-char-with-cursor loop
        loop
        self do-update-display
      ;] over do-with-term-lock
    ; define do-refresh-term

    \ Update the default foreground color
    :noname { self -- }
      self fg-color-default @ if default-fg-color self fg-color ! then
    ; define update-default-fg-color

    \ Update the default background color
    :noname { self -- }
      self bk-color-default @ if default-bk-color self bk-color ! then
    ; define update-default-bk-color

  end-implement

  \ Get the terminal pixel dimensions
  : term-pixels-dim@ ( -- width height ) display-width display-height ;

  \ Get the terminal dimensions in characters
  : term-dim@ ( -- width height ) term-width term-height ;

  \ Get the terminal character dimensions
  : term-char-dim@ ( -- width height ) char-width char-height ;

  \ Get the terminal font
  : term-font@ ( -- font )
    [ use-4x8-font? ] [if] a-simple-font-4x8 [then]
    [ use-5x8-font? ] [if] a-simple-font-5x8 [then]
    [ use-5x8-v2-font? ] [if] a-simple-font-5x8-v2 [then]
    [ use-6x8-font? ] [if] a-simple-font-6x8 [then]
    [ use-6x12-font? ] [if] a-simple-font-6x12 [then]
    [ use-7x8-font? ] [if] a-simple-font [then]
  ;

  \ Get the terminal default foreground color
  : term-default-fg-color@ ( -- color-const ) default-fg-color ;

  \ Set the terminal default foreground color
  : term-default-fg-color! ( color-const -- )
    dup validate-color to default-fg-color
  ;

  \ Get the terminal default background color
  : term-default-bk-color@ ( -- color-const ) default-bk-color ;

  \ Set the terminal default background color
  : term-default-bk-color! ( color-const -- )
    dup validate-color to default-bk-color
  ;

  \ Get a terminal color as RGB8
  : term-color-rgb8@ ( color-const -- color )
    dup validate-color get-color
  ;

  \ Set a terminal color as RGB8
  : term-color-rgb8! ( color color-const -- )
    dup validate-color over $100 u< averts x-color-not-8-bit
    color-index current-term-colors + c!
  ;
  
end-module
