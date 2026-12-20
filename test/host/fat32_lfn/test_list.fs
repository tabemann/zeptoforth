: compat::u.r ( u width -- ) u.r ;
: date-time-year ; : date-time-month 8 + ; : date-time-day 9 + ; : date-time-hour 10 + ; : date-time-minute 11 + ;
create ent 40 allot  variable ent-dt
: entry-dir? 11 + c@ $10 and 0<> ; : entry-file? 11 + c@ $58 and 0= ; : entry-file-size 28 + ;
: modify-date-time@ ( date-time entry -- ) drop ent-dt @ swap 16 move ;
include list.fs
create now 16 allot create dt 16 allot create scratch 16 allot
: set ( min hour day month year addr -- ) >r r@ ! r@ 8 + c! r@ 9 + c! r@ 10 + c! r> 11 + c! ;
0 12 20 12 2026 now set
: row ( addr u attr size -- ) ent 28 + ! ent 11 + c! ent scratch now list-entry ;
: ruler cr 8 0 do ." 1234567890" loop ;
ruler list-header.
5 9 20 12 2026 dt set dt ent-dt !
s" short.txt" 0 123 row
s" Sub Directory" $10 0 row
30 23 1 7 2026 dt set
s" exactly six months back is recent.txt" 0 4000000000 row
59 8 30 6 2026 dt set
s" older than six months shows the year.txt" 0 1 row
0 0 3 1 2027 dt set
s" future date shows the year.txt" 0 1 row
s" a very long file name that goes on and on past the end of the name column.txt" 0 42 row
s" a very long directory name that goes on and on past the end of the column" $10 0 row
s" ünïcödé nämé thät ïs löng énoügh to nééd trüncätïon ät fïfty-sïx pöïnts.txt" 0 7 row
s" emoji 😀😀😀😀😀😀😀😀😀😀😀😀😀😀😀😀😀😀😀😀😀😀😀😀😀😀😀😀😀😀😀😀😀😀😀😀😀😀😀😀😀😀😀😀😀😀😀😀😀😀😀😀😀😀😀😀.txt" 0 7 row
s" exactly fifty-six code points long name for a file .txt" 2dup cr . . 0 7 row
cr bye
