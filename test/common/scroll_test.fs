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

begin-module scroll-test

  ansi-term import

  : fill-rect-chars { c row column rows columns -- }
    row dup rows + swap ?do i column go-to-coord columns 0 ?do c emit loop loop
  ;
  
  : full-term-scroll-up { lines -- }
    disable-set-left-right-margins
    get-terminal-size { rows columns }
    0 rows 1- set-top-bottom-margins
    black color-effect!
    b-green background color-effect!
    underline color-effect!
    reverse-color-off color-effect!
    [char] * 0 0 rows columns fill-rect-chars
    lines scroll-up
    key drop
    b-blue color-effect!
    b-red background color-effect!
    underline-off color-effect!
    reverse-color color-effect!
    [char] * 0 0 rows columns fill-rect-chars
    lines scroll-up
    key drop
    reset-terminal-color
  ;

  : full-term-scroll-down { lines -- }
    disable-set-left-right-margins
    get-terminal-size { rows columns }
    0 rows 1- set-top-bottom-margins
    black color-effect!
    b-green background color-effect!
    underline color-effect!
    reverse-color-off color-effect!
    [char] * 0 0 rows columns fill-rect-chars
    lines scroll-down
    key drop
    b-blue color-effect!
    b-red background color-effect!
    underline-off color-effect!
    reverse-color color-effect!
    [char] * 0 0 rows columns fill-rect-chars
    lines scroll-down
    key drop
    reset-terminal-color
  ;
  
  : center-height-term-scroll-up { lines -- }
    disable-set-left-right-margins
    get-terminal-size { rows columns }
    rows 3 / rows 2 * 3 / 1- set-top-bottom-margins
    black color-effect!
    b-green background color-effect!
    underline color-effect!
    reverse-color-off color-effect!
    [char] * 0 0 rows columns fill-rect-chars
    lines scroll-up
    key drop
    b-blue color-effect!
    b-red background color-effect!
    underline-off color-effect!
    reverse-color color-effect!
    [char] * 0 0 rows columns fill-rect-chars
    lines scroll-up
    key drop
    reset-terminal-color
    0 rows 1- set-top-bottom-margins
  ;

  : center-height-term-scroll-down { lines -- }
    disable-set-left-right-margins
    get-terminal-size { rows columns }
    rows 3 / rows 2 * 3 / 1- set-top-bottom-margins
    black color-effect!
    b-green background color-effect!
    underline color-effect!
    reverse-color-off color-effect!
    [char] * 0 0 rows columns fill-rect-chars
    lines scroll-down
    key drop
    b-blue color-effect!
    b-red background color-effect!
    underline-off color-effect!
    reverse-color color-effect!
    [char] * 0 0 rows columns fill-rect-chars
    lines scroll-down
    key drop
    reset-terminal-color
    0 rows 1- set-top-bottom-margins
  ;

  : center-term-scroll-up { lines -- }
    enable-set-left-right-margins
    get-terminal-size { rows columns }
    rows 3 / rows 2 * 3 / 1- set-top-bottom-margins
    columns 3 / columns 2 * 3 / 1- set-left-right-margins
    black color-effect!
    b-green background color-effect!
    underline color-effect!
    reverse-color-off color-effect!
    [char] * 0 0 rows columns fill-rect-chars
    lines scroll-up
    key drop
    b-blue color-effect!
    b-red background color-effect!
    underline-off color-effect!
    reverse-color color-effect!
    [char] * 0 0 rows columns fill-rect-chars
    lines scroll-up
    key drop
    reset-terminal-color
    disable-set-left-right-margins
    0 rows 1- set-top-bottom-margins
  ;

  : center-term-scroll-down { lines -- }
    enable-set-left-right-margins
    get-terminal-size { rows columns }
    rows 3 / rows 2 * 3 / 1- set-top-bottom-margins
    columns 3 / columns 2 * 3 / 1- set-left-right-margins
    black color-effect!
    b-green background color-effect!
    underline color-effect!
    reverse-color-off color-effect!
    [char] * 0 0 rows columns fill-rect-chars
    lines scroll-down
    key drop
    b-blue color-effect!
    b-red background color-effect!
    underline-off color-effect!
    reverse-color color-effect!
    [char] * 0 0 rows columns fill-rect-chars
    lines scroll-down
    key drop
    reset-terminal-color
    disable-set-left-right-margins
    0 rows 1- set-top-bottom-margins
  ;
  
  : run-test ( -- )
    page
    1 full-term-scroll-up
    1 full-term-scroll-down
    1 center-height-term-scroll-up
    1 center-height-term-scroll-down
    1 center-term-scroll-up
    1 center-term-scroll-down
    5 full-term-scroll-up
    5 full-term-scroll-down
    5 center-height-term-scroll-up
    5 center-height-term-scroll-down
    5 center-term-scroll-up
    5 center-term-scroll-down
    10 full-term-scroll-up
    10 full-term-scroll-down
    10 center-height-term-scroll-up
    10 center-height-term-scroll-down
    10 center-term-scroll-up
    10 center-term-scroll-down
    page
  ;

end-module
