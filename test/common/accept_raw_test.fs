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

begin-module accept-raw-test

  256 constant buf-size
  
  : basic-accept-raw-test ( -- )
    buf-size [: { buf }
      begin
        buf buf-size [: $0D = ;] accept-raw { bytes }
        bytes 0> if
          buf bytes type
          buf bytes 1- + c@ $0D =
        else
          false
        then
      until
    ;] with-allot
  ;

  : file-accept-raw-test ( path-addr path-bytes -- )
    buf-size [: ( path-addr path-bytes buf )
      -rot [: { buf }
        begin key? while
          buf buf-size [: $0A = ;] accept-raw { bytes }
          bytes 0> if
            buf bytes 1- + c@ $0A = if
              buf bytes 1- type cr
            else
              buf bytes type
            then
          then
        repeat
      ;] fat32-tools::with-file-input
    ;] with-allot
  ;
  
end-module
