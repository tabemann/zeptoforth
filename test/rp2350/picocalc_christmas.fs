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

begin-module christmas

  turtle import
  float32 import
  
  15 value level
  60e0 value length
  
  : step ( -- )
    level 0> if
      length v>n forward
      -1 +to level
      length 0.8e0 v* to length
      recurse
      -2 +to level
      length 0.8e0 v/ 0.5e0 v* to length
      120 left
      recurse
      240 right
      recurse
      120 left
      3 +to level
      length 0.5e0 v/ to length
      penup
      length v>n backward
      pendown
    then
  ;
  
  : draw-tree ( -- )
    level length { level' length' }
    [:
      page 0 255 0 setpencolor penup home clear 140 backward pendown step
    ;] try
    255 255 255 setpencolor
    level' to level length' to length
    ?raise
  ;
  
end-module
