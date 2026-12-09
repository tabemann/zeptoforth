\ Copyright (c) 2023 Travis Bemann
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

compile-to-flash

begin-module console

  task import
  stream import
  closure import
  slock import
  alarm import

  \ End of input exception
  : x-end-of-input ( -- ) ." end of input" cr ;

  begin-module console-internal

    begin-structure stream-output-size
      closure-size +field stream-emit
      closure-size +field stream-emit?
      closure-size +field stream-flush-console
      closure-size +field stream-type
    end-structure

    begin-structure stream-input-size
      closure-size +field stream-key
      closure-size +field stream-key?
      closure-size +field stream-accept-raw
    end-structure

    \ Initialize stream output
    : init-stream-output { stream stream-output -- }
      stream stream-output stream-emit [:
        { W^ c stream } c 1 stream send-stream
      ;] bind
      stream stream-output stream-emit? [:
        stream-full? not
      ;] bind
      stream stream-output stream-flush-console [:
        begin dup stream-empty? dup not if pause then until drop
      ;] bind
      stream stream-output stream-type ['] send-stream-parts bind
    ;

    \ Initialize stream input
    : init-stream-input { stream stream-input -- }
      stream stream-input stream-key [:
        { stream } 0 { W^ c } c 1 stream recv-stream drop c c@
      ;] bind
      stream stream-input stream-key? [:
        stream-empty? not
      ;] bind
      stream stream-input stream-accept-raw [:
        { addr bytes delimiter stream -- bytes' }
        delimiter 0= if
          addr bytes stream recv-stream-no-block
        else
          bytes 0 ?do
            addr i + 1 stream recv-stream-no-block 0= if i to bytes leave then
            addr i + c@ delimiter execute if i 1+ to bytes leave then
          loop
          bytes
        then
      ;] bind
    ;

  end-module> import
  
  \ Set the current input within an xt
  : with-input ( input-hook input?-hook xt -- )
    key-hook @ key?-hook @ { saved-input-hook saved-input?-hook }
    accept-raw-hook @ { saved-accept-raw-hook }
    [:
      ['] do-accept-raw-hook accept-raw-hook !
      swap key?-hook ! swap key-hook ! execute
    ;] try
    saved-accept-raw-hook accept-raw-hook !
    saved-input?-hook key?-hook ! saved-input-hook key-hook !
    ?raise
  ;

  \ Set the current input within an xt with accept-raw redirection
  : with-input-and-accept-raw ( input-hook input?-hook accept-raw-hook xt -- )
    key-hook @ key?-hook @ { saved-input-hook saved-input?-hook }
    accept-raw-hook @ { saved-accept-raw-hook }
    [:
      swap accept-raw-hook !
      swap key?-hook ! swap key-hook ! execute
    ;] try
    saved-accept-raw-hook accept-raw-hook !
    saved-input?-hook key?-hook ! saved-input-hook key-hook !
    ?raise
  ;

  \ Set the current output within an xt
  : with-output ( output-hook output?-hook flush-console-hook xt -- )
    flush-console-hook @ { saved-flush-console-hook }
    emit-hook @ emit?-hook @ { saved-output-hook saved-output?-hook }
    type-hook @ { saved-type-hook }
    [:
      ['] do-type type-hook !
      swap flush-console-hook ! swap emit?-hook ! swap emit-hook ! execute
    ;] try
    saved-type-hook type-hook !
    saved-flush-console-hook flush-console-hook !
    saved-output?-hook emit?-hook ! saved-output-hook emit-hook !
    ?raise
  ;

  \ Set the current output within an xt with type-hook redirection
  : with-output-and-type
    ( output-hook output?-hook flush-console-hook type-hook xt -- )
    flush-console-hook @ { saved-flush-console-hook }
    emit-hook @ emit?-hook @ { saved-output-hook saved-output?-hook }
    type-hook @ { saved-type-hook }
    [:
      swap type-hook !
      swap flush-console-hook ! swap emit?-hook ! swap emit-hook ! execute
    ;] try
    saved-type-hook type-hook !
    saved-flush-console-hook flush-console-hook !
    saved-output?-hook emit?-hook ! saved-output-hook emit-hook !
    ?raise
  ;

  \ Set the current error output within an xt
  : with-error-output
    ( error-output-hook error-output?-hook error-flush-console-hook xt -- )
    error-flush-console-hook @ { saved-flush-console-hook }
    error-emit-hook @ error-emit?-hook @
    error-type-hook @ { saved-type-hook }
    { saved-output-hook saved-output?-hook }
    [:
      ['] do-type error-type-hook !
      swap error-flush-console-hook !
      swap error-emit?-hook ! swap error-emit-hook ! execute
    ;] try
    saved-type-hook type-hook !
    saved-flush-console-hook error-flush-console-hook !
    saved-output?-hook error-emit?-hook !
    saved-output-hook error-emit-hook !
    ?raise
  ;

  \ Set the current error output within an xt with type-hook redirection
  : with-error-output-and-type
    ( error-output-hook error-output?-hook error-flush-console-hook )
    ( error-type-hook xt -- )
    error-flush-console-hook @ { saved-flush-console-hook }
    error-emit-hook @ error-emit?-hook @
    error-type-hook @ { saved-type-hook }
    { saved-output-hook saved-output?-hook }
    [:
      swap error-type-hook !
      swap error-flush-console-hook !
      swap error-emit?-hook ! swap error-emit-hook ! execute
    ;] try
    saved-type-hook type-hook !
    saved-flush-console-hook error-flush-console-hook !
    saved-output?-hook error-emit?-hook !
    saved-output-hook error-emit-hook !
    ?raise
  ;

  \ Set the current accept-raw hook within an xt
  : with-accept-raw ( accept-raw-hook xt -- )
    accept-raw-hook @ { saved-accept-raw-hook }
    [:
      swap accept-raw-hook ! execute
    ;] try saved-accept-raw-hook accept-raw-hook ! ?raise
  ;

  \ Set the current type hook within an xt
  : with-type ( type-hook xt -- )
    type-hook @ { saved-type-hook }
    [:
      swap type-hook ! execute
    ;] try saved-type-hook type-hook ! ?raise
  ;

  \ Set the current error type hook within an xt
  : with-error-type ( error-type-hook -- )
    error-type-hook @ { saved-error-type-hook }
    [:
      swap error-type-hook ! execute
    ;] try saved-error-type-hook error-type-hook ! ?raise
  ;
  
  \ Set the current input to null within an xt
  : with-null-input ( xt -- )
    ['] false ['] false rot with-input
  ;

  \ Set the current output to null within an xt
  : with-null-output ( xt -- )
    ['] drop ['] true rot [: ;] swap with-output
  ;

  \ Set the current error output to null within an xt
  : with-null-error-output ( error-output-hook error-output?-hook xt -- )
    ['] drop ['] true rot [: ;] swap with-error-output
  ;

  \ Set the curent input to serial within an xt
  : with-serial-input ( xt -- )
    ['] serial::serial-internal::do-key
    ['] serial::serial-internal::do-key?
    rot with-input
  ;

  \ Set the current output to serial within an xt
  : with-serial-output ( xt -- )
    ['] serial::serial-internal::do-emit
    ['] serial::serial-internal::do-emit?
    rot
    ['] serial::serial-internal::do-flush-console
    swap with-output
  ;

  \ Set the current error output to serial within an xt
  : with-serial-error-output ( xt -- )
    ['] serial::serial-internal::do-emit
    ['] serial::serial-internal::do-emit?
    rot
    ['] serial::serial-internal::do-flush-console
    swap with-error-output
  ;

  \ Set the current input to a stream within an xt
  : with-stream-input ( stream xt -- )
    stream-input-size [:
      rot over init-stream-input
      dup stream-key
      swap dup stream-key?
      swap stream-accept-raw
      3 roll with-input-and-accept-raw
    ;] with-aligned-allot
  ;
  
  \ Set the current output to a stream within an xt
  : with-stream-output ( stream xt -- )
    stream-output-size [:
      rot over init-stream-output
      dup stream-emit
      swap dup stream-emit?
      swap dup stream-flush-console
      swap stream-type
      4 roll with-output-and-type
    ;] with-aligned-allot
  ;

  \ Set the current error output to a stream within an xt
  : with-stream-error-output ( stream xt -- )
    stream-output-size [:
      rot over init-stream-output
      dup stream-emit
      swap dup stream-emit?
      swap dup stream-flush-console
      swap stream-type
      4 roll with-error-output-and-type
    ;] with-aligned-allot
  ;

  \ Set the current error output to the current output
  : with-output-as-error-output ( xt -- )
    emit-hook @
    swap emit?-hook @
    swap flush-console-hook @
    swap type-hook @
    swap with-error-output-and-type
  ;

end-module

compile-to-ram
