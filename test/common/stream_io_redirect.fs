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

begin-module stream-io-redirect

  stream import
  console import
  task import

  256 constant my-stream-bytes
  my-stream-bytes stream-size buffer: my-stream

  : do-init-stream ( -- )
    my-stream-bytes my-stream init-stream
    0 [:
      emit-hook @ my-stream [: { saved-emit-hook }
        begin key? if key saved-emit-hook execute else pause then again
      ;] with-stream-input
    ;] 320 256 512 spawn c" stream-output" over task-name! run
  ;
  initializer do-init-stream
  
  : message ( addr bytes -- )
    my-stream [:
      begin emit? not while pause repeat $0D emit type flush-console
    ;] with-stream-output
  ;
  
end-module
